<#
.SYNOPSIS
    Read-only baseline inventory and artifact policy audit for the AutoCAD/Civil 3D API repository.
.DESCRIPTION
    Scans the repository completely read-only (no repo edits, no AutoCAD/network calls).
    Excludes .agents/, .claude/, .git/, worktrees/, CadBuild/, bin/, obj/, backups/ (plus .agent/, .vs/, .vscode/, .codex-tmp/, packages/, node_modules/, scratch*, output/, ErrorReports/).
    Gracefully handles DecoderFallbackException when checking UTF-8 encoding and always exits 0.
.PARAMETER Root
    Repository root directory. Defaults to parent of scripts/.
.PARAMETER OutputPath
    Optional file path to export the Markdown report (UTF-8 without BOM). Report is also printed to stdout.
#>
[CmdletBinding()]
param(
    [string]$Root = '',
    [string]$OutputPath = ''
)

$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($Root)) {
    $Root = Split-Path -Parent $PSScriptRoot
}
$Root = (Resolve-Path -LiteralPath $Root).Path

# Excluded directory segments (exact segment match, case-insensitive)
$excludedDirs = [System.Collections.Generic.HashSet[string]]::new(
    [string[]]@(
        '.agent', '.agents', '.claude', '.codex-tmp', '.git', '.vs', '.vscode',
        'worktrees', 'CadBuild', 'bin', 'obj', 'backups',
        'packages', 'node_modules', 'scratch', 'scratch_inspect', 'output', 'ErrorReports'
    ),
    [System.StringComparer]::OrdinalIgnoreCase
)

function Test-IsExcludedRelativePath {
    param([string]$RelPath)
    $parts = $RelPath -split '[\\/]'
    for ($i = 0; $i -lt ($parts.Length - 1); $i++) {
        if ($excludedDirs.Contains($parts[$i])) { return $true }
        if ($parts[$i] -like 'scratch*') { return $true }
    }
    return $false
}

function Get-RepoFiles {
    param([string[]]$Extensions = @())
    $all = Get-ChildItem -LiteralPath $Root -File -Recurse -ErrorAction SilentlyContinue
    $list = [System.Collections.Generic.List[System.IO.FileInfo]]::new()
    foreach ($f in $all) {
        $rel = $f.FullName.Substring($Root.Length + 1)
        if (Test-IsExcludedRelativePath -RelPath $rel) { continue }
        if ($Extensions.Count -gt 0 -and $f.Extension -notin $Extensions) { continue }
        $list.Add($f)
    }
    return $list
}

function Strip-CSharpCommentsPreserveLines {
    param([string]$RawText)
    $sb = [System.Text.StringBuilder]::new($RawText.Length)
    $n = $RawText.Length
    $i = 0
    while ($i -lt $n) {
        $c = $RawText[$i]
        # Line comment //
        if ($c -eq '/' -and ($i + 1) -lt $n -and $RawText[$i + 1] -eq '/') {
            while ($i -lt $n -and $RawText[$i] -ne "`n") {
                [void]$sb.Append(' ')
                $i++
            }
            continue
        }
        # Block comment /* ... */
        if ($c -eq '/' -and ($i + 1) -lt $n -and $RawText[$i + 1] -eq '*') {
            [void]$sb.Append('  ')
            $i += 2
            while ($i -lt $n) {
                if ($RawText[$i] -eq '*' -and ($i + 1) -lt $n -and $RawText[$i + 1] -eq '/') {
                    [void]$sb.Append('  ')
                    $i += 2
                    break
                }
                [void]$sb.Append($(if ($RawText[$i] -eq "`n") { "`n" } else { ' ' }))
                $i++
            }
            continue
        }
        # Verbatim string @"..."
        if ($c -eq '@' -and ($i + 1) -lt $n -and $RawText[$i + 1] -eq '"') {
            [void]$sb.Append('@"')
            $i += 2
            while ($i -lt $n) {
                if ($RawText[$i] -eq '"') {
                    if (($i + 1) -lt $n -and $RawText[$i + 1] -eq '"') {
                        [void]$sb.Append('""')
                        $i += 2
                        continue
                    }
                    [void]$sb.Append('"')
                    $i++
                    break
                }
                [void]$sb.Append($RawText[$i])
                $i++
            }
            continue
        }
        # Normal string "..."
        if ($c -eq '"') {
            [void]$sb.Append('"')
            $i++
            while ($i -lt $n) {
                if ($RawText[$i] -eq '\') {
                    [void]$sb.Append($RawText[$i])
                    $i++
                    if ($i -lt $n) { [void]$sb.Append($RawText[$i]); $i++ }
                    continue
                }
                if ($RawText[$i] -eq '"') {
                    [void]$sb.Append('"')
                    $i++
                    break
                }
                [void]$sb.Append($RawText[$i])
                $i++
            }
            continue
        }
        # Char literal '...'
        if ($c -eq "'") {
            [void]$sb.Append("'")
            $i++
            while ($i -lt $n) {
                if ($RawText[$i] -eq '\') {
                    [void]$sb.Append($RawText[$i])
                    $i++
                    if ($i -lt $n) { [void]$sb.Append($RawText[$i]); $i++ }
                    continue
                }
                if ($RawText[$i] -eq "'") {
                    [void]$sb.Append("'")
                    $i++
                    break
                }
                if ($RawText[$i] -eq "`n") {
                    [void]$sb.Append("`n")
                    $i++
                    break
                }
                [void]$sb.Append($RawText[$i])
                $i++
            }
            continue
        }
        [void]$sb.Append($c)
        $i++
    }
    return $sb.ToString()
}

