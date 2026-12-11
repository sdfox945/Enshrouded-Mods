[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $KilnSdkFeed,
    [Parameter(Mandatory)]
    [string] $KilnHostDir,
    [Parameter(Mandatory)]
    [string] $KilnNativeAbi,
    [string] $KilnServerHostDir = $KilnHostDir,
    [string] $DotNet = 'dotnet',
    [string] $Compiler = 'cl.exe',
    [string] $OutputDirectory = "$PSScriptRoot/dist/kiln-1.1.10",
    [ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z]+(?:[.-][0-9A-Za-z]+)*)?$')]
    [string] $ClientVersion = '1.1.10',
    [ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z]+(?:[.-][0-9A-Za-z]+)*)?$')]
    [string] $ClientSupportVersion,
    [switch] $ClientOnly
)

$ErrorActionPreference = 'Stop'
$relayVersion = '1.1.7'
$sdk = '0.2.0-dev.32.28'
$feed = (Resolve-Path -LiteralPath $KilnSdkFeed).Path
$hostDir = (Resolve-Path -LiteralPath $KilnHostDir).Path
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$work = Join-Path "$PSScriptRoot/.out" ("kiln-edition-" + [Guid]::NewGuid().ToString('N'))
$packages = Join-Path $work 'packages'
$clientName = "Embervale-Minimap-$clientVersion-Kiln-Client.zip"
$serverName = "Embervale-Minimap-$relayVersion-Kiln-Dedicated-Server.zip"
$names = if ($ClientOnly) { @($clientName) } else { @($clientName, $serverName) }
foreach ($name in $names) {
    if (Test-Path -LiteralPath (Join-Path $output $name)) { throw "An archive already exists at $output/$name" }
}

$null = New-Item -ItemType Directory -Path $work,$packages -Force
$feedXml = [Security.SecurityElement]::Escape($feed)
$cacheXml = [Security.SecurityElement]::Escape((Join-Path $work 'nuget'))
@"
<configuration>
  <config><add key="globalPackagesFolder" value="$cacheXml" /></config>
  <packageSources><clear /><add key="kiln-sdk" value="$feedXml" /></packageSources>
</configuration>
"@ | Set-Content -LiteralPath "$work/NuGet.Config" -Encoding utf8

$projectTemplate = @'
<Project Sdk="Kiln.Sdk/{0}">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <DebugType>none</DebugType>
    <DefineConstants>$(DefineConstants);EMBERVALE_KILN_PACKAGE</DefineConstants>
    <Version>{1}</Version>
    <PackageLicenseExpression>MIT</PackageLicenseExpression>
    <KilnModId>{2}</KilnModId>
    <KilnModName>{3}</KilnModName>
    <Description>{4}</Description>
    <KilnSide>{5}</KilnSide>
    <KilnApiVersion Condition="'$(KilnSide)' == 'server'">0.2.50</KilnApiVersion>
    <KilnClients>none</KilnClients>
    <KilnServices>{6}</KilnServices>
    <KilnGameIds>false</KilnGameIds>
    <KilnGameTypes>false</KilnGameTypes>
    <KilnModFolders>art</KilnModFolders>
  </PropertyGroup>
  <ItemGroup>
    <None Update="LICENSE.txt;THIRD-PARTY-NOTICES.txt" CopyToOutputDirectory="PreserveNewest" />
    <Reference Include="$(EditionKilnHostDir)/Kiln.Api.dll" Private="false" />
  </ItemGroup>
  <!-- Compile against the tested runtime. KilnPack stamps the build from the resolved Kiln.Api assembly. -->
  <Target Name="ExcludeSdkApiAssembly" BeforeTargets="CollectPackageReferences">
    <ItemGroup>
      <PackageReference Update="Kiln.Api" ExcludeAssets="compile;runtime" />
    </ItemGroup>
  </Target>
  <Target Name="UseEditionRuntimeAssemblies" BeforeTargets="ResolveAssemblyReferences"
          DependsOnTargets="_KilnServiceClosure;ResolveLockFileReferences">
    <ItemGroup>
      <_EditionSdkReference Include="@(Reference)"
                            Condition="$([System.String]::Copy('%(Reference.Filename)').StartsWith('Kiln.'))" />
      <_EditionRuntimeReference Include="@(_EditionSdkReference->'$(EditionKilnHostDir)/%(Filename)%(Extension)')" />
      <Reference Remove="@(_EditionSdkReference)" />
      <Reference Include="@(_EditionRuntimeReference)" Private="false" />
    </ItemGroup>
    <Error Condition="!Exists('%(_EditionRuntimeReference.FullPath)')"
           Text="Missing tested runtime assembly %(_EditionRuntimeReference.Identity)." />
  </Target>
