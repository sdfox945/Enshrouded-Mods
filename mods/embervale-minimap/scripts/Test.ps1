[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $KilnHostDir,
    [string] $DotNet = 'dotnet',
    [string] $MapCatalog,
    [string] $ClientSupportDll
)

$ErrorActionPreference = 'Stop'
$project = (Resolve-Path -LiteralPath "$PSScriptRoot/..").Path
$hostDir = (Resolve-Path -LiteralPath $KilnHostDir).Path
$work = Join-Path "$project/.out" ("checks-" + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $work

if ($ClientSupportDll -and !$MapCatalog) { throw 'The Client Support check needs the extracted map catalog.' }
$argsForChecks = @("$work/terrain.rgba", "$work/fixtures")
if ($MapCatalog) { $argsForChecks += (Resolve-Path -LiteralPath $MapCatalog).Path }
if ($ClientSupportDll) { $argsForChecks += (Resolve-Path -LiteralPath $ClientSupportDll).Path }

# A synthetic terrain atlas is sufficient for the deterministic checks.
$pixels = [byte[]]::new(1280 * 1280 * 4)
[Array]::Fill($pixels, [byte]144)
[IO.File]::WriteAllBytes($argsForChecks[0], $pixels)

& $DotNet build "$project/tests/EmbervaleMinimap.Checks.csproj" -c Release --artifacts-path "$work/build" `
    "-p:KilnHostDir=$hostDir" --disable-build-servers
if ($LASTEXITCODE -ne 0) { throw 'Could not build Embervale Minimap checks.' }
& $DotNet "$work/build/bin/EmbervaleMinimap.Checks/release/EmbervaleMinimap.Checks.dll" @argsForChecks
if ($LASTEXITCODE -ne 0) { throw 'Embervale Minimap checks failed.' }
