$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
$Tools = if ($env:DESKORI_TOOLS) { $env:DESKORI_TOOLS } else { Join-Path $Root '.tools' }
$env:DOTNET_CLI_HOME = Join-Path $Tools 'home'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:NUGET_PACKAGES = Join-Path $Tools 'nuget'
$env:NUGET_HTTP_CACHE_PATH = Join-Path $Tools 'http-cache'
$env:NUGET_PLUGINS_CACHE_PATH = Join-Path $Tools 'plugins-cache'
$env:npm_config_cache = Join-Path $Tools 'npm-cache'
$env:PLAYWRIGHT_BROWSERS_PATH = Join-Path $Tools 'browsers'
$env:TEMP = Join-Path $Tools 'temp'
$env:TMP = $env:TEMP
$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = Join-Path $Tools 'bundles'
[IO.Directory]::CreateDirectory($env:TEMP) | Out-Null
if (Test-Path -LiteralPath (Join-Path $Tools 'dotnet\dotnet.exe')) {
    $env:DOTNET_ROOT = Join-Path $Tools 'dotnet'
    $env:PATH = "$env:DOTNET_ROOT;$env:PATH"
}
function Assert-BuildStep([string] $Name) {
    if ($LASTEXITCODE -ne 0) { throw "$Name failed ($LASTEXITCODE)" }
}
