# Host-only synthetic rehearsal. Does not change PostgreSQL client rules, the firewall,
# Vite, or certificate trust on other computers. Passwords are not printed.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('Preflight', 'Provision', 'Start', 'Backup', 'Restore')]
    [string]$Command,

    [ValidateSet('Source', 'Restore', 'Both')]
    [string]$Pair = 'Source'
)

$ErrorActionPreference = 'Stop'
$RepoRoot = Split-Path -Parent $PSScriptRoot
$Backend = Join-Path $RepoRoot 'backend'
$Frontend = Join-Path $RepoRoot 'frontend'
$PgBin = 'C:\Program Files\PostgreSQL\18\bin'
$Psql = Join-Path $PgBin 'psql.exe'
$PgDump = Join-Path $PgBin 'pg_dump.exe'
$PgRestore = Join-Path $PgBin 'pg_restore.exe'
$SecretsId = 'lithograph-beta-rehearsal'
$Port = 5443
$BackupRoot = 'D:\LithographBetaFiles\rehearsal-backup'
$ForbiddenDatabases = @('lithograph_beta_dev', 'lithograph_beta_test')

$Pairs = @{
    Source = @{
        Name = 'Source'
        Database = 'lithograph_beta_rehearsal'
        Directory = 'D:\LithographBetaFiles\rehearsal'
        Username = 'lithograph_beta_rehearsal_owner'
        Secret = 'ConnectionStrings:RehearsalSource'
        Migration = 'RehearsalSource'
    }
    Restore = @{
        Name = 'Restore'
        Database = 'lithograph_beta_rehearsal_restore'
        Directory = 'D:\LithographBetaFiles\rehearsal-restore'
        Username = 'lithograph_beta_rehearsal_restore_owner'
        Secret = 'ConnectionStrings:RehearsalRestore'
        Migration = 'RehearsalRestore'
    }
}

function Write-Status([string]$Message) {
    Write-Output $Message
}

function Assert-Tool([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) {
        throw "Required program is missing: $Path"
    }
}

function Assert-SafeDatabase([string]$Database) {
    if ($ForbiddenDatabases -contains $Database) {
        throw "Refusing to use the protected database '$Database'."
    }
    $allowed = @($Pairs.Source.Database, $Pairs.Restore.Database, 'postgres')
    if ($allowed -notcontains $Database) {
        throw "Refusing to use an unlisted database '$Database'."
    }
}

function Get-SecretFile {
    Join-Path $env:APPDATA "Microsoft\UserSecrets\$SecretsId\secrets.json"
}

function Get-SecretValue([string]$Name) {
    $path = Get-SecretFile
    if (-not (Test-Path -LiteralPath $path)) {
        return $null
    }
    $parsed = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
    $property = $parsed.PSObject.Properties[$Name]
    if ($null -eq $property) {
        return $null
    }
    return [string]$property.Value
}

function Test-SecretPresent([string]$Name) {
    $value = Get-SecretValue $Name
    return -not [string]::IsNullOrWhiteSpace($value)
}

function Save-SecretValue([string]$Name, [string]$Value) {
    $project = Join-Path $Backend 'src\Lithograph.Api'
    $output = Join-Path $env:TEMP ("rehearsal-secret-out-" + [guid]::NewGuid().ToString('N'))
    $errorFile = Join-Path $env:TEMP ("rehearsal-secret-err-" + [guid]::NewGuid().ToString('N'))
    try {
        $process = Start-Process -FilePath 'dotnet' -ArgumentList @(
            'user-secrets', 'set', $Name, $Value, '--id', $SecretsId, '--project', $project
        ) -Wait -PassThru -WindowStyle Hidden -RedirectStandardOutput $output -RedirectStandardError $errorFile
        if ($process.ExitCode -ne 0) {
            throw "The rehearsal user-secrets store could not save '$Name'. The value was not printed."
        }
    }
    finally {
        Remove-Item -LiteralPath $output, $errorFile -Force -ErrorAction SilentlyContinue
    }
}

