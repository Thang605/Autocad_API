#requires -Version 5.1
[CmdletBinding()]
param([switch]$Preview,[switch]$Open)
$ErrorActionPreference='Stop'
if($PSScriptRoot -ine (Join-Path $env:LOCALAPPDATA 'AGYMemoryV3')){throw 'Cần chạy bản cài V3.'}
. "$PSScriptRoot\Core.ps1"
. "$PSScriptRoot\Catalog.ps1"
$cfg=Get-LocalConfig
$index=Merge-Catalog $cfg.Root $cfg.Device -Preview:$Preview
$index
if(!$index.Versions){Write-Warning 'Chưa có cặp bản sao và xác nhận V3. Chờ Dropbox đồng bộ, sau đó chạy lại.';return}
if($Open -and !$Preview -and $index.Path){Invoke-Item -LiteralPath $index.Path}