function Strip-CSharpCommentsAndStringsPreserveLines {
    param([string]$RawText)
    $sb = [System.Text.StringBuilder]::new($RawText.Length)
    $n = $RawText.Length
    $i = 0
    while ($i -lt $n) {
        $c = $RawText[$i]
        if ($c -eq '/' -and ($i + 1) -lt $n -and $RawText[$i + 1] -eq '/') {
            while ($i -lt $n -and $RawText[$i] -ne "`n") { [void]$sb.Append(' '); $i++ }
            continue
        }
        if ($c -eq '/' -and ($i + 1) -lt $n -and $RawText[$i + 1] -eq '*') {
            [void]$sb.Append('  ')
            $i += 2
            while ($i -lt $n) {
                if ($RawText[$i] -eq '*' -and ($i + 1) -lt $n -and $RawText[$i + 1] -eq '/') {
                    [void]$sb.Append('  '); $i += 2; break
                }
                [void]$sb.Append($(if ($RawText[$i] -eq "`n") { "`n" } else { ' ' }))
                $i++
            }
            continue
        }
        if (($c -eq '@' -and ($i + 1) -lt $n -and $RawText[$i + 1] -eq '"') -or
            ($c -eq '$' -and ($i + 2) -lt $n -and $RawText[$i + 1] -eq '@' -and $RawText[$i + 2] -eq '"') -or
            ($c -eq '@' -and ($i + 2) -lt $n -and $RawText[$i + 1] -eq '$' -and $RawText[$i + 2] -eq '"')) {
            $step = if ($c -eq '@' -and $RawText[$i + 1] -eq '"') { 2 } else { 3 }
            [void]$sb.Append('""')
            $i += $step
            while ($i -lt $n) {
                if ($RawText[$i] -eq '"') {
                    if (($i + 1) -lt $n -and $RawText[$i + 1] -eq '"') {
                        [void]$sb.Append('  '); $i += 2; continue
                    }
                    [void]$sb.Append(' '); $i++; break
                }
                [void]$sb.Append($(if ($RawText[$i] -eq "`n") { "`n" } else { ' ' }))
                $i++
            }
            continue
        }
        if ($c -eq '"') {
            [void]$sb.Append('"'); $i++
            while ($i -lt $n) {
                if ($RawText[$i] -eq '\') {
                    [void]$sb.Append(' '); $i++
                    if ($i -lt $n) { [void]$sb.Append($(if ($RawText[$i] -eq "`n") { "`n" } else { ' ' })); $i++ }
                    continue
                }
                if ($RawText[$i] -eq '"') { [void]$sb.Append('"'); $i++; break }
                [void]$sb.Append($(if ($RawText[$i] -eq "`n") { "`n" } else { ' ' }))
                $i++
            }
            continue
        }
        if ($c -eq "'") {
            [void]$sb.Append("'"); $i++
            while ($i -lt $n) {
                if ($RawText[$i] -eq '\') {
                    [void]$sb.Append(' '); $i++
                    if ($i -lt $n) { [void]$sb.Append(' '); $i++ }
                    continue
                }
                if ($RawText[$i] -eq "'") { [void]$sb.Append("'"); $i++; break }
                if ($RawText[$i] -eq "`n") { [void]$sb.Append("`n"); $i++; break }
                [void]$sb.Append(' '); $i++
            }
            continue
        }
        [void]$sb.Append($c)
        $i++
    }
    return $sb.ToString()
}

