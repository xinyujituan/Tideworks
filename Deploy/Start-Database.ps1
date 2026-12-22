#Requires -Version 7.4
[CmdletBinding()]
param([ValidatePattern('^[a-z][a-z0-9_]{0,19}$')][string] $Instance='local',[switch]$RequireFresh)
. "$PSScriptRoot/Common.ps1"
if (-not $IsWindows) { throw '此脚本用于 Windows 本机。Linux 部署请按 Docs/Deploy.md 指定已有 PostgreSQL。' }
$mutex = [Threading.Mutex]::new($false, "Local\TidePrivatePostgres$PgPort")
if (-not $mutex.WaitOne([TimeSpan]::FromMinutes(15))) { throw '另一个 PostgreSQL 初始化仍在运行。' }
try {
    Set-TideInstance $Instance
    $ctl = Join-Path $PgBin 'pg_ctl.exe'
    if (-not (Test-Path -LiteralPath $ctl)) {
        $source = 'https://get.enterprisedb.com/postgresql/postgresql-18.7-4-windows-x64-binaries.zip'
        $sha = 'C9BF7CEC5FC3943BD89A3212DB22D23394B1B14FA021432395BD1CBD05E77347'
        $zip = Join-Path $TideLocal 'postgresql.zip'
        if (-not (Test-Path -LiteralPath $zip) -or (Get-FileHash -LiteralPath $zip).Hash -ne $sha) {
            Write-Host '下载 PostgreSQL 18.7 Windows 二进制包，仅存于工作区。'
            & curl.exe -fsSL --retry 3 --max-time 900 --output "$zip.tmp" $source
            if ($LASTEXITCODE -ne 0 -or (Get-FileHash -LiteralPath "$zip.tmp").Hash -ne $sha) {
                throw 'PostgreSQL 下载中断或校验不符。'
            }
            [IO.File]::Move("$zip.tmp",$zip,$true)
        }
        & tar.exe -xf $zip -C $TideLocal pgsql/bin pgsql/share pgsql/lib pgsql/server_license.txt pgsql/commandlinetools_3rd_party_licenses.txt
        if ($LASTEXITCODE -ne 0) { throw '解压 PostgreSQL 失败。' }
    }
    if (-not (Test-Path -LiteralPath (Join-Path $PgData 'PG_VERSION'))) {
        $keyfile = Join-Path $TideLocal 'cluster.secret'
        [void](Get-TideSecret $keyfile)
        & (Join-Path $PgBin 'initdb.exe') -D $PgData -U tide_owner --encoding=UTF8 --locale=C --auth=scram-sha-256 "--pwfile=$keyfile"
        if ($LASTEXITCODE -ne 0) { throw 'initdb 初始化本机私有数据库失败，现有数据保留。' }
        @"
listen_addresses = '127.0.0.1'
port = $PgPort
max_connections = 120
shared_buffers = '96MB'
password_encryption = 'scram-sha-256'
log_statement = 'none'
log_min_error_statement = 'panic'
log_connections = off
log_disconnections = off
log_parameter_max_length = 0
log_parameter_max_length_on_error = 0
"@ | Add-Content -LiteralPath (Join-Path $PgData 'postgresql.conf') -Encoding ascii
    }
    $savedPort = & (Join-Path $PgBin 'postgres.exe') -D $PgData -C port
    if ($LASTEXITCODE -ne 0 -or [int]$savedPort -ne $PgPort) {
        throw '私有 PostgreSQL 端口与初始化配置不一致。请恢复此集群使用的 pg.port 文件后重试。'
    }
    & $ctl -D $PgData status *> $null
    if ($LASTEXITCODE -ne 0) {
        # A caller may pipe script output to a log. Native PowerShell pipes
        # can stay open for the lifetime of the spawned database server.
        # Wait specifically on pg_ctl and keep its children off that pipe.
        $startInfo=[Diagnostics.ProcessStartInfo]::new($ctl)
        $startInfo.UseShellExecute=$false
        $startInfo.CreateNoWindow=$true
        $startInfo.WindowStyle=[Diagnostics.ProcessWindowStyle]::Hidden
        foreach ($argValue in '-D',$PgData,'-w','-t','45','-l',(Join-Path $TideLocal 'cluster.log'),'start') {
            $startInfo.ArgumentList.Add($argValue)
        }
        $controller=[Diagnostics.Process]::Start($startInfo)
        try {
            if (!$controller.WaitForExit(55000)) {
                throw 'pg_ctl 未按时返回。保留数据库进程，请核对私有目录的 cluster.log 与端口。'
            }
            if ($controller.ExitCode -ne 0) { throw "本机 PostgreSQL 未能启动，请核对 127.0.0.1:$PgPort 是否已占用。" }
        } finally { $controller.Dispose() }
    }
    # Database and app role are isolated per instance. Never modify an existing password.
    $dbExists = Invoke-TidePg -AsOwner -Program psql -DbName postgres -Sql "SELECT 1 FROM pg_database WHERE datname='$Database'"
    if ($dbExists -eq '1' -and $RequireFresh) { throw '目标库已经存在，请使用新的实例名。现有数据未更改。' }
    if ($dbExists -ne '1') {
        $roleExists = Invoke-TidePg -AsOwner -Program psql -DbName postgres -Sql "SELECT 1 FROM pg_roles WHERE rolname='$AppRole'"
        if ($roleExists -ne '1') {
            Invoke-TidePg -AsOwner -Program psql -DbName postgres -Quiet -Sql "CREATE ROLE $AppRole LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION PASSWORD '$AppPassword';"
        }
        Invoke-TidePg -AsOwner -Program psql -DbName postgres -Sql "CREATE DATABASE $Database OWNER $AppRole; REVOKE ALL ON DATABASE $Database FROM PUBLIC; GRANT CONNECT ON DATABASE $Database TO $AppRole;"
    }
    $actual = Invoke-TidePg -Program psql -Sql 'SELECT current_database()'
    if ($actual -ne $Database) { throw '数据库校验异常。' }
    Write-Host "PostgreSQL 就绪，127.0.0.1:$PgPort，数据库 $Database"
} finally { $mutex.ReleaseMutex(); $mutex.Dispose() }