function New-RolePassword {
    $bytes = New-Object byte[] 24
    [System.Security.Cryptography.RandomNumberGenerator]::Fill($bytes)
    return ([Convert]::ToHexString($bytes)).ToLowerInvariant()
}

function Get-ConnectionString($PairInfo, [string]$Password) {
    return "Host=localhost;Port=5432;Database=$($PairInfo.Database);Username=$($PairInfo.Username);Password=$Password"
}

function Invoke-Psql([string]$Database, [string]$Username, [string]$Sql, [string]$Password) {
    Assert-SafeDatabase $Database
    Assert-Tool $Psql
    $previous = $env:PGPASSWORD
    $file = Join-Path $env:TEMP ("rehearsal-sql-" + [guid]::NewGuid().ToString('N') + '.sql')
    try {
        [System.IO.File]::WriteAllText($file, $Sql, [System.Text.UTF8Encoding]::new($false))
        if (-not [string]::IsNullOrEmpty($Password)) {
            $env:PGPASSWORD = $Password
        }
        elseif ([string]::IsNullOrEmpty($previous)) {
            Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
        }
        $result = Invoke-Native $Psql @('-w', '-h', '127.0.0.1', '-p', '5432', '-U', $Username, '-d', $Database, '-v', 'ON_ERROR_STOP=1', '-f', $file)
        if ($result.Code -ne 0) {
            throw "psql failed for database '$Database' as '$Username'."
        }
    }
    finally {
        if ($null -eq $previous) {
            Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
        }
        else {
            $env:PGPASSWORD = $previous
        }
        Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue
    }
}

function Invoke-PsqlScalar([string]$Database, [string]$Username, [string]$Sql, [string]$Password) {
    Assert-SafeDatabase $Database
    Assert-Tool $Psql
    $previous = $env:PGPASSWORD
    try {
        if (-not [string]::IsNullOrEmpty($Password)) {
            $env:PGPASSWORD = $Password
        }
        elseif ([string]::IsNullOrEmpty($previous)) {
            Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
        }
        $result = Invoke-Native $Psql @('-w', '-h', '127.0.0.1', '-p', '5432', '-U', $Username, '-d', $Database, '-v', 'ON_ERROR_STOP=1', '-tA', '-c', $Sql)
        $text = ($result.Output | Out-String)
        if ($result.Code -ne 0) {
            if ($text -match 'does not exist') {
                return $null
            }
            throw "psql failed for database '$Database' as '$Username'."
        }
        return $text.Trim()
    }
    finally {
        if ($null -eq $previous) {
            Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
        }
        else {
            $env:PGPASSWORD = $previous
        }
    }
}

function Invoke-Native {
    param(
        [Parameter(Mandatory = $true)][string]$File,
        [Parameter(Mandatory = $true)][string[]]$ArgumentList
    )

    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $output = & $File @ArgumentList 2>&1
        return @{ Code = $LASTEXITCODE; Output = @($output) }
    }
    finally {
        $ErrorActionPreference = $previous
    }
}

function Test-Superuser {
    Assert-Tool $Psql
    $previous = $env:PGPASSWORD
    try {
        Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
        $result = Invoke-Native $Psql @('-w', '-h', '127.0.0.1', '-p', '5432', '-U', 'postgres', '-d', 'postgres', '-c', 'SELECT 1')
        return $result.Code -eq 0
    }
    finally {
        if ($null -eq $previous) {
            Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
        }
        else {
            $env:PGPASSWORD = $previous
        }
    }
}

function Test-CanPrompt {
    try {
        return [Environment]::UserInteractive -and -not [Console]::IsInputRedirected
    }
    catch {
        return $false
    }
}

