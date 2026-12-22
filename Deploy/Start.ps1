#Requires -Version 7.4
[CmdletBinding()]
param(
    [ValidatePattern('^[a-z][a-z0-9_]{0,19}$')][string]$Instance='local',
    [ValidateRange(1024,65500)][int]$Port=47210,
    [ValidateSet('A','B','C','D')][string[]]$Nodes=@('A'),
    [ValidateRange(1,1024)][int]$Capacity=2,
    [ValidateRange(300,10000000)][int]$UnitBudget=5000,
    [switch]$OnlyLobby,[switch]$OnlyNodes,[switch]$NoBuild,[switch]$Test,[switch]$TestHttps,
    [ValidateRange(0,25000)][int]$TestFirstCreateDelay=0,
    [string]$WebRoot,
    [ValidateRange(1,120)][int]$DisconnectSeconds=120
)
. "$PSScriptRoot/Common.ps1"
if ($OnlyLobby -and $OnlyNodes) { throw 'OnlyLobby 和 OnlyNodes 不可同时指定。' }
if ($Test -and $Instance -eq 'local') { throw '测试请指定独立的 Instance。' }
if (($TestHttps -or $TestFirstCreateDelay -gt 0) -and (-not $Test -or -not $Instance.StartsWith('qa'))) {
    throw '临时证书与模拟创建延迟仅允许在新建 qa 测试实例上运行。'
}
if ($DisconnectSeconds -lt 120 -and -not $Test) { throw '仅隔离测试允许缩短断线时限。' }
$instanceHome=Join-Path $TideLocal $Instance
$guard=Join-Path $instanceHome 'upgrading.json'
if([IO.File]::Exists($guard)){
    $owner=Get-Content -LiteralPath $guard -Raw -Encoding utf8 | ConvertFrom-Json
    if($owner.pid -ne $PID -or $owner.started -ne (Get-Process -Id $PID).StartTime.ToUniversalTime().Ticks){
        throw '此实例正在进行版本切换或恢复，请先核对升级记录。'
    }
}
$pinnedFolder=$null
if([IO.File]::Exists((Join-Path $instanceHome 'active-service.json'))){
    . "$PSScriptRoot/Pinned-Version.ps1"
    $pinnedFolder=Get-TidePinnedFolder $instanceHome ([bool]$Test)
    $expectedSite=Join-Path $pinnedFolder 'AdminWeb/dist'
    if($WebRoot -and [IO.Path]::GetFullPath($WebRoot) -ne $expectedSite){throw '此实例固定使用发行副本中配套的管理站点。'}
    $WebRoot=$expectedSite
    $NoBuild=$true
}
if (-not $OnlyNodes) { & "$PSScriptRoot/Start-Database.ps1" -Instance $Instance }
Set-TideInstance $Instance
if (Test-Path -LiteralPath (Join-Path $RunHome 'RESTORE_REVIEW')) {
    throw '此目录为离线恢复演练库。切换前请核对实例密钥、会话、节点映射及写入者，见 Docs/Deploy.md。'
}
$instanceMode = Join-Path $RunHome 'instance.mode'
$mode = if ($Test) { '1' } else { '0' }
if ([IO.File]::Exists($instanceMode) -and [IO.File]::ReadAllText($instanceMode) -ne $mode) {
    throw '同一实例不能混用本机与隔离测试模式。'
}
[IO.File]::WriteAllText($instanceMode,$mode)
if (-not $WebRoot) { $WebRoot = Join-Path $TideRoot 'AdminWeb/dist' }
$scheme = if ($TestHttps) { 'https' } else { 'http' }
$endpoint = "$scheme`://127.0.0.1:$Port"
$stamp = [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fff')
function Get-TideBinary([string]$Part) {
    if($pinnedFolder){return Join-Path $pinnedFolder "bin/$Part/Tide.$Part.dll"}
    $pathFile = Join-Path $RunHome "$Part.build"
    $project = Join-Path $TideRoot "Server/$Part/Tide.$Part.csproj"
    $packaged = Join-Path $TideRoot "bin/$Part/Tide.$Part.dll"
    if (-not [IO.File]::Exists($project) -and [IO.File]::Exists($packaged)) { return $packaged }
    if (-not $NoBuild) {
        $output = Join-Path $RunHome "published/$Part-$stamp"
        & dotnet publish $project -c Release --nologo -o $output -p:UseAppHost=false | Out-Host
        if ($LASTEXITCODE -ne 0) { throw "$Part 发布失败" }
        [IO.File]::WriteAllText($pathFile,(Join-Path $output "Tide.$Part.dll"))
    }
    if (-not [IO.File]::Exists($pathFile)) { throw "$Part 未构建，请移除 -NoBuild" }
    return [IO.File]::ReadAllText($pathFile)
}
if (-not $OnlyLobby) {
    foreach ($node in $Nodes) { [void](Get-TideSecret (Join-Path $NodeSecrets "$node.secret")) }
}
if (-not $OnlyNodes) {
    $dll = Get-TideBinary 'Lobby'
    $config = @{
        TIDE_DB = $DbConnection; TIDE_TEST = $mode; TIDE_NODE_KEYS = $NodeSecrets
        TIDE_ADMIN_KEY_FILE = Join-Path $RunHome 'admin.secret'
        TIDE_ADMIN_BOOTSTRAP_FILE = Join-Path $RunHome 'admin.secret.bootstrap'
        TIDE_WEB_ROOT = [IO.Path]::GetFullPath($WebRoot)
        TIDE_ADMIN_KEY = $null; TIDE_ADMIN_BOOTSTRAP = $null
    }
    Start-TideProcess 'Lobby' $dll $config $endpoint
    Write-Host "管理入口 $endpoint/admin/，初始化凭据路径 $RunHome/admin.secret.bootstrap"
}
if (-not $OnlyLobby) {
    $dll = Get-TideBinary 'Node'
    foreach ($id in $Nodes) {
        $id = $id.ToUpperInvariant()
        $offset = 1 + [int][char]$id.ToUpperInvariant()[0] - [int][char]'A'
        $url = "$scheme`://127.0.0.1:$($Port + $offset)"
        $config = @{
            TIDE_NODE_ID=$id; TIDE_LOBBY=$endpoint; TIDE_NODE_KEY_FILE=Join-Path $NodeSecrets "$id.secret"
            TIDE_PUBLIC_URL=$url; TIDE_REGION='local'; TIDE_CAPACITY="$Capacity"; TIDE_UNIT_BUDGET="$UnitBudget"
            TIDE_TEST=$mode; TIDE_TEST_REPEAT_RESULT=$mode; TIDE_DISCONNECT_SECONDS="$DisconnectSeconds"
            TIDE_TEST_CREATE_DELAY_MS="$TestFirstCreateDelay"
            TIDE_DB=$null; TIDE_ADMIN_KEY=$null; TIDE_ADMIN_BOOTSTRAP=$null
        }
        Start-TideProcess "Node-$id" $dll $config $url
    }
}

