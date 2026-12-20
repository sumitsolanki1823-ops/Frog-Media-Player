param(
    [string]$Publisher = "FrogPlayer Studio",
    [string]$TimestampUrl = "http://timestamp.digicert.com",
    [switch]$RecompileInstaller = $true
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$appProject = Join-Path $repoRoot "src\FrogPlayer.App\FrogPlayer.App.csproj"
$portableRoot = Join-Path $repoRoot "artifacts\portable"
$portableDir = Join-Path $portableRoot "FrogPlayer-win-x64"
$installerDir = Join-Path $repoRoot "artifacts\installer"
$installerExe = Join-Path $installerDir "setup-frogplayer-win64.exe"
$nsiScript = Join-Path $PSScriptRoot "frogplayer-installer.nsi"
$makensis = "C:\Program Files (x86)\NSIS\makensis.exe"

if (-not (Test-Path $portableDir)) {
    throw "Portable publish directory not found at '$portableDir'."
}

$subject = "CN=$Publisher"
$cert = Get-ChildItem -Path Cert:\CurrentUser\My |
    Where-Object {
        $_.Subject -eq $subject -and
        $_.HasPrivateKey -and
        ($_.EnhancedKeyUsageList | Where-Object { $_.ObjectId -eq "1.3.6.1.5.5.7.3.3" }) -and
        $_.NotAfter -gt (Get-Date).AddDays(7)
    } |
    Sort-Object NotAfter -Descending |
    Select-Object -First 1

if (-not $cert) {
    Write-Host "Creating self-signed Code Signing certificate in Cert:\CurrentUser\My ($subject)..."
    $cert = New-SelfSignedCertificate `
        -Type CodeSigningCert `
        -Subject $subject `
        -FriendlyName "$Publisher Local Code Signing" `
        -CertStoreLocation "Cert:\CurrentUser\My" `
        -HashAlgorithm SHA256 `
        -KeyLength 2048 `
        -NotAfter (Get-Date).AddYears(3)
}

Write-Host "Using Code Signing Certificate: $($cert.Thumbprint) ($($cert.Subject))"
Write-Warning "Note: A self-signed certificate embeds a real PE Authenticode signature block + timestamp, but does NOT chain to a publicly trusted CA (for Microsoft SmartScreen / CA store trust, sign with a CA-issued certificate via sign-windows-artifacts.ps1)."

$appBinaries = Get-ChildItem -Path $portableDir -File -Recurse |
    Where-Object { $_.Name -like "FrogPlayer*.exe" -or $_.Name -like "FrogPlayer*.dll" }

foreach ($file in $appBinaries) {
    $res = Set-AuthenticodeSignature -FilePath $file.FullName -Certificate $cert -HashAlgorithm SHA256 -TimestampServer $TimestampUrl -IncludeChain All
    if (-not $res.SignerCertificate) {
        throw "Failed to embed Authenticode signature on $($file.FullName): $($res.StatusMessage)"
    }
    Write-Host "Signed $($file.Name) -> Thumbprint=$($res.SignerCertificate.Thumbprint), Timestamped=$($null -ne $res.TimeStamperCertificate)"
}

$checksumFile = Join-Path $portableDir "SHA256SUMS.txt"
Get-ChildItem -Path $portableDir -File -Recurse |
    Where-Object { $_.Name -ne "SHA256SUMS.txt" } |
    ForEach-Object {
        $hash = (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        $relativePath = $_.FullName.Substring($portableDir.Length + 1).Replace("\", "/")
        "$hash  $relativePath"
    } | Set-Content -Path $checksumFile -Encoding UTF8

$versionOutput = (& dotnet msbuild $appProject -getProperty:Version).Trim()
if ([string]::IsNullOrWhiteSpace($versionOutput)) { $versionOutput = "0.1.0" }
$fileVersion = ($versionOutput -split '[+-]', 2)[0]
if (($fileVersion.Split('.')).Count -eq 3) { $fileVersion = "$fileVersion.0" }
$portableZip = Join-Path $portableRoot "FrogPlayer-$versionOutput-win64-portable.zip"

if (Test-Path $portableZip) { Remove-Item $portableZip -Force }
Write-Host "Updating portable ZIP archive: $portableZip..."
Compress-Archive -Path (Join-Path $portableDir "*") -DestinationPath $portableZip -CompressionLevel Optimal -Force

if ($RecompileInstaller) {
    if (-not (Test-Path $makensis)) {
        throw "NSIS not found at $makensis"
    }
    New-Item -ItemType Directory -Path $installerDir -Force | Out-Null
    Write-Host "Recompiling NSIS installer: $installerExe..."
    Push-Location $PSScriptRoot
    try {
        & $makensis /V3 "/DPUBLISH_DIR=$portableDir" "/DOUT_FILE=$installerExe" "/DPRODUCT_VERSION=$versionOutput" "/DFILE_VERSION=$fileVersion" "/DPRODUCT_PUBLISHER=$Publisher" $nsiScript
        if ($LASTEXITCODE -ne 0) { throw "NSIS failed with code $LASTEXITCODE" }
    }
    finally {
        Pop-Location
    }
}

Write-Host "Signing installer: $installerExe..."
$instSig = Set-AuthenticodeSignature -FilePath $installerExe -Certificate $cert -HashAlgorithm SHA256 -TimestampServer $TimestampUrl -IncludeChain All
if (-not $instSig.SignerCertificate) {
    throw "Failed to embed Authenticode signature on ${installerExe}: $($instSig.StatusMessage)"
}

$releaseChecksumFile = Join-Path $repoRoot "artifacts\SHA256SUMS.txt"
@(
    "$((Get-FileHash $portableZip -Algorithm SHA256).Hash.ToLowerInvariant())  portable/$(Split-Path -Leaf $portableZip)"
    "$((Get-FileHash $installerExe -Algorithm SHA256).Hash.ToLowerInvariant())  installer/$(Split-Path -Leaf $installerExe)"
) | Set-Content -Path $releaseChecksumFile -Encoding UTF8

Write-Host "Done! Verify signatures:"
Get-AuthenticodeSignature $installerExe, (Join-Path $portableDir "FrogPlayer.App.exe") | Format-List Path, Status, StatusMessage, SignerCertificate, TimeStamperCertificate
