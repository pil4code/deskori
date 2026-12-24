# Quick compile while developing. Pass dotnet arguments straight through.
. "$PSScriptRoot\Environment.ps1"
Set-Location $Root
dotnet @args
exit $LASTEXITCODE
