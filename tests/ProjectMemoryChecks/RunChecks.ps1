param(
    [string]$Root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path,
    [string]$OutputDirectory = (Join-Path $PSScriptRoot '..\..\docs\project-memory-test')
)
$ErrorActionPreference = 'Stop'
$script = Join-Path $Root 'scripts\ProjectMemory\Export-ProjectMemory.ps1'
if (-not (Test-Path -LiteralPath $script)) { throw "Missing generator: $script" }
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File $script -Root $Root -OutputDirectory $OutputDirectory -NoStableReport
if ($LASTEXITCODE -ne 0) { throw "Generator failed with exit code $LASTEXITCODE" }
$required = @('project-memory.json','handoffs')
foreach ($item in $required) {
    if (-not (Test-Path -LiteralPath (Join-Path $OutputDirectory $item))) { throw "Missing output: $item" }
}
$jsonPath = Join-Path $OutputDirectory 'project-memory.json'
$data = Get-Content -LiteralPath $jsonPath -Raw | ConvertFrom-Json
if ([string]::IsNullOrWhiteSpace([string]$data.repository.root)) { throw 'Repository root is empty' }
if ($null -eq $data.git.head) { throw 'Git head section is missing' }
if ($null -eq $data.workingTree.counts) { throw 'Working tree counts are missing' }
$handoff = Get-ChildItem -LiteralPath (Join-Path $OutputDirectory 'handoffs') -Filter '*.md' | Select-Object -First 1
if ($null -eq $handoff) { throw 'Handoff markdown is missing' }
Write-Output 'ProjectMemoryChecks: PASS'
Write-Output ("HEAD=" + $data.git.head.short)
Write-Output ("WORKTREE=" + $data.workingTree.counts.modified + '/' + $data.workingTree.counts.deleted + '/' + $data.workingTree.counts.untracked)
