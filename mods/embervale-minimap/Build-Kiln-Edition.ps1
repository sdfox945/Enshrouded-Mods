[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $KilnSdkFeed,
    [Parameter(Mandatory)]
    [string] $KilnHostDir,
    [Parameter(Mandatory)]
    [string] $KilnNativeAbi,
    [Parameter(Mandatory)]
    [string] $KilnKfcTools,
    [Parameter(Mandatory)]
    [string] $DungeonPythonArchive,
    [string] $KilnServerHostDir = $KilnHostDir,
    [string] $DotNet = 'dotnet',
    [string] $Compiler = 'cl.exe',
    [string] $OutputDirectory = "$PSScriptRoot/dist/kiln-1.3.4",
    [ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z]+(?:[.-][0-9A-Za-z]+)*)?$')]
    [string] $ClientVersion = '1.3.4',
    [ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z]+(?:[.-][0-9A-Za-z]+)*)?$')]
    [string] $RelayVersion = '1.3.1',
    [ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z]+(?:[.-][0-9A-Za-z]+)*)?$')]
    [string] $ClientSupportVersion,
    [switch] $ClientOnly,
    [switch] $KeepGenerated,
    [string] $BuildPython
)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/scripts/Build-Tools.ps1"
$python = Resolve-BuildPython $BuildPython
$arguments = @(
    'edition', '--dotnet', (Get-Command $DotNet -CommandType Application -ErrorAction Stop).Source,
    '--client-host', (Resolve-Path -LiteralPath $KilnHostDir).Path,
    '--feed', (Resolve-Path -LiteralPath $KilnSdkFeed).Path,
    '--abi', (Resolve-Path -LiteralPath $KilnNativeAbi).Path,
    '--kfc', (Resolve-Path -LiteralPath $KilnKfcTools).Path,
    '--python-archive', (Resolve-Path -LiteralPath $DungeonPythonArchive).Path,
    '--compiler', (Get-Command $Compiler -CommandType Application -ErrorAction Stop).Source,
    '--pwsh', (Join-Path $PSHOME 'pwsh.exe'),
    '--client-version', $ClientVersion, '--relay-version', $RelayVersion,
    '--output', $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
)
if (!$ClientOnly) { $arguments += @('--server-host', (Resolve-Path -LiteralPath $KilnServerHostDir).Path) }
if ($ClientSupportVersion) { $arguments += @('--support-version', $ClientSupportVersion) }
if ($KeepGenerated) { $arguments += '--keep-generated' }
& $python -B "$PSScriptRoot/scripts/build_storage.py" @arguments | ForEach-Object { Write-Host $_ }
if ($LASTEXITCODE -ne 0) { throw 'Embervale edition build failed. See the job log above.' }
Get-Item -LiteralPath (Join-Path $OutputDirectory "Embervale-Minimap-$ClientVersion-Kiln-Client.zip")
if (!$ClientOnly) {
    Get-Item -LiteralPath (Join-Path $OutputDirectory "Embervale-Minimap-$RelayVersion-Kiln-Dedicated-Server.zip")
}
