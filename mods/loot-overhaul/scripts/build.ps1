#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$DotNet = 'dotnet',
    [string]$SdkAssetDirectory,
    [string]$TestHostDirectory,
    [string]$ArtifactsDirectory,
    [switch]$ManagedOnly
)

$ErrorActionPreference = 'Stop'
$mod = Split-Path -Parent $PSScriptRoot
$src = Join-Path $mod 'src'
$artifacts = if ($ArtifactsDirectory) {
    $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ArtifactsDirectory)
} else {
    Join-Path $mod 'artifacts'
}
$staging = Join-Path $artifacts ('staging-' + [Guid]::NewGuid().ToString('N'))
$priorPackages = $env:NUGET_PACKAGES
$dependencies = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'kiln-dependencies.json') -Raw | ConvertFrom-Json
if ($TestHostDirectory) { $TestHostDirectory = (Resolve-Path -LiteralPath $TestHostDirectory).Path }
if (Test-Path -LiteralPath $DotNet) { $DotNet = (Resolve-Path -LiteralPath $DotNet).Path }

if (!$ManagedOnly) {
    if (!$IsWindows) { throw 'The native companion requires the Windows x64 MSVC toolchain. Use -ManagedOnly to build just the .kiln package.' }
    if ($env:VSCMD_ARG_TGT_ARCH -ne 'x64' -or !(Get-Command cl.exe -ErrorAction SilentlyContinue)) {
        $locator = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
        if (!(Test-Path -LiteralPath $locator)) { throw 'Install Visual Studio Build Tools with Desktop development with C++.' }
        $installation = & $locator -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
        if (!$installation) { throw 'The Visual Studio x64 C++ toolchain was not found.' }
        Import-Module (Join-Path $installation 'Common7/Tools/Microsoft.VisualStudio.DevShell.dll')
        Enter-VsDevShell -VsInstallPath $installation -SkipAutomaticLocation -DevCmdArguments '-arch=x64 -host_arch=x64' | Out-Null
    }
}

& (Join-Path $PSScriptRoot 'get-kiln-sdk.ps1') -AssetDirectory $SdkAssetDirectory
try {
    $env:NUGET_PACKAGES = Join-Path $mod '.deps/nuget'
    $project = Join-Path $src 'LootOverhaul.csproj'
    Push-Location $src
    try {
        & $DotNet build $project -c Release -t:KilnDeploy "-p:KilnModsDir=$staging" --nologo
        if ($LASTEXITCODE -ne 0) { throw 'Managed build failed.' }
    } finally { Pop-Location }

    $payload = Join-Path $staging 'loot-overhaul'
    $manifest = Get-Content -LiteralPath (Join-Path $payload 'kiln.mod.json') -Raw | ConvertFrom-Json
    $license = Join-Path $mod '../../LICENSE'
    if (Test-Path -LiteralPath $license) { Copy-Item -LiteralPath $license -Destination $payload }

    if (!$ManagedOnly) {
        $headers = Join-Path $env:NUGET_PACKAGES "kiln.sdk/$($dependencies.version)/native/include"
        $native = Join-Path $src 'native'
        $dll = Join-Path $staging 'ember-crucible-native.dll'
        & cl.exe /nologo /LD /std:c++20 /O2 /EHsc /MT "/I$headers" (Join-Path $native 'ember-crucible-native.cpp') `
            "/Fo$(Join-Path $staging 'ember-crucible-native.obj')" "/Fe$dll" /link "/IMPLIB:$(Join-Path $staging 'ember-crucible-native.lib')"
        if ($LASTEXITCODE -ne 0) { throw 'Native build failed.' }

        if ($TestHostDirectory) {
            $probe = Join-Path $staging 'crucible-bridge-test.exe'
            & cl.exe /nologo /std:c++20 /EHsc /MT "/I$headers" "/I$native" (Join-Path $mod 'tests/crucible-bridge-test.cpp') `
                "/Fo$(Join-Path $staging 'crucible-bridge-test.obj')" "/Fe$probe"
            if ($LASTEXITCODE -ne 0) { throw 'Native test build failed.' }
            & $probe
            if ($LASTEXITCODE -ne 0) { throw 'Native bridge test failed.' }
        }

        $destination = Join-Path $artifacts 'kiln/native/ember-crucible-native'
        New-Item -ItemType Directory -Path $destination -Force | Out-Null
        Copy-Item -LiteralPath $dll,(Join-Path $native 'native.json') -Destination $destination -Force
        if (Test-Path -LiteralPath $license) { Copy-Item -LiteralPath $license -Destination $destination -Force }
    }

    if ($TestHostDirectory) {
        $tests = Join-Path $mod 'tests/bonus/BonusChecks.csproj'
        & $DotNet run --project $tests -c Release -- $TestHostDirectory (Join-Path $payload $manifest.entryAssembly)
        if ($LASTEXITCODE -ne 0) { throw 'Personal bonus gear tests failed.' }
    }

    $package = Join-Path $artifacts "$($manifest.id)-$($manifest.version).kiln"
    $temporary = Join-Path $staging 'managed.kiln'
    $archive = [IO.Compression.ZipFile]::Open($temporary, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($file in Get-ChildItem -LiteralPath $payload -Recurse -File) {
            $entry = [IO.Path]::GetRelativePath($payload, $file.FullName).Replace('\', '/')
            if ($entry.StartsWith('assets/cooked/') -or $file.Extension -eq '.pdb') { continue }
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, $entry, 'Optimal') | Out-Null
        }
    } finally { $archive.Dispose() }
    [IO.File]::Move($temporary, $package, $true)
    Write-Host "Built $package"
} finally {
    $env:NUGET_PACKAGES = $priorPackages
    if (Test-Path -LiteralPath $staging) {
        $parent = (Resolve-Path -LiteralPath $artifacts).Path
        $temporary = (Resolve-Path -LiteralPath $staging).Path
        if ((Split-Path -Parent $temporary) -ne $parent -or (Split-Path -Leaf $temporary) -notlike 'staging-*') {
            throw 'The staging directory is outside the artifact directory.'
        }
        Remove-Item -LiteralPath $temporary -Recurse -Force
    }
}
