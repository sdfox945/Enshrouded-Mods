[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $KilnHostDir,
    [Parameter(Mandatory)]
    [string] $KilnNativeAbi,
    [string] $DotNet = 'dotnet',
    [string] $Compiler = 'cl.exe',
    [string] $OutputDirectory = "$PSScriptRoot/dist",
    [switch] $ClientOnly
)

$ErrorActionPreference = 'Stop'
$hostDir = (Resolve-Path -LiteralPath $KilnHostDir).Path
$manifest = Get-Content -LiteralPath "$PSScriptRoot/client/kiln.mod.json" -Raw | ConvertFrom-Json
$companion = Get-Content -LiteralPath "$PSScriptRoot/native/native.json" -Raw | ConvertFrom-Json
$version = $manifest.version
if ($companion.version -ne $version) {
    throw 'The client and client support manifests must use the same release version.'
}

$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$clientZip = Join-Path $output "Embervale-Minimap-$version-Client.zip"
$archives = @($clientZip)
$projects = @('client/EmbervaleMinimap.csproj')
if (!$ClientOnly) {
    $relay = Get-Content -LiteralPath "$PSScriptRoot/server/kiln.mod.json" -Raw | ConvertFrom-Json
    $serverZip = Join-Path $output "Embervale-Minimap-$($relay.version)-Dedicated-Server.zip"
    $archives += $serverZip
    $projects += 'server/EmbervaleMinimap.Server.csproj'
}
foreach ($zip in $archives) {
    if (Test-Path -LiteralPath $zip) { throw "Choose a new output folder. An archive already exists at $zip" }
}

$work = Join-Path "$PSScriptRoot/.out" ("release-" + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $work,$output -Force
$artifacts = Join-Path $work 'dotnet'
foreach ($project in $projects) {
    & $DotNet build "$PSScriptRoot/$project" -c Release --artifacts-path $artifacts "-p:KilnHostDir=$hostDir" --disable-build-servers
    if ($LASTEXITCODE -ne 0) { throw "Could not build $project" }
}

& "$PSScriptRoot/scripts/Build-ClientSupport.ps1" -KilnNativeAbi $KilnNativeAbi -OutputDirectory $work -Compiler $Compiler

$clientPayload = Join-Path $work "client/embervale-minimap"
$nativePayload = Join-Path $work "client/embervale-minimap-client-support"
$payloads = @($clientPayload, $nativePayload)
$null = New-Item -ItemType Directory -Force -Path $payloads
$clientBuild = Join-Path $artifacts 'bin/EmbervaleMinimap/release'
foreach ($file in 'kiln.mod.json','kiln.programs.json','EmbervaleMinimap.dll','EmbervaleMinimap.deps.json') {
    Copy-Item -LiteralPath (Join-Path $clientBuild $file) -Destination $clientPayload
}
Copy-Item -LiteralPath "$PSScriptRoot/client/art" -Destination $clientPayload -Recurse
Copy-Item -LiteralPath "$PSScriptRoot/native/native.json",(Join-Path $work $companion.dlls[0]) -Destination $nativePayload
if (!$ClientOnly) {
    $relayPayload = Join-Path $work "server/embervale-minimap-server"
    $null = New-Item -ItemType Directory -Force -Path $relayPayload
    $relayBuild = Join-Path $artifacts 'bin/EmbervaleMinimap.Server/release'
    foreach ($file in 'kiln.mod.json','EmbervaleMinimap.Server.dll','EmbervaleMinimap.Server.deps.json') {
        Copy-Item -LiteralPath (Join-Path $relayBuild $file) -Destination $relayPayload
    }
    $payloads += $relayPayload
}
foreach ($folder in $payloads) {
    Copy-Item -LiteralPath "$PSScriptRoot/client/mod-icon.png","$PSScriptRoot/LICENSE.txt","$PSScriptRoot/THIRD-PARTY-NOTICES.txt" -Destination $folder
}

[IO.Compression.ZipFile]::CreateFromDirectory((Join-Path $work 'client'), $clientZip)
if (!$ClientOnly) {
    [IO.Compression.ZipFile]::CreateFromDirectory((Join-Path $work 'server'), $serverZip)
}
Get-Item -LiteralPath $archives
