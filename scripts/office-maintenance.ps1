# Reviewed maintenance only. Run from an independent trusted tool directory,
# never from inside the candidate release. No registration, start or recovery.
#Requires -Version 5.1
#Requires -RunAsAdministrator
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Provision','Migrate','Director','Reconcile','Verify','Update')][string]$Step,
    [Parameter(Mandatory)][ValidatePattern('^[A-Z]:\\LithographOffice\z')][string]$Root,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{64}\z')][string]$Manifest,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{40}\z')][string]$Source,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-z.-]{1,60}\z')][string]$Version
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$failed = $true
$oldDotnet = $env:DOTNET_ENVIRONMENT
$oldAsp = $env:ASPNETCORE_ENVIRONMENT
try {
    if ($Root -cnotmatch '^[A-Z]:\\LithographOffice\z' -or $Manifest -cnotmatch '^[0-9a-f]{64}\z' -or
        $env:OS -ne 'Windows_NT' -or $oldAsp -or $oldDotnet -or
        [Console]::IsInputRedirected -or [Console]::IsOutputRedirected -or
        (Get-ChildItem Env: | Where-Object Name -Match '^(PG|NODE_|DOTNET_|ASPNETCORE_|CORECLR_|COR_)')) { throw 'Context' }
    $service = Get-Service -Name LithographOffice
    if ($service.Status -ne 'Stopped' -or $service.StartType -ne 'Disabled') { throw 'Service' }
    $sid = ([Security.Principal.NTAccount]'NT SERVICE\LithographOffice').Translate([Security.Principal.SecurityIdentifier]).Value
    $release = "$Root\Releases\$Manifest"
    $node = "$env:ProgramFiles\nodejs\node.exe"
    $dotnet = "$env:ProgramFiles\dotnet\dotnet.exe"
    # Check ancestors first. Never execute a candidate from writable or redirected storage.
    function Check-Entry([string]$Path) {
        $item = Get-Item -LiteralPath $Path -Force
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Link' }
        $acl = Get-Acl -LiteralPath $Path
        $type = [Security.Principal.SecurityIdentifier]
        if ($acl.GetOwner($type).Value -notin 'S-1-5-18','S-1-5-32-544') { throw 'Owner' }
        foreach ($rule in $acl.GetAccessRules($true,$true,$type)) {
            if ($rule.IdentityReference.Value -in 'S-1-5-18','S-1-5-32-544') { continue }
            if ($rule.IdentityReference.Value -ne $sid -or $rule.AccessControlType -ne 'Allow' -or
                ($rule.FileSystemRights -band (-bnot [int][Security.AccessControl.FileSystemRights]'ReadAndExecute,Synchronize'))) {
                throw 'ACL'
            }
        }
    }
    if ([IO.DriveInfo]::new($Root).DriveType -ne 'Fixed') { throw 'Volume' }
    Check-Entry $Root
    Check-Entry "$Root\Releases"
    Check-Entry $release
    # Independent D2 verifier rejects missing/extra, changed and linked payloads.
    & $node "$PSScriptRoot\release.mjs" verify $release $Version $Source $Manifest *> $null
    if ($LASTEXITCODE -ne 0) { throw 'Inventory' }
    Get-ChildItem -LiteralPath $release -Recurse -Force | ForEach-Object { Check-Entry $_.FullName }
    $env:DOTNET_ENVIRONMENT = $env:ASPNETCORE_ENVIRONMENT = 'Office'
    & $dotnet "$release\app\Lithograph.Api.dll" --office-maintenance $Step $Root $Manifest
    if ($LASTEXITCODE -ne 0) { throw 'Maintenance' }
    $failed = $false
} catch {
    [Console]::Error.WriteLine('Office maintenance stopped. Keep service disabled. Reconcile before further action.')
} finally {
    $env:DOTNET_ENVIRONMENT = $oldDotnet
    $env:ASPNETCORE_ENVIRONMENT = $oldAsp
}
if ($failed) { exit 1 }
Write-Host 'Reviewed step completed. Office remains disabled.'
