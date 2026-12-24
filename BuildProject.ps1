# BuildProject.ps1
# Khi thiếu bộ nhớ: .\BuildProject.ps1 -LowMemory (giảm song song, có thể chậm hơn).
param([switch]$LowMemory, [switch]$SideBySide)
$ErrorActionPreference = "Stop"

# Detect dotnet executable & directory dynamically
$dotnetExe = ""
$dotnetDir = ""

$userDotnet = "$env:USERPROFILE\.dotnet\dotnet.exe"
$pfDotnet = "$env:ProgramFiles\dotnet\dotnet.exe"

if (Test-Path $userDotnet) {
    $dotnetExe = $userDotnet
    $dotnetDir = "$env:USERPROFILE\.dotnet"
} elseif (Test-Path $pfDotnet) {
    $dotnetExe = $pfDotnet
    $dotnetDir = "$env:ProgramFiles\dotnet"
} else {
    $dotnetExe = "dotnet"
}

$buildEnvironment = @{}
if ($dotnetDir) {
    $buildEnvironment.DOTNET_ROOT = $dotnetDir
    $buildEnvironment.PATH = "$dotnetDir;" + $env:PATH
}
if ($LowMemory) {
    $buildEnvironment += @{
        DOTNET_PROCESSOR_COUNT = '1'
        DOTNET_gcServer = '0'
        DOTNET_GCConserveMemory = '7'
        UseSharedCompilation = 'false'
        BuildInParallel = 'false'
        MSBUILDDISABLENODEREUSE = '1'
        DOTNET_CLI_USE_MSBUILD_SERVER = '0'
    }
}

$repoRoot = $PSScriptRoot
# Output, intermediate files, and reload artifacts stay in the Dropbox checkout.
$buildRoot = $repoRoot
$projectDir = "$repoRoot\MyFirstProject"
$csproj = "$projectDir\MyFirstProject.csproj"

# Build the out-of-process AI/MCP host separately from the CAD plugin.
$assistantProject = Join-Path $repoRoot 'Assistant/Host/Civil3D.Assistant.Host.csproj'
$binDebugDir = Join-Path $buildRoot 'MyFirstProject/bin/Debug'
$extraBuildArgs = @()
if ($SideBySide) {
    # Gói độc lập khi Civil 3D đang dùng AssistantHost. Không thay bản chạy hoặc đích RELOAD.
    $binDebugDir = Join-Path $binDebugDir ('Assistant_' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
    $extraBuildArgs += "/p:OutputPath=$binDebugDir"
}
$assistantOutput = Join-Path $binDebugDir 'AssistantHost'

# Chỉ áp dụng trong lúc chạy dotnet, kể cả khi gọi trực tiếp từ PowerShell.
$previousEnvironment = @{}
try {
    foreach ($key in $buildEnvironment.Keys) {
        $previousEnvironment[$key] = [Environment]::GetEnvironmentVariable($key)
        [Environment]::SetEnvironmentVariable($key, $buildEnvironment[$key])
    }

    & $dotnetExe publish $assistantProject -c Debug --no-self-contained -o $assistantOutput "/p:CadBuildRoot=$buildRoot" /nowarn:NU1510
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    # Generate unique assembly name
    $randomName = [System.IO.Path]::GetRandomFileName().Replace(".", "")
    $uniqueAssemblyName = "Civil3D_Tools_$randomName"

    & $dotnetExe build $csproj -c Debug /p:AssemblyName=$uniqueAssemblyName "/p:CadBuildRoot=$buildRoot" /p:Clean=false /nowarn:MSB3061,NU1510 @extraBuildArgs
} finally {
    foreach ($key in $previousEnvironment.Keys) {
        [Environment]::SetEnvironmentVariable($key, $previousEnvironment[$key])
    }
}

if ($LASTEXITCODE -eq 0) {
    if ($SideBySide) {
        $plugin = Join-Path $binDebugDir "$uniqueAssemblyName.dll"
        $hostExe = Join-Path $assistantOutput 'Civil3D.Assistant.Host.exe'
        if (!(Test-Path -LiteralPath $plugin) -or !(Test-Path -LiteralPath $hostExe)) { throw 'Missing side-by-side output' }
        Write-Output "PLUGIN=$plugin"
        Write-Output "ASSISTANT=$hostExe"
        exit 0
    }
    $dllPath = "$binDebugDir\$uniqueAssemblyName.dll"
    $forwardSlashPath = $dllPath.Replace("\", "/")

    # Đồng bộ sang Civil3D_Tools.dll để lệnh RELOAD / NETRELOAD luôn nhận bản mới nhất
    try {
        Copy-Item $dllPath "$binDebugDir\Civil3D_Tools.dll" -Force
        $pdbPath = "$binDebugDir\$uniqueAssemblyName.pdb"
        if (Test-Path $pdbPath) {
            Copy-Item $pdbPath "$binDebugDir\Civil3D_Tools.pdb" -Force
        }
    } catch { }

    # Dọn dẹp các bản build cũ, giữ lại 5 bản gần nhất
    try {
        $staleDlls = Get-ChildItem -Path $binDebugDir -Filter "Civil3D_Tools_*.dll" |
            Sort-Object LastWriteTimeUtc -Descending |
            Select-Object -Skip 5
        foreach ($f in $staleDlls) {
            Remove-Item $f.FullName -Force -ErrorAction SilentlyContinue
            $p = [System.IO.Path]::ChangeExtension($f.FullName, ".pdb")
            if (Test-Path $p) { Remove-Item $p -Force -ErrorAction SilentlyContinue }
            $d = [System.IO.Path]::ChangeExtension($f.FullName, ".deps.json")
            if (Test-Path $d) { Remove-Item $d -Force -ErrorAction SilentlyContinue }
        }
    } catch { }

    # Output path for AutoLISP to read directly (UTF-8 without BOM)
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText("$repoRoot\last_dll.txt", $forwardSlashPath, $utf8NoBom)

    # Write cleanly formatted AutoLISP command
    $lspContent = "(vl-load-com)`n(vl-cmdf `"._NETLOAD`" `"$forwardSlashPath`")`n(princ `"\n=======================================================\n`")`n(princ `"\n[NETLOAD] DA NAP THANH CONG: $uniqueAssemblyName.dll\n`")`n(princ `"\n👉 Go lenh: AT_Solid_Update_PropertySet de mo Form!\n`")`n(princ `"\n=======================================================\n`")`n(princ)"
    [System.IO.File]::WriteAllText("$repoRoot\last_reload.lsp", $lspContent, $utf8NoBom)

    exit 0
} else {
    exit $LASTEXITCODE
}
