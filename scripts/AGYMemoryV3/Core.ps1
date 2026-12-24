#requires -Version 5.1
# AGYMemory V3: only import the known, machine-local V2 helpers. No commands from Dropbox data.
$ErrorActionPreference='Stop'
$GuidPattern='\A[a-f0-9]{8}(-[a-f0-9]{4}){3}-[a-f0-9]{12}\z'
$PcPattern='\APC-[a-f0-9]{12}\z'
$StateV2=Join-Path $env:LOCALAPPDATA 'AGYMemory'
$expected=@{
    'Cloud.ps1'='D5E0E0ABAE071C567DA6834A8EC78B4160148F1C22272ED528BE7D5DF28150AF'
    'Location.ps1'='CEE47F151CBEE1518058E911D7344EE7B768B1D55A3567E4DD7A7C0B86BF0D84'
    'Export.ps1'='7C374C8B41E15F731430F401FB57A07E27F24EBB9092C3821439FBBE7DC60267'
    'Store.ps1'='B0A1ABF2FD83B739E014AF44C22CB169539F440896240D39AE34ED8684FAB9CA'
}
foreach($unit in $expected.Keys){
    $pathV2=Join-Path $StateV2 $unit
    for($partV2=$pathV2;$partV2;$partV2=[IO.Path]::GetDirectoryName($partV2)){
        if([IO.File]::GetAttributes($partV2) -band [IO.FileAttributes]::ReparsePoint){throw 'Liên kết trong bộ cài V2.'}
    }
    if((Get-FileHash -LiteralPath $pathV2 -Algorithm SHA256).Hash -cne $expected[$unit]){throw 'Cần AGYMemory Windows 2.0.0 nguyên bản.'}
}
foreach($unit in $expected.Keys){. (Join-Path $StateV2 $unit)}
. "$PSScriptRoot\FilterV3.ps1"
function Get-LocalConfig {
    foreach($name in 'Scope.json','Device.txt','Destination.txt'){Assert-MemoryLocalPath (Join-Path $StateV2 $name)}
    $box=Get-MemoryBox
    $pc=[IO.File]::ReadAllText("$StateV2\Device.txt").Trim()
    if($pc -cnotmatch $PcPattern -or $box -ine [IO.File]::ReadAllText("$StateV2\Destination.txt").Trim() -or
       $StateV2.StartsWith($box+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Sai máy hoặc Dropbox.'}
    $scope=Read-ProjectBinding $StateV2 $box
    return [pscustomobject]@{Device=$pc;Box=$box;Scope=$scope;Root=(Join-Path $box '00_AI_MEMORY\Autocad_2026_API')}
}
function Assert-Session($Cfg,[string]$Id){
    if($Id -cnotmatch $GuidPattern){throw 'Sai mã phiên.'}
    if($env:ANTIGRAVITY_PROJECT_ID -and $env:ANTIGRAVITY_PROJECT_ID -cne $Cfg.Scope.ProjectId){throw 'Sai dự án.'}
    if(!(Test-AutocadScope (Get-ChatIdentity $Id) $Id $Cfg.Scope)){throw 'Không xác minh được phiên chính.'}
}
function Open-SaveLock {
    $lockFile=Join-Path $StateV2 'run.lock'
    if(Test-MemoryEntry $lockFile){Assert-MemoryLocalPath $lockFile}
    return [IO.File]::Open($lockFile,'OpenOrCreate','ReadWrite','None')
}
function Get-SafeDigest([string]$Path){
    Assert-MemoryLocalPath $Path -Cloud
    $file=[IO.File]::Open($Path,'Open','Read','Read')
    try {
        if(![MemoryKit.CloudInfo]::OneLink($file)){throw 'Không phải tệp riêng.'}
        return (Get-FileHash -InputStream $file -Algorithm SHA256).Hash
    }finally{$file.Dispose()}
}
function Get-TextDigest([string]$Text){
    $sha=[Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes([string][char]0xFEFF+$Text))).Replace('-','') }
    finally{$sha.Dispose()}
}
function Write-Once([string]$Path,[string]$Text){
    $parent=[IO.Path]::GetDirectoryName($Path)
    Assert-MemoryLocalPath $parent -Cloud
    $sum=Get-TextDigest $Text
    if(Test-MemoryEntry $Path){
        if((Get-SafeDigest $Path) -cne $sum){throw 'Tệp đích khác nội dung.'}
        return $false
    }
    $tmp=Join-Path $parent ([guid]::NewGuid().ToString('N')+'.tmp')
    $out=[IO.File]::Open($tmp,'CreateNew','Write','None')
    try{
        try{
            $bytes=[Text.Encoding]::UTF8.GetBytes([string][char]0xFEFF+$Text)
            $out.Write($bytes,0,$bytes.Length);$out.Flush($true)
        }finally{$out.Dispose()}
        if((Get-SafeDigest $tmp) -cne $sum){throw 'Sai tệp tạm.'}
        [IO.File]::Move($tmp,$Path)
    }finally{if([IO.File]::Exists($tmp)){[IO.File]::Delete($tmp)}}
    if((Get-SafeDigest $Path) -cne $sum){throw 'Sai tệp đích.'}
    return $true
}
function Publish-Receipt([string]$Path,[string]$Pc,[string]$Id,[string]$ProjectId,[string]$Text){
    $leaf=[IO.Path]::GetFileName($Path)
    if($leaf -cnotmatch '\Av[0-9]{8}\.txt\z' -or $Id -cnotmatch $GuidPattern -or $ProjectId -cnotmatch $GuidPattern -or
        $Pc -cnotmatch $PcPattern -or !$Path.EndsWith("\Autocad_2026_API\$Pc\$Id\$leaf",[StringComparison]::Ordinal)){throw 'Sai nguồn.'}
    $digest=Get-TextDigest $Text
    if((Get-SafeDigest $Path) -cne $digest){throw 'Không thể đối chiếu bản lưu.'}
    # Không xuất mã dự án cục bộ hay đường dẫn cá nhân. Dấu này kiểm tra toàn vẹn, không phải chữ ký.
    $null=Write-Once "$Path.agy3" "AGY3|Autocad_2026_API|$Pc|$Id|$leaf|$digest"
}
function Save-ScopedTurn($Cfg,[string]$Id,[switch]$PriorOnly,[switch]$Preview){
    Assert-Session $Cfg $Id
    $logs=Join-Path $env:USERPROFILE ".gemini\antigravity\brain\$Id\.system_generated\logs"
    Assert-MemoryLocalPath $logs
    $stamp=Get-ChatStamp $logs
    $chat=Read-CheckedChat $logs -PriorOnly:$PriorOnly
    if($chat.Status -eq 'Retry' -or (Get-ChatStamp $logs) -cne $stamp){throw 'Phiên chưa ổn định.'}
    $result=[ordered]@{Status='Skip';Messages=$chat.Count;Filtered=$chat.Filtered;Complete=$chat.Complete;ReplyKept=$chat.ReplyKept;File=''}
    if(!$PriorOnly -and !$chat.Complete){$result.Status='Pending';return [pscustomobject]$result}
    if($chat.Status -ne 'OK' -or !$chat.Count -or !$chat.Text){return [pscustomobject]$result}
    if($Preview){$result.Status='Preview';return [pscustomobject]$result}
    $lock=Open-SaveLock
    try{
        $check=Get-LocalConfig
        if($Cfg.Device -cne $check.Device -or $Cfg.Box -ine $check.Box -or $Cfg.Scope.ProjectId -cne $check.Scope.ProjectId -or
            $Cfg.Scope.Workspace -ine $check.Scope.Workspace){throw 'Cấu hình đã thay đổi.'}
        Assert-Session $check $Id
        if((Get-ChatStamp $logs) -cne $stamp){throw 'Dữ liệu vừa thay đổi.'}
        $saved=Save-ChatSnapshot $Cfg.Box 'Autocad_2026_API' $Cfg.Device $Id $chat.Text
        Publish-Receipt $saved.Path $Cfg.Device $Id $Cfg.Scope.ProjectId $chat.Text
        $result.Status=if($saved.Changed){'Saved'}else{'Unchanged'}
        $result.File=[IO.Path]::GetFileName($saved.Path)
        return [pscustomobject]$result
    }finally{$lock.Dispose()}
}

# Tệp cũ phải đúng các tin đầy đủ ở đầu bản đã được lọc trên chính máy nguồn.
function Test-OldSnapshot([string]$Path,[string]$SafeText){
    Assert-MemoryLocalPath $Path -Cloud
    $n=[IO.FileInfo]::new($Path).Length
    if($n -le 3 -or $n -gt 3+[Text.Encoding]::UTF8.GetByteCount($SafeText)){return $false}
    $utf8=[Text.UTF8Encoding]::new($false,$true)
    $bytes=$utf8.GetBytes($SafeText)
    try{$prefix=$utf8.GetString($bytes,0,[int]($n-3))}catch{return $false}
    if($SafeText.Length -gt $prefix.Length -and $SafeText.Substring($prefix.Length) -cnotmatch '\A\r\n\r\n(?:Người dùng|AI): '){return $false}
    if(!$prefix.StartsWith('Người dùng: ',[StringComparison]::Ordinal)){return $false}
    return (Get-SafeDigest $Path) -ceq (Get-TextDigest $prefix)
}
