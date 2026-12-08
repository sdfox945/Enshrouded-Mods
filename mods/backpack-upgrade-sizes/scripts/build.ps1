param(
    [Parameter(Mandatory)] [string]$Feed,
    [string]$Dotnet = 'dotnet',
    [string]$ArtifactsDirectory,
    [switch]$Package,
    [switch]$LabTests
)

$ErrorActionPreference = 'Stop'
if ($Package -and $LabTests) {
    throw 'A player archive must use the build with lab tests disabled.'
}

$project = Split-Path -Parent $PSScriptRoot
$artifacts = if ($ArtifactsDirectory) {
    $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ArtifactsDirectory)
} else {
    $project
}
$previousFeed = $env:KILN_FEED
$env:KILN_FEED = (Resolve-Path -LiteralPath $Feed).Path
Push-Location -LiteralPath $project
try {
    $testSwitch = if ($LabTests) { 'true' } else { 'false' }
    $buildOutput = if ($LabTests) { Join-Path $artifacts 'bin/lab-tests' } else { Join-Path $artifacts 'bin/release-mod' }
    & $Dotnet build BackpackUpgradeSizes.csproj -c Release "-p:BackpackLabTests=$testSwitch" `
        -p:EnableSourceControlManagerQueries=false -o $buildOutput
    if ($LASTEXITCODE -ne 0) { throw "dotnet build exited with $LASTEXITCODE." }

    if ($Package) {
        $output = $buildOutput
        $manifest = Get-Content -LiteralPath (Join-Path $output 'kiln.mod.json') -Raw | ConvertFrom-Json
        if ($manifest.id -ne 'backpack-upgrade-sizes') { throw 'Unexpected package manifest ID.' }
        $dist = Join-Path $artifacts 'dist'
        New-Item -ItemType Directory -Path $dist -Force | Out-Null
        $archive = Join-Path $dist "$($manifest.id)-$($manifest.version).zip"
        $staging = Join-Path $dist "$($manifest.id)-$($manifest.version).zip.tmp"
        $zip = [IO.Compression.ZipFile]::Open($staging, [IO.Compression.ZipArchiveMode]::Create)
        try {
            foreach ($name in @('BackpackUpgradeSizes.dll', 'kiln.mod.json', 'README.md')) {
                $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                    $zip, (Join-Path $output $name), "$($manifest.id)/$name")
            }
            $license = Join-Path $project '../../LICENSE'
            $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                $zip, $license, "$($manifest.id)/LICENSE.txt")
        }
        finally {
            $zip.Dispose()
        }
        Move-Item -LiteralPath $staging -Destination $archive -Force
        Get-FileHash -LiteralPath $archive -Algorithm SHA256
    }
}
finally {
    Pop-Location
    $env:KILN_FEED = $previousFeed
}