function Get-PostgresPassword {
    if ($script:PostgresPasswordReady) {
        return $script:PostgresPassword
    }
    if (Test-Superuser) {
        $script:PostgresPassword = ''
        $script:PostgresPasswordReady = $true
        return ''
    }
    if (-not (Test-CanPrompt)) {
        throw @"
PostgreSQL superuser access is required before any rehearsal database can be created.
Run this in a terminal on this computer. It asks for the postgres password and does not print it:

powershell -NoProfile -ExecutionPolicy Bypass -File "$PSCommandPath" -Command Provision -Pair Both

That creates only these objects, and only if each one is absent:
role $($Pairs.Source.Username), database $($Pairs.Source.Database), directory $($Pairs.Source.Directory)
role $($Pairs.Restore.Username), database $($Pairs.Restore.Database), directory $($Pairs.Restore.Directory)
user-secrets id $SecretsId

It does not use lithograph_beta_dev_owner, does not change pg_hba.conf, and does not open port 5432.
"@
    }

    $secure = Read-Host 'PostgreSQL superuser password for user postgres' -AsSecureString
    $script:PostgresPassword = [Net.NetworkCredential]::new('', $secure).Password
    $script:PostgresPasswordReady = $true
    try {
        $accepted = Invoke-PsqlScalar 'postgres' 'postgres' 'SELECT 1' $script:PostgresPassword
    }
    catch {
        $script:PostgresPassword = $null
        $script:PostgresPasswordReady = $false
        throw 'The postgres password was not accepted. It was not printed.'
    }
    if ($accepted -ne '1') {
        $script:PostgresPassword = $null
        $script:PostgresPasswordReady = $false
        throw 'The postgres password was not accepted. It was not printed.'
    }
    return $script:PostgresPassword
}

function Test-Reparse([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) {
        return $false
    }
    $item = Get-Item -LiteralPath $Path -Force
    return (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0)
}

function Test-PortListening {
    $listeners = Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue
    return $null -ne $listeners
}

function Get-SelectedPairs {
    if ($Pair -eq 'Both') {
        if ($Command -ne 'Provision' -and $Command -ne 'Preflight') {
            throw '-Pair Both is only valid for Preflight and Provision.'
        }
        return @($Pairs.Source, $Pairs.Restore)
    }
    return @($Pairs[$Pair])
}

function Show-PairPreflight($PairInfo) {
    $directoryExists = Test-Path -LiteralPath $PairInfo.Directory
    $reparse = Test-Reparse $PairInfo.Directory
    $secret = Test-SecretPresent $PairInfo.Secret
    Write-Status ("{0}: directory exists={1}; reparse={2}; secret stored={3}; database name={4}" -f $PairInfo.Name, $directoryExists, $reparse, $secret, $PairInfo.Database)
    if ($reparse) {
        throw "Refusing $($PairInfo.Directory) because it is a junction or another reparse point."
    }
}

function Assert-ProvisionIsEmpty($PairInfo, [string]$SuperPassword) {
    Show-PairPreflight $PairInfo
    if (Test-Path -LiteralPath $PairInfo.Directory) {
        throw "Refusing to provision $($PairInfo.Name) because $($PairInfo.Directory) already exists."
    }
    $role = Invoke-PsqlScalar 'postgres' 'postgres' "SELECT 1 FROM pg_roles WHERE rolname = '$($PairInfo.Username)'" $SuperPassword
    if ($role -eq '1') {
        throw "Refusing to provision $($PairInfo.Name) because role $($PairInfo.Username) already exists."
    }
    $database = Invoke-PsqlScalar 'postgres' 'postgres' "SELECT 1 FROM pg_database WHERE datname = '$($PairInfo.Database)'" $SuperPassword
    if ($database -eq '1') {
        throw "Refusing to provision $($PairInfo.Name) because database $($PairInfo.Database) already exists."
    }
}

