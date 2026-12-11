[CmdletBinding()]
param([string] $Archive)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
[xml] $project = Get-Content -LiteralPath (Join-Path $root 'src/GliderUpdraft.csproj') -Raw
$properties = $project.Project.PropertyGroup
$id = $properties.KilnModId
$version = $properties.Version
if (!$Archive) {
    $Archive = Join-Path $root "dist/$id-$version.kiln"
}
$archivePath = (Resolve-Path -LiteralPath $Archive).Path
$package = [IO.Compression.ZipFile]::OpenRead($archivePath)

try {
    $manifestPath = 'kiln.mod.json'
    $entryAssembly = 'GliderUpdraft.dll'
    $licensePath = 'SOFTWARE-LICENSE-MIT.txt'
    $expected = @($manifestPath, $entryAssembly, $licensePath, 'GliderUpdraft.pdb')
    $files = @($package.Entries | Where-Object Name)
    if (@($files | Where-Object FullName -CNotIn $expected).Count -gt 0 -or
        @($files | Group-Object FullName | Where-Object Count -gt 1).Count -gt 0 -or
        !$package.GetEntry($entryAssembly) -or !$package.GetEntry($manifestPath) -or !$package.GetEntry($licensePath)) {
        throw "Unexpected archive layout in $archivePath"
    }

    $licenseReader = [IO.StreamReader]::new($package.GetEntry($licensePath).Open())
    try {
        $expectedLicense = Get-Content -Raw -LiteralPath (Join-Path $root '../../LICENSE')
        if ($licenseReader.ReadToEnd() -cne $expectedLicense) { throw 'The packaged software license differs from the repository license.' }
    } finally {
        $licenseReader.Dispose()
    }

    $reader = [IO.StreamReader]::new($package.GetEntry($manifestPath).Open())
    try {
        $manifest = $reader.ReadToEnd() | ConvertFrom-Json -AsHashtable
    } finally {
        $reader.Dispose()
    }

    $kilnDependency = ($project.Project.ItemGroup.KilnDependency | Where-Object Include -EQ 'kiln').Version
    if ($manifest.id -cne $id -or $manifest.version -cne $version -or
        $manifest.name -cne $properties.KilnModName -or
        $manifest.entryAssembly -cne 'GliderUpdraft.dll' -or
        $manifest.side -cne $properties.KilnSide -or $manifest.clients -cne $properties.KilnClients -or
        $manifest.dependencies.kiln -cne $kilnDependency) {
        throw 'The packaged manifest differs from the project settings.'
    }
} finally {
    $package.Dispose()
}

"Verified $id $version package at $archivePath"
