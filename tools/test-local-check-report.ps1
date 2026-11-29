$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'local-check-report.ps1')
$dir = Join-Path ([IO.Path]::GetTempPath()) ('berwick-report-test-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $dir | Out-Null
try {
    $out = Join-Path $dir 'tests.stdout.log'
    $err = Join-Path $dir 'tests.stderr.log'
    [IO.File]::WriteAllText($out, "PASS before`r`nFAIL expected assertion: actual failure`r`n99 passed, 1 failed`r`n", [Text.Encoding]::Unicode)
    [IO.File]::WriteAllText($err, '', [Text.Encoding]::UTF8)
    $report = Get-LocalCheckFailureReport -Stage 'offline-tests' -ExitCode 1 -Stdout $out -Stderr $err -Revision ('a' * 40) -Tree ('b' * 40) -Skipped @('windows-map-tests')
    foreach ($expected in @('offline-tests', 'exit code 1', 'FAIL expected assertion: actual failure', $out, $err, ('a' * 40), ('b' * 40), 'windows-map-tests')) {
        if (-not $report.Contains($expected)) { throw "Missing report field: $expected" }
    }
    Write-Host 'PASS readable failure report with UTF-16 output and skipped stage'
} finally { Remove-Item -LiteralPath $dir -Recurse -Force }
