#Requires -Version 7.4
[CmdletBinding()]
param(
    [ValidatePattern('^[a-z][a-z0-9_]{0,19}$')][string]$Instance='local',
    [ValidateSet('A','B','C','D')][string[]]$Nodes=@('A','B','C','D'),
    [switch]$OnlyNodes,[switch]$OnlyLobby,[switch]$CrashTest,[switch]$StopDatabase
)
. "$PSScriptRoot/Common.ps1"
if ($OnlyNodes -and $OnlyLobby) { throw 'OnlyLobby 和 OnlyNodes 不能同时指定。' }
if (-not (Test-Path -LiteralPath (Join-Path $TideLocal $Instance))) { throw '实例不存在。' }
Set-TideInstance $Instance
$targets = @()
if (-not $OnlyLobby) { foreach ($id in $Nodes) { $targets += "Node-$id" } }
if (-not $OnlyNodes) { $targets += 'Lobby' }
$records = @()
foreach ($tag in $targets) {
    $file = Join-Path $RunHome "$tag.pid"
    if (-not (Test-Path -LiteralPath $file)) { continue }
    $record = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
    $process = Get-Process -Id $record.Id -ErrorAction SilentlyContinue
    if (-not $process) { continue }
    if ($process.StartTime.ToUniversalTime().Ticks -ne $record.StartTicks -or $process.ProcessName -ne 'dotnet') {
        Write-Host "$tag 的旧 PID 已被复用，跳过。"
        continue
    }
    $fullDll = [IO.Path]::GetFullPath($record.Dll)
    $packaged = $fullDll.StartsWith((Join-Path $TideRoot 'bin')+'\',[StringComparison]::OrdinalIgnoreCase)
    if ((-not $fullDll.StartsWith($RunHome+'\',[StringComparison]::OrdinalIgnoreCase) -and -not $packaged) -or
        [IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($record.StopFile)) -ne $RunHome) { throw '实例元数据不合法。' }
    if ($CrashTest) {
        if ($Instance -eq 'local' -or -not $record.Test) { throw '模拟突然离线仅供隔离测试。' }
    } elseif ($tag.StartsWith('Node-')) {
        # A lobby result may already be committed while the node is waiting
        # for its next heartbeat to retire the final settlement receipt.
        $limit = [DateTime]::UtcNow.AddSeconds(3)
        do {
            $health = Get-TideHealth $record.Url
            if ($health.active -eq 0) { break }
            Start-Sleep -Milliseconds 300
        } while ([DateTime]::UtcNow -lt $limit)
        if ($health.active -gt 0) { throw "$tag 仍有 $($health.active) 个对局，请先在后台停接并等待结束。" }
    }
    $records += [pscustomobject]@{ Process=$process; Record=$record; Tag=$tag }
}
foreach ($item in $records) {
    if ($CrashTest) { Stop-Process -InputObject $item.Process -ErrorAction Stop }
    else { [IO.File]::WriteAllText($item.Record.StopFile,'stop') }
    if (-not $item.Process.WaitForExit(18000)) { throw "$($item.Tag) 尚未退出，请检查日志。" }
    Write-Host "$($item.Tag) 已停止。"
}
if ($StopDatabase) {
    $connections=Invoke-TidePg -AsOwner -Program psql -DbName postgres -Sql "SELECT count(*) FROM pg_stat_activity WHERE pid<>pg_backend_pid() AND backend_type='client backend'"
    if ([int]$connections -gt 0) { throw '私有 PostgreSQL 仍有其他实例使用，已保留运行。' }
    & (Join-Path $PgBin 'pg_ctl.exe') -D $PgData -w -t 45 -m smart stop
    if ($LASTEXITCODE -ne 0) { throw '数据库未正常停止，请检查是否仍有连接。' }
}

