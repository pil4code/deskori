# Runs the real Windows app against a separate test workspace and captures every page.
. "$PSScriptRoot\Environment.ps1"
Push-Location $Root
try {
    $out = Join-Path $Root 'artifacts\diagnostics'
    dotnet publish src\Switchboard --no-restore -c Debug -r win-x64 --self-contained true -o $out
    Assert-BuildStep 'Diagnostic publish'
    $env:SWITCHBOARD_CHECKS = Join-Path $Root 'artifacts\checks'
    [IO.Directory]::CreateDirectory($env:SWITCHBOARD_CHECKS) | Out-Null
    $program = Start-Process -FilePath (Join-Path $out 'Switchboard.exe') -ArgumentList '--verify-ui' -PassThru -WindowStyle Hidden
    $null = $program.Handle
    if (!$program.WaitForExit(90000)) {
        $program.Kill()
        throw 'Desktop UI checks timed out.'
    }
    if ($program.ExitCode) {
        Get-Content -LiteralPath (Join-Path $out 'check-error.txt') -ErrorAction SilentlyContinue
        throw "Desktop UI checks failed ($($program.ExitCode))."
    }
    Get-Content -LiteralPath (Join-Path $env:SWITCHBOARD_CHECKS 'checks.txt')
} finally { Pop-Location }
