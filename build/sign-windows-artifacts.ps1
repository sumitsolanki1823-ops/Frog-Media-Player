param(
    [Parameter(Mandatory = $true)]
    [string[]]$Path,
    [ValidateSet("Sign", "Verify")]
    [string]$Mode = "Sign"
)

$ErrorActionPreference = "Stop"

function Get-SignToolPath {
    $kitsRoot = Join-Path ${env:ProgramFiles(x86)} "Windows Kits\10\bin"
    if (-not (Test-Path $kitsRoot)) {
        return $null
    }

    $sdkSignTool = Get-ChildItem -Path $kitsRoot -Directory |
        Sort-Object Name -Descending |
        ForEach-Object {
            $candidate = Join-Path $_.FullName "x64\signtool.exe"
            if (Test-Path $candidate) { $candidate }
        } |
        Select-Object -First 1

    return $sdkSignTool
}

function Get-AuthenticodeTargets {
    $targets = @()
    foreach ($inputPath in $Path) {
        $resolvedPath = Resolve-Path -LiteralPath $inputPath -ErrorAction Stop
        if (Test-Path -LiteralPath $resolvedPath.Path -PathType Container) {
            $targets += Get-ChildItem -LiteralPath $resolvedPath.Path -File -Recurse |
                Where-Object { $_.Extension -in @(".exe", ".dll") } |
                ForEach-Object { $_.FullName }
        }
        else {
            if ([IO.Path]::GetExtension($resolvedPath.Path) -notin @(".exe", ".dll")) {
                throw "Signing target '$($resolvedPath.Path)' is not an executable or DLL."
            }
            $targets += $resolvedPath.Path
        }
    }

    $targets = @($targets | Sort-Object -Unique)
    if ($targets.Count -eq 0) {
        throw "No executable or DLL files were found in the requested signing targets."
    }

    return $targets
}

function Get-SigningCertificate {
    param(
        [string]$CertificateThumbprint,
        [string]$StoreName,
        [string]$StoreLocation
    )

    $storeLocationValue = [System.Enum]::Parse(
        [System.Security.Cryptography.X509Certificates.StoreLocation],
        $StoreLocation
    )
    $store = [System.Security.Cryptography.X509Certificates.X509Store]::new($StoreName, $storeLocationValue)
    try {
        $store.Open([System.Security.Cryptography.X509Certificates.OpenFlags]::ReadOnly)
        $matches = @($store.Certificates | Where-Object {
            ($_.Thumbprint -replace "\s", "") -eq ($CertificateThumbprint -replace "\s", "")
        })
    }
    finally {
        $store.Close()
    }

    if ($matches.Count -ne 1) {
        throw "Expected one signing certificate with thumbprint '$CertificateThumbprint' in $StoreLocation\$StoreName; found $($matches.Count)."
    }

    if (-not $matches[0].HasPrivateKey) {
        throw "Signing certificate '$CertificateThumbprint' does not have an accessible private key."
    }

    if ((Get-Date) -lt $matches[0].NotBefore -or (Get-Date) -gt $matches[0].NotAfter) {
        throw "Signing certificate '$CertificateThumbprint' is not currently valid."
    }

    return $matches[0]
}

function Assert-ExpectedPublisher {
    param(
        [System.Security.Cryptography.X509Certificates.X509Certificate2]$Certificate,
        [string]$ExpectedSubject,
        [string]$ExpectedPublisher
    )

    if ($Certificate.Subject -cne $ExpectedSubject) {
        throw "Signing certificate subject '$($Certificate.Subject)' does not exactly match configured subject '$ExpectedSubject'."
    }
    if (-not $Certificate.HasPrivateKey) {
        throw "Signing certificate '$($Certificate.Thumbprint)' does not have an accessible private key."
    }
    if ((Get-Date) -lt $Certificate.NotBefore -or (Get-Date) -gt $Certificate.NotAfter) {
        throw "Signing certificate '$($Certificate.Thumbprint)' is not currently valid."
    }

    $certificatePublisher = $Certificate.GetNameInfo(
        [System.Security.Cryptography.X509Certificates.X509NameType]::SimpleName,
        $false
    )
    if ($certificatePublisher -cne $ExpectedPublisher) {
        throw "Publisher '$ExpectedPublisher' does not match the signing certificate's verified common name '$certificatePublisher'."
    }
}

