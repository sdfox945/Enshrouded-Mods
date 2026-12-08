#Requires -Version 7.0
[CmdletBinding(DefaultParameterSetName = 'Build')]
param(
    [string]$ArtifactsDirectory,
    [Parameter(ParameterSetName = 'Build')][switch]$Package,
    [Parameter(Mandatory, ParameterSetName = 'Lab')][switch]$IncludeLabTests
)

$ErrorActionPreference = 'Stop'
$modRoot = Split-Path $PSScriptRoot -Parent
$artifacts = if ($ArtifactsDirectory) {
    $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ArtifactsDirectory)
} else {
    Join-Path $modRoot 'artifacts'
}
$project = Join-Path $modRoot 'src/SkillPointRewards.csproj'
$configuration = 'Release'
$buildFolder = if ($IncludeLabTests) { 'lab-build' } else { 'build' }
$output = Join-Path $artifacts $buildFolder
$buildArgs = @('build', $project, '-c', $configuration, '-o', $output)
if ($IncludeLabTests) { $buildArgs += '-p:SkillPointLabTests=true' }

Push-Location $modRoot
try {
    & dotnet @buildArgs
    if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE." }
} finally {
    Pop-Location
}
if (!$Package) { return }

$manifest = Get-Content -LiteralPath (Join-Path $output 'kiln.mod.json') -Raw | ConvertFrom-Json
$release = Join-Path $artifacts "release/$($manifest.version)"
$null = New-Item -ItemType Directory $release -Force
$packageName = "Skill-Point-Rewards-$($manifest.version)"
$files = @('kiln.mod.json', $manifest.entryAssembly, $manifest.icon, 'INSTALL.txt', 'SOFTWARE-LICENSE-MIT.txt')

function Write-ReleaseArchive([string]$Path, [string]$Prefix) {
    $fileStream = [IO.File]::Create($Path)
    try {
        $archive = [IO.Compression.ZipArchive]::new($fileStream, [IO.Compression.ZipArchiveMode]::Create)
        try {
            foreach ($fileName in $files) {
                $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                    $archive, (Join-Path $output $fileName), "$Prefix$fileName", [IO.Compression.CompressionLevel]::Optimal)
            }
            if ($Prefix) {
                $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                    $archive, (Join-Path $modRoot 'docs/INSTALL-NEXUS.txt'), 'INSTALL-NEXUS.txt',
                    [IO.Compression.CompressionLevel]::Optimal)
            }
        } finally {
            $archive.Dispose()
        }
    } finally {
        $fileStream.Dispose()
    }
}

$kilnArchive = Join-Path $release "$packageName.kiln"
$nexusZip = Join-Path $release "$packageName.zip"
Write-ReleaseArchive $kilnArchive ''
Write-ReleaseArchive $nexusZip "$($manifest.id)/"
Get-FileHash -LiteralPath $nexusZip, $kilnArchive | ForEach-Object {
    '{0}  {1}' -f $_.Hash.ToLowerInvariant(), (Split-Path $_.Path -Leaf)
} | Set-Content -LiteralPath (Join-Path $release 'SHA256SUMS.txt') -Encoding ascii
Write-Output "Release files are in $release"
