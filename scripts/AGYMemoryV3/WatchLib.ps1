#requires -Version 5.1
$ErrorActionPreference='Stop'
if(!('AGYWatch.Changes' -as [type])){
    Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'WatchEvents.cs')))
}
function New-WatchLease([string]$Name){
    $created=$false
    $handle=[Threading.EventWaitHandle]::new($false,[Threading.EventResetMode]::ManualReset,$Name,[ref]$created)
    if(!$created){$handle.Dispose();throw 'Watch:AlreadyRunning'}
    return $handle
}
function Test-WatchActive([string]$Name){
    $handle=$null
    if(![Threading.EventWaitHandle]::TryOpenExisting($Name,[ref]$handle)){return $false}
    try{return !$handle.WaitOne(0)}finally{$handle.Dispose()}
}
function Request-WatchStop([string]$Name){
    $handle=$null
    if(![Threading.EventWaitHandle]::TryOpenExisting($Name,[ref]$handle)){return}
    try{[void]$handle.Set()}finally{$handle.Dispose()}
}
function Get-WatchAction($Chat,[bool]$First){
    if($Chat.Status -eq 'Retry'){return 'Retry'}
    if($Chat.Status -ne 'OK'){return 'Skip'}
    if(!$Chat.Complete){if($First){return 'Previous'};return 'Pending'}
    if(!$Chat.ReplyKept){return 'Filtered'}
    return 'Complete'
}
function New-WatchResult([string]$Status,[string]$Trigger,$Item){
    $v=[ordered]@{Version='3.1-pilot';LocalTime=(Get-Date).ToString('o');Status=$Status;Trigger=$Trigger}
    if($Item){
        $v.Messages=[int]$Item.Messages;$v.Filtered=[int]$Item.Filtered;$v.ReplyKept=[bool]$Item.ReplyKept
        if($Item.File -cmatch '\Av[0-9]{8}\.txt\z'){$v.File=$Item.File}
    }
    return [pscustomobject]$v
}
function Write-WatchStatus([string]$State,$Current,$LastSaved=$null){
    Assert-MemoryLocalPath $State
    $dest=Join-Path $State 'LastWatch.json'
    $tmp=Join-Path $State ([guid]::NewGuid().ToString('N')+'.tmp')
    $body=[pscustomobject]@{Current=$Current;LastSaved=$LastSaved}|ConvertTo-Json -Depth 4 -Compress
    $null=Write-Once $tmp $body
    if(Test-MemoryEntry $dest){
        Assert-MemoryLocalPath $dest
        [IO.File]::Replace($tmp,$dest,[NullString]::Value)
    }else{[IO.File]::Move($tmp,$dest)}
}
function Assert-WatchBinding($Expected,[string]$Conversation){
    $live=Get-LocalConfig
    if(!$Conversation -or $env:ANTIGRAVITY_CONVERSATION_ID -cne $Conversation -or
       $env:ANTIGRAVITY_PROJECT_ID -cne $Expected.Scope.ProjectId -or
       $live.Device -cne $Expected.Device -or $live.Box -ine $Expected.Box -or
       $live.Scope.ProjectId -cne $Expected.Scope.ProjectId -or
       $live.Scope.Workspace -ine $Expected.Scope.Workspace -or
       $live.Scope.Workspace -ine (Get-Location).Path){throw 'Watch:ContextChanged'}
    Assert-Session $live $Conversation
}
function Invoke-WatchCapture($Cfg,[string]$Conversation,$Events,$Lease,[bool]$First){
    $trigger=if($First){'Startup'}else{'Change'}
    Assert-WatchBinding $Cfg $Conversation
    $logs=Join-Path $env:USERPROFILE ".gemini\antigravity\brain\$Conversation\.system_generated\logs"
    $pause=Join-Path $env:LOCALAPPDATA 'AGYMemoryV3\PAUSE'
    if($Events.Ending($Lease) -or (Test-MemoryEntry $pause)){return New-WatchResult 'Stopped' $trigger $null}
    Assert-MemoryLocalPath $logs
    $stamp=Get-ChatStamp $logs
    $chat=Read-CheckedChat $logs
    if($stamp -cne (Get-ChatStamp $logs)){return New-WatchResult 'Retry' $trigger $null}
    $action=Get-WatchAction $chat $First
    if($action -eq 'Previous'){
        # Lúc khởi động chỉ lấy các lượt trước trong cùng phiên.
        Assert-WatchBinding $Cfg $Conversation
        Assert-MemoryLocalPath $logs
        if($stamp -cne (Get-ChatStamp $logs)){return New-WatchResult 'Retry' $trigger $null}
        $chat=Read-CheckedChat $logs -PriorOnly
        if($chat.Status -eq 'Retry'){return New-WatchResult 'Retry' $trigger $null}
        $trigger='Previous'
    }elseif($action -ne 'Complete'){return New-WatchResult $action $trigger $null}
    if($chat.Status -ne 'OK' -or !$chat.Count -or !$chat.Text){return New-WatchResult 'Skip' $trigger $null}
    $lock=Open-SaveLock
    try{
        Assert-WatchBinding $Cfg $Conversation
        Assert-MemoryLocalPath $logs
        if($stamp -cne (Get-ChatStamp $logs)){return New-WatchResult 'Retry' $trigger $null}
        if($Events.Ending($Lease) -or (Test-MemoryEntry $pause)){return New-WatchResult 'Stopped' $trigger $null}
        $out=Save-ChatSnapshot $Cfg.Box 'Autocad_2026_API' $Cfg.Device $Conversation $chat.Text
        Publish-Receipt $out.Path $Cfg.Device $Conversation $Cfg.Scope.ProjectId $chat.Text
        $state=if($out.Changed){'Saved'}else{'Unchanged'}
        $stats=@{Messages=$chat.Count;Filtered=$chat.Filtered;ReplyKept=$chat.ReplyKept;File=[IO.Path]::GetFileName($out.Path)}
        return New-WatchResult $state $trigger $stats
    }finally{$lock.Dispose()}
}