function Invoke-SignTool {
    param(
        [string]$SignToolPath,
        [string[]]$Arguments,
        [string]$Operation
    )

    $output = & $SignToolPath @Arguments 2>&1
    $exitCode = $LASTEXITCODE
    $output | ForEach-Object { Write-Host $_ }
    if ($exitCode -ne 0) {
        throw "SignTool $Operation failed with exit code $exitCode."
    }
}

function Test-AuthenticodeSignature {
    param(
        [string]$SignToolPath,
        [string]$FilePath,
        [string]$ExpectedSubject,
        [string]$ExpectedPublisher
    )

    if ($SignToolPath) {
        Invoke-SignTool -SignToolPath $SignToolPath -Arguments @(
            "verify", "/pa", "/all", "/v", $FilePath
        ) -Operation "verification for '$FilePath'"
    }

    $signature = Get-AuthenticodeSignature -FilePath $FilePath
    if ($signature.Status -ne [System.Management.Automation.SignatureStatus]::Valid) {
        throw "Authenticode status for '$FilePath' is '$($signature.Status)': $($signature.StatusMessage)"
    }
    if (-not $signature.SignerCertificate) {
        throw "No signing certificate was found on '$FilePath'."
    }
    if ($signature.SignerCertificate.Subject -cne $ExpectedSubject) {
        throw "Signed publisher on '$FilePath' is '$($signature.SignerCertificate.Subject)', not '$ExpectedSubject'."
    }
    if (-not $signature.TimeStamperCertificate) {
        throw "No RFC 3161 timestamp was found on '$FilePath'."
    }

    $certificatePublisher = $signature.SignerCertificate.GetNameInfo(
        [System.Security.Cryptography.X509Certificates.X509NameType]::SimpleName,
        $false
    )
    if ($certificatePublisher -cne $ExpectedPublisher) {
        throw "Signed publisher '$certificatePublisher' on '$FilePath' does not match '$ExpectedPublisher'."
    }

    Write-Host "Verified signature, certificate chain, RFC 3161 timestamp, and publisher: $FilePath"
}

$signToolPath = Get-SignToolPath
if (-not $signToolPath) {
    Write-Warning "Windows SDK SignTool (signtool.exe) not found; falling back to PowerShell Set-AuthenticodeSignature."
}
$targets = Get-AuthenticodeTargets
$expectedSubject = $env:FROGPLAYER_SIGNING_PUBLISHER_SUBJECT
$expectedPublisher = $env:FROGPLAYER_PUBLISHER

if ([string]::IsNullOrWhiteSpace($expectedSubject)) {
    throw "FROGPLAYER_SIGNING_PUBLISHER_SUBJECT must match the signing certificate subject."
}
if ([string]::IsNullOrWhiteSpace($expectedPublisher)) {
    throw "FROGPLAYER_PUBLISHER must contain the verified legal publisher name."
}

$certificateThumbprint = $env:FROGPLAYER_SIGNING_CERTIFICATE_THUMBPRINT
$certificateStore = if ($env:FROGPLAYER_SIGNING_CERTIFICATE_STORE) {
    $env:FROGPLAYER_SIGNING_CERTIFICATE_STORE
}
else {
    "My"
}
$certificateStoreLocation = if ($env:FROGPLAYER_SIGNING_CERTIFICATE_STORE_LOCATION) {
    $env:FROGPLAYER_SIGNING_CERTIFICATE_STORE_LOCATION
}
else {
    "CurrentUser"
}
$certificatePath = $env:FROGPLAYER_SIGNING_CERTIFICATE_PATH
$certificatePassword = $env:FROGPLAYER_SIGNING_CERTIFICATE_PASSWORD
$certificate = $null
$removeImportedCertificate = $false

