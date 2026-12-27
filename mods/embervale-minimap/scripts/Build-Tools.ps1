function Resolve-BuildPython([string] $ExplicitPath) {
    if ($ExplicitPath) { return (Get-Command $ExplicitPath -CommandType Application -ErrorAction Stop).Source }
    $candidates = @(Get-Command python.exe -All -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source)
    $candidates += @(Get-ChildItem -Path "$env:LOCALAPPDATA/Python/pythoncore-*/python.exe" -ErrorAction SilentlyContinue |
        Sort-Object FullName -Descending | Select-Object -ExpandProperty FullName)
    foreach ($candidate in $candidates) {
        if ($candidate -like '*\WindowsApps\python.exe') { continue }
        & $candidate -B -c 'import sys; sys.exit(sys.version_info < (3, 11))'
        if ($LASTEXITCODE -eq 0) { return $candidate }
    }
    throw 'Pass -BuildPython with a Python 3.11+ executable for the shared storage tools.'
}
