[CmdletBinding()]
param(
    [ValidateSet('Build', 'Package', 'Lab')]
    [string]$Mode = 'Build',
    [string]$SdkFeed
)

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$project = Join-Path $projectRoot 'EnemyWeaknessHud.csproj'
$localFeed = Join-Path $projectRoot '.kiln-sdk'
$sdkDeclaration = ([xml](Get-Content -LiteralPath $project -Raw)).Project.Sdk
$sdkVersion = $sdkDeclaration.Substring('Kiln.Sdk/'.Length)
$packages = @("Kiln.Api.$sdkVersion.nupkg", "Kiln.Sdk.$sdkVersion.nupkg")

if ($SdkFeed) {
    $source = (Resolve-Path -LiteralPath $SdkFeed).Path
    foreach ($package in $packages) {
        if (!(Test-Path -LiteralPath (Join-Path $source $package) -PathType Leaf)) {
            throw "The SDK feed is missing $package."
        }
    }
    $null = New-Item -ItemType Directory -Path $localFeed -Force
    if ($source -ne (Resolve-Path -LiteralPath $localFeed).Path) {
        foreach ($package in $packages) {
            Copy-Item -LiteralPath (Join-Path $source $package) -Destination $localFeed
        }
    }
}

foreach ($package in $packages) {
    if (!(Test-Path -LiteralPath (Join-Path $localFeed $package) -PathType Leaf)) {
        throw "Missing $package. Pass -SdkFeed or place the pinned Kiln packages in .kiln-sdk."
    }
}

$options = @(switch ($Mode) {
    'Package' { '-t:KilnPack'; "-p:KilnPackageOutputPath=$(Join-Path $projectRoot 'dist')" }
    'Lab' { '-p:EnemyHudLabTests=true' }
})

Push-Location -LiteralPath $projectRoot
try {
    dotnet build $project -c Release @options
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet build exited with code $LASTEXITCODE."
    }
}
finally {
    Pop-Location
}