function Find-LongCSharpMethods {
    param(
        [string]$RawText,
        [string]$RelPath,
        [int]$Threshold = 120
    )
    $clean = Strip-CSharpCommentsAndStringsPreserveLines -RawText $RawText
    $lines = $clean -split "`n"
    $depth = 0
    $fileScopedNs = ($clean -match '(?m)^\s*namespace\s+[\w\.]+\s*;')
    $methodBaseDepth = if ($fileScopedNs) { 1 } else { 2 }
    $inMethod = $false
    $mStart = 0
    $mName = ''
    $mDepth = 0
    $sigBuf = ''
    $sigStart = 0
    $results = [System.Collections.Generic.List[psobject]]::new()
    $sigRx = [regex]'(?s)(?:^|\s)([A-Za-z_][A-Za-z0-9_]*)\s*\([^;{}]*\)\s*(?:where\s+[^{;]+)?$'
    $ctrlRx = [regex]'^(if|for|foreach|while|switch|catch|using|lock|fixed|checked|unchecked|else|do|try|finally|get|set|init|add|remove|new|static|return|throw|await|yield)$'

    for ($ln = 0; $ln -lt $lines.Count; $ln++) {
        $line = $lines[$ln]
        $opens = ([regex]::Matches($line, '\{')).Count
        $closes = ([regex]::Matches($line, '\}')).Count

        if (-not $inMethod -and $depth -ge $methodBaseDepth) {
            $trimmed = $line.Trim()
            if ($trimmed.Length -gt 0) {
                if ($sigBuf -eq '') { $sigStart = $ln + 1 }
                $sigBuf += ' ' + $trimmed
                if ($sigBuf.Length -gt 900) { $sigBuf = $sigBuf.Substring($sigBuf.Length - 900) }
            }
            if ($line.Contains(';') -and $opens -eq 0) {
                $sigBuf = ''
            }
            if ($opens -gt 0) {
                $braceIdx = $sigBuf.LastIndexOf('{')
                $beforeBrace = if ($braceIdx -ge 0) { $sigBuf.Substring(0, $braceIdx).Trim() } else { '' }
                # Exclude field/collection initializers (unparenthesized '=' before '{', e.g. '= new(...) {')
                $hasAssignmentOutsideParens = $false
                $pDepth = 0
                for ($k = 0; $k -lt $beforeBrace.Length; $k++) {
                    $ch = $beforeBrace[$k]
                    if ($ch -eq '(') { $pDepth++ }
                    elseif ($ch -eq ')' -and $pDepth -gt 0) { $pDepth-- }
                    elseif ($ch -eq '=' -and $pDepth -eq 0) {
                        if (($k + 1) -lt $beforeBrace.Length -and $beforeBrace[$k + 1] -eq '>') { continue }
                        $hasAssignmentOutsideParens = $true
                        break
                    }
                }
                if (-not $hasAssignmentOutsideParens) {
                    $mm = $sigRx.Match($beforeBrace)
                    if ($mm.Success -and
                        -not $ctrlRx.IsMatch($mm.Groups[1].Value) -and
                        $beforeBrace -notmatch '=>\s*$' -and
                        $beforeBrace -notmatch '\b(class|struct|interface|enum|record|namespace)\b') {
                        $inMethod = $true
                        $mName = $mm.Groups[1].Value
                        $mStart = $sigStart
                        $mDepth = $depth
                    }
                }
                $sigBuf = ''
            }
        }

        $depth += ($opens - $closes)
        if ($inMethod -and $depth -le $mDepth) {
            $len = ($ln + 1) - $mStart + 1
            if ($len -gt $Threshold) {
                $results.Add([pscustomobject]@{
                    File = $RelPath
                    Method = $mName
                    StartLine = $mStart
                    Lines = $len
                })
            }
            $inMethod = $false
        }
    }
    return $results
}

function Invoke-GitReadOnly {
    param([string[]]$GitArgs)
    try {
        $psi = [System.Diagnostics.ProcessStartInfo]::new('git')
        $psi.WorkingDirectory = $Root
        $psi.RedirectStandardOutput = $true
        $psi.RedirectStandardError = $true
        $psi.UseShellExecute = $false
        $psi.CreateNoWindow = $true
        $quotedArgs = foreach ($a in $GitArgs) {
            if ($a -match '[\s"]') { '"' + ($a -replace '"', '\"') + '"' } else { $a }
        }
        $psi.Arguments = $quotedArgs -join ' '
        $p = [System.Diagnostics.Process]::Start($psi)
        $out = $p.StandardOutput.ReadToEnd()
        $err = $p.StandardError.ReadToEnd()
        $p.WaitForExit()
        return [pscustomobject]@{ ExitCode = $p.ExitCode; StdOut = $out.Trim(); StdErr = $err.Trim() }
    } catch {
        return [pscustomobject]@{ ExitCode = -1; StdOut = ''; StdErr = $_.Exception.Message }
    }
}

