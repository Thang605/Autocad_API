[CmdletBinding()]
param(
    [string]$Root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path,
    [string]$OutputDirectory = (Join-Path $PSScriptRoot '..\..\docs\project-memory'),
    [switch]$NoStableReport
)
$ErrorActionPreference = 'Stop'

function Invoke-GitText {
    param([string[]]$Arguments)
    $output = & git -C $Root @Arguments 2>$null
    if ($LASTEXITCODE -ne 0) { return $null }
    return (($output -join "`n").Trim())
}
function To-RelativePath([string]$Path) {
    if ([string]::IsNullOrWhiteSpace($Path)) { return $Path }
    $rootUri = [Uri]((Resolve-Path $Root).Path.TrimEnd('\') + '\')
    $pathUri = [Uri]((Resolve-Path $Path).Path)
    return [Uri]::UnescapeDataString($rootUri.MakeRelativeUri($pathUri).ToString()).Replace('/', '\')
}
function Get-StatusEntries {
    $raw = & git -C $Root status --short --untracked-files=all 2>$null
    if ($LASTEXITCODE -ne 0) { return @() }
    $items = @()
    foreach ($line in @($raw)) {
        if ([string]::IsNullOrWhiteSpace($line)) { continue }
        $code = $line.Substring(0,2)
        $path = $line.Substring(3).Trim()
        $items += [pscustomobject]@{ code=$code; path=$path }
    }
    return $items
}
function Get-DocumentInfo([string]$RelativePath) {
    $path = Join-Path $Root $RelativePath
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        return [pscustomobject]@{ path=$RelativePath; exists=$false; lines=0; bytes=0; lastWriteTime=$null }
    }
    $file = Get-Item -LiteralPath $path
    $lines = @(Get-Content -LiteralPath $path -ErrorAction SilentlyContinue).Count
    return [pscustomobject]@{
        path=$RelativePath; exists=$true; lines=$lines; bytes=$file.Length
        lastWriteTime=$file.LastWriteTime.ToString('yyyy-MM-dd HH:mm:ss zzz')
    }
}

if (-not (Test-Path -LiteralPath $Root -PathType Container)) { throw "Root not found: $Root" }
$resolvedRoot = (Resolve-Path $Root).Path
$gitAvailable = $null -ne (Get-Command git.exe -ErrorAction SilentlyContinue)
$head = $null
$branch = $null
$remotes = @()
$branches = @()
$commits = @()
$status = @()
$counts = [ordered]@{ modified=0; deleted=0; untracked=0; staged=0; conflicted=0 }
$divergence = $null

if ($gitAvailable) {
    $headHash = Invoke-GitText @('rev-parse','HEAD')
    if ($headHash) {
        $head = [pscustomobject]@{
            hash=$headHash
            short=(Invoke-GitText @('rev-parse','--short','HEAD'))
            date=(Invoke-GitText @('show','-s','--format=%cI','HEAD'))
            subject=(Invoke-GitText @('show','-s','--format=%s','HEAD'))
        }
    }
    $branchName = Invoke-GitText @('branch','--show-current')
    $upstream = Invoke-GitText @('rev-parse','--abbrev-ref','--symbolic-full-name',''+'@{u}')
    $aheadBehind = if ($upstream) { Invoke-GitText @('rev-list','--left-right','--count',"$branchName...$upstream") } else { $null }
    $branch = [pscustomobject]@{ name=$branchName; upstream=$upstream; ahead=0; behind=0 }
    if ($aheadBehind) {
        $parts = $aheadBehind -split '\s+'
        if ($parts.Count -ge 2) { $branch.ahead=[int]$parts[0]; $branch.behind=[int]$parts[1] }
    }
    foreach ($line in @(git -C $Root remote -v 2>$null | Select-Object -Unique)) {
        if ($line -match '^([^\s]+)\s+(\S+)\s+\((fetch|push)\)$') {
            $remotes += [pscustomobject]@{ name=$Matches[1]; url=$Matches[2]; kind=$Matches[3] }
        }
    }
    foreach ($line in @(git -C $Root branch -vv 2>$null)) {
        if ($line -match '^\s*[+*]?\s*([^\s]+)\s+([0-9a-f]+)\s+\[(.*?)\]\s+(.*)$') {
            $branches += [pscustomobject]@{ name=$Matches[1]; hash=$Matches[2]; tracking=$Matches[3]; subject=$Matches[4].Trim() }
        }
    }
    $log = @(git -C $Root log -n 20 --date=iso-strict --pretty=format:'%H|%h|%cI|%s' 2>$null)
    foreach ($line in $log) {
        $parts = $line -split '\|',4
        if ($parts.Count -eq 4) { $commits += [pscustomobject]@{ hash=$parts[0]; short=$parts[1]; date=$parts[2]; subject=$parts[3] } }
    }
    $status = @(Get-StatusEntries)
    foreach ($item in $status) {
        if ($item.code -eq '??') { $counts.untracked++ }
        elseif ($item.code.Contains('D')) { $counts.deleted++ }
        else { $counts.modified++ }
        if ($item.code[0] -ne ' ' -and $item.code -ne '??') { $counts.staged++ }
        if ($item.code.Contains('U')) { $counts.conflicted++ }
    }
}

$docs = @(
    'README.md','PROJECT.md','AGENTS.md','GEMINI.md','TEST_INFRA.md',
    'HANDOFF_ANTIGRAVITY_PC_MOI.md','docs/MCP_CIVIL3D_2027.md',
    'BuildProject.ps1','NewCommand.ps1'
) | ForEach-Object { Get-DocumentInfo $_ }
$timestamp = Get-Date
$handoffDir = Join-Path $OutputDirectory 'handoffs'
New-Item -ItemType Directory -Force -Path $OutputDirectory,$handoffDir | Out-Null

$data = [ordered]@{
    generatedAt = $timestamp.ToString('o')
    generator = 'scripts/ProjectMemory/Export-ProjectMemory.ps1'
    repository = [ordered]@{ root=$resolvedRoot; gitAvailable=$gitAvailable }
    git = [ordered]@{ head=$head; branch=$branch; remotes=$remotes; branches=$branches; recentCommits=$commits }
    workingTree = [ordered]@{ clean=($status.Count -eq 0); counts=$counts; entries=$status }
    documents = $docs
    notes = @(
        'Working tree changes are recorded separately and are not treated as project history.',
        'This generator does not build, reload CAD, commit, push, checkout, restore, or delete files.'
    )
}
$jsonPath = Join-Path $OutputDirectory 'project-memory.json'
$data | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $jsonPath -Encoding UTF8

$historyLines = @()
foreach ($commit in $commits | Select-Object -First 12) { $historyLines += "- $($commit.date) `$($commit.short)` $($commit.subject)" }
$statusLines = if ($status.Count -eq 0) { @('- Working tree sạch.') } else { $status | Select-Object -First 80 | ForEach-Object { "- `$($_.code)` $($_.path)" } }
$docLines = $docs | ForEach-Object { $state = if ($_.exists) { "$($_.lines) dòng, $($_.bytes) bytes" } else { 'không tồn tại' }; "- `$($_.path)`: $state" }
$markdown = @"
# Project Memory & Handoff

- **Thời điểm tạo:** $($timestamp.ToString('yyyy-MM-dd HH:mm:ss zzz'))
- **Repository:** `$resolvedRoot`
- **Mục đích:** ghi lại trạng thái để tiếp tục công việc ở lần sau.

## Trạng thái Git

- **HEAD:** `$(if($head){$head.short}else{'N/A'})` — $(if($head){$head.subject}else{'Không đọc được Git'})
- **Nhánh:** `$(if($branch){$branch.name}else{'N/A'})`
- **Upstream:** `$(if($branch){$branch.upstream}else{'chưa cấu hình'})`
- **Ahead/behind:** `$(if($branch){"$($branch.ahead)/$($branch.behind)"}else{'N/A'})`
- **Working tree:** `$(if($status.Count -eq 0){'sạch'}else{"không sạch — $($status.Count) mục"})`

## Commit gần nhất

$($historyLines -join "`n")

## Working tree hiện tại

- Modified: **$($counts.modified)**
- Deleted: **$($counts.deleted)**
- Untracked: **$($counts.untracked)**
- Staged: **$($counts.staged)**
- Conflicted: **$($counts.conflicted)**

$($statusLines -join "`n")

## Tài liệu và script quan trọng

$($docLines -join "`n")

## Ghi chú bàn giao

- Thay đổi working tree được ghi riêng, không coi là lịch sử chính thức.
- Cần review các file `Deleted` trước khi commit hoặc đồng bộ.
- Generator chỉ đọc Git và filesystem; không build, reload AutoCAD/Civil 3D, commit, push, checkout, restore hoặc xóa file.
"@

$handoffPath = Join-Path $handoffDir ("PROJECT_HANDOFF_{0}.md" -f $timestamp.ToString('yyyyMMdd-HHmmss'))
$markdown | Set-Content -LiteralPath $handoffPath -Encoding UTF8
if (-not $NoStableReport) {
    $markdown | Set-Content -LiteralPath (Join-Path $OutputDirectory 'PROJECT_MEMORY.md') -Encoding UTF8
}
Write-Output "Generated: $jsonPath"
Write-Output "Generated: $handoffPath"
if (-not $NoStableReport) { Write-Output ("Generated: " + (Join-Path $OutputDirectory 'PROJECT_MEMORY.md')) }
