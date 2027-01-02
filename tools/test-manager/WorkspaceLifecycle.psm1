function Invoke-WorkspaceLifecycle {
    <#
    .SYNOPSIS
    Invoke the canonical lifecycle CLI and return its JSON result and exit code.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [ValidateSet('Capabilities', 'Begin', 'Copy', 'Extract', 'PlanGenerated', 'RegisterGenerated',
                     'Protect', 'Phase', 'Sample', 'Outcome', 'Hold', 'Finish', 'Status')]
        [string] $Command,
        [string] $Job,
        [hashtable] $Data,
        [string] $Python = $env:TEST_MANAGER_PYTHON,
        [string] $ManagerDirectory = $PSScriptRoot
    )

    $EntryPoint = Join-Path -Path $ManagerDirectory -ChildPath 'lifecycle.py'
    if (-not (Test-Path -LiteralPath $EntryPoint -PathType Leaf)) {
        throw "Lifecycle API 1 is unavailable. Set ManagerDirectory to the current canonical tools/test-manager directory."
    }
    $Arguments = @()
    if (-not $Python) {
        $Launcher = Get-Command -Name 'py.exe' -CommandType Application -ErrorAction SilentlyContinue |
            Select-Object -First 1
        if ($Launcher) {
            $Python = $Launcher.Source
            $Arguments += '-3'
        }
        else {
            $Python = (Get-Command -Name 'python' -CommandType Application -ErrorAction Stop |
                Select-Object -First 1).Source
        }
    }
    $Subcommand = switch ($Command) {
        'PlanGenerated' { 'plan-generated' }
        'RegisterGenerated' { 'register-generated' }
        default { $Command.ToLowerInvariant() }
    }
    $Arguments += @('-B', $EntryPoint, '--api', '1', $Subcommand)
    if ($Job) {
        $Arguments += @('--job', $Job)
    }
    $RequestPath = $null
    try {
        if ($null -ne $Data) {
            $RequestPath = [IO.Path]::GetTempFileName()
            $Json = ConvertTo-Json -InputObject $Data -Depth 32 -Compress
            [IO.File]::WriteAllText($RequestPath, $Json, [Text.UTF8Encoding]::new($false))
            $Arguments += @('--json', $RequestPath)
        }
        # A normal hold is exit 2 with a JSON result. PS 7 can otherwise turn it into an exception.
        $PSNativeCommandUseErrorActionPreference = $false
        $Response = & $Python @Arguments
        $Code = $LASTEXITCODE
        if ($Code -notin @(0, 2) -or -not $Response) {
            throw "Lifecycle $Command failed with exit $Code. Check stderr and the job's existing receipts."
        }
        [pscustomobject]@{
            ExitCode = $Code
            Result = (($Response -join "`n") | ConvertFrom-Json -ErrorAction Stop)
        }
    }
    finally {
        if ($RequestPath) {
            Remove-Item -LiteralPath $RequestPath -ErrorAction SilentlyContinue
        }
    }
}

Export-ModuleMember -Function Invoke-WorkspaceLifecycle
