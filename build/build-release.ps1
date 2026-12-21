param(
    [string]$Configuration = "Release",
    [ValidateSet("win-x64")]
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
$publisher = $env:FROGPLAYER_PUBLISHER
$publisherSubject = $env:FROGPLAYER_SIGNING_PUBLISHER_SUBJECT
$signingScript = Join-Path $PSScriptRoot "sign-windows-artifacts.ps1"
$signingCertificatePassword = $env:FROGPLAYER_SIGNING_CERTIFICATE_PASSWORD
Remove-Item Env:\FROGPLAYER_SIGNING_CERTIFICATE_PASSWORD -ErrorAction SilentlyContinue

function Invoke-ReleaseSigning {
    param([string]$TargetPath)

    try {
        if (-not [string]::IsNullOrWhiteSpace($signingCertificatePassword)) {
            $env:FROGPLAYER_SIGNING_CERTIFICATE_PASSWORD = $signingCertificatePassword
        }
        & $signingScript -Path $TargetPath -Mode Sign
    }
    finally {
        Remove-Item Env:\FROGPLAYER_SIGNING_CERTIFICATE_PASSWORD -ErrorAction SilentlyContinue
    }
}

if ([string]::IsNullOrWhiteSpace($publisher)) {
    throw "FROGPLAYER_PUBLISHER must contain the verified legal publisher name."
}
if ([string]::IsNullOrWhiteSpace($publisherSubject)) {
    throw "FROGPLAYER_SIGNING_PUBLISHER_SUBJECT must match the signing certificate subject."
}

$versionOutput = & dotnet msbuild $appProject -getProperty:Version
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$appVersion = $versionOutput.Trim()
if ($appVersion -notmatch '^\d+\.\d+\.\d+(\.\d+)?([+-][0-9A-Za-z.-]+)?$') {
    throw "Unsupported application version '$appVersion'. Use a numeric three- or four-part version, optionally with a prerelease suffix."
}
if ($env:GITHUB_REF_TYPE -eq "tag" -and $env:GITHUB_REF_NAME -cne "v$appVersion") {
    throw "Release tag '$env:GITHUB_REF_NAME' must exactly match the application version as 'v$appVersion'."
}
$fileVersion = ($appVersion -split '[+-]', 2)[0]
if (($fileVersion.Split('.')).Count -eq 3) {
    $fileVersion = "$fileVersion.0"
}
$portableZip = Join-Path $portableRoot "FrogPlayer-$appVersion-$archLabel-portable.zip"

Write-Host "1. Running tests in $Configuration..."
dotnet test $slnPath -c $Configuration --no-restore --disable-build-servers -m:1
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

if (Test-Path $portableDir) { Remove-Item $portableDir -Recurse -Force }
New-Item -ItemType Directory -Path $portableDir -Force | Out-Null
New-Item -ItemType Directory -Path $installerDir -Force | Out-Null

Write-Host "2. Publishing self-contained $Runtime bundle to $portableDir..."
dotnet publish $appProject -c $Configuration -r $Runtime --self-contained true --no-restore --disable-build-servers -m:1 -p:PublishReadyToRun=true "-p:Version=$appVersion" "-p:AssemblyVersion=$fileVersion" "-p:FileVersion=$fileVersion" "-p:Company=$publisher" "-p:Copyright=Copyright (c) $(Get-Date -Format yyyy) $publisher" -o $portableDir
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

& (Join-Path $PSScriptRoot "verify-vlc-runtime.ps1") -PublishDirectory $portableDir -Runtime $Runtime

# Trim win-arm64 libvlc native payloads from win-x64 portable/installer bundle if NuGet copied both RIDs
$arm64Vlc = Join-Path $portableDir "libvlc\win-arm64"
if ($Runtime -eq "win-x64" -and (Test-Path $arm64Vlc)) {
    Remove-Item $arm64Vlc -Recurse -Force
}

Copy-Item (Join-Path $repoRoot "docs\THIRD-PARTY-LICENSES.md") -Destination (Join-Path $portableDir "THIRD-PARTY-LICENSES.md") -Force
Copy-Item (Join-Path $repoRoot "docs\COMPATIBILITY.md") -Destination (Join-Path $portableDir "COMPATIBILITY.md") -Force

Write-Host "3. Signing and verifying all executable binaries and DLLs..."
Invoke-ReleaseSigning -TargetPath $portableDir

$checksumFile = Join-Path $portableDir "SHA256SUMS.txt"
Get-ChildItem -Path $portableDir -File -Recurse |
    Where-Object { $_.Name -ne "SHA256SUMS.txt" } |
    ForEach-Object {
        $hash = (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        $relativePath = $_.FullName.Substring($portableDir.Length + 1).Replace("\", "/")
        "$hash  $relativePath"
    } | Set-Content -Path $checksumFile -Encoding UTF8

if (Test-Path $portableZip) { Remove-Item $portableZip -Force }
Write-Host "4. Creating portable archive $portableZip..."
Compress-Archive -Path (Join-Path $portableDir "*") -DestinationPath $portableZip -CompressionLevel Optimal -Force

$makensis = "C:\Program Files (x86)\NSIS\makensis.exe"
if (-not (Test-Path $makensis)) {
    throw "NSIS compiler not found at $makensis"
}

Write-Host "5. Compiling NSIS installer $installerExe..."
$nsiScript = Join-Path $PSScriptRoot "frogplayer-installer.nsi"
Push-Location $PSScriptRoot
try {
    & $makensis /V3 "/DPUBLISH_DIR=$portableDir" "/DOUT_FILE=$installerExe" "/DPRODUCT_VERSION=$appVersion" "/DFILE_VERSION=$fileVersion" "/DPRODUCT_PUBLISHER=$publisher" $nsiScript
    if ($LASTEXITCODE -ne 0) { throw "NSIS compilation failed with exit code $LASTEXITCODE." }
}
finally {
    Pop-Location
}

Write-Host "6. Signing and verifying the NSIS installer..."
Invoke-ReleaseSigning -TargetPath $installerExe

$installerHash = (Get-FileHash $installerExe -Algorithm SHA256).Hash.ToLowerInvariant()
$installerSize = (Get-Item $installerExe).Length
$updateManifest = [ordered]@{
    appId = "com.frogplayer.desktop"
    product = "Frog Player"
    channel = "stable"
    latestVersion = $appVersion
    minimumSupportedVersion = "0.1.0"
    releaseDate = (Get-Date -Format "yyyy-MM-dd")
    mandatory = $false
    releaseNotes = @(
        "Improved media compatibility and playback reliability."
        "Verified required LibVLC codecs, demuxers, and audio outputs in the release build."
    )
    downloadUrl = "https://github.com/sumitsolanki1823-ops/Frog-Media-Player/releases/download/v$appVersion/setup-frogplayer-win64.exe"
    sha256 = $installerHash
    fileSize = $installerSize
    expectedPublisher = $publisher
    releasePageUrl = "https://github.com/sumitsolanki1823-ops/Frog-Media-Player/releases/tag/v$appVersion"
}
$updateManifestPath = Join-Path $repoRoot "artifacts\update.json"
$updateManifestJson = ConvertTo-Json -InputObject $updateManifest -Depth 4
[System.IO.File]::WriteAllText($updateManifestPath, $updateManifestJson, [System.Text.UTF8Encoding]::new($false))

$releaseChecksumFile = Join-Path $repoRoot "artifacts\SHA256SUMS.txt"
@(
    "$((Get-FileHash $portableZip -Algorithm SHA256).Hash.ToLowerInvariant())  portable/$(Split-Path -Leaf $portableZip)"
    "$((Get-FileHash $installerExe -Algorithm SHA256).Hash.ToLowerInvariant())  installer/$(Split-Path -Leaf $installerExe)"
) | Set-Content -Path $releaseChecksumFile -Encoding UTF8

Write-Host "Portable folder : $portableDir"
Write-Host "Portable archive: $portableZip"
Write-Host "NSIS installer  : $installerExe"
Write-Host "Update manifest : $updateManifestPath"
Write-Host "Release checksums: $releaseChecksumFile"
