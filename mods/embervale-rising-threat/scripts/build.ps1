#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$DotNet = 'dotnet',
    [string]$Feed,
    [string]$ValidatorArchive,
    [switch]$CheckOnly,
    [switch]$EligibilityAddendum,
    [switch]$DiscoveryFix,
    [switch]$CombatEligibility
)

$ErrorActionPreference = 'Stop'
if (@($EligibilityAddendum, $DiscoveryFix, $CombatEligibility).Where({ $_.IsPresent }).Count -gt 1) {
    throw 'Select one private package output folder.'
}
$mod = Split-Path -Parent $PSScriptRoot
$repo = Split-Path -Parent (Split-Path -Parent $mod)
$workspace = Split-Path -Parent $repo
$project = Join-Path $mod 'src/EmbervaleRisingThreat.csproj'
$metadata = ([xml](Get-Content -LiteralPath $project -Raw)).Project.PropertyGroup
$id = $metadata.KilnModId
$version = $metadata.Version
$kiln = '0.2.0-dev.33.42'
$api = '0.2.81'
$minimum = '0.2.0-dev.33.40'

if (!$Feed) { $Feed = Join-Path $workspace "dependencies/kiln/$kiln/feed" }
$Feed = (Resolve-Path -LiteralPath $Feed).Path
if (Test-Path -LiteralPath $DotNet) { $DotNet = (Resolve-Path -LiteralPath $DotNet).Path }
$pins = @{
    'kiln.api' = 'eb480772a0ec42dc21770e37ce61a6fa224a54e25fdfe01de5b02640faf85c33'
    'kiln.sdk' = '5857b64585397c1efcc75bd8d987a8a9990d1f4e95c1d56200ad99ff974e8aa8'
}
foreach ($pin in $pins.GetEnumerator()) {
    $archive = "$($pin.Key).$kiln.nupkg"
    $path = Join-Path $Feed $archive
    if (!(Test-Path -LiteralPath $path)) { $path = Join-Path $Feed "$($pin.Key)/$kiln/$archive" }
    if ((Get-FileHash -LiteralPath $path).Hash -ne $pin.Value) { throw "Incorrect SHA-256 for $archive." }
}

# Reuse the official managed validator and its service dependencies in the local
# test cache. This never runs the game or deploys a runtime.
if (!$ValidatorArchive) { $ValidatorArchive = Join-Path $workspace "dependencies/kiln/$kiln/windows/kiln-runtime-$kiln.zip" }
$runtimeHash = 'ad33da7e4fa4720b862e6a6ff3f9bc495c2053860ef6f039e0106d2939467b35'
$validatorHost = Join-Path $mod '.out/server-ui-validator-33.42'
$runtimePath = (Resolve-Path -LiteralPath $ValidatorArchive).Path
if ((Get-FileHash -LiteralPath $runtimePath).Hash -ne $runtimeHash) { throw 'Incorrect official validator archive SHA-256.' }
[IO.Directory]::CreateDirectory($validatorHost) | Out-Null
$runtime = [IO.Compression.ZipFile]::OpenRead($runtimePath)
try {
    foreach ($name in @('Kiln.Api.dll', 'Kiln.Blocks.dll')) {
        if (!$runtime.GetEntry("kiln/host/$name")) { throw "Validator assembly missing from runtime: $name" }
    }
    foreach ($entry in $runtime.Entries | Where-Object FullName -CMatch '^kiln/host/Kiln\.[A-Za-z0-9.]+\.dll$') {
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $validatorHost $entry.Name), $true)
    }
} finally { $runtime.Dispose() }

$old = @{}
$environment = @{
    RISING_THREAT_FEED = $Feed
    RISING_THREAT_VALIDATOR_HOST = $validatorHost
    NUGET_PACKAGES = (Join-Path $mod '.out/packages')
    NUGET_SCRATCH = (Join-Path $mod '.out/nuget-scratch')
    DOTNET_CLI_HOME = (Join-Path $mod '.out/home')
    DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = '0'
    DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    DOTNET_NOLOGO = '1'
}
foreach ($entry in $environment.GetEnumerator()) {
    $old[$entry.Key] = [Environment]::GetEnvironmentVariable($entry.Key)
    [Environment]::SetEnvironmentVariable($entry.Key, $entry.Value)
}

