function Get-LocalCheckFailureReport {
    param(
        [string] $Stage,
        [int] $ExitCode,
        [string] $Stdout,
        [string] $Stderr,
        [string] $Revision,
        [string] $Tree,
        [string[]] $Skipped
    )
    $lines = @(
        "Failed stage: $Stage (exit code $ExitCode)",
        "Source commit: $Revision",
        "Source tree: $Tree",
        "Standard output: $Stdout",
        "Standard error: $Stderr"
    )
    $assertions = foreach ($path in @($Stdout, $Stderr)) {
        if (Test-Path -LiteralPath $path) {
            Get-Content -LiteralPath $path | Where-Object { $_ -match '^\s*FAIL(?:\s|:)' }
        }
    }
    if ($assertions) { $lines += $assertions } else { $lines += 'No FAIL assertion found; inspect the detailed logs.' }
    $lines += if ($Skipped.Count) { 'Skipped stages: ' + ($Skipped -join ', ') } else { 'Skipped stages: none' }
    return $lines -join [Environment]::NewLine
}
