param([switch]$SkipWindows)
. "$PSScriptRoot\Environment.ps1"
# Every suite uses its own project, output folder and process, so they run side by side.
$logs = Join-Path $Root 'artifacts\logs'
[IO.Directory]::CreateDirectory($logs) | Out-Null
$suites = @(
    @{ Name = 'Core checks'; File = 'dotnet'; Args = 'run --project tests\CoreChecks -c Release'; Folder = $Root }
    @{ Name = 'UI checks'; File = 'npm.cmd'; Args = 'run test'; Folder = (Join-Path $Root 'ui') }
)
if (!$SkipWindows) {
    $suites += @{ Name = 'Read-only hardware checks'; File = 'dotnet'; Args = 'run --project tests\WindowsChecks -c Release'; Folder = $Root }
    $suites += @{ Name = 'Desktop checks'; File = 'powershell.exe'; Args = "-NoProfile -ExecutionPolicy Bypass -File `"$PSScriptRoot\Desktop.ps1`""; Folder = $Root }
}
$watch = [Diagnostics.Stopwatch]::StartNew()
foreach ($suite in $suites) {
    $suite.Log = Join-Path $logs (($suite.Name -replace '\W+', '-') + '.log')
    $suite.Process = Start-Process -FilePath $suite.File -ArgumentList $suite.Args -WorkingDirectory $suite.Folder `
        -RedirectStandardOutput $suite.Log -RedirectStandardError ($suite.Log + '.err') -PassThru -WindowStyle Hidden
    $null = $suite.Process.Handle # Keeps the exit code readable in Windows PowerShell.
}
$failed = @()
foreach ($suite in $suites) {
    $suite.Process.WaitForExit()
    $code = $suite.Process.ExitCode
    $took = [int]($suite.Process.ExitTime - $suite.Process.StartTime).TotalSeconds
    Write-Host "`n== $($suite.Name): $(if ($code) { "FAILED ($code)" } else { 'passed' }), $took s"
    if ($code) {
        $failed += $suite.Name
        Get-Content -LiteralPath $suite.Log -Tail 80 -Encoding UTF8
        Get-Content -LiteralPath ($suite.Log + '.err') -Tail 40 -Encoding UTF8
    }
    else { Get-Content -LiteralPath $suite.Log -Tail 3 -Encoding UTF8 }
}
Write-Host "`nAll suites finished in $([int]$watch.Elapsed.TotalSeconds) s"
if ($failed) { throw "Failed: $($failed -join ', ')" }
