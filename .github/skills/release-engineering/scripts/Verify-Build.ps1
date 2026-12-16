param(
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
Write-Host "Building FrogPlayer.sln ($Configuration)..."
dotnet build FrogPlayer.sln -c $Configuration --no-incremental
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "Running FrogPlayer test suites..."
dotnet test FrogPlayer.sln -c $Configuration --no-build
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "Release verification passed."
