# powershell -NoProfile -File tests/SourceEncodingChecks/RunChecks.ps1
# No Git, CAD, or build required. Legacy LISP files have their own encodings.
param([string]$Root = (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent))
$ErrorActionPreference = 'Stop'
$Root = (Resolve-Path -LiteralPath $Root).Path
$utf8 = [Text.UTF8Encoding]::new($false, $true)

# C1 controls, replacement characters, or common UTF-8 sequences read as CP1252.
# Match pairs, not isolated Vietnamese letters such as U+00C3.
$damage = [regex]'[\x00\x80-\x9F\uFFFD]|\xE1[\xBA\xBB]|[\xC2-\xC6][\xA0-\xBF\u2018-\u201F]|\xE2[\u0153\u2030\u20AC]|\xEF\xBB\xBF|\xF0\u0178'
$count = 0
foreach ($project in 'MyFirstProject', 'CAD_Reloader', 'NetReload', 'Assistant', 'AT_XREFTOBLOCK_Standalone') {
    $path = Join-Path $Root $project
    foreach ($file in Get-ChildItem -LiteralPath $path -File -Recurse) {
        if ($file.Extension -notin '.cs', '.csproj', '.resx', '.json', '.ps1' -or
            $file.FullName.Substring($path.Length) -match '[\\/](bin|obj|packages|node_modules|vendor|My Lisp|\.agent)[\\/]') { continue }
        try { $text = $utf8.GetString([IO.File]::ReadAllBytes($file.FullName)) }
        catch { throw "$($file.FullName): $($_.Exception.Message)" }
        $hit = $damage.Match($text)
        if ($hit.Success) {
            $line = $text.Substring(0, $hit.Index).Split([char]10).Length
            throw "$($file.FullName):$line - possible encoding damage"
        }
        $count++
    }
}

# Exact Civil 3D lookup keys; keep this script ASCII even on Windows PowerShell 5.1.
$profile = Join-Path $Root 'MyFirstProject/Civil Tool/06.ProfileAndProfileView.cs'
$source = $utf8.GetString([IO.File]::ReadAllBytes($profile))
$label = [regex]::Unescape('\u0110TN (\u0111\u01B0\u1EDDng TN)')
$band = [regex]::Unescape('TR\u1EAEC D\u1ECCC DO THI')
if (!$source.Contains('ProfileLabelSetStyles["' + $label + '"]')) { throw "${profile}: missing $label" }
if ([regex]::Matches($source, [regex]::Escape('ProfileViewBandSetStyles["' + $band + '"]')).Count -lt 2) {
    throw "${profile}: expected both lookups for $band"
}

$docCount = 0
foreach ($docDir in 'docs', 'MyFirstProject/Documentation') {
    $docPath = Join-Path $Root $docDir
    if (-not (Test-Path -LiteralPath $docPath)) { continue }
    foreach ($md in Get-ChildItem -LiteralPath $docPath -Filter '*.md' -File -Recurse) {
        $bytes = [IO.File]::ReadAllBytes($md.FullName)
        if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) {
            throw "$($md.FullName): unexpected UTF-8 BOM"
        }
        try { $mdText = $utf8.GetString($bytes) }
        catch { throw "$($md.FullName): invalid UTF-8 - $($_.Exception.Message)" }
        $fffdIdx = $mdText.IndexOf([char]0xFFFD)
        if ($fffdIdx -ge 0) {
            $line = $mdText.Substring(0, $fffdIdx).Split([char]10).Length
            throw "$($md.FullName):$line - contains U+FFFD replacement character"
        }
        $docCount++
    }
}

Write-Output "PASS: $count UTF-8 source files; $docCount UTF-8 Markdown docs; profile label and band style lookups intact."
