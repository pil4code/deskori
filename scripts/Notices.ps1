param([Parameter(Mandatory=$true)][string]$Destination)
$ErrorActionPreference = 'Stop'
$rootPath = Split-Path -Parent $PSScriptRoot
$packages = $env:NUGET_PACKAGES
$notices = [Text.StringBuilder]::new()
function Write-LicenseBlock([string] $Title, [string] $Body) {
    [void]$notices.AppendLine($Title)
    [void]$notices.AppendLine(('=' * $Title.Length))
    [void]$notices.AppendLine($Body.Trim())
    [void]$notices.AppendLine()
}
function Read-LicenseFile([string] $Path) {
    return [IO.File]::ReadAllText($Path)
}
function Find-NuGetFolder([string]$PackageName) {
    $location = Join-Path $packages $PackageName
    return (Get-ChildItem -LiteralPath $location -Directory | Sort-Object -Property { [version]$_.Name } -Descending | Select-Object -First 1).FullName
}
Write-LicenseBlock 'Deskori third-party notices' 'The following notices cover the components redistributed with this build.'
foreach ($module in @('react','react-dom','scheduler','lucide-react','@fontsource-variable/inter')) {
    $folder = Join-Path $rootPath "ui\node_modules\$module"
    $package = Get-Content -Raw -LiteralPath (Join-Path $folder 'package.json') | ConvertFrom-Json
    Write-LicenseBlock "$module $($package.version)" (Read-LicenseFile (Join-Path $folder 'LICENSE'))
}
$runtimePath = Find-NuGetFolder 'microsoft.netcore.app.runtime.win-x64'
$runtimeLicense = Read-LicenseFile (Join-Path $runtimePath 'LICENSE.TXT')
$audioLicense = $runtimeLicense.Replace('Copyright (c) .NET Foundation and Contributors', 'Copyright (c) Mark Heath 2023')
if ($audioLicense -eq $runtimeLicense) { throw 'The .NET license text changed. Update the NAudio notice.' }
Write-LicenseBlock 'NAudio.Core and NAudio.Wasapi 2.2.1' $audioLicense
$webViewPath = Find-NuGetFolder 'microsoft.web.webview2'
Write-LicenseBlock 'Microsoft Edge WebView2 SDK' (Read-LicenseFile (Join-Path $webViewPath 'LICENSE.txt'))
Write-LicenseBlock 'Microsoft Edge WebView2 notices' (Read-LicenseFile (Join-Path $webViewPath 'NOTICE.txt'))
Write-LicenseBlock 'Microsoft Windows SDK for .NET' 'Copyright (c) Microsoft Corporation. All rights reserved. https://aka.ms/WinSDKLicenseURL'
Write-LicenseBlock '.NET runtime, Windows Desktop and System.Management' $runtimeLicense
Write-LicenseBlock '.NET runtime notices' (Read-LicenseFile (Join-Path $runtimePath 'THIRD-PARTY-NOTICES.TXT'))
$management = Find-NuGetFolder 'system.management'
Write-LicenseBlock 'System.Management notices' (Read-LicenseFile (Join-Path $management 'THIRD-PARTY-NOTICES.TXT'))
[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Destination)) | Out-Null
[IO.File]::WriteAllText($Destination, $notices.ToString(), [Text.UTF8Encoding]::new($false))
