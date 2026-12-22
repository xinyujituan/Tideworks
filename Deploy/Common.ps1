#Requires -Version 7.4
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$script:TideRoot = Split-Path $PSScriptRoot -Parent
$script:TideLocal = Join-Path $PSScriptRoot '.local'
$script:PgHome = Join-Path $TideLocal 'pgsql'
$script:PgBin = Join-Path $PgHome 'bin'
$script:PgData = Join-Path $TideLocal 'cluster'
$script:PgPort = 55468
$portFile = Join-Path $TideLocal 'pg.port'
if ([IO.File]::Exists($portFile)) {
    $configuredPort = [IO.File]::ReadAllText($portFile).Trim()
    if ($configuredPort -notmatch '^[0-9]{4,5}$' -or [int]$configuredPort -lt 1024 -or [int]$configuredPort -gt 65535) {
        throw 'pg.port 中须为 1024 至 65535 之间的端口号。'
    }
    $script:PgPort = [int]$configuredPort
}

function New-TidePrivateDirectory([string] $Path) {
    [void] [IO.Directory]::CreateDirectory($Path)
    if ($IsWindows) {
        $dir = [IO.DirectoryInfo]::new($Path)
        $acl = [IO.FileSystemAclExtensions]::GetAccessControl($dir, [Security.AccessControl.AccessControlSections]::Access)
        $ids = @([Security.Principal.WindowsIdentity]::GetCurrent().User, [Security.Principal.SecurityIdentifier]::new('S-1-5-18'))
        $explicit = $acl.GetAccessRules($true,$false,[Security.Principal.SecurityIdentifier])
        # Reapplying the same inheritable ACL on each service restart can walk an
        # entire live database cluster and contend with checkpoint I/O.
        $safe = $acl.AreAccessRulesProtected -and $explicit.Count -eq 2
        foreach ($id in $ids) {
            $matching = @($explicit | Where-Object { $_.IdentityReference -eq $id -and
                $_.AccessControlType -eq 'Allow' -and $_.FileSystemRights -eq 'FullControl' -and
                $_.InheritanceFlags -eq 'ContainerInherit,ObjectInherit' })
            if ($matching.Count -ne 1) { $safe = $false }
        }
        if (-not $safe) {
            $acl.SetAccessRuleProtection($true, $false)
            foreach ($rule in $explicit) { $acl.RemoveAccessRuleSpecific($rule) }
            foreach ($id in $ids) {
                $acl.SetAccessRule([Security.AccessControl.FileSystemAccessRule]::new(
                    $id,'FullControl','ContainerInherit,ObjectInherit','None','Allow'))
            }
            [IO.FileSystemAclExtensions]::SetAccessControl($dir,$acl)
        }
    } else {
        [IO.File]::SetUnixFileMode($Path, [IO.UnixFileMode]::UserRead -bor [IO.UnixFileMode]::UserWrite -bor [IO.UnixFileMode]::UserExecute)
    }
    return $Path
}

