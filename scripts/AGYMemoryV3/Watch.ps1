#requires -Version 5.1
[CmdletBinding()]
param([Parameter(Mandatory)][ValidateSet('Start','Check','Stop','Verify')][string]$Mode)
$ErrorActionPreference='Stop'
$base=Join-Path $env:LOCALAPPDATA 'AGYMemoryV3'
if($PSScriptRoot -ine (Join-Path $base 'WatchPilot')){throw 'Chỉ dùng bản thử cài trên máy.'}
$signal='Local\AGYMemoryV3-Watch-'+[Security.Principal.WindowsIdentity]::GetCurrent().User.Value
# Kiểm tra và dừng không cần truy cập lịch sử, Dropbox hay agentapi.
if($Mode -in 'Stop','Check'){
    $handle=$null
    $exists=[Threading.EventWaitHandle]::TryOpenExisting($signal,[ref]$handle)
    try{
        if($Mode -eq 'Stop'){
            if($exists){[void]$handle.Set();'Đã gửi yêu cầu dừng.'}else{'Bộ theo dõi chưa chạy.'}
            return
        }
        $report=Join-Path $PSScriptRoot 'LastWatch.json'
        $data=if([IO.File]::Exists($report)){[IO.File]::ReadAllText($report)|ConvertFrom-Json}
        [pscustomobject]@{Version='3.1-pilot';Running=($exists -and !$handle.WaitOne(0));Paused=[IO.File]::Exists("$base\PAUSE");Current=$data.Current;LastSaved=$data.LastSaved}
        return
    }finally{if($handle){$handle.Dispose()}}
}
. "$base\Core.ps1"
Assert-MemoryLocalPath $PSScriptRoot
. "$PSScriptRoot\WatchLib.ps1"
$cfg=Get-LocalConfig
$conversation=$env:ANTIGRAVITY_CONVERSATION_ID
if($conversation -cnotmatch $GuidPattern -or !$env:ANTIGRAVITY_PROJECT_ID){throw 'Cần phiên chính Antigravity của dự án.'}
Assert-WatchBinding $cfg $conversation
$folder=Join-Path $env:USERPROFILE ".gemini\antigravity\brain\$conversation\.system_generated\logs"
Assert-MemoryLocalPath $folder
Assert-MemoryLocalPath (Join-Path $folder 'transcript.jsonl')
if(Test-MemoryEntry "$base\PAUSE"){throw 'Đang tạm dừng.'}
if($Mode -eq 'Verify'){
    [pscustomobject]@{Version='3.1-pilot';Verified=$true;Running=(Test-WatchActive $signal)}
    return
}
$lease=New-WatchLease $signal
$events=$null;$last=$null;$first=$true;$final='Stopped'
try{
    $events=[AGYWatch.Changes]::new($folder,$base)
    while(!$events.Ending($lease)){
        if(Test-MemoryEntry "$base\PAUSE"){break}
        # Chỉ thử lại tối đa hai lần khi nguồn bận trong cùng sự kiện.
        for($attempt=0;$attempt -lt 3;$attempt++){
            try{$result=Invoke-WatchCapture $cfg $conversation $events $lease $first}
            catch [IO.IOException]{$result=New-WatchResult 'Retry' 'Busy' $null}
            if($result.Status -ne 'Retry' -or $attempt -eq 2){break}
            if($lease.WaitOne(350*($attempt+1))){break}
        }
        if($result.Status -eq 'Stopped' -or $events.Ending($lease)){break}
        if($result.Status -in 'Saved','Unchanged'){$last=$result}
        Write-WatchStatus $PSScriptRoot $result $last
        if($first){'Bộ theo dõi 3.1: '+$result.Status+' ('+$result.Trigger+'); số tin: '+$result.Messages}
        if($result.Status -ne 'Retry'){$first=$false}
        $next=$events.Next($lease,-1)
        if($next -eq 'Fault'){$final='WatchError';break}
        if($next -ne 'Changed'){break}
    }
    if($events.Faulted){$final='WatchError'}
}catch{
    $code=Get-IdentityFailure $_
    $final=if($code -ne 'Unknown'){'Identity:'+ $code}elseif($_.Exception.Message -ceq 'Watch:ContextChanged'){'ContextChanged'}else{'WatchError'}
}finally{
    if($events){$events.Dispose()}
    try{Write-WatchStatus $PSScriptRoot (New-WatchResult $final 'Exit' $null) $last}finally{$lease.Dispose()}
}
if($final -ne 'Stopped'){throw "Đã dừng an toàn: $final"}
