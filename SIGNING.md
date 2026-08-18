# Signing a GitHub release

Use a publicly trusted Windows code-signing certificate for public releases. A self-signed certificate is suitable only for private testing and normally does not remove Microsoft Defender SmartScreen warnings.

## Prerequisites

1. Obtain an OV/EV code-signing certificate from a trusted certificate authority, or use Microsoft's Artifact Signing service.
2. Install the Windows 10/11 SDK so `signtool.exe` is available.
3. Keep the certificate private key and password outside the repository. Use GitHub Actions secrets or a protected certificate store for automation.
4. Use the RFC 3161 timestamp URL supplied by your certificate authority.

## Build and sign

Sign the application before embedding it in Setup, and then sign Setup. `-SkipAppBuild` is important because rebuilding would overwrite the signed application.

```powershell
.\Build-App.ps1

$signTool = 'C:\Program Files (x86)\Windows Kits\10\bin\<SDK-version>\x64\signtool.exe'
$timestamp = '<RFC-3161 timestamp URL from your certificate authority>'

& $signTool sign /fd SHA256 /f 'C:\secure\PublisherCertificate.pfx' /p '<PFX password>' `
    /tr $timestamp /td SHA256 /d 'Quick Control Battery Gauge for Lenovo' `
    '.\build\BatteryGaugeForLenovo.exe'

.\Build-Installer.ps1 -SkipAppBuild

& $signTool sign /fd SHA256 /f 'C:\secure\PublisherCertificate.pfx' /p '<PFX password>' `
    /tr $timestamp /td SHA256 /d 'Quick Control Battery Gauge Setup' `
    '.\build\QuickControlBatteryGaugeForLenovo-Setup.exe'
```

If the certificate is installed in the Windows certificate store, select it by SHA-1 certificate thumbprint instead of exposing a PFX password:

```powershell
& $signTool sign /fd SHA256 /sha1 '<certificate thumbprint>' `
    /tr $timestamp /td SHA256 '.\build\QuickControlBatteryGaugeForLenovo-Setup.exe'
```

## Verify before publishing

```powershell
& $signTool verify /pa /all /v '.\build\BatteryGaugeForLenovo.exe'
& $signTool verify /pa /all /v '.\build\QuickControlBatteryGaugeForLenovo-Setup.exe'
Get-AuthenticodeSignature '.\build\QuickControlBatteryGaugeForLenovo-Setup.exe' | Format-List
```

Sign only after the final build. Any change to a signed executable invalidates its signature. Calculate the SHA-256 checksum after signing and publish that checksum with the GitHub release.

Even a newly signed file can initially show a SmartScreen reputation warning. Consistently signing releases with the same trusted publisher identity allows reputation to accumulate; a self-signed certificate does not provide public trust.