</Project>
'@

$client = Join-Path $work 'client'
$server = Join-Path $work 'server'
$null = New-Item -ItemType Directory -Path $client,$server
$clientSources = Get-ChildItem -LiteralPath "$PSScriptRoot/client" -Filter '*.cs' -File
Copy-Item -LiteralPath $clientSources.FullName -Destination $client
Copy-Item -LiteralPath "$PSScriptRoot/client/art" -Destination $client -Recurse
Copy-Item -LiteralPath "$PSScriptRoot/client/kiln.programs.json" -Destination $client
foreach ($file in 'MinimapRoster.cs','WorldLootChest.cs','WorldLootChestRelay.cs','QuestMarkers.cs') {
    Copy-Item -LiteralPath "$PSScriptRoot/client/$file" -Destination $server
}
Copy-Item -LiteralPath "$PSScriptRoot/server/EmbervaleMinimapRelayMod.cs" -Destination $server
foreach ($folder in $client,$server) {
    Copy-Item -LiteralPath "$PSScriptRoot/client/mod-icon.png","$PSScriptRoot/LICENSE.txt","$PSScriptRoot/THIRD-PARTY-NOTICES.txt" -Destination $folder
}

$clientProject = Join-Path $client 'EmbervaleMinimap.csproj'
$serverProject = Join-Path $server 'EmbervaleMinimap.Server.csproj'
$projectTemplate -f $sdk,$clientVersion,'kiln-fog-minimap','Embervale Minimap',
    'A customizable minimap with native exploration fog, loot chest markers and optional multiplayer player tracking.',
    'client','Client;Content;Map;Markers;Network;Time;Players;Quests;Spawn;World;Ui' |
    Set-Content -LiteralPath $clientProject -Encoding utf8
$projectTemplate -f $sdk,$relayVersion,'embervale-minimap-server','Embervale Minimap Server Relay',
    'Optional dedicated-server relay for character names, player markers, quest marker categories and world loot chest status.',
    'server','Client;Network;Time;Players;Quests;Spawn;World' |
    Set-Content -LiteralPath $serverProject -Encoding utf8

$projects = if ($ClientOnly) { @($clientProject) } else { @($clientProject, $serverProject) }
foreach ($project in $projects) {
    $runtimeHost = if ($project -eq $serverProject) { (Resolve-Path -LiteralPath $KilnServerHostDir).Path } else { $hostDir }
    & $DotNet build $project -c Release -t:KilnPack "-p:KilnPackageOutputPath=$packages" "-p:EditionKilnHostDir=$runtimeHost" --disable-build-servers
    if ($LASTEXITCODE -ne 0) { throw "Could not pack $project" }
}

# Kiln imports the managed .kiln and the native companion folder from the same client ZIP.
$clientBundle = Join-Path $work 'client-bundle'
$support = Join-Path $clientBundle 'embervale-minimap-client-support'
$null = New-Item -ItemType Directory -Path $support -Force
Copy-Item -LiteralPath "$packages/kiln-fog-minimap-$clientVersion.kiln" -Destination $clientBundle
$nativeBuild = Join-Path $work 'native-build'
& "$PSScriptRoot/scripts/Build-ClientSupport.ps1" -KilnNativeAbi $KilnNativeAbi -OutputDirectory $nativeBuild -Compiler $Compiler
$manifest = Get-Content -LiteralPath "$PSScriptRoot/native/native.json" -Raw | ConvertFrom-Json
Copy-Item -LiteralPath "$PSScriptRoot/native/native.json","$nativeBuild/$($manifest.dlls[0])",`
    "$PSScriptRoot/client/mod-icon.png","$PSScriptRoot/LICENSE.txt","$PSScriptRoot/THIRD-PARTY-NOTICES.txt" -Destination $support
if ($ClientSupportVersion) {
    $manifest.version = $ClientSupportVersion
    $manifest | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath "$support/native.json" -Encoding utf8NoBOM
}

$null = New-Item -ItemType Directory -Path $output -Force
[IO.Compression.ZipFile]::CreateFromDirectory($clientBundle, (Join-Path $output $clientName))
if (!$ClientOnly) {
    Copy-Item -LiteralPath "$packages/embervale-minimap-server-$relayVersion.zip" -Destination (Join-Path $output $serverName)
}
Get-Item -LiteralPath ($names | ForEach-Object { Join-Path $output $_ })
