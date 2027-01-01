#Requires -RunAsAdministrator
# Signiert CableLens.exe mit einem Zertifikat, das nur auf diesem PC gilt. Danach wird der private Schluessel geloescht.
$ErrorActionPreference = 'Stop'
$exe = Join-Path $PSScriptRoot 'CableLens.exe'
$c = New-SelfSignedCertificate -Type CodeSigningCert -Subject 'CN=CableLens (local)' -CertStoreLocation Cert:\CurrentUser\My -NotAfter (Get-Date).AddYears(3)
$f = Join-Path $env:TEMP 'cablelens.cer'
try {
  Export-Certificate $c -FilePath $f | Out-Null
  Import-Certificate -FilePath $f -CertStoreLocation Cert:\LocalMachine\Root | Out-Null
  Import-Certificate -FilePath $f -CertStoreLocation Cert:\LocalMachine\TrustedPublisher | Out-Null
  Unblock-File $exe
  (Set-AuthenticodeSignature $exe $c -HashAlgorithm SHA256).Status
} finally {
  Remove-Item "Cert:\CurrentUser\My\$($c.Thumbprint)" -DeleteKey
  Remove-Item $f -ErrorAction SilentlyContinue
}