function New-RehearsalPair($PairInfo, [string]$SuperPassword, [bool]$Migrate) {
    Assert-ProvisionIsEmpty $PairInfo $SuperPassword
    $parent = Split-Path -Parent $PairInfo.Directory
    if (Test-Reparse $parent) {
        throw "Refusing to create $($PairInfo.Directory) because its parent is a junction or another reparse point."
    }
    $password = New-RolePassword
    $escaped = $password.Replace("'", "''")
    $sql = @"
CREATE ROLE $($PairInfo.Username) LOGIN PASSWORD '$escaped';
CREATE DATABASE $($PairInfo.Database) OWNER $($PairInfo.Username);
REVOKE CONNECT ON DATABASE $($PairInfo.Database) FROM PUBLIC;
GRANT CONNECT ON DATABASE $($PairInfo.Database) TO $($PairInfo.Username);
"@
    Invoke-Psql 'postgres' 'postgres' $sql $SuperPassword
    New-Item -ItemType Directory -Path $PairInfo.Directory | Out-Null
    if (Test-Reparse $PairInfo.Directory) {
        throw "Created $($PairInfo.Directory) but it is a reparse point. It was not populated."
    }
    Save-SecretValue $PairInfo.Secret (Get-ConnectionString $PairInfo $password)
    if ($Migrate) {
        Invoke-Migration $PairInfo.Migration
    }
    Write-Status "Provisioned $($PairInfo.Name). The login password is in user-secrets id $SecretsId and was not printed."
}

function Invoke-Migration([string]$Target) {
    Push-Location $Backend
    $previous = $env:LITHOGRAPH_MIGRATION_TARGET
    try {
        $env:LITHOGRAPH_MIGRATION_TARGET = $Target
        & dotnet tool restore
        if ($LASTEXITCODE -ne 0) {
            throw 'dotnet tool restore failed.'
        }
        & dotnet ef database update --project src/Lithograph.Infrastructure --startup-project src/Lithograph.Api
        if ($LASTEXITCODE -ne 0) {
            throw "Migration failed for $Target. The development database was not the target."
        }
    }
    finally {
        if ($null -eq $previous) {
            Remove-Item Env:LITHOGRAPH_MIGRATION_TARGET -ErrorAction SilentlyContinue
        }
        else {
            $env:LITHOGRAPH_MIGRATION_TARGET = $previous
        }
        Pop-Location
    }
}

function Get-PairPassword($PairInfo) {
    $connection = Get-SecretValue $PairInfo.Secret
    if ([string]::IsNullOrWhiteSpace($connection)) {
        throw "The secret $($PairInfo.Secret) is not stored. Provision $($PairInfo.Name) first."
    }
    $builder = New-Object System.Data.Common.DbConnectionStringBuilder
    $builder.ConnectionString = $connection
    if ([string]$builder['Database'] -ne $PairInfo.Database) {
        throw "The stored connection for $($PairInfo.Name) does not name $($PairInfo.Database)."
    }
    return [string]$builder['Password']
}

function Assert-StartReady($PairInfo) {
    Show-PairPreflight $PairInfo
    if (-not (Test-Path -LiteralPath $PairInfo.Directory)) {
        throw "Missing $($PairInfo.Directory). Provision $($PairInfo.Name) first."
    }
    if (-not (Test-SecretPresent $PairInfo.Secret)) {
        throw "Missing secret $($PairInfo.Secret)."
    }
    $password = Get-PairPassword $PairInfo
    $marker = Invoke-PsqlScalar $PairInfo.Database $PairInfo.Username 'SELECT current_database()' $password
    if ($marker -ne $PairInfo.Database) {
        throw "Could not open $($PairInfo.Database) with its dedicated login."
    }
    if (Test-PortListening) {
        throw "Port $Port is already in use. Refusing to start a second host."
    }
}

function Start-RehearsalHost($PairInfo) {
    Assert-StartReady $PairInfo
    Push-Location $Frontend
    try {
        & npm.cmd run build
        if ($LASTEXITCODE -ne 0) {
            throw 'The frontend build failed.'
        }
    }
    finally {
        Pop-Location
    }
    Push-Location $Backend
    try {
        & dotnet build src/Lithograph.Api --nologo
        if ($LASTEXITCODE -ne 0) {
            throw 'The API build failed.'
        }
        $env:ASPNETCORE_ENVIRONMENT = 'Rehearsal'
        $env:Rehearsal__Pair = $PairInfo.Name
        $env:Files__StoragePath = $PairInfo.Directory
        Remove-Item Env:ASPNETCORE_URLS -ErrorAction SilentlyContinue
        Remove-Item Env:ASPNETCORE_HTTPS_PORTS -ErrorAction SilentlyContinue
        Write-Status "Starting $($PairInfo.Name) at https://localhost:$Port/ (loopback only)."
        & dotnet run --project src/Lithograph.Api --no-launch-profile --no-build
        if ($LASTEXITCODE -ne 0) {
            throw 'The rehearsal host exited with a failure.'
        }
    }
    finally {
        Remove-Item Env:ASPNETCORE_ENVIRONMENT -ErrorAction SilentlyContinue
        Remove-Item Env:Rehearsal__Pair -ErrorAction SilentlyContinue
        Remove-Item Env:Files__StoragePath -ErrorAction SilentlyContinue
        Pop-Location
    }
}

