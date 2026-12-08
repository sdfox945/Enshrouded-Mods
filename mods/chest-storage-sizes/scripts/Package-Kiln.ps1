param(
    [Parameter(Mandatory, Position = 0)]
    [string] $MainZip
)

$ErrorActionPreference = 'Stop'
$inputPath = (Resolve-Path -LiteralPath $MainZip).Path
$directory = Split-Path -Parent $inputPath
$modId = 'chest-storage-sizes'
$prefix = "$modId/"
$source = [IO.Compression.ZipFile]::OpenRead($inputPath)
try {
    $manifestEntry = $source.GetEntry("${prefix}kiln.mod.json")
    if (!$manifestEntry) { throw 'The main ZIP is missing its Kiln manifest.' }
    $reader = [IO.StreamReader]::new($manifestEntry.Open())
    try { $manifest = $reader.ReadToEnd() | ConvertFrom-Json }
    finally { $reader.Dispose() }
    if ($manifest.id -cne $modId -or $manifest.version -cnotmatch '^\d+\.\d+\.\d+(?:[-+][A-Za-z0-9.-]+)?$') {
        throw 'The main ZIP has an unexpected mod ID or version.'
    }
    $packagePath = Join-Path $directory "$modId-$($manifest.version).kiln"
    $zipPath = Join-Path $directory "$modId-$($manifest.version)-kiln.zip"
    foreach ($output in @($packagePath, $zipPath)) {
        if (Test-Path -LiteralPath $output) { throw "Output already exists: $output" }
    }
    $entries = @($source.Entries | Where-Object Name)
    foreach ($entry in $entries) {
        if (!$entry.FullName.StartsWith($prefix, [StringComparison]::Ordinal) -or
            $entry.FullName -match '\\|:|(?:^|/)\.\.(?:/|$)') {
            throw "Unexpected entry in the main ZIP: $($entry.FullName)"
        }
    }

    $package = [IO.Compression.ZipFile]::Open($packagePath, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($entry in $entries) {
            $target = $package.CreateEntry($entry.FullName.Substring($prefix.Length))
            $target.LastWriteTime = $entry.LastWriteTime
            $inputStream = $entry.Open()
            try {
                $outputStream = $target.Open()
                try { $inputStream.CopyTo($outputStream) }
                finally { $outputStream.Dispose() }
            } finally { $inputStream.Dispose() }
        }
    } finally { $package.Dispose() }
} finally { $source.Dispose() }

$wrapper = [IO.Compression.ZipFile]::Open($zipPath, [IO.Compression.ZipArchiveMode]::Create)
try {
    $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
        $wrapper, $packagePath, [IO.Path]::GetFileName($packagePath))
} finally { $wrapper.Dispose() }

Get-FileHash -LiteralPath $inputPath, $packagePath, $zipPath -Algorithm SHA256
