# Host-only synthetic rehearsal. Does not change PostgreSQL client rules, the firewall,
# Vite, or certificate trust on other computers. Passwords are not printed.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('Preflight', 'Provision', 'Start', 'Backup', 'Restore', 'Migrate', 'Check')]
    [string]$Command,

    [ValidateSet('Source', 'Restore', 'Both')]
    [string]$Pair = 'Source'
)

$ErrorActionPreference = 'Stop'
$RepoRoot = Split-Path -Parent $PSScriptRoot
$Backend = Join-Path $RepoRoot 'backend'
$Frontend = Join-Path $RepoRoot 'frontend'
$ApiProject = Join-Path $Backend 'src\Lithograph.Api\Lithograph.Api.csproj'
$PgBin = 'C:\Program Files\PostgreSQL\18\bin'
$Psql = Join-Path $PgBin 'psql.exe'
$PgDump = Join-Path $PgBin 'pg_dump.exe'
$PgRestore = Join-Path $PgBin 'pg_restore.exe'
$SecretsId = 'lithograph-beta-rehearsal'
$Port = 5443
$BackupRoot = 'D:\LithographBetaFiles\rehearsal-backup'
$OrderCountFile = Join-Path $BackupRoot 'orders.count'
$StoreRoot = 'D:\LithographBetaFiles'
$DevelopmentDirectory = 'D:\LithographBetaFiles\dev'
$ProtectedInstallation = 'D:\Lithograph ERP'
$ForbiddenDatabases = @('lithograph_beta_dev', 'lithograph_beta_test')
$UserObjectCountSql = @'
SELECT (
    (SELECT COUNT(*)
     FROM pg_class AS c
     JOIN pg_namespace AS n ON n.oid = c.relnamespace
     WHERE c.relkind IN ('r', 'p', 'v', 'm', 'S', 'f')
       AND n.nspname NOT IN ('pg_catalog', 'information_schema')
       AND n.nspname NOT LIKE 'pg_toast%'
       AND n.nspname NOT LIKE 'pg_temp%')
  + (SELECT COUNT(*)
     FROM pg_proc AS p
     JOIN pg_namespace AS n ON n.oid = p.pronamespace
     WHERE n.nspname NOT IN ('pg_catalog', 'information_schema')
       AND n.nspname NOT LIKE 'pg_toast%'
       AND n.nspname NOT LIKE 'pg_temp%')
  + (SELECT COUNT(*)
     FROM pg_namespace AS n
     WHERE n.nspname NOT IN ('pg_catalog', 'information_schema', 'public')
       AND n.nspname NOT LIKE 'pg_toast%'
       AND n.nspname NOT LIKE 'pg_temp%')
  + (SELECT COUNT(*)
     FROM pg_extension AS e
     WHERE e.extname <> 'plpgsql')
)::text
'@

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

$RehearsalFinalPathSource = @'
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

