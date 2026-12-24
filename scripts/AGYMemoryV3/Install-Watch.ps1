#requires -Version 5.1
[CmdletBinding()]
param([switch]$CheckOnly)
$ErrorActionPreference='Stop'
$base=Join-Path $env:LOCALAPPDATA 'AGYMemoryV3'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$check=& "$PSScriptRoot\Install.ps1" -CheckOnly
if(!$check.Ready -or !$check.Installed){throw 'Cần bản 3.0.1 đúng với mã nguồn trên máy.'}
. "$base\Core.ps1"
Assert-MemoryLocalPath $base
$cfg=Get-LocalConfig
if($root -ine $cfg.Scope.Workspace -or $root -ine (Get-Location).Path -or $env:ANTIGRAVITY_PROJECT_ID -cne $cfg.Scope.ProjectId -or $base.StartsWith($cfg.Box+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Không khớp cấu hình.'}
Assert-Session $cfg $env:ANTIGRAVITY_CONVERSATION_ID
$target=Join-Path $base 'WatchPilot'
$files='Watch.ps1','WatchLib.ps1','WatchEvents.cs'
$exists=Test-MemoryEntry $target
if($exists){Assert-MemoryLocalPath $target}
foreach($file in $files){
    $src=Join-Path $PSScriptRoot $file
    Assert-MemoryLocalPath $src -Cloud
    if($exists){
        $dest=Join-Path $target $file
        Assert-MemoryLocalPath $dest
        if((Get-SafeDigest $src) -cne (Get-SafeDigest $dest)){throw 'Bản thử cũ khác mã nguồn, không ghi đè.'}
    }
}
if($CheckOnly -or $exists){[pscustomobject]@{Verified=$true;Installed=$exists};return}
$staging=Join-Path $base ('setup-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($staging); Assert-MemoryLocalPath $staging
foreach($file in $files){
    $src=Join-Path $PSScriptRoot $file;$dest=Join-Path $staging $file
    [IO.File]::Copy($src,$dest,$false)
    Assert-MemoryLocalPath $dest
    if((Get-SafeDigest $src) -cne (Get-SafeDigest $dest)){throw 'Sai bản cài.'}
}
[IO.Directory]::Move($staging,$target)
& "$target\Watch.ps1" -Mode Verify
