param([string]$InstallRoot = (Join-Path $env:LOCALAPPDATA 'Civil3D_Tools_AI\voice'))
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$InstallRoot = [IO.Path]::GetFullPath($InstallRoot)
New-Item -ItemType Directory -Force -Path $InstallRoot | Out-Null

function Get-Asset([string]$Url, [string]$RelativePath, [string]$Sha256 = '') {
    $target = Join-Path $InstallRoot $RelativePath
    New-Item -ItemType Directory -Force -Path ([IO.Path]::GetDirectoryName($target)) | Out-Null
    if ((Test-Path -LiteralPath $target) -and $Sha256 -and
        (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -eq $Sha256) { return $target }
    $partial = $target + '.download'
    try {
        Invoke-WebRequest -Uri $Url -OutFile $partial -UseBasicParsing
        if ($Sha256 -and (Get-FileHash -LiteralPath $partial -Algorithm SHA256).Hash -ne $Sha256) {
            throw "Checksum mismatch: $RelativePath"
        }
        Move-Item -LiteralPath $partial -Destination $target -Force
    } finally { if (Test-Path -LiteralPath $partial) { Remove-Item -LiteralPath $partial } }
    return $target
}

$whisper = Get-Asset 'https://github.com/ggml-org/whisper.cpp/releases/download/v1.8.3/whisper-bin-x64.zip' 'downloads\whisper-bin-x64.zip' 'd824b1e37599f882b396e73f1ee0bfd5d0529f700314c48311dcbd00b803321d'
Expand-Archive -LiteralPath $whisper -DestinationPath (Join-Path $InstallRoot 'whisper') -Force
Write-Output 'Whisper runtime installed.'
$null = Get-Asset 'https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo-q5_0.bin' 'models\ggml-large-v3-turbo-q5_0.bin' '394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2'
Write-Output 'Multilingual recognition model verified.'
$piper = Get-Asset 'https://github.com/rhasspy/piper/releases/download/2023.11.14-2/piper_windows_amd64.zip' 'downloads\piper_windows_amd64.zip' 'f3c58906402b24f3a96d92145f58acba6d86c9b5db896d207f78dc80811efcea'
Expand-Archive -LiteralPath $piper -DestinationPath $InstallRoot -Force
$voiceBase = 'https://huggingface.co/rhasspy/piper-voices/resolve/375a0fe641dea077c2a47b4e9a056d6da521eed3/vi/vi_VN/vais1000/medium/'
$null = Get-Asset ($voiceBase + 'vi_VN-vais1000-medium.onnx') 'models\vi_VN-vais1000-medium.onnx' 'ec7c89e2c85f4d1edc24b6120c18aaf1bda614f06b511567eb9c7c0de15e2dab'
$null = Get-Asset ($voiceBase + 'vi_VN-vais1000-medium.onnx.json') 'models\vi_VN-vais1000-medium.onnx.json' 'fafb9da1354ed4b77c31af228ed41fb41cd825c14cffa105454b25e6ae751ee0'
$null = Get-Asset ($voiceBase + 'MODEL_CARD') 'licenses\VIETNAMESE_MODEL_CARD.txt'
$null = Get-Asset 'https://raw.githubusercontent.com/ggml-org/whisper.cpp/v1.8.3/LICENSE' 'licenses\WHISPER_LICENSE.txt'
$null = Get-Asset 'https://raw.githubusercontent.com/rhasspy/piper/2023.11.14-2/LICENSE.md' 'licenses\PIPER_LICENSE.txt'
Get-ChildItem -LiteralPath $InstallRoot -File -Recurse | Where-Object Extension -in '.exe','.bin','.onnx' |
    ForEach-Object { [pscustomobject]@{File=$_.FullName.Substring($InstallRoot.Length+1); SHA256=(Get-FileHash -LiteralPath $_.FullName).Hash} } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $InstallRoot 'installed-manifest.json') -Encoding UTF8
Write-Output 'Vietnamese voice assets installed; microphone was not opened.'
