#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$DotNet = 'dotnet',
    [string]$SdkAssetDirectory,
    [string]$ArtifactsDirectory
)

$ErrorActionPreference = 'Stop'
$mod = Split-Path -Parent $PSScriptRoot
$repo = Split-Path -Parent (Split-Path -Parent $mod)
$src = Join-Path $mod 'src'
$project = Join-Path $src 'EmbervaleLootMultipliers.csproj'
$metadata = ([xml](Get-Content -LiteralPath $project -Raw)).Project.PropertyGroup
$id = $metadata.KilnModId
$version = $metadata.Version
$work = Join-Path $mod '.work'
$dist = Join-Path (Split-Path -Parent $repo) "dist/$id"
$output = if ($ArtifactsDirectory) {
    $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ArtifactsDirectory)
} else { $dist }
$output = [IO.Path]::GetFullPath($output)
if ($output -ne $dist -and !$output.StartsWith($work + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Use the central distribution directory or an output under the project .work directory.'
}
$package = Join-Path $output "$id-$version.kiln"
if (Test-Path -LiteralPath $package) { throw "Package already exists: $package" }
if (Test-Path -LiteralPath $DotNet) { $DotNet = (Resolve-Path -LiteralPath $DotNet).Path }
if ($SdkAssetDirectory) { $SdkAssetDirectory = (Resolve-Path -LiteralPath $SdkAssetDirectory).Path }

$pins = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'kiln-dependencies.json') | ConvertFrom-Json -AsHashtable
$feed = Join-Path $mod '.deps/feed'
[IO.Directory]::CreateDirectory($feed) | Out-Null
foreach ($entry in $pins.packages.GetEnumerator()) {
    $file = Join-Path $feed $entry.Key
    if (!(Test-Path -LiteralPath $file)) {
        $pending = "$file.$([Guid]::NewGuid().ToString('N')).tmp"
        try {
            if ($SdkAssetDirectory) {
                Copy-Item -LiteralPath (Join-Path $SdkAssetDirectory $entry.Key) -Destination $pending
            } else {
                Invoke-WebRequest -Uri "$($pins.releaseUrl)/$($entry.Key)" -OutFile $pending
            }
            if ((Get-FileHash -LiteralPath $pending).Hash -ne $entry.Value) { throw "Incorrect SHA-256 for $($entry.Key)" }
            [IO.File]::Move($pending, $file)
        } finally { [IO.File]::Delete($pending) }
    }
    if ((Get-FileHash -LiteralPath $file).Hash -ne $entry.Value) { throw "Incorrect SHA-256 for $file" }
}

$previous = @{}
$variables = @{
    NUGET_PACKAGES = (Join-Path $mod '.deps/nuget')
    NUGET_SCRATCH = (Join-Path $work 'nuget-scratch')
    DOTNET_CLI_HOME = (Join-Path $work 'dotnet')
    DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = '0'
    DOTNET_NOLOGO = '1'
}
foreach ($entry in $variables.GetEnumerator()) {
    $previous[$entry.Key] = [Environment]::GetEnvironmentVariable($entry.Key)
    [Environment]::SetEnvironmentVariable($entry.Key, $entry.Value)
}
Push-Location $src
try {
    $build = & $DotNet build $project -c Release --nologo '-t:Build;_KilnModFiles' '-getItem:_KilnModFile' '-getProperty:TargetDir' --disable-build-servers
    if ($LASTEXITCODE -ne 0) { throw ($build -join "`n") }
    $payload = ($build -join "`n") | ConvertFrom-Json
} finally {
    Pop-Location
    foreach ($entry in $previous.GetEnumerator()) { [Environment]::SetEnvironmentVariable($entry.Key, $entry.Value) }
}

$files = [ordered]@{}
foreach ($file in $payload.Items._KilnModFile) {
    $name = [IO.Path]::GetRelativePath($payload.Properties.TargetDir, $file.FullPath).Replace('\','/')
    if ($name -like '*.pdb') { continue }
    if ($name -notin @('EmbervaleLootMultipliers.dll', 'kiln.mod.json', 'kiln.gametypes.json')) {
        throw "Unexpected SDK payload: $name"
    }
    $files.Add($name, $file.FullPath)
}
$manifest = Get-Content -LiteralPath $files['kiln.mod.json'] -Raw | ConvertFrom-Json -AsHashtable
if ($manifest.id -cne $id -or $manifest.name -cne $metadata.KilnModName -or $manifest.version -cne $version -or
    $manifest.apiVersion -cne '0.2.81' -or $manifest.side -cne 'both' -or $manifest.clients -cne 'none' -or
    $manifest.entryAssembly -cne 'EmbervaleLootMultipliers.dll' -or !$files.Contains($manifest.entryAssembly) -or
    'Kelaren' -cnotin @($manifest.authors) -or $manifest.license -cne 'MIT' -or
    $manifest.incompatible['loot-overhaul'] -cne '*' -or $manifest.dependencies.Count -ne 1 -or
    $manifest.dependencies['kiln'] -cne ('>=' + $pins.version) -or
    !$manifest.kilnBuild.version.StartsWith($pins.version + '+')) {
    throw 'Unexpected SDK manifest.'
}
$files['LICENSE'] = Join-Path $repo 'LICENSE'
$files['README.md'] = Join-Path $mod 'README.md'
$example = "$id-server.example.json"
$files["config/$example"] = Join-Path $mod "config/$example"

[IO.Directory]::CreateDirectory($output) | Out-Null
$pending = Join-Path $output "$id-$version.$([Guid]::NewGuid().ToString('N')).tmp"
try {
    $archive = [IO.Compression.ZipFile]::Open($pending, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($file in $files.GetEnumerator()) {
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.Value, $file.Key)
        }
    } finally { $archive.Dispose() }
    $archive = [IO.Compression.ZipFile]::OpenRead($pending)
    try {
        if (Compare-Object @($files.Keys | Sort-Object) @($archive.Entries.FullName | Sort-Object) -CaseSensitive) {
            throw 'The packaged files differ from the verified payload.'
        }
        foreach ($entry in $archive.Entries) {
            $stream = $entry.Open()
            try {
                if ((Get-FileHash -InputStream $stream).Hash -ne (Get-FileHash -LiteralPath $files[$entry.FullName]).Hash) {
                    throw "The packaged bytes differ for $($entry.FullName)."
                }
            } finally { $stream.Dispose() }
        }
    } finally { $archive.Dispose() }
    [IO.File]::Move($pending, $package)
} finally { [IO.File]::Delete($pending) }
Get-FileHash -LiteralPath $package
