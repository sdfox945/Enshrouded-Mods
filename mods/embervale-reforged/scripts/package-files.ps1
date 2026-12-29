# Helpers for the two PowerShell entry points. Never extract an archive for verification.
function Assert-ReforgedOutputPath([string]$Path) {
    $current = [IO.Path]::GetFullPath($Path)
    while ($current) {
        if (Test-Path -LiteralPath $current) {
            $entry = Get-Item -LiteralPath $current -Force
            if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw "Redirected output path: $current"
            }
        }
        $current = [IO.Path]::GetDirectoryName($current)
    }
}

function Assert-ReforgedManagedPackage([string]$Path, [string]$Version, [string]$License) {
    $zip = [IO.Compression.ZipFile]::OpenRead($Path)
    try {
        $reader = [IO.StreamReader]::new($zip.GetEntry('kiln.mod.json').Open())
        try { $manifest = $reader.ReadToEnd() | ConvertFrom-Json } finally { $reader.Dispose() }
        if ($manifest.id -cne 'embervale-reforged' -or $manifest.version -cne $Version -or
            $manifest.side -cne 'both' -or $manifest.clients -cne 'mod' -or
            $manifest.entryAssembly -cne 'EmbervaleReforged.dll') { throw 'Unexpected managed manifest.' }
        $names = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        foreach ($entry in $zip.Entries) {
            $name = $entry.FullName
            if (!$names.Add($name) -or $name -match '\\|:|(^|/)\.\.?(/|$)|^/|//|^assets/cooked/|\.pdb$' -or
                ($name -like '*.dll' -and $name -cne $manifest.entryAssembly)) {
                throw "Unexpected package member $name"
            }
        }
        foreach ($name in 'EmbervaleReforged.dll','assets/cook.json','assets/assets.json','blocks/ember-crucible.json','LICENSE') {
            if (!$zip.GetEntry($name).Length) { throw "Missing package member $name" }
        }
        $stream = $zip.GetEntry('LICENSE').Open()
        try {
            if ((Get-FileHash -InputStream $stream).Hash -ne (Get-FileHash -LiteralPath $License).Hash) {
                throw 'Managed license mismatch.'
            }
        } finally { $stream.Dispose() }
    } finally { $zip.Dispose() }
}

function New-ReforgedVerifiedArchive([string]$Path, [System.Collections.IDictionary]$Files) {
    $expected = @{}
    $archive = [IO.Compression.ZipFile]::Open($Path, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($key in $Files.Keys) {
            $expected[$key] = (Get-FileHash -LiteralPath $Files[$key]).Hash
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$Files[$key],$key,'Optimal') | Out-Null
        }
    } finally { $archive.Dispose() }
    $archive = [IO.Compression.ZipFile]::OpenRead($Path)
    try {
        if ($archive.Entries.Count -ne $expected.Count) { throw 'Unexpected archive member count.' }
        foreach ($key in $Files.Keys) {
            $stream = $archive.GetEntry($key).Open()
            try {
                if ((Get-FileHash -InputStream $stream).Hash -ne $expected[$key] -or
                    (Get-FileHash -LiteralPath $Files[$key]).Hash -ne $expected[$key]) {
                    throw "Archive verification failed for $key"
                }
            } finally { $stream.Dispose() }
        }
    } finally { $archive.Dispose() }
    return $expected
}

# Only Windows C++ builds leave loose intermediates. Get their actual volume/file
# identity and link count, including on Windows PowerShell hosts without a link count property.
function Get-ReforgedScratchIdentity([string]$Path) {
    if (!('LootBuildFileId' -as [type])) {
        Add-Type -TypeDefinition @"
using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
public static class LootBuildFileId {
    [DllImport("kernel32.dll", SetLastError=true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle,
        [Out, MarshalAs(UnmanagedType.LPArray, SizeConst=13)] uint[] info);
    public static string Read(string path) {
        using (var stream = File.OpenRead(path)) {
            var info = new uint[13]; // BY_HANDLE_FILE_INFORMATION, DWORD fields
            if (!GetFileInformationByHandle(stream.SafeFileHandle, info) || info[10] != 1)
                throw new IOException("Shared or unidentified file: " + path);
            return info[7] + ":" + info[11] + ":" + info[12];
        }
    }
}
"@
    }
    Assert-ReforgedOutputPath $Path
    return [LootBuildFileId]::Read($Path)
}

function Get-ReforgedScratchPin([string]$Path) {
    $id = Get-ReforgedScratchIdentity $Path
    return "$id/$((Get-FileHash -LiteralPath $Path).Hash)"
}
