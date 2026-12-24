#requires -Version 5.1
# Chỉ đối chiếu các bản có sẵn trên máy nguồn. Mặc định không ghi.
[CmdletBinding()]
param([switch]$ConfirmLocal)
$ErrorActionPreference='Stop'
if($PSScriptRoot -ine (Join-Path $env:LOCALAPPDATA 'AGYMemoryV3')){throw 'Cần bản đã cài.'}
. "$PSScriptRoot\Core.ps1"
$cfg=Get-LocalConfig
Assert-Session $cfg $env:ANTIGRAVITY_CONVERSATION_ID
$pcDir=Join-Path $cfg.Root $cfg.Device
Assert-MemoryLocalPath $pcDir -Cloud
$stats=[ordered]@{Matched=0;Confirmed=0;Different=0;SkippedChats=0;FailedChats=0}
foreach($folder in [IO.Directory]::EnumerateDirectories($pcDir)){
    $id=[IO.Path]::GetFileName($folder)
    if($id -cnotmatch $GuidPattern){continue}
    try{
        Assert-MemoryLocalPath $folder -Cloud
        $old=@([IO.Directory]::EnumerateFiles($folder) | Where-Object {[IO.Path]::GetFileName($_) -cmatch '\Av[0-9]{8}\.txt\z' -and ![IO.File]::Exists("$_.agy3")})
        if(!$old.Count){continue}
        Assert-Session $cfg $id
        $logs=Join-Path $env:USERPROFILE ".gemini\antigravity\brain\$id\.system_generated\logs"
        Assert-MemoryLocalPath $logs
        $stamp=Get-ChatStamp $logs
        $chat=Read-CheckedChat $logs -PriorOnly:($id -ceq $env:ANTIGRAVITY_CONVERSATION_ID)
        if($chat.Status -ne 'OK' -or (!$chat.Complete -and $id -cne $env:ANTIGRAVITY_CONVERSATION_ID) -or $stamp -cne (Get-ChatStamp $logs)){$stats.SkippedChats++;continue}
        foreach($file in $old){
            if(!(Test-OldSnapshot $file $chat.Text)){$stats.Different++;continue}
            $stats.Matched++
            if(!$ConfirmLocal){continue}
            $lock=Open-SaveLock
            try{
                $now=Get-LocalConfig
                if($now.Box -ine $cfg.Box -or $now.Device -cne $cfg.Device -or $now.Scope.ProjectId -cne $cfg.Scope.ProjectId -or $now.Scope.Workspace -ine $cfg.Scope.Workspace){throw 'Đã đổi cấu hình.'}
                Assert-Session $now $id
                if($stamp -cne (Get-ChatStamp $logs) -or !(Test-OldSnapshot $file $chat.Text)){throw 'Đã thay đổi.'}
                $prefix=[Text.UTF8Encoding]::new($false,$true).GetString([Text.Encoding]::UTF8.GetBytes($chat.Text),0,([IO.FileInfo]::new($file).Length-3))
                Publish-Receipt $file $now.Device $id $now.Scope.ProjectId $prefix
                $stats.Confirmed++
            }finally{$lock.Dispose()}
        }
    }catch{$stats.FailedChats++}
}
[pscustomobject]$stats
