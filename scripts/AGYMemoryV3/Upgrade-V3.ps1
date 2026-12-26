#requires -Version 5.1
[CmdletBinding()]
param([switch]$CheckOnly)
$ErrorActionPreference='Stop'
. "$PSScriptRoot\Core.ps1"
. "$PSScriptRoot\UpgradeLib.ps1"
$cfg=Get-LocalConfig
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
if($root -ine $cfg.Scope.Workspace){throw 'Upgrade:WrongWorkspace'}
if($env:ANTIGRAVITY_PROJECT_ID -and $env:ANTIGRAVITY_PROJECT_ID -cne $cfg.Scope.ProjectId){throw 'Upgrade:WrongProject'}
Assert-Session $cfg $env:ANTIGRAVITY_CONVERSATION_ID
$target=Join-Path $env:LOCALAPPDATA 'AGYMemoryV3'
$files='Core.ps1','Catalog.ps1','FilterV3.ps1','Header.html','Merge.ps1','ReviewV2.ps1','Save.ps1','GOM_CHAT.cmd'
$plan=New-UpgradePlan $PSScriptRoot $target $files
if($CheckOnly){$plan;return}
if($plan.Action -ne 'Upgrade'){throw 'Upgrade:NoExistingInstall'}
if($plan.FilesToUpdate -eq 0){'Đã đúng phiên bản V3. Không cần nâng cấp.';return}
$backup=New-UpgradeBackup $target
$expected=$plan.SourceHashes
$lock=Open-SaveLock
try {
    $result=Invoke-UpgradeFiles $PSScriptRoot $target $files $expected
    [pscustomobject]@{Action='Upgrade';Device=$cfg.Device;Backup=$backup.Path;Updated=$result.Updated;Unchanged=$result.Unchanged;Preserved=$backup.Files}|Format-List
    & (Join-Path $target 'Save.ps1') -Mode Check
} catch {
    try {Restore-UpgradeFiles $target $backup.Path $files} catch {throw 'Upgrade:RollbackFailed'}
    throw
} finally {$lock.Dispose()}
