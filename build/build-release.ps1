param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64"
)

$ErrorActionPreference = "Stop"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"

$repoRoot = Split-Path -Parent $PSScriptRoot
$slnPath = Join-Path $repoRoot "FrogPlayer.sln"
$appProject = Join-Path $repoRoot "src\FrogPlayer.App\FrogPlayer.App.csproj"
$portableRoot = Join-Path $repoRoot "artifacts\portable"
$portableDir = Join-Path $portableRoot "FrogPlayer-$Runtime"
$installerDir = Join-Path $repoRoot "artifacts\installer"
$archLabel = if ($Runtime -eq "win-x64") { "win64" } else { $Runtime }
$installerExe = Join-Path $installerDir "setup-frogplayer-$archLabel.exe"
$portableZip = Join-Path $portableRoot "FrogPlayer-0.1.0-$archLabel-portable.zip"

Write-Host "1. Running tests in $Configuration..."
dotnet test $slnPath -c $Configuration --no-restore --disable-build-servers -m:1
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

if (Test-Path $portableDir) { Remove-Item $portableDir -Recurse -Force }
New-Item -ItemType Directory -Path $portableDir -Force | Out-Null
New-Item -ItemType Directory -Path $installerDir -Force | Out-Null

Write-Host "2. Publishing self-contained $Runtime bundle to $portableDir..."
dotnet publish $appProject -c $Configuration -r $Runtime --self-contained true --no-restore --disable-build-servers -m:1 -p:PublishReadyToRun=true -o $portableDir
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

# Trim win-arm64 libvlc native payloads from win-x64 portable/installer bundle if NuGet copied both RIDs
$arm64Vlc = Join-Path $portableDir "libvlc\win-arm64"
if ($Runtime -eq "win-x64" -and (Test-Path $arm64Vlc)) {
    Remove-Item $arm64Vlc -Recurse -Force
}

Copy-Item (Join-Path $repoRoot "docs\THIRD-PARTY-LICENSES.md") -Destination (Join-Path $portableDir "THIRD-PARTY-LICENSES.md") -Force
Copy-Item (Join-Path $repoRoot "docs\COMPATIBILITY.md") -Destination (Join-Path $portableDir "COMPATIBILITY.md") -Force

$checksumFile = Join-Path $portableDir "SHA256SUMS.txt"
Get-ChildItem -Path $portableDir -File |
    Where-Object { $_.Name -ne "SHA256SUMS.txt" } |
    ForEach-Object {
        $hash = (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        "$hash  $($_.Name)"
    } | Set-Content -Path $checksumFile -Encoding UTF8

$sevenZip = "C:\Program Files\7-Zip\7z.exe"
if (Test-Path $sevenZip) {
    if (Test-Path $portableZip) { Remove-Item $portableZip -Force }
    Write-Host "3. Creating portable archive $portableZip..."
    & $sevenZip a -tzip -mx=7 $portableZip "$portableDir\*" | Out-Null
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

$makensis = "C:\Program Files (x86)\NSIS\makensis.exe"
if (-not (Test-Path $makensis)) {
    throw "NSIS compiler not found at $makensis"
}

Write-Host "4. Compiling NSIS installer $installerExe..."
$nsiScript = Join-Path $PSScriptRoot "frogplayer-installer.nsi"
& $makensis /V3 "/DPUBLISH_DIR=$portableDir" "/DOUT_FILE=$installerExe" $nsiScript
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "Portable folder : $portableDir"
Write-Host "Portable archive: $portableZip"
Write-Host "NSIS installer  : $installerExe"
