# Embervale Lanterns server window regression suite

Run after KilnPack on an offline disposable copy, before the isolated server tests. The runner loads the actual packaged assembly. It calls Kiln’s internal page validator and sync reader by reflection in this test process only. The shipping mod uses public APIs. A missing internal method should fail the test when a future Kiln update changes the contract.

Use the .NET 10 SDK. Set `$hostDir` to a disposable copy of the target Kiln runtime’s host DLLs with the TestKit dependencies, `$kitDir` to the compatible Kiln.TestKit DLL folder, `$package` to the newly built .kiln and `$scratch` to a new empty test output directory. Use absolute paths. Do not point the runner at game configurations. From this directory in PowerShell 7 run

```powershell
$ErrorActionPreference = 'Stop'
$project = Join-Path $PWD 'Check.csproj'
$payload = Join-Path $scratch 'payload'
Expand-Archive -LiteralPath $package -DestinationPath $payload
Push-Location -LiteralPath $scratch
try {
    dotnet build $project -c Release --artifacts-path "$scratch/build" "-p:HostDir=$hostDir" "-p:KitDir=$kitDir" "-p:PackageDir=$payload"
    if ($LASTEXITCODE) { throw 'Build failed' }
    foreach ($phase in @('write','read')) {
        dotnet "$scratch/build/bin/Check/release/Check.dll" "$scratch/fixture" $phase
        if ($LASTEXITCODE) { throw "Regression failed in $phase" }
    }
} finally { Pop-Location }
```

Require 57 Gameplay and nine Lighting pages, 2,389 Gameplay values and 448 brightness selections across eight lamps, cycling every radius. A host and a remote fake player with KickBan must be authorized. A guest must be refused for every submission. Validate navigation, cancellation, invalid inputs, stale edits, every returned page, synced values on a second config instance and a separate read process. Check every button used by the menu when adding a new section and update the coverage counts deliberately.

This runs no game renderer and establishes no live network connection. Follow with a dedicated admin and a real guest. Verify Apply, write refusal, reconnect and persisted settings in the UI.
