[CmdletBinding()]
param(
    [switch]$Check,
    [switch]$SkipWindows,
    [switch]$Msix,
    [string]$Publisher = 'CN=Switchboard',
    [switch]$Run
)
. "$PSScriptRoot\scripts\Environment.ps1"
Push-Location $Root
try {
    if (!$IsWindows -and $PSVersionTable.PSVersion.Major -ge 6) {
        throw 'Use an x64 Windows machine for this desktop build.'
    }
    Push-Location ui
    try {
        npm.cmd ci --no-fund --no-audit --ignore-scripts
        Assert-BuildStep 'UI dependency install'
        npm.cmd run build
        Assert-BuildStep 'UI build'
    } finally { Pop-Location }

    dotnet restore src\Switchboard --locked-mode --runtime win-x64
    Assert-BuildStep 'Windows host restore'
    $release = Join-Path $Root 'artifacts\release'
    $notices = Join-Path $release 'THIRD-PARTY-NOTICES.txt'
    & "$PSScriptRoot\scripts\Notices.ps1" -Destination $notices
    if ($Check) { & "$PSScriptRoot\scripts\Check.ps1" -SkipWindows:$SkipWindows }

    $publish = Join-Path $Root 'artifacts\publish'
    dotnet publish src\Switchboard --no-restore --configuration Release --runtime win-x64 --self-contained true -o $publish
    Assert-BuildStep 'Publish Switchboard'
    $executable = Join-Path $release 'Switchboard.exe'
    Copy-Item -LiteralPath (Join-Path $publish 'Switchboard.exe') -Destination $executable -Force
    Copy-Item -LiteralPath (Join-Path $Root 'docs\Getting started.txt') -Destination $release -Force
    $archive = Join-Path $Root 'artifacts\Switchboard-win-x64.zip'
    Compress-Archive -LiteralPath $executable,$notices,(Join-Path $release 'Getting started.txt') -DestinationPath $archive -Force
    if ($Msix) { & "$PSScriptRoot\scripts\Package.ps1" -ReleasePath $release -Publisher $Publisher }
    Write-Host "Ready at $executable"
    if ($Run) { Start-Process -FilePath $executable }
} finally { Pop-Location }
