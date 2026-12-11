[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $KilnNativeAbi,
    [Parameter(Mandatory)]
    [string] $OutputDirectory,
    [string] $Compiler = 'cl.exe'
)

$ErrorActionPreference = 'Stop'
$native = (Resolve-Path -LiteralPath "$PSScriptRoot/../native").Path
$abi = (Resolve-Path -LiteralPath $KilnNativeAbi).Path
$manifest = Get-Content -LiteralPath "$native/native.json" -Raw | ConvertFrom-Json
$null = New-Item -ItemType Directory -Path $OutputDirectory -Force

Push-Location -LiteralPath $OutputDirectory
try {
    & $Compiler /nologo /O2 /EHsc /std:c++20 /W4 /MT /LD ("/I" + $abi) `
        "$native/client_support.cpp" "$native/game_terrain.cpp" "$native/lore_progress.cpp" `
        /link ole32.lib windowscodecs.lib "/OUT:$($manifest.dlls[0])"
    if ($LASTEXITCODE -ne 0) { throw 'Could not build the Windows x64 client support DLL.' }
} finally { Pop-Location }