try {
    if ($Mode -eq "Sign") {
        if (-not [string]::IsNullOrWhiteSpace($certificatePath)) {
            if ([string]::IsNullOrWhiteSpace($certificatePassword)) {
                throw "FROGPLAYER_SIGNING_CERTIFICATE_PASSWORD is required when using a PFX certificate."
            }
            if ($certificateStoreLocation -ne "CurrentUser" -or $certificateStore -ne "My") {
                throw "PFX certificates are imported into CurrentUser\My; do not override the certificate store for PFX mode."
            }

            $securePassword = ConvertTo-SecureString -String $certificatePassword -AsPlainText -Force
            $existingCertificate = $null
            if ($certificateThumbprint) {
                $existingCertificate = Get-ChildItem -Path Cert:\CurrentUser\My |
                    Where-Object { $_.Thumbprint -eq $certificateThumbprint } |
                    Select-Object -First 1
            }

            if ($certificateThumbprint -and $existingCertificate) {
                $certificate = $existingCertificate
            }
            else {
                if (-not (Test-Path -LiteralPath $certificatePath -PathType Leaf)) {
                    throw "Signing PFX file was not found at '$certificatePath'."
                }

                $importedCertificates = Import-PfxCertificate `
                    -FilePath $certificatePath `
                    -CertStoreLocation Cert:\CurrentUser\My `
                    -Password $securePassword
                $certificate = @($importedCertificates | Where-Object { $_.HasPrivateKey }) |
                    Where-Object {
                        [string]::IsNullOrWhiteSpace($certificateThumbprint) -or
                        $_.Thumbprint -eq $certificateThumbprint
                    } |
                    Select-Object -First 1
                if (-not $certificate) {
                    throw "The PFX did not import a signing certificate with a private key."
                }
                $certificateThumbprint = $certificate.Thumbprint
                $removeImportedCertificate = $true
            }
        }
        elseif ([string]::IsNullOrWhiteSpace($certificateThumbprint)) {
            throw "Configure FROGPLAYER_SIGNING_CERTIFICATE_THUMBPRINT for a certificate store or FROGPLAYER_SIGNING_CERTIFICATE_PATH and FROGPLAYER_SIGNING_CERTIFICATE_PASSWORD for a PFX."
        }
    }

    if ($Mode -eq "Sign") {
        if (-not $certificate) {
            $certificate = Get-SigningCertificate `
                -CertificateThumbprint $certificateThumbprint `
                -StoreName $certificateStore `
                -StoreLocation $certificateStoreLocation
        }

        Assert-ExpectedPublisher `
            -Certificate $certificate `
            -ExpectedSubject $expectedSubject `
            -ExpectedPublisher $expectedPublisher

        $timestampUrl = if ($env:FROGPLAYER_TIMESTAMP_URL) {
            $env:FROGPLAYER_TIMESTAMP_URL
        }
        else {
            "http://timestamp.digicert.com"
        }
        $timestampUri = [Uri]$timestampUrl
        if ($timestampUri.Scheme -notin @("http", "https") -or [string]::IsNullOrWhiteSpace($timestampUri.Host)) {
            throw "FROGPLAYER_TIMESTAMP_URL must be an HTTP(S) URL for a trusted RFC 3161 timestamp authority."
        }

        $signArguments = @("sign", "/fd", "SHA256", "/tr", $timestampUrl, "/td", "SHA256", "/sha1", $certificateThumbprint, "/s", $certificateStore, "/d", "Frog Player")
        if ($certificateStoreLocation -eq "LocalMachine") {
            $signArguments += "/sm"
        }
        elseif ($certificateStoreLocation -ne "CurrentUser") {
            throw "FROGPLAYER_SIGNING_CERTIFICATE_STORE_LOCATION must be CurrentUser or LocalMachine."
        }
        $signArguments += "/v"

        foreach ($target in $targets) {
            if ($signToolPath) {
                Invoke-SignTool -SignToolPath $signToolPath -Arguments ($signArguments + @($target)) -Operation "signing for '$target'"
            }
            else {
                $sigResult = Set-AuthenticodeSignature `
                    -FilePath $target `
                    -Certificate $certificate `
                    -HashAlgorithm SHA256 `
                    -TimestampServer $timestampUrl `
                    -IncludeChain All
                if ($sigResult.Status -eq [System.Management.Automation.SignatureStatus]::NotSigned) {
                    throw "Set-AuthenticodeSignature failed for '$target': $($sigResult.StatusMessage)"
                }
            }
        }
    }

    foreach ($target in $targets) {
        Test-AuthenticodeSignature `
            -SignToolPath $signToolPath `
            -FilePath $target `
            -ExpectedSubject $expectedSubject `
            -ExpectedPublisher $expectedPublisher
    }
}
finally {
    if ($removeImportedCertificate -and $certificateThumbprint) {
        Remove-Item -LiteralPath "Cert:\CurrentUser\My\$certificateThumbprint" -Force -ErrorAction SilentlyContinue
    }
}