# 1. Git & Artifact Policy Status
$gitHead = (Invoke-GitReadOnly @('rev-parse', 'HEAD')).StdOut
$gitBranch = (Invoke-GitReadOnly @('rev-parse', '--abbrev-ref', 'HEAD')).StdOut
$gitSubject = (Invoke-GitReadOnly @('log', '-1', '--pretty=%s')).StdOut
$aheadBehindRes = Invoke-GitReadOnly @('rev-list', '--left-right', '--count', 'origin/master...HEAD')
$behindCount = 'N/A'
$aheadCount = 'N/A'
if ($aheadBehindRes.ExitCode -eq 0 -and $aheadBehindRes.StdOut -match '^(\d+)\s+(\d+)$') {
    $behindCount = $Matches[1]
    $aheadCount = $Matches[2]
}
$gitStatusRes = Invoke-GitReadOnly @('-c', 'core.quotepath=false', 'status', '--short')
$statusLines = if ([string]::IsNullOrWhiteSpace($gitStatusRes.StdOut)) { @() } else { $gitStatusRes.StdOut -split "`r?`n" }
$cadBuildPath = Join-Path $Root 'CadBuild'
$cadBuildExists = Test-Path -LiteralPath $cadBuildPath
$cadBuildUntracked = @($statusLines | Where-Object { $_ -match '^\?\?\s+CadBuild/?$' }).Count -gt 0

$artifactPolicies = @(
    [pscustomobject]@{ Pattern = 'bin'; Scope = 'Build output directories (**/bin/)'; Rule = 'Never commit or stage' },
    [pscustomobject]@{ Pattern = 'obj'; Scope = 'Intermediate build directories (**/obj/)'; Rule = 'Never commit or stage' },
    [pscustomobject]@{ Pattern = 'CadBuild'; Scope = 'Local/worktree build root (CadBuild/)'; Rule = 'Keep untouched; never commit or delete' },
    [pscustomobject]@{ Pattern = 'last_dll.txt'; Scope = 'Auto-generated reloader path pointer'; Rule = 'Never commit or stage' },
    [pscustomobject]@{ Pattern = 'last_reload.lsp'; Scope = 'Auto-generated AutoLISP reload script'; Rule = 'Never commit or stage' },
    [pscustomobject]@{ Pattern = '*.dwl*'; Scope = 'AutoCAD drawing lock files (*.dwl, *.dwl2)'; Rule = 'Never commit or stage' },
    [pscustomobject]@{ Pattern = '*.log'; Scope = 'Diagnostic / build / runtime logs'; Rule = 'Never commit or stage' },
    [pscustomobject]@{ Pattern = 'scratch*'; Scope = 'Temporary scratch directories (scratch/, scratch_inspect/)'; Rule = 'Never commit or stage' }
)

# 2. Scan [CommandMethod], file sizes, and method sizes across MyFirstProject, CAD_Reloader, NetReload
$projects = @('MyFirstProject', 'CAD_Reloader', 'NetReload')
$commandRecords = [System.Collections.Generic.List[psobject]]::new()
$filesOver800 = [System.Collections.Generic.List[psobject]]::new()
$methodsOver120 = [System.Collections.Generic.List[psobject]]::new()
$totalCsFiles = 0

$attrRx = [regex]'\[\s*CommandMethod(?:Attribute)?\s*\(([^\]]*)\)\s*\]'
$strRx = [regex]'"([^"]+)"'

