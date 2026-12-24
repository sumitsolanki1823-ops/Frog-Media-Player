param(
    [Parameter(Mandatory = $true)]
    [string]$Version,
    [Parameter(Mandatory = $true)]
    [string]$DownloadUrl,
    [Parameter(Mandatory = $true)]
    [string]$InstallerPath,
    [string]$Description = "New Frog Player release with playback, UI, and stability improvements.",
    [ValidateSet("win-x64", "win-arm64")]
    [string]$Arch = "win-x64",
    [string]$OutputDir = (Join-Path $PSScriptRoot "updates")
)

$ErrorActionPreference = "Stop"

if (-not (Test-Path -LiteralPath $InstallerPath -PathType Leaf)) {
    throw "Installer file not found: $InstallerPath"
}
if ($Version -notmatch '^\d+\.\d+\.\d+(\.\d+)?$') {
    throw "Version must be X.Y.Z or X.Y.Z.E (got '$Version')."
}
if (-not $DownloadUrl.StartsWith("https://", [StringComparison]::OrdinalIgnoreCase)) {
    throw "DownloadUrl must use HTTPS."
}

$sha256 = (Get-FileHash -LiteralPath $InstallerPath -Algorithm SHA256).Hash.ToUpperInvariant()
New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null

$fileName = "status-$Arch"
$statusPath = Join-Path $OutputDir $fileName
$sidecarPath = "$statusPath.sha256"

# VLC-style plain status format (line 1: version, line 2: HTTPS URL, metadata header, description)
$content = "$Version`n$DownloadUrl`nSHA256: $sha256`n$Description`n"
[System.IO.File]::WriteAllText($statusPath, $content, [System.Text.UTF8Encoding]::new($false))

$statusHash = (Get-FileHash -LiteralPath $statusPath -Algorithm SHA256).Hash.ToUpperInvariant()
[System.IO.File]::WriteAllText($sidecarPath, "$statusHash  $fileName`n", [System.Text.UTF8Encoding]::new($false))

Write-Host "Generated VLC-style status file : $statusPath"
Write-Host "Generated SHA-256 sidecar       : $sidecarPath"
Write-Host "Installer SHA-256               : $sha256"
