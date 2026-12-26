#requires -Version 5.1
$ErrorActionPreference='Stop'

function Assert-UpgradePath([string]$Path,[switch]$AllowCloud) {
    if([string]::IsNullOrWhiteSpace($Path) -or $Path -notmatch '^[A-Za-z]:\\') { throw 'Upgrade:InvalidPath' }
    $full=[IO.Path]::GetFullPath($Path)
    if($full -ne $Path) { throw 'Upgrade:NonCanonicalPath' }
    if([IO.DriveInfo]::new($full.Substring(0,1)).DriveType -ne [IO.DriveType]::Fixed) { throw 'Upgrade:NotLocalDisk' }
    $cursor=$full
    while($cursor) {
        if(Test-Path -LiteralPath $cursor) {
            $attrs=[IO.File]::GetAttributes($cursor)
            if($attrs -band [IO.FileAttributes]::ReparsePoint) {
                $cloud=$false
                if($AllowCloud -and (Get-Command Test-DropboxCloudEntry -CommandType Function -ErrorAction SilentlyContinue)) {
                    try{$cloud=Test-DropboxCloudEntry $cursor}catch{$cloud=$false}
                }
                if(!$cloud){throw 'Upgrade:ReparsePath'}
            }
        } else {break}
        $cursor=[IO.Path]::GetDirectoryName($cursor)
    }
}

function Get-UpgradeFileHash([string]$Path) {
    Assert-UpgradePath $Path -AllowCloud
    if(!(Test-Path -LiteralPath $Path -PathType Leaf)) { throw 'Upgrade:MissingFile' }
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
}

function New-UpgradePlan([string]$Source,[string]$Target,[string[]]$Files) {
    Assert-UpgradePath $Source -AllowCloud
    Assert-UpgradePath $Target -AllowCloud
    if(!(Test-Path -LiteralPath $Source -PathType Container)) { throw 'Upgrade:MissingSourceRoot' }
    $action=if(Test-Path -LiteralPath $Target -PathType Container){'Upgrade'}else{'Install'}
    $updates=0;$unchanged=0;$preserved=0;$hashes=[ordered]@{}
    foreach($name in $Files) {
        if($name -notmatch '^[A-Za-z0-9_.-]{1,80}(?:\\[A-Za-z0-9_.-]{1,80})*$'){throw 'Upgrade:InvalidFileName'}
        $src=Join-Path $Source $name
        $srcHash=Get-UpgradeFileHash $src
        $hashes[$name]=$srcHash
        $dst=Join-Path $Target $name
        if(Test-Path -LiteralPath $dst -PathType Leaf) {
            if((Get-UpgradeFileHash $dst) -ceq $srcHash){$unchanged++}else{$updates++}
        } else {$updates++}
    }
    if($action -eq 'Upgrade') {
        $preserved=@(Get-ChildItem -LiteralPath $Target -File -Recurse -ErrorAction SilentlyContinue | Where-Object {
            $rel=$_.FullName.Substring($Target.Length).TrimStart('\'); $Files -notcontains $rel
        }).Count
    }
    return [pscustomobject]@{Action=$action;FilesToUpdate=$updates;Unchanged=$unchanged;Preserved=$preserved;SourceHashes=$hashes}
}

function New-UpgradeBackup([string]$Target) {
    Assert-UpgradePath $Target -AllowCloud
    $path=Join-Path $env:LOCALAPPDATA ('AGYMemoryV3-backup-'+(Get-Date -Format 'yyyyMMdd-HHmmss'))
    Assert-UpgradePath $path
    if([IO.Directory]::Exists($path)){throw 'Upgrade:BackupExists'}
    [IO.Directory]::CreateDirectory($path)|Out-Null
    foreach($item in Get-ChildItem -LiteralPath $Target -Force){
        $dest=Join-Path $path $item.Name
        if($item.PSIsContainer){Copy-Item -LiteralPath $item.FullName -Destination $dest -Recurse -Force}else{Copy-Item -LiteralPath $item.FullName -Destination $dest -Force}
    }
    $sourceFiles=@(Get-ChildItem -LiteralPath $Target -File -Recurse)
    $backupFiles=@(Get-ChildItem -LiteralPath $path -File -Recurse)
    if($sourceFiles.Count -ne $backupFiles.Count){throw 'Upgrade:BackupMismatch'}
    foreach($file in $sourceFiles) {
        $rel=$file.FullName.Substring($Target.Length).TrimStart('\')
        $copy=Join-Path $path $rel
        if((Get-FileHash $file.FullName -Algorithm SHA256).Hash -cne (Get-FileHash $copy -Algorithm SHA256).Hash){throw 'Upgrade:BackupMismatch'}
    }
    return [pscustomobject]@{Path=$path;Files=$sourceFiles.Count}
}

function Invoke-UpgradeFiles([string]$Source,[string]$Target,[string[]]$Files,[hashtable]$ExpectedHashes) {
    Assert-UpgradePath $Source -AllowCloud;Assert-UpgradePath $Target -AllowCloud
    $updated=0;$unchanged=0
    foreach($name in $Files) {
        $src=Join-Path $Source $name;$dst=Join-Path $Target $name
        $srcHash=Get-UpgradeFileHash $src
        if($ExpectedHashes.ContainsKey($name) -and $ExpectedHashes[$name] -cne $srcHash){throw 'Upgrade:SourceChanged'}
        if((Test-Path -LiteralPath $dst -PathType Leaf) -and ((Get-UpgradeFileHash $dst) -ceq $srcHash)){$unchanged++;continue}
        $parent=[IO.Path]::GetDirectoryName($dst)
        if(!(Test-Path -LiteralPath $parent -PathType Container)){[IO.Directory]::CreateDirectory($parent)|Out-Null}
        $tmp=Join-Path $parent ([guid]::NewGuid().ToString('N')+'.tmp')
        [IO.File]::Copy($src,$tmp,$false)
        try {
            if((Get-UpgradeFileHash $tmp) -cne $srcHash){throw 'Upgrade:CopyMismatch'}
            if(Test-Path -LiteralPath $dst -PathType Leaf){[IO.File]::Replace($tmp,$dst,[NullString]::Value)}else{[IO.File]::Move($tmp,$dst)}
        } finally {if(Test-Path -LiteralPath $tmp){Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue}}
        if((Get-UpgradeFileHash $dst) -cne $srcHash){throw 'Upgrade:TargetMismatch'}
        $updated++
    }
    return [pscustomobject]@{Updated=$updated;Unchanged=$unchanged}
}

function Restore-UpgradeFiles([string]$Target,[string]$Backup,[string[]]$Files) {
    Assert-UpgradePath $Target -AllowCloud;Assert-UpgradePath $Backup -AllowCloud
    foreach($name in $Files) {
        $src=Join-Path $Backup $name;$dst=Join-Path $Target $name
        if(Test-Path -LiteralPath $src -PathType Leaf){Copy-Item -LiteralPath $src -Destination $dst -Force}
    }
    foreach($name in $Files) {
        $src=Join-Path $Backup $name;$dst=Join-Path $Target $name
        if((Test-Path -LiteralPath $src -PathType Leaf) -and (!(Test-Path -LiteralPath $dst -PathType Leaf) -or (Get-FileHash $src).Hash -cne (Get-FileHash $dst).Hash)){throw 'Upgrade:RollbackMismatch'}
    }
}