# The collection checkout uses SHA-256 Git objects. The installed SourceLink validator accepts SHA-1 only.
$buildOptions = @('-p:EnableSourceLink=false', '-p:EnableSourceControlManagerQueries=false', '--disable-build-servers')
try {
    & $DotNet run --project (Join-Path $mod 'tests/RisingThreatChecks.csproj') -c Release @buildOptions
    if ($LASTEXITCODE -ne 0) { throw 'Offline checks failed.' }

    $result = & $DotNet build $project -c Release @buildOptions '-t:Build;_KilnModFiles' '-getItem:_KilnModFile' '-getProperty:TargetDir'
    if ($LASTEXITCODE -ne 0) { throw ($result -join "`n") }
    $build = ($result -join "`n") | ConvertFrom-Json
} finally {
    foreach ($entry in $old.GetEnumerator()) {
        [Environment]::SetEnvironmentVariable($entry.Key, $entry.Value)
    }
}

$files = [ordered]@{}
foreach ($file in $build.Items._KilnModFile) {
    $name = [IO.Path]::GetRelativePath($build.Properties.TargetDir, $file.FullPath).Replace('\','/')
    if ($name -like '*.pdb') { continue }
    if ($name -cnotin @('EmbervaleRisingThreat.dll', 'kiln.mod.json')) { throw "Unexpected SDK payload $name." }
    $files.Add($name, $file.FullPath)
}
$manifest = Get-Content -Raw -LiteralPath $files['kiln.mod.json'] | ConvertFrom-Json -AsHashtable
if ($manifest.id -cne $id -or $manifest.name -cne $metadata.KilnModName -or
    $manifest.version -cne $version -or $manifest.apiVersion -cne $api -or
    $manifest.side -cne 'server' -or $manifest.clients -cne 'none' -or
    $manifest.entryAssembly -cne 'EmbervaleRisingThreat.dll' -or !$files.Contains($manifest.entryAssembly) -or
    $manifest.dependencies.Count -ne 1 -or $manifest.dependencies.kiln -cne ">=$minimum" -or
    !$manifest.kilnBuild.version.StartsWith("$kiln+") -or $manifest.kilnBuild.api -cne '0.2.82' -or $manifest.license -cne 'MIT') {
    throw 'Generated Kiln manifest did not match the pinned package contract.'
}
Write-Output "Managed build and manifest verified (SDK $kiln / declared API $api / runtime floor $minimum)."
if ($CheckOnly) { return }

$files['LICENSE'] = Join-Path $repo 'LICENSE'
$files['README.md'] = Join-Path $mod 'README.md'
$files["config/$id-server.example.json"] = Join-Path $mod "config/$id-server.example.json"
$output = Join-Path $workspace "dist/$id"
if ($EligibilityAddendum) { $output = Join-Path $output 'rc1-eligibility-addendum' }
if ($DiscoveryFix) { $output = Join-Path $output 'rc1-discovery-fix' }
if ($CombatEligibility) { $output = Join-Path $output 'rc1-combat-eligibility' }
[IO.Directory]::CreateDirectory($output) | Out-Null
$package = Join-Path $output "$id-$version.kiln"
if (Test-Path -LiteralPath $package) { throw "Package already exists at $package." }
$pending = Join-Path $output ".$id.$([Guid]::NewGuid().ToString('N')).tmp"
try {
    $zip = [IO.Compression.ZipFile]::Open($pending, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($name in ($files.Keys | Sort-Object -CaseSensitive)) {
            $entry = $zip.CreateEntry($name, [IO.Compression.CompressionLevel]::Optimal)
            $entry.LastWriteTime = [DateTimeOffset]::new(2000, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
            $source = [IO.File]::OpenRead($files[$name])
            try {
                $stream = $entry.Open()
                try { $source.CopyTo($stream) } finally { $stream.Dispose() }
            } finally { $source.Dispose() }
        }
    } finally { $zip.Dispose() }
    $zip = [IO.Compression.ZipFile]::OpenRead($pending)
    try {
        if (Compare-Object @($files.Keys | Sort-Object) @($zip.Entries.FullName | Sort-Object) -CaseSensitive) {
            throw 'Package members differ from the verified payload.'
        }
        foreach ($entry in $zip.Entries) {
            $stream = $entry.Open()
            try {
                if ((Get-FileHash -InputStream $stream).Hash -ne (Get-FileHash -LiteralPath $files[$entry.FullName]).Hash) {
                    throw "Package member bytes differ for $($entry.FullName)."
                }
            } finally { $stream.Dispose() }
        }
    } finally { $zip.Dispose() }
    [IO.File]::Move($pending, $package)
} finally { [IO.File]::Delete($pending) }

[pscustomobject]@{ Path = $package; Bytes = (Get-Item -LiteralPath $package).Length; SHA256 = (Get-FileHash -LiteralPath $package).Hash }