foreach ($proj in $projects) {
    $projPath = Join-Path $Root $proj
    if (-not (Test-Path -LiteralPath $projPath)) { continue }
    $csFiles = Get-ChildItem -LiteralPath $projPath -Filter '*.cs' -File -Recurse | Where-Object {
        $rel = $_.FullName.Substring($Root.Length + 1)
        -not (Test-IsExcludedRelativePath -RelPath $rel)
    } | Sort-Object FullName

    foreach ($f in $csFiles) {
        $totalCsFiles++
        $rel = $f.FullName.Substring($Root.Length + 1).Replace('\', '/')
        $rawText = [System.IO.File]::ReadAllText($f.FullName)
        $lineCount = [System.IO.File]::ReadAllLines($f.FullName).Count
        if ($lineCount -gt 800) {
            $filesOver800.Add([pscustomobject]@{ File = $rel; Lines = $lineCount })
        }

        # CommandMethod extraction (strip comments only, preserve string literals and line numbers)
        $noComments = Strip-CSharpCommentsPreserveLines -RawText $rawText
        $noCommentLines = $noComments -split "`n"
        for ($i = 0; $i -lt $noCommentLines.Count; $i++) {
            foreach ($m in $attrRx.Matches($noCommentLines[$i])) {
                $strs = @($strRx.Matches($m.Groups[1].Value) | ForEach-Object { $_.Groups[1].Value })
                if ($strs.Count -gt 0) {
                    $cmdName = if ($strs.Count -ge 2) { $strs[1] } else { $strs[0] }
                    $prefix = if ($proj -eq 'CAD_Reloader') { 'Reloader (CAD_Reloader)' }
                              elseif ($proj -eq 'NetReload') { 'Reloader (NetReload)' }
                              elseif ($cmdName -match '^(CTA|CTC|CTP|CTS|CTT|CT|AT)_') { $Matches[1] }
                              else { 'Legacy/Other' }
                    $commandRecords.Add([pscustomobject]@{
                        Project = $proj
                        Prefix  = $prefix
                        Command = $cmdName
                        File    = $rel
                        Line    = $i + 1
                    })
                }
            }
        }

        # Methods > 120 lines
        foreach ($lm in (Find-LongCSharpMethods -RawText $rawText -RelPath $rel -Threshold 120)) {
            $methodsOver120.Add($lm)
        }
    }
}

$dupCommands = @($commandRecords | Group-Object Command | Where-Object { $_.Count -gt 1 })
$uniqueCodeCommands = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
$uniqueMyFirstCommands = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
foreach ($c in $commandRecords) {
    [void]$uniqueCodeCommands.Add($c.Command)
    if ($c.Project -eq 'MyFirstProject') { [void]$uniqueMyFirstCommands.Add($c.Command) }
}

# 3. Cross-check ToolPaletteDataReader.cs vs ToolPalette.json
$readerPath = Join-Path $Root 'MyFirstProject\Menu form\ToolPaletteDataReader.cs'
$jsonPath = Join-Path $Root 'MyFirstProject\Menu form\ToolPalette.json'

$readerEntries = [System.Collections.Generic.List[psobject]]::new()
if (Test-Path -LiteralPath $readerPath) {
    $rdrText = [System.IO.File]::ReadAllText($readerPath)
    $constMap = @{}
    foreach ($m in [regex]::Matches($rdrText, 'const\s+string\s+(C\d+|A\d+)\s*=\s*"([^"]+)"\s*;')) {
        $constMap[$m.Groups[1].Value] = $m.Groups[2].Value
    }
    foreach ($m in [regex]::Matches($rdrText, 'Add\s*\(\s*(C\d+|A\d+)\s*,\s*"([^"]*)"\s*,\s*"([^"]*)"\s*,\s*"([^"]*)"')) {
        $grp = $m.Groups[1].Value
        $readerEntries.Add([pscustomobject]@{
            Group    = $grp
            Category = if ($constMap.ContainsKey($grp)) { $constMap[$grp] } else { $grp }
            Label    = $m.Groups[2].Value
            Command  = $m.Groups[3].Value
        })
    }
}

$jsonEntries = [System.Collections.Generic.List[psobject]]::new()
if (Test-Path -LiteralPath $jsonPath) {
    $tpJson = [System.IO.File]::ReadAllText($jsonPath) | ConvertFrom-Json
    if ($null -ne $tpJson.categories) {
        foreach ($cat in $tpJson.categories) {
            if ($null -eq $cat.commands) { continue }
            foreach ($cmd in $cat.commands) {
                $jsonEntries.Add([pscustomobject]@{
                    Category = $cat.name
                    Label    = $cmd.label
                    Command  = $cmd.command
                })
            }
        }
    }
}

$readerDupes = @($readerEntries | Group-Object Command | Where-Object { $_.Count -gt 1 })
$jsonDupes = @($jsonEntries | Group-Object Command | Where-Object { $_.Count -gt 1 })

$readerSet = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
foreach ($e in $readerEntries) { [void]$readerSet.Add($e.Command) }
$jsonSet = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
foreach ($e in $jsonEntries) { [void]$jsonSet.Add($e.Command) }

$inReaderMissingInJson = @($readerEntries | Where-Object { -not $jsonSet.Contains($_.Command) } | Select-Object -ExpandProperty Command | Sort-Object)
$inJsonMissingInReader = @($jsonEntries | Where-Object { -not $readerSet.Contains($_.Command) } | Select-Object -ExpandProperty Command | Sort-Object)
$inMyFirstMissingInReader = @($uniqueMyFirstCommands | Where-Object { -not $readerSet.Contains($_) } | Sort-Object)
$inReaderDefinedOutsideMyFirst = @($readerEntries | Where-Object { -not $uniqueMyFirstCommands.Contains($_.Command) -and $uniqueCodeCommands.Contains($_.Command) } | Select-Object -ExpandProperty Command | Sort-Object)
$inReaderMissingInAllCode = @($readerEntries | Where-Object { -not $uniqueCodeCommands.Contains($_.Command) } | Select-Object -ExpandProperty Command | Sort-Object)

# 4. Encoding Check across source & documentation files (catch DecoderFallbackException gracefully)
$utf8Strict = [System.Text.UTF8Encoding]::new($false, $true)
$encFiles = Get-RepoFiles -Extensions @('.cs', '.csproj', '.resx', '.json', '.ps1', '.md')
$invalidUtf8Files = [System.Collections.Generic.List[psobject]]::new()
$replacementCharFiles = [System.Collections.Generic.List[psobject]]::new()
$bomFiles = [System.Collections.Generic.List[string]]::new()
$extCounts = @{}

foreach ($f in $encFiles) {
    $rel = $f.FullName.Substring($Root.Length + 1).Replace('\', '/')
    $ext = $f.Extension.ToLowerInvariant()
    if (-not $extCounts.ContainsKey($ext)) { $extCounts[$ext] = 0 }
    $extCounts[$ext]++

    $bytes = [System.IO.File]::ReadAllBytes($f.FullName)
    if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) {
        $bomFiles.Add($rel)
    }
    try {
        $decoded = $utf8Strict.GetString($bytes)
        if ($decoded.IndexOf([char]0xFFFD) -ge 0) {
            $replacementCharFiles.Add([pscustomobject]@{ File = $rel; Reason = 'Contains U+FFFD replacement char' })
        }
    } catch [System.Text.DecoderFallbackException] {
        $invalidUtf8Files.Add([pscustomobject]@{ File = $rel; Reason = $_.Exception.Message })
    }
}

# 5. Discover Offline Test Suites
$testsDir = Join-Path $Root 'tests'
$testScripts = @()
$testCsprojs = @()
if (Test-Path -LiteralPath $testsDir) {
    $testScripts = @(Get-ChildItem -LiteralPath $testsDir -Filter 'RunChecks.ps1' -File -Recurse | Sort-Object FullName)
    $testCsprojs = @(Get-ChildItem -LiteralPath $testsDir -Filter '*.csproj' -File -Recurse | Sort-Object FullName)
}

# Build deterministic Markdown report
$out = [System.Text.StringBuilder]::new()
$nl = "`n"
function Append-Line([string]$s = '') { [void]$out.Append($s).Append($nl) }

Append-Line '# Repository Baseline Audit Report'
Append-Line ''
Append-Line "## 1. Git & Artifact Policy Status"
Append-Line "- **Repository Root**: ``$Root``"
Append-Line "- **Branch / HEAD**: ``$gitBranch`` @ ``$gitHead`` (``$gitSubject``)"
Append-Line "- **Ahead / Behind vs origin/master**: ahead ``$aheadCount``, behind ``$behindCount``"
Append-Line "- **CadBuild/ Status**: $(if ($cadBuildExists) { if ($cadBuildUntracked) { 'Present (untracked, preserved)' } else { 'Present' } } else { 'Absent' })"
Append-Line "- **Working Tree Entries (``git status --short``)**: $($statusLines.Count)"
Append-Line ''
Append-Line '### Non-Commit Artifact Policy'
Append-Line '| Pattern | Scope | Policy | Present in Repo Root |'
Append-Line '|---|---|---|---|'
foreach ($ap in $artifactPolicies) {
    $present = 'No'
    if ($ap.Pattern -eq 'CadBuild') { $present = if ($cadBuildExists) { 'Yes (untracked)' } else { 'No' } }
    elseif ($ap.Pattern -in 'bin', 'obj') { $present = 'Excluded from scan & git' }
    elseif ($ap.Pattern -eq 'scratch*') {
        $sc = @(Get-ChildItem -LiteralPath $Root -Directory -Filter 'scratch*' -ErrorAction SilentlyContinue)
        $present = if ($sc.Count -gt 0) { "Yes ($(($sc | ForEach-Object Name) -join ', '))" } else { 'No' }
    } else {
        $hits = @(Get-ChildItem -LiteralPath $Root -Filter $ap.Pattern -File -ErrorAction SilentlyContinue)
        $present = if ($hits.Count -gt 0) { "Yes ($($hits.Count) file(s))" } else { 'No' }
    }
    Append-Line "| ``$($ap.Pattern)`` | $($ap.Scope) | $($ap.Rule) | $present |"
}
Append-Line ''

Append-Line '## 2. [CommandMethod] Inventory'
Append-Line "- **Scanned C# Files**: $totalCsFiles (across ``MyFirstProject``, ``CAD_Reloader``, ``NetReload``)"
Append-Line "- **Total [CommandMethod] Registrations**: $($commandRecords.Count) (Unique: $($uniqueCodeCommands.Count), Duplicates: $($dupCommands.Count))"
Append-Line ''
Append-Line '| Project / Prefix | Count |'
Append-Line '|---|---:|'
$prefixOrder = @('AT', 'CT', 'CTA', 'CTC', 'CTP', 'CTS', 'CTT', 'Legacy/Other', 'Reloader (CAD_Reloader)', 'Reloader (NetReload)')
$groupedPrefix = @{}
foreach ($g in ($commandRecords | Group-Object Prefix)) { $groupedPrefix[$g.Name] = $g.Count }
foreach ($p in $prefixOrder) {
    $cnt = if ($groupedPrefix.ContainsKey($p)) { $groupedPrefix[$p] } else { 0 }
    Append-Line "| $p | $cnt |"
}
foreach ($g in ($commandRecords | Group-Object Prefix | Where-Object { $_.Name -notin $prefixOrder } | Sort-Object Name)) {
    Append-Line "| $($g.Name) | $($g.Count) |"
}
$myFirstCount = @($commandRecords | Where-Object { $_.Project -eq 'MyFirstProject' }).Count
$cadReloaderCount = @($commandRecords | Where-Object { $_.Project -eq 'CAD_Reloader' }).Count
$netReloadCount = @($commandRecords | Where-Object { $_.Project -eq 'NetReload' }).Count
Append-Line "| **Subtotal MyFirstProject** | **$myFirstCount** |"
Append-Line "| **Subtotal CAD_Reloader** | **$cadReloaderCount** |"
Append-Line "| **Subtotal NetReload** | **$netReloadCount** |"
if ($dupCommands.Count -gt 0) {
    Append-Line ''
    Append-Line '**Duplicate [CommandMethod] Names:**'
    foreach ($d in $dupCommands) {
        Append-Line "- ``$($d.Name)`` ($($d.Count) occurrences)"
    }
}
Append-Line ''

function Format-CodeList {
    param([string[]]$Items)
    if ($null -eq $Items -or $Items.Count -eq 0) { return 'None' }
    $bt = [char]96
    return (($Items | ForEach-Object { $bt + $_ + $bt }) -join ', ')
}

Append-Line '## 3. ToolPalette Cross-Check (ToolPaletteDataReader.cs vs ToolPalette.json)'
Append-Line "- **ToolPaletteDataReader.GetDefaultCommands()**: $($readerEntries.Count) entries (Duplicates: $($readerDupes.Count))"
Append-Line "- **ToolPalette.json**: $($jsonEntries.Count) entries (Duplicates: $($jsonDupes.Count))"
Append-Line "- **In ToolPaletteDataReader.cs but missing in ToolPalette.json ($($inReaderMissingInJson.Count))**: $(Format-CodeList $inReaderMissingInJson)"
Append-Line "- **In ToolPalette.json but missing in ToolPaletteDataReader.cs ($($inJsonMissingInReader.Count))**: $(Format-CodeList $inJsonMissingInReader)"
Append-Line "- **In MyFirstProject [CommandMethod] but not in ToolPaletteDataReader.cs ($($inMyFirstMissingInReader.Count))**: $(Format-CodeList $inMyFirstMissingInReader)"
Append-Line "- **In ToolPaletteDataReader.cs defined in CAD_Reloader/NetReload ($($inReaderDefinedOutsideMyFirst.Count))**: $(Format-CodeList $inReaderDefinedOutsideMyFirst)"
Append-Line "- **In ToolPaletteDataReader.cs missing from ALL projects ($($inReaderMissingInAllCode.Count))**: $(Format-CodeList $inReaderMissingInAllCode)"
Append-Line ''

Append-Line '## 4. File & Method Size Hotspots'
Append-Line "- **C# Files > 800 lines**: $($filesOver800.Count)"
Append-Line "- **C# Methods > 120 lines**: $($methodsOver120.Count)"
Append-Line ''
if ($filesOver800.Count -gt 0) {
    Append-Line '### Files > 800 Lines (Top 25)'
    Append-Line '| File | Lines |'
    Append-Line '|---|---:|'
    foreach ($f in ($filesOver800 | Sort-Object Lines -Descending | Select-Object -First 25)) {
        Append-Line "| ``$($f.File)`` | $($f.Lines) |"
    }
    if ($filesOver800.Count -gt 25) {
        $minTop25 = ($filesOver800 | Sort-Object Lines -Descending | Select-Object -Skip 25 -First 1).Lines
        Append-Line "- *(Plus $($filesOver800.Count - 25) additional files between 801 and $minTop25 lines)*"
    }
    Append-Line ''
}
if ($methodsOver120.Count -gt 0) {
    Append-Line '### C# Methods > 120 Lines (Top 20)'
    Append-Line '| File | Method | StartLine | Lines |'
    Append-Line '|---|---|---:|---:|'
    foreach ($m in ($methodsOver120 | Sort-Object Lines -Descending | Select-Object -First 20)) {
        Append-Line "| ``$($m.File)`` | ``$($m.Method)`` | $($m.StartLine) | $($m.Lines) |"
    }
    if ($methodsOver120.Count -gt 20) {
        Append-Line "- *(Total methods > 120 lines: $($methodsOver120.Count))*"
    }
    Append-Line ''
}

Append-Line '## 5. Encoding Check Summary (Source & Documentation)'
Append-Line "- **Total Scanned Files**: $($encFiles.Count)"
$bt = [char]96
$extParts = foreach ($k in ($extCounts.Keys | Sort-Object)) { "${bt}${k}${bt}: $($extCounts[$k])" }
$extSummary = $extParts -join ', '
Append-Line "- **Breakdown by Extension**: $extSummary"
Append-Line "- **UTF-8 BOM Files**: $($bomFiles.Count)"
Append-Line "- **Invalid UTF-8 Files (DecoderFallbackException)**: $($invalidUtf8Files.Count)"
Append-Line "- **Files Containing U+FFFD**: $($replacementCharFiles.Count)"
if ($invalidUtf8Files.Count -gt 0) {
    Append-Line ''
    Append-Line '### Invalid UTF-8 Files'
    Append-Line '| File | Error |'
    Append-Line '|---|---|'
    foreach ($bf in ($invalidUtf8Files | Sort-Object File)) {
        Append-Line "| ``$($bf.File)`` | $($bf.Reason) |"
    }
}
if ($replacementCharFiles.Count -gt 0) {
    Append-Line ''
    Append-Line '### Files Containing U+FFFD'
    foreach ($rf in ($replacementCharFiles | Sort-Object File)) {
        Append-Line "- ``$($rf.File)``: $($rf.Reason)"
    }
}
$notableBom = @($bomFiles | Where-Object { $_ -match 'ToolPalette\.json$|Documentation/|\.md$' } | Sort-Object)
if ($notableBom.Count -gt 0) {
    Append-Line ''
    Append-Line "- **Notable BOM Files (JSON / Markdown)**: $(Format-CodeList $notableBom)"
}
Append-Line ''

Append-Line '## 6. Offline Test Groups & Run Commands'
Append-Line '| Test Group | Type | Command |'
Append-Line '|---|---|---|'
Append-Line '| `git diff --check` | Git whitespace/conflict | `git diff --check` |'
foreach ($sc in $testScripts) {
    $relSc = $sc.FullName.Substring($Root.Length + 1)
    $grpName = Split-Path -Leaf (Split-Path -Parent $sc.FullName)
    Append-Line "| ``$grpName`` | PowerShell script | ``powershell -NoProfile -ExecutionPolicy Bypass -File .\$relSc`` |"
}
foreach ($cp in $testCsprojs) {
    $relCp = $cp.FullName.Substring($Root.Length + 1)
    $grpName = [System.IO.Path]::GetFileNameWithoutExtension($cp.Name)
    $extraArgs = if ($grpName -eq 'CatalogChecks') { ' -- "C:\ProgramData\Autodesk\C3D 2027\enu" "$env:TEMP\TeamworkTestBuild\cat"' }
                 elseif ($grpName -eq 'AssistantUiChecks') { ' -- "$env:TEMP\TeamworkTestBuild\ui"' }
                 else { '' }
    $note = if ($grpName -eq 'CatalogChecks') { ' (requires C3D enu disk path)' } else { '' }
    Append-Line "| ``$grpName`` | .NET Console$note | ``dotnet run --project $relCp -c Release `"-p:CadBuildRoot=`$env:TEMP\TeamworkTestBuild\`" --no-launch-profile$extraArgs`` |"
}

$reportText = $out.ToString()
Write-Output $reportText

if (-not [string]::IsNullOrWhiteSpace($OutputPath)) {
    $resolvedOutDir = Split-Path -Parent $OutputPath
    if (-not [string]::IsNullOrWhiteSpace($resolvedOutDir) -and -not (Test-Path -LiteralPath $resolvedOutDir)) {
        [void](New-Item -ItemType Directory -Path $resolvedOutDir -Force)
    }
    $utf8NoBom = [System.Text.UTF8Encoding]::new($false)
    [System.IO.File]::WriteAllText($OutputPath, $reportText, $utf8NoBom)
}

exit 0