function Get-TideSecret([string]$Path) {
    if (-not [IO.File]::Exists($Path)) {
        $key = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
        try {
            $file = [IO.File]::Open($Path,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
            try { $file.Write([Text.Encoding]::ASCII.GetBytes($key)) }
            finally { $file.Dispose() }
        } catch [IO.IOException] {
            if (-not [IO.File]::Exists($Path)) { throw }
        }
    }
    $value = [IO.File]::ReadAllText($Path).Trim()
    if ([Convert]::FromBase64String($value).Length -ne 32) { throw "本机配置文件损坏，拒绝覆盖 $Path" }
    return $value
}

function Set-TideInstance([ValidatePattern('^[a-z][a-z0-9_]{0,19}$')][string] $Instance) {
    $script:Instance = $Instance
    $script:Database = "tide_$Instance"
    $script:AppRole = "tide_${Instance}_app"
    $script:RunHome = New-TidePrivateDirectory (Join-Path $TideLocal $Instance)
    $script:NodeSecrets = New-TidePrivateDirectory (Join-Path $RunHome 'keys')
    $script:AppPassword = Get-TideSecret (Join-Path $RunHome 'database.secret')
    $script:DbConnection = "Host=127.0.0.1;Port=$PgPort;Database=$Database;Username=$AppRole;Password=$AppPassword;SSL Mode=Disable;Maximum Pool Size=32;Connection Idle Lifetime=60;Timeout=4;Command Timeout=8;Application Name=TideLocal"
}

function Invoke-TidePg(
    [Parameter(Mandatory)][string]$Program, [string[]]$Arguments, [string]$Sql,
    [switch]$AsOwner, [string]$DbName, [switch]$Quiet) {
    if (-not $DbName) { $DbName = $Database }
    $user = if ($AsOwner) { 'tide_owner' } else { $AppRole }
    $old = $env:PGPASSWORD
    $oldEncoding = $env:PGCLIENTENCODING
    try {
        $env:PGPASSWORD = if ($AsOwner) { Get-TideSecret (Join-Path $TideLocal 'cluster.secret') } else { $AppPassword }
        $env:PGCLIENTENCODING = 'UTF8'
        $path = Join-Path $PgBin "$Program.exe"
        $params = @('-w','-h','127.0.0.1','-p',"$PgPort",'-U',$user,'-d',$DbName) + $Arguments
        if ($Program -eq 'psql') {
            $output = $Sql | & $path @params '-X' '-v' 'ON_ERROR_STOP=1' '-A' '-t' '-q' 2>&1
        } else { $output = & $path @params 2>&1 }
        if ($LASTEXITCODE -ne 0) {
            if ($Quiet) { throw "$Program 初始化失败，检查日志文件权限和端口。" }
            throw "$Program 返回 $LASTEXITCODE，详情 $output"
        }
        if (-not $Quiet) { $output }
    } finally { $env:PGPASSWORD = $old; $env:PGCLIENTENCODING = $oldEncoding }
}

function Get-TideHealth([string]$Url) {
    if (-not $Url.StartsWith('https://',[StringComparison]::OrdinalIgnoreCase)) {
        return Invoke-RestMethod -Uri "$Url/health" -TimeoutSec 3 -MaximumRetryCount 0 -SkipHttpErrorCheck
    }
    if (-not ([Uri]$Url).IsLoopback -or -not $Instance.StartsWith('qa')) { throw '仅支持隔离回环测试证书。' }
    $bytes=[IO.File]::ReadAllBytes((Join-Path $RunHome 'test-root.cer'))
    $root=[Security.Cryptography.X509Certificates.X509Certificate2]::new($bytes)
    $policy=[Security.Cryptography.X509Certificates.X509ChainPolicy]::new()
    $policy.TrustMode='CustomRootTrust'
    $policy.RevocationMode='NoCheck'
    $policy.DisableCertificateDownloads=$true
    [void]$policy.CustomTrustStore.Add($root)
    $handler=[Net.Http.SocketsHttpHandler]::new()
    $handler.SslOptions.CertificateChainPolicy=$policy
    $handler.AllowAutoRedirect=$false
    $handler.UseProxy=$false
    $client=[Net.Http.HttpClient]::new($handler)
    $client.Timeout=[TimeSpan]::FromSeconds(3)
    try {
        $res=$client.GetAsync("$Url/health").GetAwaiter().GetResult()
        try { return $res.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json }
        finally { $res.Dispose() }
    } finally { $client.Dispose(); $root.Dispose() }
}

function Test-TideHealth([string]$Url) {
    try {
        $result = Get-TideHealth $Url
        return $result.ok -eq $true
    } catch { return $false }
}

function Start-TideProcess(
    [string]$Tag, [string]$Dll, [hashtable]$Environment, [string]$Url, [int]$Seconds=40) {
    $pidFile = Join-Path $RunHome "$Tag.pid"
    if (Test-Path -LiteralPath $pidFile) {
        $record = Get-Content -LiteralPath $pidFile -Raw | ConvertFrom-Json
        $p = Get-Process -Id $record.Id -ErrorAction SilentlyContinue
        if ($p -and $p.StartTime.ToUniversalTime().Ticks -eq $record.StartTicks) {
            if ($Url -eq $record.Url -and (Test-TideHealth $Url)) {
                Write-Host "$Tag 已在运行，$Url"
                return
            }
            throw "$Tag 已在 $($record.Url) 运行但本次地址或健康状态不匹配，请先检查现有服务。"
        }
    }
    if (Test-TideHealth $Url) { throw "$Url 正被其他实例使用，请指定其他端口。" }
    $out = Join-Path $RunHome "$Tag.log"
    $err = Join-Path $RunHome "$Tag.err.log"
    foreach ($log in $out,$err) {
        if (Test-Path -LiteralPath $log) {
            Move-Item -LiteralPath $log -Destination "$log.$([DateTime]::UtcNow.Ticks)"
        }
    }
    $stopFile = Join-Path $RunHome "$Tag-$([Guid]::NewGuid().ToString('N')).stop"
    $Environment['TIDE_STOP_FILE'] = $stopFile
    $Environment['DOTNET_ENVIRONMENT'] = 'Production'
    $Environment['ASPNETCORE_ENVIRONMENT'] = 'Production'
    $Environment['ASPNETCORE_URLS'] = $Url
    $Environment['TIDE_URL'] = $Url
    $Environment['TIDE_LOCAL'] = '1'
    if ($Url.StartsWith('https://',[StringComparison]::OrdinalIgnoreCase)) {
        if ($Environment['TIDE_TEST'] -ne '1' -or -not $Instance.StartsWith('qa')) { throw '临时证书仅限隔离测试。' }
        $Environment['TIDE_TEST_CA_FILE']=Join-Path $RunHome 'test-root.cer'
        if ($Environment['ASPNETCORE_Kestrel__Certificates__Default__KeyPath']) {
            if ($Environment['ASPNETCORE_Kestrel__Certificates__Default__Path'] -ne (Join-Path $RunHome 'loopback.crt') -or
                $Environment['ASPNETCORE_Kestrel__Certificates__Default__KeyPath'] -ne (Join-Path $RunHome 'loopback.key')) {
                throw '隔离验证只能使用本轮临时 PEM。'
            }
            $Environment['ASPNETCORE_Kestrel__Certificates__Default__Password']=$null
        } else {
            $Environment['ASPNETCORE_Kestrel__Certificates__Default__Path']=Join-Path $RunHome 'test-server.pfx'
            $Environment['ASPNETCORE_Kestrel__Certificates__Default__Password']=Get-TideSecret (Join-Path $RunHome 'test-server.secret')
        }
    } else { $Environment['TIDE_TEST_CA_FILE']=$null }
    $proc = Start-Process -FilePath (Get-Command dotnet.exe).Source -ArgumentList ('"' + $Dll + '"') -WorkingDirectory $RunHome -WindowStyle Hidden -Environment $Environment -RedirectStandardOutput $out -RedirectStandardError $err -PassThru
    [ordered]@{Id=$proc.Id;StartTicks=$proc.StartTime.ToUniversalTime().Ticks;Url=$Url;Dll=$Dll;StopFile=$stopFile;Test=($Environment['TIDE_TEST'] -eq '1')} | ConvertTo-Json | Set-Content -LiteralPath $pidFile -Encoding utf8
    $limit = [DateTime]::UtcNow.AddSeconds($Seconds)
    do {
        if ($proc.HasExited) { throw "$Tag 提前退出 $($proc.ExitCode)，请查看 $err 和 $out" }
        if (Test-TideHealth $Url) { Write-Host "$Tag 可用，$Url"; return }
        Start-Sleep -Milliseconds 250
    } while ([DateTime]::UtcNow -lt $limit)
    throw "$Tag 启动超过 $Seconds 秒，请查看 $err 和 $out"
}

[void](New-TidePrivateDirectory $TideLocal)

