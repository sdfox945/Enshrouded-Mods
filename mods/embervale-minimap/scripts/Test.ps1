[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $KilnHostDir,
    [string] $DotNet = 'dotnet',
    [string] $MapCatalog,
    [string] $ClientSupportDll,
    [switch] $KeepGenerated,
    [string] $BuildPython
)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/Build-Tools.ps1"
if ($ClientSupportDll -and !$MapCatalog) { throw 'The Client Support check needs the extracted map catalog.' }
$python = Resolve-BuildPython $BuildPython
$arguments = @(
    'checks', '--dotnet', (Get-Command $DotNet -CommandType Application -ErrorAction Stop).Source,
    '--client-host', (Resolve-Path -LiteralPath $KilnHostDir).Path
)
if ($MapCatalog) { $arguments += @('--catalog', (Resolve-Path -LiteralPath $MapCatalog).Path) }
if ($ClientSupportDll) { $arguments += @('--support', (Resolve-Path -LiteralPath $ClientSupportDll).Path) }
if ($KeepGenerated) { $arguments += '--keep-generated' }
& $python -B "$PSScriptRoot/build_storage.py" @arguments
if ($LASTEXITCODE -ne 0) { throw 'Embervale Minimap checks failed. See the job log above.' }
