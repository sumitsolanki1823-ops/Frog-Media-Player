param(
    [ValidateSet("win-x64", "win-arm64")]
    [string]$Runtime = "win-x64",
    [string]$Configuration = "Release",
    [string]$OutputDir = "artifacts/publish"
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$slnPath = Join-Path $repoRoot "FrogPlayer.sln"
$appProject = Join-Path $repoRoot "src/FrogPlayer.App/FrogPlayer.App.csproj"
$targetDir = Join-Path $repoRoot "$OutputDir/$Runtime"

Write-Host "Running pre-package verification for $Runtime ($Configuration)..."
dotnet test $slnPath -c $Configuration
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "Publishing FrogPlayer.App to $targetDir..."
dotnet publish $appProject -c $Configuration -r $Runtime --self-contained false -p:PublishReadyToRun=true -o $targetDir
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

& (Join-Path $PSScriptRoot "verify-vlc-runtime.ps1") -PublishDirectory $targetDir -Runtime $Runtime

$licenseSrc = Join-Path $repoRoot "docs/THIRD-PARTY-LICENSES.md"
Copy-Item $licenseSrc -Destination (Join-Path $targetDir "THIRD-PARTY-LICENSES.md") -Force

$compatSrc = Join-Path $repoRoot "docs/COMPATIBILITY.md"
Copy-Item $compatSrc -Destination (Join-Path $targetDir "COMPATIBILITY.md") -Force

Write-Host "Generating SHA-256 checksums..."
$checksumFile = Join-Path $targetDir "SHA256SUMS.txt"
Get-ChildItem -Path $targetDir -File |
    Where-Object { $_.Name -ne "SHA256SUMS.txt" } |
    ForEach-Object {
        $hash = (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        "$hash  $($_.Name)"
    } | Set-Content -Path $checksumFile -Encoding UTF8

Write-Host "Package ready at $targetDir"
