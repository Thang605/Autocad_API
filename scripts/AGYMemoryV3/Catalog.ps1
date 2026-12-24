#requires -Version 5.1
# Chỉ dựng đường dẫn từ mã hợp lệ. Không lấy đường dẫn từ nội dung của tệp.
function Test-Receipt($Path,$Pc,$Id,$Leaf){
    $mark="$Path.agy3"
    Assert-MemoryLocalPath $mark -Cloud
    $stream=[IO.File]::Open($mark,'Open','Read','Read')
    try{
        if($stream.Length -gt 256 -or ![MemoryKit.CloudInfo]::OneLink($stream)){return $false}
        $reader=[IO.StreamReader]::new($stream,[Text.UTF8Encoding]::new($false,$true),$true)
        try{$note=$reader.ReadToEnd()}finally{$reader.Dispose()}
    }finally{$stream.Dispose()}
    $prefix="AGY3|Autocad_2026_API|$Pc|$Id|$Leaf|"
    if(!$note.StartsWith($prefix,[StringComparison]::Ordinal)){return $false}
    $digest=$note.Substring($prefix.Length)
    if($digest -cnotmatch '\A[A-F0-9]{64}\z' -or $digest -cne (Get-SafeDigest $Path)){return $false}
    return $digest
}
function Find-VerifiedVersions($Root,$Stats){
    Assert-MemoryLocalPath $Root -Cloud
    foreach($pc in [IO.Directory]::EnumerateDirectories($Root)){
        $device=[IO.Path]::GetFileName($pc)
        if($device -cnotmatch $PcPattern){continue}
        Assert-MemoryLocalPath $pc -Cloud
        foreach($folder in [IO.Directory]::EnumerateDirectories($pc)){
            $id=[IO.Path]::GetFileName($folder)
            if($id -cnotmatch $GuidPattern){continue}
            Assert-MemoryLocalPath $folder -Cloud
            foreach($path in [IO.Directory]::EnumerateFiles($folder)){
                $leaf=[IO.Path]::GetFileName($path)
                if($leaf -cmatch '\Av[0-9]{8}\.txt\.agy3\z'){
                    if(![IO.File]::Exists($path.Substring(0,$path.Length-5))){$Stats.Pending++}
                    continue
                }
                if($leaf -cnotmatch '\Av[0-9]{8}\.txt\z'){if($leaf -match '\.txt(?:\.agy3)?$'){$Stats.Invalid++};continue}
                if(![IO.File]::Exists("$path.agy3")){$Stats.Pending++;continue}
                try{
                    $sum=Test-Receipt $path $device $id $leaf
                    if(!$sum){$Stats.Invalid++;continue}
                    [pscustomobject]@{Id=$id;Pc=$device;File=$leaf;Digest=$sum;Time=[IO.File]::GetLastWriteTimeUtc($path).AddHours(7).ToString('yyyy-MM-dd HH:mm:ss')}
                }catch{$Stats.Invalid++}
            }
        }
    }
}
function Format-Catalog($Entries,$Stats){
    $page=[Text.StringBuilder]::new()
    [void]$page.AppendLine([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Header.html')))
    [void]$page.AppendLine("<p>$($Stats.Devices) máy có bản hợp lệ · $($Stats.Chats) hội thoại · $($Stats.Unique) nội dung khác nhau / $($Stats.Versions) bản được đối chiếu</p></header>")
    if($Stats.Pending -or $Stats.Invalid){[void]$page.AppendLine("<aside>Chưa có cặp xác nhận (kể cả V2): $($Stats.Pending) · Lỗi hoặc xung đột: $($Stats.Invalid). Các bản này chưa đưa vào mục lục.</aside>")}
    [void]$page.AppendLine('<p>Giờ sửa bản lưu (UTC+7), không phải giờ gửi tin. Chọn liên kết để mở văn bản đã lọc. Dùng Ctrl+F tìm ngày, mã máy hoặc mã hội thoại.</p>')
    foreach($chat in ($Entries | Group-Object Id)){
        [void]$page.AppendLine("<section><time>$($chat.Group[0].Time)</time> · <code>$($chat.Name)</code><br>")
        $n=0
        foreach($variant in ($chat.Group | Group-Object Digest)){
            if($n -eq 1){[void]$page.AppendLine('<details><summary>Các phiên bản khác</summary>')}
            [void]$page.Append('<p>')
            foreach($entry in $variant.Group){
                [void]$page.Append("<a href='../$($entry.Pc)/$($entry.Id)/$($entry.File)'>$($entry.Pc) · $($entry.File)</a> ")
            }
            if($n){[void]$page.Append("<small>$($variant.Group[0].Time)</small>")}
            [void]$page.AppendLine('</p>');$n++
        }
        if($n -gt 1){[void]$page.AppendLine('</details>')}
        [void]$page.AppendLine('</section>')
    }
    [void]$page.AppendLine('<small>Ảnh chụp danh mục, không phải dữ liệu nhập vào Antigravity. Chạy lại GOM_CHAT sau khi Dropbox đồng bộ.</small></body></html>')
    return $page.ToString()
}
function Merge-Catalog([string]$Root,[string]$Device,[switch]$Preview){
    if($Device -cnotmatch $PcPattern -or [IO.Path]::GetFileName($Root) -cne 'Autocad_2026_API'){throw 'Sai đích.'}
    $s=[pscustomobject]@{Devices=0;Chats=0;Versions=0;Unique=0;Pending=0;Invalid=0;Changed=$false;Path=''}
    $items=@(Find-VerifiedVersions $Root $s | Sort-Object @{Expression='Time';Descending=$true},Id,Pc,@{Expression='File';Descending=$true})
    $s.Devices=@($items.Pc|Where-Object {$_}|Sort-Object -Unique).Count
    $s.Chats=@($items.Id|Where-Object {$_}|Sort-Object -Unique).Count
    $s.Versions=$items.Count
    $s.Unique=@($items|Group-Object Id,Digest).Count
    if(!$s.Versions -or $Preview){return $s}
    $page=Format-Catalog $items $s
    $out=Join-Path $Root 'LICH_SU_CHUNG'
    [void][IO.Directory]::CreateDirectory($out);Assert-MemoryLocalPath $out -Cloud
    $s.Path=Join-Path $out ('LichSu_'+(Get-TextDigest $page).Substring(0,24)+'.html')
    $s.Changed=Write-Once $s.Path $page
    return $s
}
