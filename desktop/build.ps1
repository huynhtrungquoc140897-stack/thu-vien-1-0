$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
New-Item -ItemType Directory -Force -Path build,release | Out-Null
node desktop/prepare.cjs
if ($LASTEXITCODE) {throw "UI build failed"}
node desktop/icon.cjs
if ($LASTEXITCODE) {throw "Icon generation failed"}
node desktop/test.cjs
if ($LASTEXITCODE) {throw "Circulation tests failed"}
dotnet build desktop/ThuVien.csproj -c Release -o "$PWD/build/app" --nologo
if ($LASTEXITCODE) {throw "Windows build failed"}
foreach ($f in 'ThuVien.exe','ThuVien.html','Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll','WebView2Loader.dll'){
  if (!(Test-Path "build/app/$f")) { throw "Missing $f" }
}
$guide=(Get-Content desktop/Huong-dan.txt -Raw -Encoding utf8) -replace "\r?\n",[Environment]::NewLine
Set-Content release/Huong-dan.txt $guide -NoNewline -Encoding utf8BOM
if ((Get-Content release/Huong-dan.txt).Count -lt 12) {throw 'Check guide formatting'}
$iscc=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Inno Setup 6\ISCC.exe'
if (!(Test-Path $iscc)) {
  choco install innosetup --yes --no-progress --limit-output
  if ($LASTEXITCODE) {throw "No Inno Setup compiler"}
}
& $iscc /Qp desktop/setup.iss
if ($LASTEXITCODE) {throw "Failed to compile installer"}
$dest=Join-Path $env:RUNNER_TEMP 'ThuVienInstallTest'
function Invoke-TestProcess([string]$exePath,[string]$options) {
  $stderrFile=Join-Path $env:RUNNER_TEMP ('tv-test-'+[Guid]::NewGuid().ToString('N')+'.log')
  $redirect=@{}
  if ($exePath.EndsWith('ThuVien.exe')) { $redirect.RedirectStandardError=$stderrFile }
  $proc=Start-Process -FilePath $exePath -ArgumentList $options -PassThru @redirect
  if (!$proc.WaitForExit(90000)) { $proc.Kill(); throw "$exePath timed out" }
  $proc.WaitForExit()
  if (Test-Path $stderrFile) {
    if ($proc.ExitCode -ne 0) {Get-Content $stderrFile | Write-Host}
    Remove-Item -LiteralPath $stderrFile
  }
  if ($proc.ExitCode -eq 22 -and $exePath.EndsWith('ThuVien.exe')) {
    Write-Warning 'WebView2 unavailable on CI. Native storage passed, GUI test skipped.'
  } elseif ($proc.ExitCode -ne 0) {throw "$exePath failed with $($proc.ExitCode)"}
  else {Write-Host "Passed: $exePath"}
}
Invoke-TestProcess "$PWD\release\ThuVien-Setup.exe" ('/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /DIR="'+$dest+'"')
Invoke-TestProcess "$dest\ThuVien.exe" '--test'
$sha=(Get-FileHash release/ThuVien-Setup.exe -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content release/SHA256.txt "$sha  ThuVien-Setup.exe" -Encoding ascii
Write-Host "Installer SHA256: $sha"
$zip=Join-Path $PWD 'build/ThuVien-Windows-x64.zip'
Compress-Archive -Path release/ThuVien-Setup.exe,release/Huong-dan.txt,release/SHA256.txt -DestinationPath $zip -Force
Invoke-TestProcess "$dest\ThuVien.exe" ('--test-update "'+$zip+'" '+$sha)
Write-Host "PASS: update ZIP, installer version, source code, checksums, old/invalid packages, staging and pre-update backup"
Invoke-TestProcess "$dest\unins000.exe" '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART'
$code=$sha.Substring(0,24)
Write-Host "Update code: $code"
if ($env:GITHUB_STEP_SUMMARY) {
  "### Thư viện Windows x64" >> $env:GITHUB_STEP_SUMMARY
  "Mã đối chiếu để cập nhật từ ZIP" >> $env:GITHUB_STEP_SUMMARY
  "" >> $env:GITHUB_STEP_SUMMARY
  ('    '+$code) >> $env:GITHUB_STEP_SUMMARY
  "" >> $env:GITHUB_STEP_SUMMARY
  "SHA-256 của ThuVien-Setup.exe" >> $env:GITHUB_STEP_SUMMARY
  "" >> $env:GITHUB_STEP_SUMMARY
  ('    '+$sha) >> $env:GITHUB_STEP_SUMMARY
}