function Get-FileHashes([string]$Root) {
    if (-not (Test-Path -LiteralPath $Root)) {
        return @()
    }
    return @(Get-ChildItem -LiteralPath $Root -Recurse -File | ForEach-Object {
        $hash = Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256
        [PSCustomObject]@{
            Relative = $_.FullName.Substring($Root.Length).TrimStart('\')
            Hash = $hash.Hash
        }
    })
}

function Copy-RehearsalFiles([string]$From, [string]$To) {
    if (Test-Reparse $From) {
        throw "Refusing to copy '$From' because it is a reparse point."
    }
    New-Item -ItemType Directory -Path $To -Force | Out-Null
    $children = @(Get-ChildItem -LiteralPath $From -Force)
    foreach ($child in $children) {
        Copy-Item -LiteralPath $child.FullName -Destination $To -Recurse -Force
    }
}

function Invoke-PgTool([string]$Tool, [string[]]$ArgumentList, [string]$Password) {
    $previous = $env:PGPASSWORD
    try {
        $env:PGPASSWORD = $Password
        $result = Invoke-Native $Tool (@('-w', '-h', '127.0.0.1', '-p', '5432') + $ArgumentList)
        if ($result.Code -ne 0) {
            throw "$([IO.Path]::GetFileName($Tool)) failed."
        }
    }
    finally {
        if ($null -eq $previous) {
            Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
        }
        else {
            $env:PGPASSWORD = $previous
        }
    }
}

function Backup-Source {
    Assert-Tool $PgDump
    if (Test-PortListening) {
        throw "Port $Port is listening. Stop the rehearsal host before taking the backup."
    }
    if (Test-Path -LiteralPath $BackupRoot) {
        throw "Refusing to overwrite the existing backup at $BackupRoot."
    }
    $source = $Pairs.Source
    if (Test-Reparse $source.Directory) {
        throw "Refusing to back up $($source.Directory) because it is a reparse point."
    }
    $password = Get-PairPassword $source
    $orders = Invoke-PsqlScalar $source.Database $source.Username 'SELECT COUNT(*) FROM work.orders' $password
    New-Item -ItemType Directory -Path $BackupRoot | Out-Null
    $dump = Join-Path $BackupRoot 'source.dump'
    Invoke-PgTool $PgDump @('-U', $source.Username, '-d', $source.Database, '-F', 'c', '-f', $dump) $password
    Copy-RehearsalFiles $source.Directory (Join-Path $BackupRoot 'files')
    Write-Status "Backup written to $BackupRoot. Source orders: $orders. Source files were copied beside the dump."
}

function Restore-BesideSource {
    Assert-Tool $PgRestore
    if (Test-PortListening) {
        throw "Port $Port is listening. Stop the rehearsal host before restoring."
    }
    $dump = Join-Path $BackupRoot 'source.dump'
    $files = Join-Path $BackupRoot 'files'
    if (-not (Test-Path -LiteralPath $dump) -or -not (Test-Path -LiteralPath $files)) {
        throw "The backup at $BackupRoot is incomplete. Take the backup first."
    }
    $restore = $Pairs.Restore
    $source = $Pairs.Source
    if (-not (Test-Path -LiteralPath $restore.Directory)) {
        throw "Missing $($restore.Directory). Provision the restore pair first."
    }
    $existing = @(Get-ChildItem -LiteralPath $restore.Directory -Force -ErrorAction SilentlyContinue)
    if ($existing.Count -gt 0) {
        throw "Refusing to copy files into $($restore.Directory) because it is not empty."
    }
    $password = Get-PairPassword $restore
    $orders = Invoke-PsqlScalar $restore.Database $restore.Username 'SELECT COUNT(*) FROM work.orders' $password
    if ($null -ne $orders -and $orders -ne '0') {
        throw "Refusing to restore because $($restore.Database) already has $orders orders."
    }
    $stored = Invoke-PsqlScalar $restore.Database $restore.Username 'SELECT COUNT(*) FROM files.stored_files' $password
    if ($null -ne $stored -and $stored -ne '0') {
        throw "Refusing to restore because $($restore.Database) already has stored files."
    }
    $sourcePassword = Get-PairPassword $source
    $sourceOrdersBefore = Invoke-PsqlScalar $source.Database $source.Username 'SELECT COUNT(*) FROM work.orders' $sourcePassword
    $sourceHashesBefore = Get-FileHashes $source.Directory
    Invoke-PgTool $PgRestore @('-U', $restore.Username, '-d', $restore.Database, '--no-owner', '--no-acl', $dump) $password
    Copy-RehearsalFiles $files $restore.Directory
    $sourceOrdersAfter = Invoke-PsqlScalar $source.Database $source.Username 'SELECT COUNT(*) FROM work.orders' $sourcePassword
    $sourceHashesAfter = Get-FileHashes $source.Directory
    $restoreOrders = Invoke-PsqlScalar $restore.Database $restore.Username 'SELECT COUNT(*) FROM work.orders' $password
    if ($sourceOrdersBefore -ne $sourceOrdersAfter) {
        throw "Source order count changed during restore ($sourceOrdersBefore to $sourceOrdersAfter)."
    }
    $beforeText = ($sourceHashesBefore | Sort-Object Relative | ForEach-Object { "$($_.Relative)=$($_.Hash)" }) -join "`n"
    $afterText = ($sourceHashesAfter | Sort-Object Relative | ForEach-Object { "$($_.Relative)=$($_.Hash)" }) -join "`n"
    if ($beforeText -ne $afterText) {
        throw 'Source file hashes changed during restore.'
    }
    $restoreHashes = Get-FileHashes $restore.Directory
    $restoreText = ($restoreHashes | Sort-Object Relative | ForEach-Object { "$($_.Relative)=$($_.Hash)" }) -join "`n"
    if ($restoreText -ne $afterText) {
        throw 'Restored file hashes do not match the source file hashes.'
    }
    Write-Status "Restore finished beside the source. Orders in source: $sourceOrdersAfter. Orders in restore: $restoreOrders."
    Write-Status 'Source file hashes were unchanged and match the restore directory.'
    foreach ($row in ($restoreHashes | Sort-Object Relative)) {
        Write-Status ("SHA256 {0} {1}" -f $row.Relative, $row.Hash)
    }
}

Assert-Tool $Psql
switch ($Command) {
    'Preflight' {
        Write-Status "Port ${Port} listening: $(Test-PortListening)"
        foreach ($item in (Get-SelectedPairs)) {
            Show-PairPreflight $item
        }
        if (Test-Superuser) {
            Write-Status 'PostgreSQL superuser postgres can connect on 127.0.0.1 without a prompt.'
        }
        else {
            Write-Status 'PostgreSQL superuser postgres cannot connect without a password prompt.'
        }
    }
    'Provision' {
        $super = Get-PostgresPassword
        foreach ($item in (Get-SelectedPairs)) {
            $migrate = $item.Name -eq 'Source'
            New-RehearsalPair $item $super $migrate
        }
    }
    'Start' {
        if ($Pair -eq 'Both') {
            throw 'Start one pair at a time.'
        }
        Start-RehearsalHost $Pairs[$Pair]
    }
    'Backup' {
        Backup-Source
    }
    'Restore' {
        Restore-BesideSource
    }
}
