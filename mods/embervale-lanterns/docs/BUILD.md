# Build Embervale Lanterns
Use .NET 10 and the pinned Kiln SDK dev.33.42. Download the official Kiln.Sdk and Kiln.Api NuGet packages for that release and verify publisher digests. Put them in a local feed and configure NuGet for that feed. A local NuGet.Config is intentionally excluded from the proposed public source scope.
Build EmbervaleLanterns.csproj in Release and run the KilnPack target. Use isolated artifact/output paths. The generated entry assembly is EmbervaleLanterns.dll. The package has Mod API 0.2.63 and requires matching clients.
Cook the assets with the official Kiln tools against an installed supported game. Generated numeric armor profiles remain in source; reproducing them requires local game data. No game geometry is redistributed.
The private identity-change procedure and test fixtures are outside this public directory. Do not install the old and new modules together.
