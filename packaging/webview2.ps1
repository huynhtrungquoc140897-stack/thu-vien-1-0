# Called only on the build machine. The resulting installer needs no network.
$runtime = Join-Path $PWD 'build/MicrosoftEdgeWebView2RuntimeInstallerX64.exe'
$endpoint = 'https://go.microsoft.com/fwlink/p/?LinkId=2124701'
$resolved = & curl.exe -fsSL --proto '=https' --proto-redir '=https' --retry 3 --max-time 240 --output $runtime --write-out '%{url_effective}' $endpoint
if ($LASTEXITCODE -or ([uri]$resolved).Segments[-1] -ne 'MicrosoftEdgeWebView2RuntimeInstallerX64.exe') {
  throw "Could not retrieve the x64 Evergreen Standalone Installer from Microsoft. Received path $(([uri]$resolved).AbsolutePath)"
}
$sig = Get-AuthenticodeSignature -LiteralPath $runtime
if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.GetNameInfo('SimpleName',$false) -ne 'Microsoft Corporation' -or (Get-Item $runtime).Length -lt 50MB) {
  throw "Invalid or incomplete Microsoft WebView2 offline installer ($($sig.Status))"
}
Write-Host "Validated x64 offline WebView2: $($sig.SignerCertificate.Subject) / SHA256 $((Get-FileHash $runtime).Hash)"
$cscPath = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
& $cscPath /nologo /target:winexe /platform:x64 '/out:build\RuntimeProbe.exe' '.\packaging\RuntimeProbe.cs'
if ($LASTEXITCODE) { throw 'Could not build RuntimeProbe' }
