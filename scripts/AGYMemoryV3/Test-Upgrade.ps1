#requires -Version 5.1
$ErrorActionPreference='Stop'
. "$PSScriptRoot\Core.ps1"
. "$PSScriptRoot\UpgradeLib.ps1"
function Check($ok,$name){if(!$ok){throw "FAIL: $name"};"OK: $name"}
Check (Test-Path -LiteralPath "$PSScriptRoot\UpgradeLib.ps1") 'Có thư viện nâng cấp'
Check (Test-Path -LiteralPath "$PSScriptRoot\Upgrade-V3.ps1") 'Có script nâng cấp'
$root=Join-Path $env:TEMP ('agy-upgrade-'+[guid]::NewGuid().ToString('N'))
$target=Join-Path $root 'AGYMemoryV3';$source=Join-Path $root 'source'
[IO.Directory]::CreateDirectory($target)|Out-Null;[IO.Directory]::CreateDirectory($source)|Out-Null
try {
    foreach($name in 'Core.ps1','Save.ps1','LastStop.json','custom.txt'){[IO.File]::WriteAllText((Join-Path $target $name),"old-$name",[Text.Encoding]::UTF8)}
    [IO.File]::WriteAllText((Join-Path $source 'Core.ps1'),'new-core',[Text.Encoding]::UTF8)
    [IO.File]::WriteAllText((Join-Path $source 'Save.ps1'),'new-save',[Text.Encoding]::UTF8)
    $plan=New-UpgradePlan $source $target @('Core.ps1','Save.ps1')
    $ok=($plan.Action -eq 'Upgrade')
    $ok=$ok -and ($plan.FilesToUpdate -eq 2)
    $ok=$ok -and ($plan.Preserved -eq 2)
    Check $ok 'Nhận diện nâng cấp và giữ trạng thái'
    $backup=New-UpgradeBackup $target
    $ok=[IO.Directory]::Exists($backup.Path)
    $ok=$ok -and (Test-Path -LiteralPath (Join-Path $backup.Path 'LastStop.json'))
    $ok=$ok -and (Test-Path -LiteralPath (Join-Path $backup.Path 'custom.txt'))
    $ok=$ok -and ($backup.Files -eq 4)
    Check $ok 'Sao lưu toàn bộ trạng thái'
    $hashes=@{'Core.ps1'=(Get-UpgradeFileHash (Join-Path $source 'Core.ps1'));'Save.ps1'=(Get-UpgradeFileHash (Join-Path $source 'Save.ps1'))}
    $result=Invoke-UpgradeFiles $source $target @('Core.ps1','Save.ps1') $hashes
    $coreText=Get-Content (Join-Path $target 'Core.ps1') -Raw
    $oldText=Get-Content (Join-Path $target 'LastStop.json') -Raw
    $ok=($result.Updated -eq 2)
    $ok=$ok -and ($coreText -match 'new-core')
    $ok=$ok -and ($oldText -match 'old-LastStop')
    Check $ok 'Cập nhật code, giữ dữ liệu'
    $same=Invoke-UpgradeFiles $source $target @('Core.ps1','Save.ps1') $hashes
    $ok=($same.Updated -eq 0)
    $ok=$ok -and ($same.Unchanged -eq 2)
    Check $ok 'Chạy lại không ghi trùng'
    [IO.File]::WriteAllText((Join-Path $source 'Save.ps1'),'different',[Text.Encoding]::UTF8)
    $blocked=$false
    try{Invoke-UpgradeFiles $source $target @('Core.ps1','Save.ps1') $hashes}catch{$blocked=$_.Exception.Message -eq 'Upgrade:SourceChanged'}
    Check $blocked 'Chặn nguồn thay đổi giữa các bước'
} finally {if(Test-Path -LiteralPath $root){[IO.Directory]::Delete($root,$true)}}
