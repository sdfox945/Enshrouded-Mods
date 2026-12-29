#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string]$Package,
    [Parameter(Mandatory)] [string]$KilnHost,
    [Parameter(Mandatory)] [string]$KilnTestSupport,
    [string]$DotNet = 'dotnet',
    [string]$ReferencePackage,
    [string]$LegacyExample,
    [string]$UpgradeArchives
)

$ErrorActionPreference = 'Stop'
$mod = Split-Path -Parent $PSScriptRoot
$Package = (Resolve-Path -LiteralPath $Package).Path
$KilnHost = (Resolve-Path -LiteralPath $KilnHost).Path
$KilnTestSupport = (Resolve-Path -LiteralPath $KilnTestSupport).Path
if (Test-Path -LiteralPath $DotNet) { $DotNet = (Resolve-Path -LiteralPath $DotNet).Path }
if ($ReferencePackage) { $ReferencePackage = (Resolve-Path -LiteralPath $ReferencePackage).Path }
if ($LegacyExample) { $LegacyExample = (Resolve-Path -LiteralPath $LegacyExample).Path }

$run = Join-Path $mod ".work/test-$([Guid]::NewGuid().ToString('N'))"
[IO.Directory]::CreateDirectory($run) | Out-Null
$pinnedFeed = Join-Path $mod '.deps/feed'
$example = Join-Path $mod 'config/embervale-loot-multipliers-server.example.json'
if (!$LegacyExample) {
    $legacy = Get-Content -LiteralPath $example -Raw | ConvertFrom-Json -AsHashtable
    $legacy.crucible = @{ enabled = $true; stationCost = 1 }
    $LegacyExample = Join-Path $run 'synthetic-legacy.example.json'
    $legacy | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $LegacyExample
}
if ($UpgradeArchives) {
    $source = (Resolve-Path -LiteralPath $UpgradeArchives).Path
    $upgrade = Join-Path $run 'standalone-upgrades'
    [IO.Directory]::CreateDirectory($upgrade) | Out-Null
    foreach ($version in '0.8.0-dev.1','0.9.0-dev.1','0.9.0-dev.2','0.9.0-dev.3','0.9.1-dev.1','0.9.1-dev.2','0.9.1-dev.3') {
        $archive = [IO.Compression.ZipFile]::OpenRead((Join-Path $source "embervale-loot-multipliers-$version.kiln"))
        try {
            $entry = $archive.GetEntry('config/embervale-loot-multipliers-server.example.json')
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $upgrade "$version.json"), $false)
        } finally { $archive.Dispose() }
    }
}

$env:DOTNET_CLI_HOME = Join-Path $mod '.work/dotnet'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = '0'
$env:DOTNET_NOLOGO = '1'
$env:NUGET_PACKAGES = Join-Path $mod '.deps/nuget'
$env:NUGET_SCRATCH = Join-Path $mod '.work/nuget-scratch'
$checks = Join-Path $mod 'tests/LootChecks.csproj'
$replay = Join-Path $mod 'tests/replay/ReplayChecks.csproj'
foreach ($project in $checks, $replay) {
    & $DotNet build $project -c Release --source $pinnedFeed --nologo --disable-build-servers "-p:KilnHost=$KilnHost" "-p:KilnTestSupport=$KilnTestSupport"
    if ($LASTEXITCODE -ne 0) { throw "Check build failed: $project" }
}
$checksDll = Join-Path $mod 'tests/bin/Release/net10.0/LootChecks.dll'
$replayDll = Join-Path $mod 'tests/replay/bin/Release/net10.0/ReplayChecks.dll'

function Invoke-LootChecks([string]$Archive, [string]$Prefix) {
    $zip = [IO.Compression.ZipFile]::OpenRead($Archive)
    try {
        $reader = [IO.StreamReader]::new($zip.GetEntry('kiln.mod.json').Open())
        try { $assembly = ($reader.ReadToEnd() | ConvertFrom-Json).entryAssembly }
        finally { $reader.Dispose() }
        if ($assembly -notin 'EmbervaleLootMultipliers.dll','LootOverhaul.dll') { throw 'Unexpected loot assembly.' }
        $path = Join-Path $run ($Prefix + $assembly)
        [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry($assembly), $path)
    }
    finally { $zip.Dispose() }
    [string[]]$extras = @()
    if ($UpgradeArchives -and !$Prefix) { $extras += $upgrade }
    & $DotNet $checksDll $KilnHost $path $example $run $LegacyExample @extras
    if ($LASTEXITCODE -ne 0) { throw "Configuration and reward checks failed: $Prefix" }
    foreach ($lane in 'dedicated', 'hosted', '1x', 'registry', 'disabled', 'hives', 'bonus') {
        & $DotNet $replayDll $Archive "$Prefix$lane" $run
        if ($LASTEXITCODE -ne 0) { throw "Replay failed: $Prefix$lane" }
    }
    if (!$Prefix) {
        & $DotNet $replayDll $Archive 'settings-v9' $run
        if ($LASTEXITCODE -ne 0) { throw 'Settings and production replay failed.' }
        foreach ($lane in 'mining', 'joined-settings') {
            & $DotNet $replayDll $Archive $lane $run
            if ($LASTEXITCODE -ne 0) { throw "Replay failed: $lane" }
        }
    }
}

Invoke-LootChecks $Package ''
if ($ReferencePackage) { Invoke-LootChecks $ReferencePackage 'reference-' }
Write-Output "Offline fixtures: $run"
