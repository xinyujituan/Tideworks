#Requires -Version 7.4
# A single small pointer selects the tested binaries and the web directory
# together. Only local, immutable release copies are accepted.
function Get-TideInstalledDigest([string]$Folder) {
    $base=[IO.Path]::GetFullPath($Folder)
    if([IO.File]::GetAttributes($base) -band [IO.FileAttributes]::ReparsePoint){throw '版本目录不能重定向。'}
    $pending=[Collections.Generic.Stack[string]]::new()
    $files=[Collections.Generic.List[string]]::new()
    foreach($sub in 'bin','AdminWeb'){ $pending.Push((Join-Path $base $sub)) }
    while($pending.Count){
        $dir=$pending.Pop()
        if([IO.File]::GetAttributes($dir) -band [IO.FileAttributes]::ReparsePoint){throw '版本目录不能包含重定向。'}
        foreach($d in [IO.Directory]::EnumerateDirectories($dir)){$pending.Push($d)}
        foreach($f in [IO.Directory]::EnumerateFiles($dir)){
            if([IO.File]::GetAttributes($f) -band [IO.FileAttributes]::ReparsePoint){throw '版本文件不能重定向。'}
            $files.Add([IO.Path]::GetRelativePath($base,$f).Replace('\','/'))
        }
    }
    foreach($name in 'AdminWeb/dist/index.html','bin/Lobby/Tide.Lobby.dll','bin/Node/Tide.Node.dll'){
        if(!$files.Contains($name)){throw "本机发行副本缺少 $name"}
    }
    $files.Sort([StringComparer]::Ordinal)
    $lines=[Text.StringBuilder]::new()
    foreach($file in $files) {
        $hash=(Get-FileHash -LiteralPath (Join-Path $base $file)).Hash
        [void]$lines.Append($hash).Append('  ').Append($file).Append([char]10)
    }
    return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($lines.ToString())))
}
function Get-TidePinnedFolder([string]$HomeDir,[bool]$Testing) {
    $marker=Join-Path $HomeDir 'active-service.json'
    $versions=Join-Path $HomeDir 'versions'
    foreach($p in $HomeDir,$marker,$versions){
        if([IO.File]::GetAttributes($p) -band [IO.FileAttributes]::ReparsePoint){throw '实例版本指针不能重定向。'}
    }
    $record=Get-Content -LiteralPath $marker -Raw -Encoding utf8 | ConvertFrom-Json -AsHashtable
    if($record.schema -ne 1 -or $record.build -cnotmatch '^\d{8}-\d{6}-\d{3}$' -or
        $record.test -isnot [bool] -or $record.test -ne $Testing -or $record.digest -cnotmatch '^[0-9A-F]{64}$'){
        throw '本机版本指针无效或测试状态不同。'
    }
    $base=Join-Path $versions $record.build
    if((Get-TideInstalledDigest $base) -cne $record.digest){throw '固定的本机版本或管理站点已变更，保留原有数据，不回退至源码构建。'}
    return $base
}

