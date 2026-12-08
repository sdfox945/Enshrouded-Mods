#requires -Version 7.0
[CmdletBinding()]
param([string]$AssetDirectory)

$ErrorActionPreference = 'Stop'
$mod = Split-Path -Parent $PSScriptRoot
$dependencies = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'kiln-dependencies.json') -Raw | ConvertFrom-Json -AsHashtable
$feed = Join-Path $mod '.deps/feed'
New-Item -ItemType Directory -Path $feed -Force | Out-Null
if ($AssetDirectory) { $AssetDirectory = (Resolve-Path -LiteralPath $AssetDirectory).Path }

foreach ($package in $dependencies.packages.Keys) {
    $target = Join-Path $feed $package
    $expected = $dependencies.packages[$package]
    if (Test-Path -LiteralPath $target) {
        if ((Get-FileHash -LiteralPath $target).Hash -ine $expected) { throw "SDK cache hash mismatch for $package" }
        continue
    }

    $temporary = Join-Path $feed ("$package." + [Guid]::NewGuid() + '.tmp')
    try {
        if ($AssetDirectory) {
            Copy-Item -LiteralPath (Join-Path $AssetDirectory $package) -Destination $temporary
        } else {
            Invoke-WebRequest -Uri "$($dependencies.releaseUrl)/$package" -OutFile $temporary
        }
        if ((Get-FileHash -LiteralPath $temporary).Hash -ine $expected) { throw "Release hash mismatch for $package" }
        [IO.File]::Move($temporary, $target)
        Write-Host "Verified $package"
    } finally {
        if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary }
    }
}
