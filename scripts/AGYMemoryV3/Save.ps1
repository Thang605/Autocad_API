#requires -Version 5.1
# Chỉ ghi kết quả cục bộ đã thu gọn. Không lưu payload của Antigravity.
[CmdletBinding()]
param([Parameter(Mandatory)][ValidateSet('Stop','Probe','Previous','Check','IdentityOnly')][string]$Mode)
$ErrorActionPreference='Stop'
$isHook=$Mode -in 'Stop','Probe'
$stage='Input';$canReport=$false;$reason=$null;$r=$null
$context=[ordered]@{HasProject=[bool]$env:ANTIGRAVITY_PROJECT_ID;HasSession=[bool]$env:ANTIGRAVITY_CONVERSATION_ID}
try {
    $id=$env:ANTIGRAVITY_CONVERSATION_ID
    if($isHook){
        $stdin=[IO.StreamReader]::new([Console]::OpenStandardInput(),[Text.Encoding]::UTF8)
        try{$eventData=$stdin.ReadToEnd()|ConvertFrom-Json}finally{$stdin.Dispose()}
        if($eventData.hookEventName -cne 'Stop' -or $eventData.terminationReason -cnotin 'NO_TOOL_CALL','TERMINAL_STEP_TYPE' -or
            $eventData.error -or $eventData.conversationId -isnot [string] -or $eventData.workspacePaths -isnot [array] -or
            $eventData.workspacePaths.Count -ne 1 -or $eventData.workspacePaths[0] -isnot [string]){return}
        if($id -and $id -cne $eventData.conversationId){return}
        $id=$eventData.conversationId
    }
    if($PSScriptRoot -ine (Join-Path $env:LOCALAPPDATA 'AGYMemoryV3')){throw 'Chỉ chạy bản đã cài trên máy.'}
    if($Mode -eq 'Stop' -and [IO.File]::Exists("$PSScriptRoot\PAUSE")){return}
    $stage='Config'
    . "$PSScriptRoot\Core.ps1"
    Assert-MemoryLocalPath $PSScriptRoot

    $cfg=Get-LocalConfig
    if($isHook -and $eventData.workspacePaths[0].TrimEnd('\','/').Replace('/','\') -ine $cfg.Scope.Workspace){return}
    if($Mode -eq 'Check'){
        [pscustomobject]@{Version='3.0.1';Device=$cfg.Device;Scope=$cfg.Scope.Workspace;Paused=[IO.File]::Exists("$PSScriptRoot\PAUSE")}
        return
    }
    $canReport=$Mode -eq 'Stop'
    $stage='Identity'
    Assert-Session $cfg $id
    if($Mode -eq 'IdentityOnly'){
        [pscustomobject]@{Mode=$Mode;Status='Verified';Context=$context}
        return
    }
    $stage='Snapshot'
    $r=Save-ScopedTurn $cfg $id -PriorOnly:($Mode -in 'Previous','Probe') -Preview:($Mode -eq 'Probe')
    if(!$isHook){$r;return}
    if($Mode -eq 'Probe'){
        if($r.Status -notin 'Preview','Skip'){throw 'Không thử được phiên.'}
        [Console]::Error.WriteLine('AGY3 PROBE: '+$r.Status+'; messages='+$r.Messages)
        return
    }
    $stage=$r.Status
} catch {
    if($stage -in 'Identity','Snapshot'){
        $reason=Get-IdentityFailure $_
        if($stage -eq 'Snapshot' -and $reason -ne 'Unknown'){$stage='IdentityRecheck'}
    }
    if(!$isHook){throw}
    if($Mode -eq 'Probe'){[Console]::Error.WriteLine('AGY3 PROBE failed: '+$stage+' '+$reason);exit 1}
    $stage='Failed:'+ $stage
} finally {
    if($canReport){
        try{
            $report=Join-Path $PSScriptRoot 'LastStop.json'
            $tmp=Join-Path $PSScriptRoot ([guid]::NewGuid().ToString('N')+'.tmp')
            $status=New-StopReport $stage $reason $context $r
            $null=Write-Once $tmp ($status|ConvertTo-Json -Compress)
            if(Test-MemoryEntry $report){Assert-MemoryLocalPath $report;[IO.File]::Replace($tmp,$report,[NullString]::Value)}else{[IO.File]::Move($tmp,$report)}
        }catch{[Console]::Error.WriteLine('AGY3: status unavailable')}
    }
    if($isHook){[Console]::Out.WriteLine('{"decision":"allow"}')}
}
