param(
    [string]$Feed = $env:KILN_FEED,
    [string]$Output = (Join-Path $PSScriptRoot 'artifacts'),
    [string]$Dotnet = 'dotnet'
)
$ErrorActionPreference = 'Stop'
$version = '0.2.0-dev.33.33'
if (!$Feed) { $Feed = Join-Path $PSScriptRoot '.kiln-feed' }
$Feed = [IO.Path]::GetFullPath($Feed)
$Output = [IO.Path]::GetFullPath($Output)
$packages = @{
    'Kiln.Api' = '2b34e17a606748e749ab8d2650fe8c302c44af6ee0243e7be58bb50b715580a0'
    'Kiln.Sdk' = '1c8616105bd79e2b20151ad816d0f9fe75c958e92282345072e4fe3f67372bdd'
}
[void][IO.Directory]::CreateDirectory($Feed)
foreach ($package in $packages.Keys) {
    $file = "$package.$version.nupkg"
    $path = Join-Path $Feed $file
    if (!(Test-Path -LiteralPath $path)) {
        Invoke-WebRequest -Uri "https://github.com/frostdev-ops/kiln/releases/download/v$version/$file" -OutFile $path
    }
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $packages[$package]) {
        throw "Unexpected SHA-256 for $file. Check the official release before continuing."
    }
}
$previous = $env:KILN_FEED
try {
    $env:KILN_FEED = $Feed
    & $Dotnet run --project "$PSScriptRoot/tests/Checks.csproj" -c Release -p:NuGetAudit=false --artifacts-path "$Output/checks"
    if ($LASTEXITCODE) { throw 'Provisions checks failed.' }
    & $Dotnet build "$PSScriptRoot/src/EmbervaleProvisions.csproj" -c Release -p:NuGetAudit=false --artifacts-path "$Output/build" -t:KilnPack "-p:KilnPackageOutputPath=$Output/package"
    if ($LASTEXITCODE) { throw 'Kiln packaging failed.' }
    Get-ChildItem -LiteralPath "$Output/package" -File | Get-FileHash -Algorithm SHA256
} finally { $env:KILN_FEED = $previous }
