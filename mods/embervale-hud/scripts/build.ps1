[CmdletBinding()]
param(
    [ValidateSet('Build', 'Lab', 'Test')][string]$Mode = 'Build',
    [Parameter(Mandatory)][string]$SdkFeed,
    [string]$Output,
    [string]$RuntimeBundle,
    [string]$KilnSource,
    [string]$Python = 'python'
)

$ErrorActionPreference = 'Stop'
$arguments = @('-B', (Join-Path $PSScriptRoot 'build.py'), $Mode, '--sdk-feed', $SdkFeed)
if ($Output) { $arguments += @('--output', $Output) }
if ($RuntimeBundle) { $arguments += @('--runtime-bundle', $RuntimeBundle) }
if ($KilnSource) { $arguments += @('--kiln-source', $KilnSource) }
& $Python @arguments
if ($LASTEXITCODE) { throw "Embervale HUD build or validation failed ($LASTEXITCODE)." }