public static class RehearsalFinalPath
{
    public static string Resolve(string path)
    {
        string full = Path.GetFullPath(path);
        string existing = full;
        List<string> missing = new List<string>();
        while (!Directory.Exists(existing) && !File.Exists(existing))
        {
            string parent = Path.GetDirectoryName(existing);
            if (string.IsNullOrEmpty(parent) || string.Equals(parent, existing, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            missing.Insert(0, Path.GetFileName(existing));
            existing = parent;
        }

        string finalExisting = FinalOfExisting(existing);
        if (finalExisting == null)
        {
            return null;
        }

        string combined = finalExisting;
        foreach (string segment in missing)
        {
            combined = Path.Combine(combined, segment);
        }

        return Path.GetFullPath(combined);
    }

    private static string FinalOfExisting(string existing)
    {
        IntPtr handle = CreateFile(existing, 0x80, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);
        if (handle == IntPtr.Zero || handle == new IntPtr(-1))
        {
            return null;
        }

        try
        {
            StringBuilder buffer = new StringBuilder(4096);
            int length = GetFinalPathNameByHandle(handle, buffer, buffer.Capacity, 0);
            if (length <= 0)
            {
                return null;
            }

            string value = buffer.ToString(0, Math.Min(length, buffer.Length));
            const string prefix = "\\\\?\\";
            const string unc = "\\\\?\\UNC\\";
            if (value.StartsWith(unc, StringComparison.OrdinalIgnoreCase))
            {
                value = "\\\\" + value.Substring(unc.Length);
            }
            else if (value.StartsWith(prefix, StringComparison.Ordinal))
            {
                value = value.Substring(prefix.Length);
            }

            return value;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateFile(
        string fileName,
        uint desiredAccess,
        uint shareMode,
        IntPtr securityAttributes,
        uint creationDisposition,
        uint flagsAndAttributes,
        IntPtr templateFile);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetFinalPathNameByHandle(
        IntPtr handle,
        StringBuilder buffer,
        int length,
        int flags);
}
'@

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

function Hide-SecretText([string]$Text) {
    if ([string]::IsNullOrEmpty($Text)) {
        return 'The step failed.'
    }
    if ($Text -match 'Password=' -or $Text -match 'PGPASSWORD') {
        return 'The failure details were withheld because they contained a secret.'
    }
    return $Text
}

function Get-SecretsPath([string]$Id) {
    $folder = Join-Path $env:APPDATA "Microsoft\UserSecrets\$Id"
    Join-Path $folder 'secrets.json'
}

function Read-SecretMap([string]$Id) {
    $path = Get-SecretsPath $Id
    $map = @{}
    if (-not (Test-Path -LiteralPath $path)) {
        return $map
    }
    $parsed = Get-Content -LiteralPath $path -Raw -Encoding UTF8 | ConvertFrom-Json
    foreach ($property in $parsed.PSObject.Properties) {
        $map[$property.Name] = [string]$property.Value
    }
    return $map
}

function Get-SecretValue([string]$Name, [string]$Id = $SecretsId) {
    $map = Read-SecretMap $Id
    if (-not $map.ContainsKey($Name)) {
        return $null
    }
    $value = [string]$map[$Name]
    if ([string]::IsNullOrWhiteSpace($value)) {
        return $null
    }
    return $value
}

function Test-SecretPresent([string]$Name) {
    return -not [string]::IsNullOrWhiteSpace((Get-SecretValue $Name))
}

function Save-UserSecret([string]$Id, [string]$Name, [string]$Value) {
    if ([string]::IsNullOrWhiteSpace($Id) -or [string]::IsNullOrWhiteSpace($Name)) {
        throw 'The user-secrets id and name are required. The value was not printed.'
    }
    $map = Read-SecretMap $Id
    $map[$Name] = $Value
    $json = $map | ConvertTo-Json -Compress -Depth 3
    $temp = Join-Path $env:TEMP ("rehearsal-secret-" + [guid]::NewGuid().ToString('N') + '.json')
    $argument = '/c dotnet user-secrets set --id "{0}" --project "{1}" < "{2}"' -f $Id, $ApiProject, $temp
    if ($argument.Contains($Value)) {
        throw "Refusing to pass the value of '$Name' on a child process command line."
    }
    try {
        [System.IO.File]::WriteAllText($temp, $json, [System.Text.UTF8Encoding]::new($false))
        $psi = New-Object System.Diagnostics.ProcessStartInfo
        $psi.FileName = 'cmd.exe'
        $psi.Arguments = $argument
        $psi.UseShellExecute = $false
        $psi.RedirectStandardOutput = $true
        $psi.RedirectStandardError = $true
        $psi.CreateNoWindow = $true
        $process = [System.Diagnostics.Process]::Start($psi)
        $stdout = $process.StandardOutput.ReadToEnd()
        $stderr = $process.StandardError.ReadToEnd()
        $process.WaitForExit()
        if ($process.ExitCode -ne 0 -or $stdout.Contains($Value) -or $stderr.Contains($Value)) {
            throw "The user-secrets store could not save '$Name'. The value was not printed."
        }
    }
    finally {
        Remove-Item -LiteralPath $temp -Force -ErrorAction SilentlyContinue
    }
}

function New-RolePassword {
    $bytes = New-Object byte[] 24
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try {
        $rng.GetBytes($bytes)
    }
    finally {
        $rng.Dispose()
    }
    $chars = New-Object System.Text.StringBuilder 48
    foreach ($byte in $bytes) {
        [void]$chars.Append($byte.ToString('x2'))
    }
    return $chars.ToString()
}

function Get-ConnectionString($PairInfo, [string]$Password) {
    return "Host=localhost;Port=5432;Database=$($PairInfo.Database);Username=$($PairInfo.Username);Password=$Password"
}

function Invoke-Native {
    param(
        [Parameter(Mandatory = $true)][string]$File,
        [Parameter(Mandatory = $true)][string[]]$ArgumentList
    )

    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $output = @(& $File @ArgumentList 2>&1)
        $stdout = New-Object System.Collections.Generic.List[string]
        $stderr = New-Object System.Collections.Generic.List[string]
        foreach ($item in $output) {
            if ($item -is [System.Management.Automation.ErrorRecord]) {
                $stderr.Add([string]$item)
            }
            else {
                $stdout.Add([string]$item)
            }
        }
        return @{ Code = $LASTEXITCODE; Stdout = $stdout; Stderr = $stderr }
    }
    finally {
        $ErrorActionPreference = $previous
    }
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
        else {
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
        else {
            Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
        }
        $result = Invoke-Native $Psql @('-w', '-h', '127.0.0.1', '-p', '5432', '-U', $Username, '-d', $Database, '-v', 'ON_ERROR_STOP=1', '-tA', '-c', $Sql)
        if ($result.Code -ne 0) {
            throw "psql failed for database '$Database' as '$Username'."
        }
        return (($result.Stdout -join "`n").Trim())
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
Run this from the repository root. It asks for the postgres password and does not print it:

powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\rehearsal.ps1 -Command Provision -Pair Both

Directory, secret, and path conflicts for every selected pair are reported before that prompt. Role and database conflicts for every selected pair are collected after the password is accepted and before any create. An existing restore target prevents creation of the source. A later failure leaves completed objects in place and does not delete them.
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

function Normalize-PathText([string]$Path) {
    if ([string]::IsNullOrWhiteSpace($Path)) {
        return ''
    }
    return [System.IO.Path]::GetFullPath($Path).TrimEnd('\')
}

function Test-PathsEqual([string]$Left, [string]$Right) {
    return [string]::Equals((Normalize-PathText $Left), (Normalize-PathText $Right), [StringComparison]::OrdinalIgnoreCase)
}

function Test-InsidePath([string]$Candidate, [string]$Root) {
    $candidate = Normalize-PathText $Candidate
    $root = (Normalize-PathText $Root) + '\'
    return $candidate.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)
}

function Test-ProtectedResolvedPath([string]$Candidate, [string]$Allowed) {
    if (Test-PathsEqual $Candidate $Allowed) {
        return $false
    }
    if (Test-PathsEqual $Candidate $StoreRoot) {
        return $true
    }
    if ((Test-PathsEqual $Candidate $DevelopmentDirectory) -or (Test-InsidePath $Candidate $DevelopmentDirectory)) {
        return $true
    }
    if ((Test-PathsEqual $Candidate $ProtectedInstallation) -or (Test-InsidePath $Candidate $ProtectedInstallation)) {
        return $true
    }
    foreach ($item in @($Pairs.Source, $Pairs.Restore)) {
        if (Test-PathsEqual $item.Directory $Allowed) {
            continue
        }
        if ((Test-PathsEqual $Candidate $item.Directory) -or (Test-InsidePath $Candidate $item.Directory)) {
            return $true
        }
    }
    return $false
}

function Get-PathSafetyFailure([string]$Allowed, [string]$Resolved) {
    if ([string]::IsNullOrWhiteSpace($Resolved)) {
        return 'The directory could not be resolved.'
    }
    if (Test-ProtectedResolvedPath $Resolved $Allowed) {
        return 'The directory resolves into a protected path.'
    }
    if (-not (Test-PathsEqual $Resolved $Allowed)) {
        return 'The resolved directory is not the rehearsal directory.'
    }
    return $null
}

function Resolve-RehearsalPath([string]$Path) {
    if (-not ('RehearsalFinalPath' -as [type])) {
        Add-Type -TypeDefinition $RehearsalFinalPathSource -Language CSharp | Out-Null
    }
    return [RehearsalFinalPath]::Resolve($Path)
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

function Get-FilesystemConflicts($PairInfo, $Facts) {
    $items = @()
    if ($Facts.DirectoryExists) {
        $items += "$($PairInfo.Name) directory already exists."
    }
    if ($Facts.IsReparse) {
        $items += "$($PairInfo.Name) directory is a reparse point."
    }
    if ($Facts.SecretStored) {
        $items += "$($PairInfo.Name) secret is already stored."
    }
    if (-not [string]::IsNullOrWhiteSpace([string]$Facts.SafetyFailure)) {
        $items += "$($PairInfo.Name) path: $($Facts.SafetyFailure)"
    }
    return ,$items
}

function Get-DatabaseConflicts($PairInfo, $Facts) {
    $items = @()
    if ($Facts.RoleExists) {
        $items += "$($PairInfo.Name) role already exists."
    }
    if ($Facts.DatabaseExists) {
        $items += "$($PairInfo.Name) database already exists."
    }
    return ,$items
}

function Format-ProvisionStop([string[]]$Conflicts) {
    $lines = @('Provision refused before any write.') + @($Conflicts) + @('No rehearsal object was created.')
    return ($lines -join [Environment]::NewLine)
}

function Format-ProvisionFailure($Completed, [string]$Detail) {
    $names = @($Completed)
    $list = 'none'
    if ($names.Count -gt 0) {
        $list = $names -join ', '
    }
    return "Provision failed after a write. Completed steps left in place: $list. Nothing was deleted. $(Hide-SecretText $Detail)"
}

function Invoke-CheckedProvision {
    param(
        [Parameter(Mandatory = $true)]$PairInfos,
        [Parameter(Mandatory = $true)][scriptblock]$ReadFilesystem,
        [Parameter(Mandatory = $true)][scriptblock]$ReadDatabase,
        [Parameter(Mandatory = $true)][scriptblock]$WritePair
    )

    $conflicts = New-Object System.Collections.Generic.List[string]
    foreach ($info in @($PairInfos)) {
        $facts = & $ReadFilesystem $info
        foreach ($item in @(Get-FilesystemConflicts $info $facts)) {
            if (-not [string]::IsNullOrWhiteSpace([string]$item)) {
                $conflicts.Add([string]$item)
            }
        }
    }
    if ($conflicts.Count -eq 0) {
        foreach ($info in @($PairInfos)) {
            $facts = & $ReadDatabase $info
            foreach ($item in @(Get-DatabaseConflicts $info $facts)) {
                if (-not [string]::IsNullOrWhiteSpace([string]$item)) {
                    $conflicts.Add([string]$item)
                }
            }
        }
    }
    if ($conflicts.Count -gt 0) {
        throw (Format-ProvisionStop -Conflicts @($conflicts))
    }

    $completed = New-Object System.Collections.Generic.List[string]
    foreach ($info in @($PairInfos)) {
        try {
            & $WritePair $info $completed
        }
        catch {
            throw (Format-ProvisionFailure $completed $_.Exception.Message)
        }
    }
}

function Get-LiveFilesystemFacts($PairInfo) {
    $resolved = Resolve-RehearsalPath $PairInfo.Directory
    return @{
        DirectoryExists = [bool](Test-Path -LiteralPath $PairInfo.Directory)
        IsReparse = [bool](Test-Reparse $PairInfo.Directory)
        SecretStored = [bool](Test-SecretPresent $PairInfo.Secret)
        SafetyFailure = (Get-PathSafetyFailure -Allowed $PairInfo.Directory -Resolved $resolved)
    }
}

function Get-LiveDatabaseFacts($PairInfo, [string]$SuperPassword) {
    $role = Invoke-PsqlScalar 'postgres' 'postgres' "SELECT 1 FROM pg_roles WHERE rolname = '$($PairInfo.Username)'" $SuperPassword
    $database = Invoke-PsqlScalar 'postgres' 'postgres' "SELECT 1 FROM pg_database WHERE datname = '$($PairInfo.Database)'" $SuperPassword
    return @{
        RoleExists = ($role -eq '1')
        DatabaseExists = ($database -eq '1')
    }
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

function Write-RehearsalPair($PairInfo, [string]$SuperPassword, $Completed) {
    $label = $PairInfo.Name
    $password = New-RolePassword
    $escaped = $password.Replace("'", "''")
    Invoke-Psql 'postgres' 'postgres' "CREATE ROLE $($PairInfo.Username) LOGIN PASSWORD '$escaped';" $SuperPassword
    $Completed.Add("$label role")
    Invoke-Psql 'postgres' 'postgres' "CREATE DATABASE $($PairInfo.Database) OWNER $($PairInfo.Username);" $SuperPassword
    $Completed.Add("$label database")
    Invoke-Psql 'postgres' 'postgres' @"
REVOKE CONNECT ON DATABASE $($PairInfo.Database) FROM PUBLIC;
GRANT CONNECT ON DATABASE $($PairInfo.Database) TO $($PairInfo.Username);
"@ $SuperPassword
    New-Item -ItemType Directory -Path $PairInfo.Directory | Out-Null
    $Completed.Add("$label directory")
    $resolved = Resolve-RehearsalPath $PairInfo.Directory
    $safety = Get-PathSafetyFailure -Allowed $PairInfo.Directory -Resolved $resolved
    if ($safety -or (Test-Reparse $PairInfo.Directory)) {
        throw "The directory $($PairInfo.Directory) was created but is not a safe rehearsal directory."
    }
    Save-UserSecret -Id $SecretsId -Name $PairInfo.Secret -Value (Get-ConnectionString $PairInfo $password)
    $Completed.Add("$label secret")
    if ($label -eq 'Source') {
        Invoke-Migration $PairInfo.Migration
        $Completed.Add("$label migration")
    }
    Write-Status "Provisioned $label. The login password is in user-secrets id $SecretsId and was not printed."
}

function Test-PinnedEfOutput([string]$PinnedVersion, [string]$Output, [int]$Code) {
    if ($Code -ne 0) { return $false }
    if ($Output -match 'dotnet tool restore') { return $false }
    if ($Output -match '(?m)^11\.') { return $false }
    $pattern = '(?m)^' + [regex]::Escape($PinnedVersion) + '\s*$'
    return [bool]($Output -match $pattern)
}

function Get-PinnedEfVersion {
    $manifestPath = Join-Path $Backend '.config\dotnet-tools.json'
    $manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $version = [string]$manifest.tools.'dotnet-ef'.version
    if ($version -ne '10.0.12') {
        throw "The local dotnet-ef pin is '$version'. Rehearsal stays on 10.0.12."
    }
    return $version
}

function Get-NuGetPackagesRoot {
    $result = Invoke-Native 'dotnet' @('nuget', 'locals', 'global-packages', '-l')
    $text = ((@($result.Stdout) + @($result.Stderr)) | Out-String)
    $match = [regex]::Match($text, 'global-packages:\s*(.+)')
    if ($result.Code -ne 0 -or -not $match.Success) {
        throw 'The NuGet global packages folder could not be read.'
    }
    return $match.Groups[1].Value.Trim()
}

function Get-PinnedEfDll {
    $version = Get-PinnedEfVersion
    $dll = Get-NuGetPackagesRoot
    foreach ($part in @('dotnet-ef', $version, 'tools', 'net8.0', 'any', 'dotnet-ef.dll')) {
        $dll = Join-Path $dll $part
    }
    if (-not (Test-Path -LiteralPath $dll)) {
        Push-Location $Backend
        try {
            $restore = Invoke-Native 'dotnet' @('tool', 'restore')
            Write-SafeLines $restore.Stdout
            Write-SafeLines $restore.Stderr
            if ($restore.Code -ne 0) {
                throw 'dotnet tool restore failed for the pinned dotnet-ef 10.0.12 tool.'
            }
        }
        finally {
            Pop-Location
        }
    }
    if (-not (Test-Path -LiteralPath $dll)) {
        throw 'The pinned dotnet-ef 10.0.12 tool is not on disk.'
    }
    return $dll
}

function Assert-PinnedEfLaunches {
    $version = Get-PinnedEfVersion
    $dll = Get-PinnedEfDll
    $result = Invoke-Native 'dotnet' @('exec', $dll, '--version')
    $text = ((@($result.Stdout) + @($result.Stderr)) | Out-String)
    if (-not (Test-PinnedEfOutput $version $text $result.Code)) {
        throw 'The pinned dotnet-ef 10.0.12 tool did not launch. No rehearsal object was written.'
    }
    return $dll
}

function Invoke-Migration([string]$Target) {
    if ($Target -ne 'RehearsalSource') {
        throw "Refusing to migrate '$Target'. This script migrates only the existing rehearsal source database."
    }
    $dll = Get-PinnedEfDll
    Push-Location $Backend
    $previous = $env:LITHOGRAPH_MIGRATION_TARGET
    try {
        $env:LITHOGRAPH_MIGRATION_TARGET = 'RehearsalSource'
        $update = Invoke-Native 'dotnet' @(
            'exec', $dll, 'database', 'update',
            '--project', 'src/Lithograph.Infrastructure',
            '--startup-project', 'src/Lithograph.Infrastructure')
        Write-SafeLines $update.Stdout
        Write-SafeLines $update.Stderr
        if ($update.Code -ne 0) {
            throw 'Migration failed for RehearsalSource. Development, test, and the restore database were not the target. Do not run Provision -Pair Both again. Resume with -Command Migrate -Pair Source.'
        }
        $list = Invoke-Native 'dotnet' @(
            'exec', $dll, 'migrations', 'list', '--no-build',
            '--project', 'src/Lithograph.Infrastructure',
            '--startup-project', 'src/Lithograph.Infrastructure')
        $listText = ((@($list.Stdout) + @($list.Stderr)) | Out-String)
        if ($list.Code -ne 0 -or $listText -match '\(Pending\)') {
            Write-SafeLines $list.Stdout
            Write-SafeLines $list.Stderr
            throw 'Source still has pending migrations. Development, test, and the restore database were not migrated.'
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

function Write-SafeLines($Lines) {
    foreach ($line in @($Lines)) {
        $text = [string]$line
        if ([string]::IsNullOrWhiteSpace($text)) {
            continue
        }
        if ($text -match 'Password=' -or $text -match 'PGPASSWORD') {
            continue
        }
        Write-Status $text
    }
}

function Get-ConnectionPart([string]$Connection, [string]$Key) {
    $match = [regex]::Match($Connection, '(?i)(?:^|;)' + [regex]::Escape($Key) + '=([^;]*)')
    if (-not $match.Success) {
        return $null
    }
    return $match.Groups[1].Value
}

function Get-PairPassword($PairInfo) {
    $connection = Get-SecretValue $PairInfo.Secret
    if ([string]::IsNullOrWhiteSpace($connection)) {
        throw "The secret $($PairInfo.Secret) is not stored. Provision $($PairInfo.Name) first."
    }
    $database = Get-ConnectionPart $connection 'Database'
    $username = Get-ConnectionPart $connection 'Username'
    $password = Get-ConnectionPart $connection 'Password'
    if ($database -ne $PairInfo.Database -or $username -ne $PairInfo.Username -or [string]::IsNullOrWhiteSpace($password)) {
        throw "The stored connection for $($PairInfo.Name) does not name $($PairInfo.Database)."
    }
    return $password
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

function Convert-OrderCount([string]$Text) {
    $parsed = 0
    if (-not [int]::TryParse($Text, [ref]$parsed) -or $parsed -lt 0) {
        throw 'The order count was not a whole number.'
    }
    return $parsed
}

function Assert-RestoredOrderCount([int]$Fixture, [int]$Source, [int]$Restored) {
    if ($Source -ne $Fixture) {
        throw "The source order count $Source differs from the backup fixture $Fixture."
    }
    if ($Restored -ne $Fixture) {
        throw "The restored order count $Restored differs from the source fixture $Fixture."
    }
}

function Assert-RestoreDatabaseEmpty([string]$CountText) {
    if ($CountText -ne '0') {
        throw 'Refusing to restore because the target database is not free of user-created objects.'
    }
}

function Get-RestoreDirectoryFailure([string]$Path, [string]$Allowed) {
    if (-not (Test-Path -LiteralPath $Path)) {
        return 'The restore directory is missing.'
    }
    if (Test-Reparse $Path) {
        return 'The restore directory is a reparse point.'
    }
    $resolved = Resolve-RehearsalPath $Path
    $safety = Get-PathSafetyFailure -Allowed $Allowed -Resolved $resolved
    if ($safety) {
        return $safety
    }
    $children = @(Get-ChildItem -LiteralPath $Path -Force)
    if ($children.Count -gt 0) {
        return 'The restore directory is not empty.'
    }
    return $null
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
    $orders = Convert-OrderCount (Invoke-PsqlScalar $source.Database $source.Username 'SELECT COUNT(*) FROM work.orders' $password)
    New-Item -ItemType Directory -Path $BackupRoot | Out-Null
    $dump = Join-Path $BackupRoot 'source.dump'
    Invoke-PgTool $PgDump @('-U', $source.Username, '-d', $source.Database, '-F', 'c', '-f', $dump) $password
    Copy-RehearsalFiles $source.Directory (Join-Path $BackupRoot 'files')
    [System.IO.File]::WriteAllText($OrderCountFile, $orders.ToString([Globalization.CultureInfo]::InvariantCulture), [System.Text.UTF8Encoding]::new($false))
    Write-Status "Backup written to $BackupRoot. Source orders: $orders. Source files were copied beside the dump."
}

function Restore-BesideSource {
    Assert-Tool $PgRestore
    if (Test-PortListening) {
        throw "Port $Port is listening. Stop the rehearsal host before restoring."
    }
    $dump = Join-Path $BackupRoot 'source.dump'
    $files = Join-Path $BackupRoot 'files'
    if (-not (Test-Path -LiteralPath $dump) -or -not (Test-Path -LiteralPath $files) -or -not (Test-Path -LiteralPath $OrderCountFile)) {
        throw "The backup at $BackupRoot is incomplete. Take the backup first."
    }
    $fixture = Convert-OrderCount ((Get-Content -LiteralPath $OrderCountFile -Raw).Trim())
    $restore = $Pairs.Restore
    $source = $Pairs.Source
    $directoryFailure = Get-RestoreDirectoryFailure $restore.Directory $restore.Directory
    if ($directoryFailure) {
        throw "Refusing to restore. $directoryFailure"
    }
    $password = Get-PairPassword $restore
    $sourcePassword = Get-PairPassword $source
    $userObjects = Invoke-PsqlScalar $restore.Database $restore.Username $UserObjectCountSql $password
    Assert-RestoreDatabaseEmpty $userObjects
    $sourceOrdersBefore = Convert-OrderCount (Invoke-PsqlScalar $source.Database $source.Username 'SELECT COUNT(*) FROM work.orders' $sourcePassword)
    if ($sourceOrdersBefore -ne $fixture) {
        throw "The source order count $sourceOrdersBefore differs from the backup fixture $fixture."
    }
    $sourceHashesBefore = Get-FileHashes $source.Directory
    $completed = New-Object System.Collections.Generic.List[string]
    try {
        Invoke-PgTool $PgRestore @('-U', $restore.Username, '-d', $restore.Database, '--no-owner', '--no-acl', $dump) $password
        $completed.Add('Restore database load')
        $sourceOrdersAfter = Convert-OrderCount (Invoke-PsqlScalar $source.Database $source.Username 'SELECT COUNT(*) FROM work.orders' $sourcePassword)
        $restoreOrders = Convert-OrderCount (Invoke-PsqlScalar $restore.Database $restore.Username 'SELECT COUNT(*) FROM work.orders' $password)
        if ($sourceOrdersAfter -ne $sourceOrdersBefore) {
            throw "Source order count changed during restore ($sourceOrdersBefore to $sourceOrdersAfter)."
        }
        Assert-RestoredOrderCount $fixture $sourceOrdersAfter $restoreOrders
        $completed.Add('Restore order count')
        Copy-RehearsalFiles $files $restore.Directory
        $completed.Add('Restore files')
        $sourceHashesAfter = Get-FileHashes $source.Directory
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
        Write-Status 'This command did not open a browser. After Start -Pair Restore, sign in at https://localhost:5443/, open the restored order, and download its cover. Compare that file with Get-FileHash -Algorithm SHA256. Do not continue past a certificate warning.'
    }
    catch {
        $names = @($completed)
        $list = 'none'
        if ($names.Count -gt 0) {
            $list = $names -join ', '
        }
        throw "Restore failed. Completed steps left in place: $list. Nothing was deleted. $(Hide-SecretText $_.Exception.Message)"
    }
}

function Get-SecretFingerprint([string]$Id) {
    $path = Get-SecretsPath $Id
    if (-not (Test-Path -LiteralPath $path)) {
        return 'absent'
    }
    return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
}

function Assert-PasswordGeneration {
    $captured = @(New-RolePassword)
    if ($captured.Count -ne 1) {
        throw 'Password generation wrote extra output.'
    }
    $first = [string]$captured[0]
    $second = [string](New-RolePassword)
    if ($first.Length -ne 48 -or $second.Length -ne 48 -or $first -notmatch '^[0-9a-f]{48}$' -or $second -notmatch '^[0-9a-f]{48}$') {
        throw 'Password generation did not return 48 lowercase hex characters.'
    }
    if ($first -eq $second) {
        throw 'Password generation returned the same value twice.'
    }
}

function Assert-DisposableSecretRoundTrip {
    if (-not $ApiProject.Contains(' ')) {
        throw 'The repository path used for user-secrets has no space.'
    }
    $before = Get-SecretFingerprint $SecretsId
    $id = 'lithograph-beta-rehearsal-check-' + [guid]::NewGuid().ToString('N')
    if ($id -eq $SecretsId) {
        throw 'The disposable secret id collided with the rehearsal id.'
    }
    $folder = Split-Path -Parent (Get-SecretsPath $id)
    $firstValue = 'Host=127.0.0.1;Port=5432;Database=disposable_check;Username=disposable_check;Password=disposable-check-first'
    $secondValue = 'Host=127.0.0.1;Port=5432;Database=disposable_check;Username=disposable_check;Password=disposable-check-second'
    try {
        Save-UserSecret -Id $id -Name 'ConnectionStrings:RehearsalCheckFirst' -Value $firstValue
        Save-UserSecret -Id $id -Name 'ConnectionStrings:RehearsalCheckSecond' -Value $secondValue
        $stored = Read-SecretMap $id
        $fileMatches = $stored['ConnectionStrings:RehearsalCheckFirst'] -eq $firstValue -and $stored['ConnectionStrings:RehearsalCheckSecond'] -eq $secondValue
        $previous = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try {
            $listed = @(& dotnet user-secrets list --id $id --project $ApiProject 2>&1)
        }
        finally {
            $ErrorActionPreference = $previous
        }
        $listText = ($listed | Out-String)
        $listMatches = $LASTEXITCODE -eq 0 -and $listText.Contains('ConnectionStrings:RehearsalCheckFirst') -and $listText.Contains($firstValue) -and $listText.Contains('ConnectionStrings:RehearsalCheckSecond') -and $listText.Contains($secondValue)
        $listText = $null
        $listed = $null
        if (-not $fileMatches -or -not $listMatches) {
            throw 'The disposable user-secrets round-trip failed.'
        }
    }
    finally {
        if (Test-Path -LiteralPath $folder) {
            Remove-Item -LiteralPath $folder -Recurse -Force
        }
        $stored = $null
    }
    if (Test-Path -LiteralPath $folder) {
        throw 'The disposable user-secrets directory was left behind.'
    }
    if ((Get-SecretFingerprint $SecretsId) -ne $before) {
        throw 'The rehearsal secrets changed.'
    }
}

function Assert-TwoPairPreflight {
    $pairs = @($Pairs.Source, $Pairs.Restore)
    $script:TwoPairDatabaseReads = 0
    $script:TwoPairWrites = 0
    $blocked = $false
    $report = ''
    try {
        Invoke-CheckedProvision -PairInfos $pairs -ReadFilesystem {
            param($info)
            if ($info.Name -eq 'Restore') {
                return @{
                    DirectoryExists = $true
                    IsReparse = $false
                    SecretStored = $true
                    SafetyFailure = (Get-PathSafetyFailure -Allowed $info.Directory -Resolved $DevelopmentDirectory)
                }
            }
            return @{
                DirectoryExists = $false
                IsReparse = $false
                SecretStored = $false
                SafetyFailure = $null
            }
        } -ReadDatabase {
            param($info)
            $script:TwoPairDatabaseReads++
            return @{ RoleExists = $false; DatabaseExists = $false }
        } -WritePair {
            param($info, $completed)
            $script:TwoPairWrites++
            $completed.Add($info.Name)
        }
    }
    catch {
        $blocked = $true
        $report = $_.Exception.Message
    }
    if (-not $blocked -or $script:TwoPairWrites -ne 0 -or $script:TwoPairDatabaseReads -ne 0) {
        throw 'An existing restore target did not stop provisioning before a write.'
    }
    foreach ($required in @(
        'Provision refused before any write.',
        'Restore directory already exists.',
        'Restore secret is already stored.',
        'protected path',
        'No rehearsal object was created.'
    )) {
        if ($report -notmatch [regex]::Escape($required) -and $report -notlike "*$required*") {
            throw 'The two-pair preflight did not report every restore conflict.'
        }
    }

    $script:TwoPairDatabaseReads = 0
    $script:TwoPairWrites = 0
    $roleBlocked = $false
    $roleReport = ''
    try {
        Invoke-CheckedProvision -PairInfos $pairs -ReadFilesystem {
            param($info)
            return @{
                DirectoryExists = $false
                IsReparse = $false
                SecretStored = $false
                SafetyFailure = $null
            }
        } -ReadDatabase {
            param($info)
            $script:TwoPairDatabaseReads++
            if ($info.Name -eq 'Restore') {
                return @{ RoleExists = $true; DatabaseExists = $true }
            }
            return @{ RoleExists = $false; DatabaseExists = $false }
        } -WritePair {
            param($info, $completed)
            $script:TwoPairWrites++
        }
    }
    catch {
        $roleBlocked = $true
        $roleReport = $_.Exception.Message
    }
    if (-not $roleBlocked -or $script:TwoPairWrites -ne 0 -or $script:TwoPairDatabaseReads -ne 2) {
        throw 'Existing restore role and database conflicts did not stop provisioning before a write.'
    }
    if ($roleReport -notlike '*Restore role already exists.*' -or $roleReport -notlike '*Restore database already exists.*' -or $roleReport -notlike '*No rehearsal object was created.*') {
        throw 'The two-pair preflight did not report the restore role and database.'
    }
}

function Assert-NonemptyRestoreTarget {
    $root = Join-Path $env:TEMP ("rehearsal-check-dir-" + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $root | Out-Null
    try {
        $empty = Get-RestoreDirectoryFailure $root $root
        if ($empty) {
            throw 'An empty disposable directory was rejected.'
        }
        New-Item -ItemType File -Path (Join-Path $root 'cover.bin') | Out-Null
        $blocked = Get-RestoreDirectoryFailure $root $root
        if ([string]$blocked -notlike '*not empty*') {
            throw 'A nonempty restore directory was accepted.'
        }
        $missing = Join-Path $root 'not-created'
        $resolvedMissing = Resolve-RehearsalPath $missing
        if (-not (Test-PathsEqual $missing $resolvedMissing)) {
            throw 'A missing directory did not resolve to itself.'
        }
    }
    finally {
        if (Test-Path -LiteralPath $root) {
            Remove-Item -LiteralPath $root -Recurse -Force
        }
    }
    $protected = Get-PathSafetyFailure -Allowed $Pairs.Restore.Directory -Resolved $DevelopmentDirectory
    if ([string]$protected -notlike '*protected path*') {
        throw 'A restore path into the development directory was accepted.'
    }
}

function Assert-MismatchedRestoredCount {
    $blocked = $false
    try {
        Assert-RestoredOrderCount -Fixture 1 -Source 1 -Restored 0
    }
    catch {
        $blocked = $_.Exception.Message -like '*differs from the source fixture*'
    }
    if (-not $blocked) {
        throw 'A mismatched restored order count was accepted.'
    }
    Assert-RestoredOrderCount -Fixture 1 -Source 1 -Restored 1
}

function Assert-ProvisionFailureReport {
    $marker = 'Password=' + 'super-secret-value'
    $report = ''
    $threw = $false
    try {
        Invoke-CheckedProvision -PairInfos @($Pairs.Source, $Pairs.Restore) -ReadFilesystem {
            param($info)
            return @{
                DirectoryExists = $false
                IsReparse = $false
                SecretStored = $false
                SafetyFailure = $null
            }
        } -ReadDatabase {
            param($info)
            return @{ RoleExists = $false; DatabaseExists = $false }
        } -WritePair {
            param($info, $completed)
            if ($info.Name -eq 'Source') {
                $completed.Add('Source role')
                $completed.Add('Source database')
                throw "failed $marker"
            }
            $completed.Add("$($info.Name) role")
        }
    }
    catch {
        $threw = $true
        $report = $_.Exception.Message
    }
    if (-not $threw -or $report -notlike '*Source role*' -or $report -notlike '*Source database*' -or $report -notlike '*Nothing was deleted*') {
        throw 'The provision failure report did not keep the completed steps.'
    }
    if ($report.Contains($marker) -or $report -match 'Password=' -or $report -match 'PGPASSWORD') {
        throw 'The provision failure report revealed a secret.'
    }
}

function Assert-CatalogEmptinessRule {
    if ($UserObjectCountSql -match 'work\.orders' -or $UserObjectCountSql -match 'stored_files') {
        throw 'The empty-database check uses application table counts.'
    }
    Assert-RestoreDatabaseEmpty '0'
    $blocked = $false
    try {
        Assert-RestoreDatabaseEmpty '2'
    }
    catch {
        $blocked = $true
    }
    if (-not $blocked) {
        throw 'A database count above zero was accepted as empty.'
    }
    try {
        Assert-RestoreDatabaseEmpty ''
    }
    catch {
        return
    }
    throw 'A missing catalog count was accepted as an empty database.'
}

function Invoke-RehearsalChecks {
    try {
        $version = $PSVersionTable.PSVersion
        $process = [System.Diagnostics.Process]::GetCurrentProcess().ProcessName
        if ($PSVersionTable.PSEdition -ne 'Desktop' -or $version.Major -ne 5 -or $process -ne 'powershell') {
            throw "This script must run in Windows PowerShell 5.1. Current process is $process $version $($PSVersionTable.PSEdition)."
        }
        Write-Status "Shell: Windows PowerShell $($version.ToString()) Desktop."
        Assert-PasswordGeneration
        Write-Status 'Password generation: passed.'
        Assert-DisposableSecretRoundTrip
        Write-Status 'Disposable user-secrets round-trip: passed. The repository path contains spaces. Rehearsal secrets were unchanged.'
        Assert-TwoPairPreflight
        Write-Status 'Two-pair preflight: an existing restore target blocked every write, including the source.'
        Assert-NonemptyRestoreTarget
        Write-Status 'Nonempty restore directory: blocked.'
        Assert-MismatchedRestoredCount
        Write-Status 'Mismatched restored order count: blocked. A matching fixture, source, and restore count was accepted.'
        Assert-ProvisionFailureReport
        Write-Status 'Provision failure report: completed steps kept, secret text withheld, nothing deleted.'
        Assert-CatalogEmptinessRule
        Write-Status 'Empty-database rule: a catalog count is required. Two application table counts are not used.'
        if ((Test-PinnedEfOutput '10.0.12' "10.0.12`r`nRun `"dotnet tool restore`" to make the `"dotnet-ef`" command available." 0) -or (Test-PinnedEfOutput '10.0.12' "11.0.0" 0)) {
            throw 'A failed or unpinned EF launch was accepted.'
        }
        if (-not (Test-PinnedEfOutput '10.0.12' "Entity Framework Core .NET Command-line Tools`r`n10.0.12`r`n" 0)) {
            throw 'The pinned EF version text was rejected.'
        }
        Assert-PinnedEfLaunches | Out-Null
        Write-Status 'Pinned EF tool: 10.0.12 launched before any rehearsal write.'
        $sample = 'Host=localhost;Port=5432;Database=lithograph_beta_rehearsal;Username=lithograph_beta_rehearsal_owner;Password=sample-value'
        if ((Get-ConnectionPart $sample 'Database') -ne 'lithograph_beta_rehearsal' -or (Get-ConnectionPart $sample 'Username') -ne 'lithograph_beta_rehearsal_owner' -or (Get-ConnectionPart $sample 'Password') -ne 'sample-value') {
            throw 'The stored connection parser did not read the database name.'
        }
        $sample = $null
        Write-Status 'Stored connection parser: database and login names are read without a generic connection builder.'
    }
    finally {
        Write-Status 'These checks are not a live paired restore.'
    }
}

if ($Command -eq 'Check') {
    Invoke-RehearsalChecks
    return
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
        Assert-PinnedEfLaunches | Out-Null
        Invoke-CheckedProvision -PairInfos @(Get-SelectedPairs) -ReadFilesystem {
            param($info)
            Get-LiveFilesystemFacts $info
        } -ReadDatabase {
            param($info)
            Get-LiveDatabaseFacts $info (Get-PostgresPassword)
        } -WritePair {
            param($info, $completed)
            Write-RehearsalPair $info (Get-PostgresPassword) $completed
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
    'Migrate' {
        if ($Pair -ne 'Source') {
            throw 'Migrate only the existing Source pair. It does not create the Restore pair and does not replace Source.'
        }
        if (-not (Test-Path -LiteralPath $Pairs.Source.Directory)) {
            throw 'The Source directory is missing. Migrate does not create it.'
        }
        if (-not (Test-SecretPresent $Pairs.Source.Secret)) {
            throw 'The Source secret is missing. Migrate does not create it.'
        }
        Assert-PinnedEfLaunches | Out-Null
        Invoke-Migration 'RehearsalSource'
        Write-Status 'Source migrations are current. No rehearsal object was created or replaced.'
    }
}
