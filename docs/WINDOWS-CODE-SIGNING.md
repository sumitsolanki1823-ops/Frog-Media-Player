# Windows Code Signing and Release

Frog Player's Windows x64 release is signed with SHA-256 Authenticode using
SignTool from the Windows SDK. The release script signs every `.exe` and `.dll`
in the portable publish directory, including `FrogPlayer.App.exe`, and signs
`setup-frogplayer-win64.exe` after NSIS compiles it. It then verifies each
signature, trust chain, RFC 3161 timestamp, and publisher before producing the
release archive and checksums. A release fails rather than falling back to an
unsigned artifact.

## Production certificate

Obtain a code-signing certificate issued by a publicly trusted certificate
authority to the publisher's verified legal entity (OV or EV). Do not use a
self-signed certificate for production distribution. Protect the private key
with the CA's hardware token/HSM or an access-controlled PFX kept outside the
repository. Limit release access to trusted maintainers and use protected
GitHub environments/approvals for signing secrets.

Install the Windows 10 or Windows 11 SDK, including its **Windows SDK Signing
Tools** feature. The scripts locate the x64 `signtool.exe` under
`%ProgramFiles(x86)%\Windows Kits\10\bin`.

### Certificate in the Windows certificate store

Install the CA-issued signing certificate and private key in `CurrentUser\My`
(or `LocalMachine\My` for a controlled build service). Set these process
environment variables before building:

```powershell
$env:FROGPLAYER_SIGNING_CERTIFICATE_THUMBPRINT = "CERTIFICATE_THUMBPRINT"
$env:FROGPLAYER_SIGNING_CERTIFICATE_STORE = "My"
$env:FROGPLAYER_SIGNING_CERTIFICATE_STORE_LOCATION = "CurrentUser"
$env:FROGPLAYER_SIGNING_PUBLISHER_SUBJECT = "CN=Legal Publisher Name, O=Legal Publisher Name, C=US"
$env:FROGPLAYER_PUBLISHER = "Legal Publisher Name"
```

Replace the example legal name and subject with the values from the certificate.
`FROGPLAYER_PUBLISHER` must match the certificate's common name; the configured
subject must exactly match the certificate subject. Do not copy these example
values as a real identity.

### PFX certificate

For local builds, provide a protected PFX path and a password through the
process environment. The script imports the certificate into the current
user's personal store, signs by thumbprint (the PFX password is not passed to
SignTool), then removes the imported certificate:

```powershell
$env:FROGPLAYER_SIGNING_CERTIFICATE_PATH = "C:\secure\frogplayer-signing.pfx"
# Supply FROGPLAYER_SIGNING_CERTIFICATE_PASSWORD from a protected secret manager.
```

The signing script reads the password from the process environment and converts
it to a `SecureString` for certificate import. Prefer a certificate store or
inject the password from a protected secret manager. Never put a password or
private key in source, workflow YAML, command-line arguments, logs, or
checked-in files. Keep the PFX outside the workspace and remove the process
variable after the build.

## GitHub Actions release configuration

Create these repository/environment secrets for the protected release job:

| Secret | Value |
|---|---|
| `FROGPLAYER_SIGNING_CERTIFICATE_BASE64` | Base64-encoded CA-issued PFX |
| `FROGPLAYER_SIGNING_CERTIFICATE_PASSWORD` | PFX password |
| `FROGPLAYER_SIGNING_PUBLISHER_SUBJECT` | Exact certificate subject |
| `FROGPLAYER_PUBLISHER` | Verified legal publisher name, matching the certificate common name |

The workflow decodes the PFX to the runner's temporary directory, imports it
only for signing, removes the imported signing certificate, and deletes the
temporary PFX even if the build fails. Protect the environment and restrict
who can trigger/tag releases. Only tags exactly matching the app's
`Directory.Build.props` version (for example `v0.1.0`) produce a GitHub Release.
The workflow's normal branch and pull-request jobs build and test without
access to signing secrets and do not publish release artifacts.

## Build a signed release locally

Run from the `FrogPlayer` directory in PowerShell on Windows with .NET 8, the
Windows SDK signing tools, and NSIS installed. Restore before running the
release script:

```powershell
dotnet restore .\FrogPlayer.sln
$env:FROGPLAYER_PUBLISHER = "Legal Publisher Name"
$env:FROGPLAYER_SIGNING_PUBLISHER_SUBJECT = "CN=Legal Publisher Name, O=Legal Publisher Name, C=US"
$env:FROGPLAYER_SIGNING_CERTIFICATE_THUMBPRINT = "CERTIFICATE_THUMBPRINT"
$env:FROGPLAYER_SIGNING_CERTIFICATE_STORE = "My"
$env:FROGPLAYER_SIGNING_CERTIFICATE_STORE_LOCATION = "CurrentUser"
.\build\build-release.ps1 -Configuration Release -Runtime win-x64
```

For a PFX, replace the thumbprint configuration with
`FROGPLAYER_SIGNING_CERTIFICATE_PATH` and
`FROGPLAYER_SIGNING_CERTIFICATE_PASSWORD`. Do not save secrets in PowerShell
profiles or scripts.
The default RFC 3161 timestamp authority is DigiCert
(`http://timestamp.digicert.com`); override it only with another trusted TSA
using `FROGPLAYER_TIMESTAMP_URL`. The timestamp token is signed by the TSA and
its trust chain is checked during verification.

The script runs the solution tests, publishes the self-contained x64 app with
the verified publisher metadata, signs and verifies all executable/DLL files,
creates the portable ZIP, compiles the installer with the actual application
version and legal publisher, and signs/verifies the installer. Output files:

- `artifacts\portable\FrogPlayer-<version>-win64-portable.zip`
- `artifacts\installer\setup-frogplayer-win64.exe`
- `artifacts\SHA256SUMS.txt`

Installer version resources contain Product Name `Frog Player`, the configured
legal Publisher, Original Filename `Frog Player Setup`, the application
version, and Architecture `x64`.

## Verify signatures

The release script runs these checks automatically and stops on any failure.
To repeat them after a build, set the expected subject and publisher as above:

```powershell
.\build\sign-windows-artifacts.ps1 `
    -Path @(
        ".\artifacts\portable\FrogPlayer-win-x64",
        ".\artifacts\installer\setup-frogplayer-win64.exe"
    ) `
    -Mode Verify

Get-AuthenticodeSignature .\artifacts\installer\setup-frogplayer-win64.exe |
    Format-List Status, StatusMessage, SignerCertificate, TimeStamperCertificate

$signtool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin" `
    -Filter signtool.exe -Recurse |
    Where-Object { $_.FullName -match '\\x64\\signtool\.exe$' } |
    Sort-Object FullName -Descending |
    Select-Object -First 1 -ExpandProperty FullName
& $signtool verify /pa /all /v .\artifacts\installer\setup-frogplayer-win64.exe
if ($LASTEXITCODE -ne 0) { throw "Installer signature verification failed." }
```

Verification requires a machine with the issuing CA chain available and access
to certificate revocation services. The verification script checks SignTool's
Authenticode policy result, PowerShell's `Valid` status, exact publisher
subject, the configured legal publisher common name, and presence of an RFC
3161 timestamp. The SignTool policy verification validates the signer and
timestamp chains.

## Renewal and incident handling

Renew before expiration, using a newly issued certificate for the same verified
publisher. Update the protected PFX/password or certificate-store thumbprint
and exact subject together, validate them on a protected test build, then
publish a newly signed release. Keep signing keys private and retain the prior
certificate only as long as needed for audits and trusted historical
verification. A valid trusted timestamp allows Windows to validate a signature
after the signing certificate expires, provided the signature and timestamp
chains remain trusted and unrevoked.

An Authenticode signature does **not** guarantee immediate Microsoft
SmartScreen reputation or prevent every warning. Reputation is evaluated
separately and can take time to build, including for correctly signed new
publishers and files. Submit suspected false positives and request review via
[Microsoft Security Intelligence file submission](https://www.microsoft.com/en-us/wdsi/filesubmission).
For SmartScreen or reputation issues, use Microsoft's
[security intelligence support](https://www.microsoft.com/en-us/wdsi/support),
provide the exact signed file and publisher details, and distribute the
verified release through the official project channel while Microsoft reviews
it. Do not claim that signing bypasses SmartScreen or instruct users to disable
Windows security protections.
