#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$DotNet = 'dotnet',
    [string]$SdkAssetDirectory,
    [string]$TestHostDirectory,
    [string]$ArtifactsDirectory,
    [string]$CompilationDirectory,
    [switch]$ManagedOnly,
    [switch]$KeepGenerated
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'package-files.ps1')
$mod = Split-Path -Parent $PSScriptRoot
$src = Join-Path $mod 'src'
$artifacts = if ($ArtifactsDirectory) {
    $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ArtifactsDirectory)
} else {
    Join-Path $mod 'artifacts'
}
$artifacts = [IO.Path]::GetFullPath($artifacts)
Assert-ReforgedOutputPath $artifacts
$compilation = @()
if ($CompilationDirectory) {
    $CompilationDirectory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($CompilationDirectory)
    Assert-ReforgedOutputPath $CompilationDirectory
    $compilation = @('--artifacts-path', $CompilationDirectory)
}
$job = [Guid]::NewGuid().ToString('N')
$staging = Join-Path $artifacts "staging-$job"
$version = ([xml](Get-Content -LiteralPath "$src/EmbervaleReforged.csproj" -Raw)).Project.PropertyGroup.Version
$package = Join-Path $artifacts "embervale-reforged-$version.kiln"
$destination = Join-Path $artifacts 'kiln/native/ember-crucible-native'
$license = [IO.Path]::GetFullPath((Join-Path $mod '../../LICENSE'))
if (!(Test-Path -LiteralPath $license -PathType Leaf)) { throw 'Missing repository license.' }
if ((Test-Path -LiteralPath $package) -or (!$ManagedOnly -and (Test-Path -LiteralPath $destination))) {
    throw 'Build output already exists. Use a fresh -ArtifactsDirectory to preserve previous candidates.'
}
if (!$ManagedOnly) { Assert-ReforgedOutputPath $destination }
$tracked = @{}
function Register-ReforgedIntermediate([string[]]$Names) {
    foreach ($name in $Names) {
        $path = Join-Path $staging $name
        if (Test-Path -LiteralPath $path -PathType Leaf) {
            $tracked[$name] = Get-ReforgedScratchPin $path
        }
    }
}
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
[IO.Directory]::CreateDirectory($artifacts) | Out-Null
New-Item -ItemType Directory -Path $staging | Out-Null
try {
    $env:NUGET_PACKAGES = Join-Path $mod '.deps/nuget'
    $project = Join-Path $src 'EmbervaleReforged.csproj'
    Push-Location $src
    try {
        # The pinned SDK's KilnDeploy copies exactly these items. Stream the same
        # files from the incremental output, without a second model/texture tree.
        $query = & $DotNet build $project -c Release '-t:Build;_KilnModFiles' '-getItem:_KilnModFile' '-getProperty:TargetDir' --nologo @compilation
        # A new .NET CLI home can prepend first-run PATH notices to MSBuild's JSON.
        $output = $query -join [Environment]::NewLine
        $start = [regex]::Match($output,'(?m)^\{\s*"(?:Properties|Items)"\s*:')
        if ($LASTEXITCODE -ne 0 -or !$start.Success) { throw "Managed build failed. $output" }
        if ($start.Index) { Write-Host $output.Substring(0,$start.Index).Trim() }
        $build = $output.Substring($start.Index) | ConvertFrom-Json
    } finally { Pop-Location }

    $payload = $build.Properties.TargetDir
    $files = [ordered]@{}
    foreach ($item in $build.Items._KilnModFile) {
        $entry = [IO.Path]::GetRelativePath($payload,$item.FullPath).Replace('\','/')
        if ($entry.StartsWith('assets/cooked/') -or $item.Extension -eq '.pdb') { continue }
        if ($entry.StartsWith('../') -or [IO.Path]::IsPathRooted($entry) -or $files.Contains($entry)) {
            throw "Unexpected SDK output $entry"
        }
        $files[$entry] = $item.FullPath
    }
    if (!$files.Contains('kiln.mod.json')) { throw 'The Kiln SDK did not return the managed file list.' }
    $files['LICENSE'] = $license
    $manifest = Get-Content -LiteralPath $files['kiln.mod.json'] -Raw | ConvertFrom-Json

    if (!$ManagedOnly) {
        $headers = Join-Path $env:NUGET_PACKAGES "kiln.sdk/$($dependencies.version)/native/include"
        $native = Join-Path $src 'native'
        $companion = Join-Path $staging 'ember-crucible-native'
        New-Item -ItemType Directory -Path $companion | Out-Null
        $dll = Join-Path $companion 'ember-crucible-native.dll'
        & cl.exe /nologo /LD /std:c++20 /O2 /EHsc /MT "/I$headers" (Join-Path $native 'ember-crucible-native.cpp') `
            "/Fo$(Join-Path $staging 'ember-crucible-native.obj')" "/Fe$dll" /link "/IMPLIB:$(Join-Path $staging 'ember-crucible-native.lib')"
        if ($LASTEXITCODE -ne 0) { throw 'Native build failed.' }
        Register-ReforgedIntermediate @('ember-crucible-native.obj','ember-crucible-native.lib','ember-crucible-native.exp')

        if ($TestHostDirectory) {
            $probe = Join-Path $staging 'crucible-bridge-test.exe'
            & cl.exe /nologo /std:c++20 /EHsc /MT "/I$headers" "/I$native" (Join-Path $mod 'tests/crucible-bridge-test.cpp') `
                "/Fo$(Join-Path $staging 'crucible-bridge-test.obj')" "/Fe$probe"
            if ($LASTEXITCODE -ne 0) { throw 'Native test build failed.' }
            Register-ReforgedIntermediate @('crucible-bridge-test.obj','crucible-bridge-test.lib','crucible-bridge-test.exp','crucible-bridge-test.exe')
            & $probe
            if ($LASTEXITCODE -ne 0) { throw 'Native bridge test failed.' }
            $hostProbe = Join-Path $staging 'forge-test-host.dll'
            & cl.exe /nologo /LD /std:c++20 /O2 /EHsc /MT "/I$headers" (Join-Path $mod 'tests/stock/test-host.cpp') `
                "/Fo$(Join-Path $staging 'forge-test-host.obj')" "/Fe$hostProbe" /link "/IMPLIB:$(Join-Path $staging 'forge-test-host.lib')"
            if ($LASTEXITCODE -ne 0) { throw 'Native fixture build failed.' }
            Register-ReforgedIntermediate @('forge-test-host.obj','forge-test-host.lib','forge-test-host.exp','forge-test-host.dll')
            & $DotNet run --project (Join-Path $mod 'tests/stock/StockChecks.csproj') -c Release -- $hostProbe $dll
            if ($LASTEXITCODE -ne 0) { throw 'Storage or native integration checks failed.' }
        }

        Copy-Item -LiteralPath (Join-Path $native 'native.json'),$license -Destination $companion
        $meta = Get-Content -LiteralPath "$companion/native.json" -Raw | ConvertFrom-Json
        if ($meta.id -cne 'ember-crucible-native' -or $meta.version -ne '0.4.0' -or
            ($meta.dlls -join ',') -cne 'ember-crucible-native.dll' -or !(Get-Item -LiteralPath $dll).Length) {
            throw 'Unexpected native build.'
        }
        if ((Get-FileHash -LiteralPath "$companion/LICENSE").Hash -ne (Get-FileHash -LiteralPath $license).Hash -or
            (Get-FileHash -LiteralPath "$companion/native.json").Hash -ne (Get-FileHash -LiteralPath "$native/native.json").Hash) {
            throw 'Native license or manifest changed while staging.'
        }
        $nativeHashes = @{}
        foreach ($file in 'ember-crucible-native.dll','native.json','LICENSE') {
            $nativeHashes[$file] = (Get-FileHash -LiteralPath "$companion/$file").Hash
        }
    }

    if ($TestHostDirectory) {
        $bench = Join-Path $mod 'tests/bench/BenchChecks.csproj'
        & $DotNet run --project $bench -c Release "-p:KilnHost=$TestHostDirectory"
        if ($LASTEXITCODE -ne 0) { throw 'Gear Bench checks failed.' }
    }

    $temporary = Join-Path $staging 'managed.kiln'
    $null = New-ReforgedVerifiedArchive $temporary $files
    Assert-ReforgedManagedPackage $temporary $version $license
    $digest = (Get-FileHash -LiteralPath $temporary).Hash
    if (!$ManagedOnly) {
        Assert-ReforgedOutputPath $destination
        [IO.Directory]::CreateDirectory((Split-Path -Parent $destination)) | Out-Null
        if (@(Get-ChildItem -LiteralPath $companion -Force).Count -ne 3) { throw 'Unexpected native output.' }
        [IO.Directory]::Move($companion,$destination)
        foreach ($file in $nativeHashes.Keys) {
            if ((Get-FileHash -LiteralPath "$destination/$file").Hash -ne $nativeHashes[$file]) {
                throw "Native output changed: $file"
            }
        }
    }
    [IO.File]::Move($temporary,$package)
    if ((Get-FileHash -LiteralPath $package).Hash -ne $digest) { throw 'Managed output changed.' }
    Write-Host "Built $package ($digest)"
} catch {
    Write-Warning "Build failed. Keeping $staging for diagnosis. $_"
    throw
} finally {
    $env:NUGET_PACKAGES = $priorPackages
}

# Only reached after all requested tests and final output checks have passed.
# The SDK file list, compiler sources and pinned headers remain available for regeneration.
if (!$KeepGenerated) {
    try {
        Assert-ReforgedOutputPath $staging
        $released = 0L
        foreach ($name in $tracked.Keys) {
            $file = Join-Path $staging $name
            if ((Get-ReforgedScratchPin $file) -cne $tracked[$name]) { throw "Intermediate changed: $name" }
            $released += (Get-Item -LiteralPath $file).Length
            Remove-Item -LiteralPath $file -ErrorAction Stop
        }
        [IO.Directory]::Delete($staging,$false) # Non-empty directories stay for review.
        Write-Host "Released $($tracked.Count) intermediate files ($released logical bytes)."
    } catch { Write-Warning "Build verified. Review retained files at $staging. $_" }
}

