param(
    [Parameter(Mandatory=$true)][string]$ReleasePath,
    [string]$Publisher = 'CN=Deskori'
)
. "$PSScriptRoot\Environment.ps1"
$toolsProject = Join-Path $Root 'scripts\WindowsTools'
dotnet restore $toolsProject --locked-mode
Assert-BuildStep 'Restore MakeAppx'
$makeAppx = Get-ChildItem -LiteralPath (Join-Path $env:NUGET_PACKAGES 'microsoft.windows.sdk.buildtools') -Filter 'makeappx.exe' -Recurse |
    Where-Object { $_.Directory.Name -eq 'x64' } | Sort-Object FullName -Descending | Select-Object -First 1
if (!$makeAppx) { throw 'MakeAppx is unavailable.' }
$stage = Join-Path $Root 'artifacts\package'
if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
[IO.Directory]::CreateDirectory((Join-Path $stage 'Assets')) | Out-Null
[xml]$manifest=Get-Content -LiteralPath (Join-Path $Root 'packaging\AppxManifest.xml') -Raw
$manifest.Package.Identity.Publisher = $Publisher
$manifest.Save((Join-Path $stage 'AppxManifest.xml'))
foreach ($size in @(44,50,150)) {
    Copy-Item -LiteralPath (Join-Path $Root "assets\Logo$size.png") -Destination (Join-Path $stage 'Assets') -Force
}
foreach ($item in @('Deskori.exe','THIRD-PARTY-NOTICES.txt')) {
    Copy-Item -LiteralPath (Join-Path $ReleasePath $item) -Destination $stage -Force
}
$msix = Join-Path $Root 'artifacts\Deskori-x64-unsigned.msix'
& $makeAppx.FullName pack /o /d $stage /p $msix
Assert-BuildStep 'Build MSIX'
Write-Host "Created $msix. Sign using your own matching publisher certificate before installing."
