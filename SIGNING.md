# SIGNING.md — Code Signing Guide for Extreme Ultra Deep Cleaner PRO 2.0

## Why Code Signing Matters

Unsigned executables trigger Windows SmartScreen warnings ("Unknown publisher"). 
A valid Authenticode signature from a trusted CA removes this warning and establishes trust.

---

## Option 1 — Commercial Code Signing Certificate (Recommended)

**Providers:** DigiCert, Sectigo, SSL.com, Certum

### Steps
1. Purchase an OV (Organization Validation) or EV (Extended Validation) certificate.
   - EV certificates provide immediate SmartScreen trust and are recommended.

2. Export the certificate as a .pfx file with a strong password.

3. Sign the published executable:
   `powershell
   signtool.exe sign ^
     /fd SHA256 ^
     /td SHA256 ^
     /tr http://timestamp.digicert.com ^
     /f YourCertificate.pfx ^
     /p YourPassword ^
     ExtremeUltraDeepCleaner\publish\ExtremeUltraDeepCleaner.exe
   `

4. Verify the signature:
   `powershell
   signtool.exe verify /pa /v ExtremeUltraDeepCleaner\publish\ExtremeUltraDeepCleaner.exe
   `

---

## Option 2 — Self-Signed Certificate (Development / Testing Only)

> ⚠ Self-signed certificates will still trigger SmartScreen. Use only for internal testing.

`powershell
# Create self-signed certificate
$cert = New-SelfSignedCertificate -DnsName "ExtremeUltraDeepCleaner" `
    -Type CodeSigning -CertStoreLocation Cert:\CurrentUser\My

# Export to pfx
$pfxPath = ".\dev-cert.pfx"
$pwd = ConvertTo-SecureString -String "DevPassword123!" -Force -AsPlainText
Export-PfxCertificate -Cert $cert -FilePath $pfxPath -Password $pwd

# Sign the executable
Set-AuthenticodeSignature -FilePath ExtremeUltraDeepCleaner\publish\ExtremeUltraDeepCleaner.exe `
    -Certificate $cert -TimestampServer "http://timestamp.digicert.com"
`

---

## Option 3 — GitHub Actions Automated Signing

Add to .github/workflows/release.yml:

`yaml
- name: Sign executable
  run: |
    signtool sign /fd SHA256 /td SHA256 `
      /tr ${{ secrets.TIMESTAMP_SERVER }} `
      /f ${{ secrets.CERTIFICATE_PATH }} `
      /p ${{ secrets.CERTIFICATE_PASSWORD }} `
      ExtremeUltraDeepCleaner/publish/ExtremeUltraDeepCleaner.exe
  env:
    TIMESTAMP_SERVER: http://timestamp.digicert.com
`

Store your .pfx file as an encrypted GitHub Secret.

---

## SHA-256 Verification

After publishing, generate a hash for distribution:

`powershell
Get-FileHash ExtremeUltraDeepCleaner\publish\ExtremeUltraDeepCleaner.exe -Algorithm SHA256 |
    Format-List
`

Include this hash in your GitHub Release notes so users can verify the download.

---

## SmartScreen Trust Building

Even with a valid OV certificate, SmartScreen requires the application to accumulate
download reputation before the warning disappears. This typically takes:
- OV certificate: Several hundred downloads over 2-4 weeks
- EV certificate: Immediate trust upon first run
