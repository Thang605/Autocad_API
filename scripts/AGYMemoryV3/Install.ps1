#requires -Version 5.1
[CmdletBinding()]
param([switch]$CheckOnly)
$ErrorActionPreference='Stop'
. "$PSScriptRoot\Core.ps1"
$cfg=Get-LocalConfig
$project=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
if($project -ine $cfg.Scope.Workspace){throw 'Bộ cài không nằm trong dự án của máy này.'}
$target=Join-Path $env:LOCALAPPDATA 'AGYMemoryV3'
Assert-MemoryLocalPath $env:LOCALAPPDATA
if($target.StartsWith($cfg.Box+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Không cài vào Dropbox.'}
$files='Core.ps1','Catalog.ps1','FilterV3.ps1','Header.html','Merge.ps1','ReviewV2.ps1','Save.ps1','GOM_CHAT.cmd'
$exists=Test-MemoryEntry $target
if($exists){Assert-MemoryLocalPath $target}
foreach($file in $files){
    $src=Join-Path $PSScriptRoot $file
    Assert-MemoryLocalPath $src -Cloud
    if($exists){
        $dst=Join-Path $target $file
        Assert-MemoryLocalPath $dst
        if((Get-SafeDigest $src) -cne (Get-SafeDigest $dst)){throw 'Đã có bộ cài V3 khác. Không ghi đè.'}
    }
}
if($CheckOnly -or $exists){[pscustomobject]@{Device=$cfg.Device;Ready=$true;Installed=$exists};return}
$staging=Join-Path $env:LOCALAPPDATA ('AGYMemoryV3-setup-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($staging)
Assert-MemoryLocalPath $staging
foreach($file in $files){
    $src=Join-Path $PSScriptRoot $file
    $dst=Join-Path $staging $file
    [IO.File]::Copy($src,$dst,$false)
    Assert-MemoryLocalPath $dst
    if((Get-SafeDigest $src) -cne (Get-SafeDigest $dst)){throw 'Không thể kiểm tra bản sao cục bộ.'}
}
[IO.Directory]::Move($staging,$target)
& "$target\Save.ps1" -Mode Check
