param(
    [string]$IdentityName = "FrogPlayerStudio.FrogPlayer",
    [string]$DisplayName = "Frog Media Player",
    [string]$Publisher = "CN=FrogPlayer Studio",
    [string]$PublisherDisplayName = "FrogPlayer Studio",
    [string]$Version = "1.0.0.0",
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [switch]$IncludeBundledYtDlp,
    [switch]$SignForLocalTest
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$appProject = Join-Path $repoRoot "src\FrogPlayer.App\FrogPlayer.App.csproj"
$templatePath = Join-Path $PSScriptRoot "msix\AppxManifest.xml.template"
$msixAssetsDir = Join-Path $repoRoot "assets\msix"
$stageDir = Join-Path $repoRoot "artifacts\msix\stage-win-x64"
$outDir = Join-Path $repoRoot "artifacts\msix"
$msixOut = Join-Path $outDir "FrogPlayer-$Version-win-x64.msix"

function Resolve-SdkTool([string]$exeName) {
    $nugetMatch = Get-ChildItem "$env:USERPROFILE\.nuget\packages\microsoft.windows.sdk.buildtools" -Filter $exeName -Recurse -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -like "*\x64\$exeName" } |
        Sort-Object FullName -Descending |
        Select-Object -First 1
    if ($nugetMatch) { return $nugetMatch.FullName }

    $kitMatch = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin" -Filter $exeName -Recurse -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -like "*\x64\$exeName" } |
        Sort-Object FullName -Descending |
        Select-Object -First 1
    if ($kitMatch) { return $kitMatch.FullName }

    throw "Could not locate $exeName in Windows Kits 10 or NuGet Microsoft.Windows.SDK.BuildTools."
}

$makeAppx = Resolve-SdkTool "makeappx.exe"
$makePri = Resolve-SdkTool "makepri.exe"
Write-Host "Using MakeAppx: $makeAppx"
Write-Host "Using MakePri : $makePri"

if (Test-Path $stageDir) { Remove-Item $stageDir -Recurse -Force }
New-Item -ItemType Directory -Path $stageDir -Force | Out-Null
New-Item -ItemType Directory -Path $outDir -Force | Out-Null

$storeFlag = if ($IncludeBundledYtDlp) { "false" } else { "true" }
Write-Host "Publishing FrogPlayer.App ($Configuration, win-x64, StoreBuild=$storeFlag)..."
& dotnet publish $appProject `
    -c $Configuration `
    -r win-x64 `
    --self-contained true `
    -p:PublishReadyToRun=true `
    -p:StoreBuild=$storeFlag `
    -p:Version=$Version `
    -p:Company="$PublisherDisplayName" `
    -o $stageDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with code $LASTEXITCODE" }

# Trim unused win-arm64 LibVLC binaries & PDB debug symbols from the x64 Store package
$arm64Vlc = Join-Path $stageDir "libvlc\win-arm64"
if (Test-Path $arm64Vlc) { Remove-Item $arm64Vlc -Recurse -Force }
Get-ChildItem -Path $stageDir -Filter "*.pdb" -Recurse | Remove-Item -Force
$createdump = Join-Path $stageDir "createdump.exe"
if (Test-Path $createdump) { Remove-Item $createdump -Force }

$stageAssets = Join-Path $stageDir "Assets"
New-Item -ItemType Directory -Path $stageAssets -Force | Out-Null
Copy-Item (Join-Path $msixAssetsDir "*.png") -Destination $stageAssets -Force

function Escape-Xml([string]$val) {
    return [System.Security.SecurityElement]::Escape($val)
}

$manifestText = [System.IO.File]::ReadAllText($templatePath)
$manifestText = $manifestText.Replace("__IDENTITY_NAME__", (Escape-Xml $IdentityName))
$manifestText = $manifestText.Replace("__APP_DISPLAY_NAME__", (Escape-Xml $DisplayName))
$manifestText = $manifestText.Replace("__PUBLISHER__", (Escape-Xml $Publisher))
$manifestText = $manifestText.Replace("__PUBLISHER_DISPLAY_NAME__", (Escape-Xml $PublisherDisplayName))
$manifestText = $manifestText.Replace("__VERSION__", (Escape-Xml $Version))
[System.IO.File]::WriteAllText((Join-Path $stageDir "AppxManifest.xml"), $manifestText, [System.Text.UTF8Encoding]::new($false))

# Generate PRI resource index cleanly for Store tile scaling
$priConfig = Join-Path $outDir "priconfig.xml"
& $makePri createconfig /cf $priConfig /dq "en-US" /o
if ($LASTEXITCODE -ne 0) { throw "makepri createconfig failed with code $LASTEXITCODE" }
& $makePri new /pr $stageDir /cf $priConfig /mn (Join-Path $stageDir "AppxManifest.xml") /of (Join-Path $stageDir "resources.pri") /o
if ($LASTEXITCODE -ne 0) { throw "makepri new failed with code $LASTEXITCODE" }
if (Test-Path $priConfig) { Remove-Item $priConfig -Force }

if (Test-Path $msixOut) { Remove-Item $msixOut -Force }
Write-Host "Packing MSIX: $msixOut..."
& $makeAppx pack /d $stageDir /p $msixOut /o
if ($LASTEXITCODE -ne 0) { throw "makeappx pack failed with code $LASTEXITCODE" }

if ($SignForLocalTest) {
    $cert = Get-ChildItem Cert:\CurrentUser\My |
        Where-Object { $_.Subject -eq $Publisher -and $_.HasPrivateKey } |
        Sort-Object NotAfter -Descending |
        Select-Object -First 1
    if ($cert) {
        $sig = Set-AuthenticodeSignature -FilePath $msixOut -Certificate $cert -HashAlgorithm SHA256 -TimestampServer "http://timestamp.digicert.com" -IncludeChain All
        Write-Host "Local test signed MSIX: Thumbprint=$($sig.SignerCertificate.Thumbprint)"
    } else {
        Write-Warning "No matching local cert for '$Publisher' found; left unsigned (Microsoft Store Partner Center signs MSIX on upload)."
    }
}

$hash = (Get-FileHash $msixOut -Algorithm SHA256).Hash
$size = (Get-Item $msixOut).Length
Write-Host "MSIX ready: $msixOut ($size bytes, SHA256=$hash)"
