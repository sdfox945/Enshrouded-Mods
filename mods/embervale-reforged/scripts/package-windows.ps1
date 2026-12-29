#requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactsDirectory)

$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'package-files.ps1')
$root=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ArtifactsDirectory)
$native=Join-Path $root 'kiln/native/ember-crucible-native'
Assert-ReforgedOutputPath $native
$version=([xml](Get-Content -LiteralPath "$PSScriptRoot/../src/EmbervaleReforged.csproj" -Raw)).Project.PropertyGroup.Version
$managed="embervale-reforged-$version.kiln"
$bundle=Join-Path $root "embervale-reforged-$version-windows-x64.zip"
$sums=Join-Path $root "embervale-reforged-$version-SHA256SUMS.txt"
if ((Test-Path -LiteralPath $bundle) -or (Test-Path -LiteralPath $sums)) {
    throw 'Existing Windows candidate or checksum list. Use a fresh -ArtifactsDirectory.'
}

# Read the existing components in place. No expanded package, archive copy or installer tree.
$files=[ordered]@{ "kiln/mods/$managed" = Join-Path $root $managed }
foreach ($file in 'native.json','ember-crucible-native.dll','LICENSE') {
    $files["kiln/native/ember-crucible-native/$file"]=Join-Path $native $file
}
foreach ($path in $files.Values) { Assert-ReforgedOutputPath $path }
$meta=Get-Content -LiteralPath "$native/native.json" -Raw | ConvertFrom-Json
if ($meta.id -cne 'ember-crucible-native' -or $meta.version -ne '0.4.0' -or
    ($meta.dlls -join ',') -cne 'ember-crucible-native.dll' -or
    !(Get-Item -LiteralPath "$native/ember-crucible-native.dll").Length) { throw 'Unexpected native companion.' }
$license = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../LICENSE'))
if ((Get-FileHash -LiteralPath "$native/LICENSE").Hash -ne (Get-FileHash -LiteralPath $license).Hash) {
    throw 'Native license mismatch.'
}
Assert-ReforgedManagedPackage "$root/$managed" $version $license

$job=[guid]::NewGuid().ToString('N')
$temporary=Join-Path $root "package-$job.tmp"
$receipt=Join-Path $root "checksums-$job.tmp"
try {
    $expected=New-ReforgedVerifiedArchive $temporary $files
    $bundleHash=(Get-FileHash -LiteralPath $temporary).Hash
    $hashes=@("$($bundleHash.ToLowerInvariant())  $([IO.Path]::GetFileName($bundle))")
    foreach ($entry in $files.Keys) {
        $relative=[IO.Path]::GetRelativePath($root,$files[$entry]).Replace('\','/')
        $hashes+="$($expected[$entry].ToLowerInvariant())  $relative"
    }
    $stream=[IO.File]::Open($receipt,'CreateNew','Write','None')
    try {
        $bytes=[Text.Encoding]::UTF8.GetBytes(($hashes -join [Environment]::NewLine)+[Environment]::NewLine)
        $stream.Write($bytes,0,$bytes.Length)
        $stream.Flush($true)
    } finally { $stream.Dispose() }
    [IO.File]::Move($temporary,$bundle)
    if ((Get-FileHash -LiteralPath $bundle).Hash -ne $bundleHash) { throw 'Final bundle changed.' }
    [IO.File]::Move($receipt,$sums)
    $hashes
} catch {
    Write-Warning "Windows packaging failed. Retained job $job in $root"
    throw
}
