#Requires -Version 7.4
[CmdletBinding()]
param([switch]$Check, [switch]$ServerOnly, [string]$Editor = $env:TIDE_UNITY_EDITOR)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'HongJing'
if (!$IsWindows -or [Runtime.InteropServices.RuntimeInformation]::OSArchitecture -ne 'X64') {
    throw 'Windows x64 required / 需要 Windows x64'
}
foreach ($cmd in 'dotnet.exe','node.exe','npm.cmd','tar.exe','curl.exe') {
    if (!(Get-Command $cmd -ErrorAction SilentlyContinue)) { throw "Missing / 未安装 $cmd. See README.md." }
}
if (!(dotnet --list-sdks | Where-Object {$_ -match '^10\.'})) { throw 'Install .NET SDK 10 / 请安装 .NET 10 SDK' }
if ([version]((node.exe -v).TrimStart('v').Split('-')[0]) -lt [version]'22.12.0') { throw 'Node.js 22.12+ required' }
foreach ($relative in 'Server/Lobby/Tide.Lobby.csproj','Server/Node/Tide.Node.csproj','Shared/Tide.Sim.csproj',
    'AdminWeb/package-lock.json','Deploy/Start.ps1','Deploy/Start-Database.ps1','Deploy/Common.ps1','Deploy/Stop.ps1') {
    if (!(Test-Path -LiteralPath (Join-Path $root $relative) -PathType Leaf)) { throw "Missing $relative" }
}
if (!$ServerOnly) {
    if (!$Editor) {
        $locations = @((Join-Path $env:ProgramFiles 'Unity/Hub/Editor'))
        $hubPath = Join-Path $env:APPDATA 'UnityHub/secondaryInstallPath.json'
        if (Test-Path -LiteralPath $hubPath -PathType Leaf) {
            try {
                $custom = Get-Content -LiteralPath $hubPath -Raw | ConvertFrom-Json
                if ($custom -is [string] -and $custom -match '^[A-Za-z]:[\\/]') { $locations += $custom }
            } catch { Write-Warning 'Check TIDE_UNITY_EDITOR' }
        }
        foreach ($location in $locations) {
            $candidate = Join-Path $location '6000.7.0f1/Editor/Unity.exe'
            if (Test-Path -LiteralPath $candidate -PathType Leaf) { $Editor = $candidate; break }
        }
    }
    if (!$Editor -or !(Test-Path -LiteralPath $Editor -PathType Leaf)) { throw 'Set TIDE_UNITY_EDITOR to Unity.exe / 请指定 Unity.exe 路径，见 README.md' }
    & "$PSScriptRoot/Expand-Media.ps1" -VerifyOnly:$Check
    if (!$Check -and !(Test-Path -LiteralPath "$project/Assets/Tide/Resources/Tide/TideSans.ttf")) { throw 'Missing font' }
    foreach ($item in 'Scenes/Starport.unity','Scenes/Tideworks.unity') {
        if (!(Test-Path -LiteralPath (Join-Path $project "Assets/$item"))) { throw "Missing Assets/$item" }
    }
}
$ports = [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port
$busy = @($ports | Where-Object { $_ -in 47210,47211 } | Sort-Object -Unique)
if ($busy.Count) { throw "Port(s) in use / 端口占用 $busy. If already playing, return to Unity. To restart this copy, run Stop.cmd." }
if (55468 -in $ports -and !(Test-Path -LiteralPath "$PSScriptRoot/.local/cluster/postmaster.pid")) {
    throw 'PostgreSQL port 55468 occupied / 数据库端口已被占用。'
}
Write-Host 'Preflight OK / 环境检查通过'
if ($Check) { return }
Push-Location -LiteralPath (Join-Path $root 'AdminWeb')
try {
    Write-Host '1/3  Building admin console / 准备管理后台'
    & npm.cmd ci --no-audit --no-fund
    if ($LASTEXITCODE) { throw 'npm ci failed / 依赖安装失败' }
    & npm.cmd run build
    if ($LASTEXITCODE) { throw 'Admin build failed / 后台构建失败' }
} finally { Pop-Location }
Write-Host '2/3  Starting local database, lobby and match node / 启动本机数据库、大厅与对局节点'
& "$PSScriptRoot/Start.ps1" -Instance community -Port 47210 -Nodes A
foreach ($port in 47210,47211) {
    $h = Invoke-RestMethod "http://127.0.0.1:$port/health" -NoProxy -TimeoutSec 10 -MaximumRedirection 0
    $expected = if ($port -eq 47210) { 'lobby' } else { 'node' }
    if (!$h.ok -or $h.role -ne $expected -or $h.test -ne $false) { throw "Health check failed / 服务检查失败 $port" }
    Write-Host "$expected OK ($($h.version) / $($h.rules))"
}
Write-Host '3/3  Ready / 本机服务已就绪    http://127.0.0.1:47210/admin/'
if (!$ServerOnly) {
    Write-Host 'Open Starport.unity and press Play if needed / 如未自动进入游戏，请打开 Starport 场景并按播放'
    Start-Process -FilePath $Editor -WorkingDirectory $root -ArgumentList ('-projectPath "' + $project + '" -executeMethod TideCommunity.OpenGame')
}
