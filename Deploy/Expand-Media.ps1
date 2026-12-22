#Requires -Version 7.4
[CmdletBinding()]
param([switch]$VerifyOnly)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$media = Join-Path $root 'Media'
$hashes = Get-Content -LiteralPath "$media/SHA256.json" -Raw | ConvertFrom-Json -AsHashtable
if (!$hashes.Count) { throw 'Missing asset list' }
$count = 0
foreach ($name in $hashes.Keys) {
    if ($name -notmatch '^Tideworks-[0-9]{2}\.zip$') { throw 'Invalid archive name' }
    $file = Join-Path $media $name
    if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $hashes[$name]) {
        throw "Download again / 素材包校验失败 $name"
    }
}
foreach ($name in $hashes.Keys) {
    $zip = [IO.Compression.ZipFile]::OpenRead((Join-Path $media $name))
    try {
        foreach ($entry in $zip.Entries) {
            $path = $entry.FullName
            if ($path -cnotmatch '^HongJing/Assets/[^:\\]+[.](png|jpg|wav|ttf|bytes|frostmesh|tmarmour)$' -or
                $path -match '(^|/)\.{1,2}(/|$)' -or $entry.Length -gt 32MB) { throw "Invalid entry $path" }
            $target = [IO.Path]::GetFullPath((Join-Path $root $path))
            if (!$target.StartsWith((Join-Path $root 'HongJing/Assets/') , [StringComparison]::OrdinalIgnoreCase) -or
                ![IO.File]::Exists("$target.meta")) { throw "Missing import metadata for $path" }
            $folder = [IO.DirectoryInfo]::new([IO.Path]::GetDirectoryName($target))
            while ($folder -and $folder.FullName -ne $root) {
                if ($folder.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) { throw "Linked folder $folder" }
                $folder = $folder.Parent
            }
            if (!$folder) { throw "Outside project $path" }
            if ($VerifyOnly -or [IO.File]::Exists($target)) { continue }
            $tmp = $target + '.' + [guid]::NewGuid().ToString('N') + '.tmp'
            try {
                [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$tmp,$false)
                [IO.File]::Move($tmp,$target,$false)
                $count++
            } finally {
                if ([IO.File]::Exists($tmp)) { [IO.File]::Delete($tmp) }
            }
        }
    } finally { $zip.Dispose() }
}
Write-Host "Asset archives OK / 素材包校验通过. Restored / 新增文件 $count."
