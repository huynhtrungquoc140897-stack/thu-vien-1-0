$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$sourceRoot = $PWD.Path
$workRoot = if ($env:RUNNER_TEMP) { $env:RUNNER_TEMP } else { [System.IO.Path]::GetTempPath() }
$iscc = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Inno Setup 6\ISCC.exe'
if (!(Test-Path -LiteralPath $iscc)) {
  choco install innosetup --yes --no-progress --limit-output
  if ($LASTEXITCODE) { throw 'No Inno Setup compiler' }
}

function Build-LibraryInstaller([string]$source) {
  Push-Location -LiteralPath $source
  try {
    New-Item -ItemType Directory -Force -Path build,release | Out-Null
    node desktop/prepare.cjs
    if ($LASTEXITCODE) { throw 'UI build failed' }
    node desktop/icon.cjs
    if ($LASTEXITCODE) { throw 'Icon generation failed' }
    node desktop/test.cjs
    if ($LASTEXITCODE) { throw 'Circulation tests failed' }
    dotnet build desktop/ThuVien.csproj -c Release -o "$PWD/build/app" --nologo
    if ($LASTEXITCODE) { throw 'Windows build failed' }
    foreach ($f in 'ThuVien.exe','ThuVien.html','Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll','WebView2Loader.dll') {
      if (!(Test-Path -LiteralPath "build/app/$f")) { throw "Missing $f" }
    }
    $guide = (Get-Content desktop/Huong-dan.txt -Raw -Encoding utf8) -replace "\r?\n",[Environment]::NewLine
    Set-Content release/Huong-dan.txt $guide -NoNewline -Encoding utf8BOM
    if ($source -eq $sourceRoot) { & ./packaging/webview2.ps1 }
    & $iscc /Qp desktop/setup.iss
    if ($LASTEXITCODE) { throw 'Failed to compile installer' }
  } finally { Pop-Location }
}

function Invoke-LibraryTestProcess([string]$exePath,[string]$optionText) {
  $stderrFile = Join-Path $workRoot ('tv-test-'+[Guid]::NewGuid().ToString('N')+'.log')
  $redirect = @{}
  if ($exePath.EndsWith('ThuVien.exe')) { $redirect.RedirectStandardError = $stderrFile }
  $proc = Start-Process -FilePath $exePath -ArgumentList $optionText -PassThru @redirect
  try {
    $waitMs = if ($exePath.EndsWith('Setup.exe')) { 300000 } else { 90000 }
    if (!$proc.WaitForExit($waitMs)) { $proc.Kill(); throw "$exePath timed out" }
    $proc.WaitForExit()
    if ($proc.ExitCode -ne 0) {
      if (Test-Path -LiteralPath $stderrFile) { Get-Content -LiteralPath $stderrFile | Write-Host }
      throw "$exePath $optionText failed with $($proc.ExitCode)"
    }
    Write-Host "PASS $exePath $optionText"
  } finally {
    if (Test-Path -LiteralPath $stderrFile) { Remove-Item -LiteralPath $stderrFile }
    $proc.Dispose()
  }
}

Build-LibraryInstaller $sourceRoot
$installer = Join-Path $sourceRoot 'release/ThuVien-Setup.exe'
$baseline = Join-Path $workRoot 'ThuVienBaseline/ThuVien-Setup.exe'
if (Test-Path -LiteralPath $baseline) {
  $sha16 = '19d8bc026ab1b82481c4157b71eef7ea34f7184623a8b83480477aa5e96e76ca'
  if ((Get-FileHash -LiteralPath $baseline -Algorithm SHA256).Hash.ToLowerInvariant() -ne $sha16) {
    throw 'The downloaded 1.6.0 installer does not match the published fingerprint.'
  }
  Write-Host 'Verified the published 1.6.0 installer against its release checksum.'
} else {
  $baselineSource = Join-Path $sourceRoot '.baseline-1.6.0'
  if (!(Test-Path -LiteralPath "$baselineSource/desktop/setup.iss")) {
    throw 'Missing the published 1.6.0 installer and its pinned source checkout.'
  }
  Build-LibraryInstaller $baselineSource
  $baseline = Join-Path $baselineSource 'release/ThuVien-Setup.exe'
  Write-Host 'Rebuilt the 1.6.0 installer from the published source commit.'
}

$freshId = [Guid]::NewGuid().ToString('N')
$upgradeId = [Guid]::NewGuid().ToString('N')
$emptyUpgradeId = [Guid]::NewGuid().ToString('N')
$freshRoot = Join-Path ([System.IO.Path]::GetTempPath()) "ThuVienTest.$freshId"
$upgradeRoot = Join-Path ([System.IO.Path]::GetTempPath()) "ThuVienTest.$upgradeId"
$emptyUpgradeRoot = Join-Path ([System.IO.Path]::GetTempPath()) "ThuVienTest.$emptyUpgradeId"
$freshInstall = Join-Path $workRoot "ThuVienFresh-$freshId"
$upgradeInstall = Join-Path $workRoot "ThuVienUpgrade-$upgradeId"
$silent = '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART'

try {
  # Exercise extraction and execution even on hosted images with a preinstalled runtime.
  $repairLog = Join-Path $workRoot "repair-$freshId.log"
  Invoke-LibraryTestProcess $installer ($silent+' /REPAIRWEBVIEW2=1 /LOG="'+$repairLog+'" /DIR="'+$freshInstall+'"')
  if (!(Select-String -LiteralPath $repairLog -SimpleMatch 'WebView2 available after offline installer.' -Quiet)) { throw 'Offline runtime installation path not exercised' }
  Write-Host 'PASS embedded Microsoft installer ran and the x64 WebView2 API returned a runtime version.'
  if (Test-Path -LiteralPath "$freshInstall/legacy-install.flag") { throw 'A clean installation was marked as an upgrade.' }
  Invoke-LibraryTestProcess "$freshInstall/ThuVien.exe" "--test-fresh $freshId"
  Invoke-LibraryTestProcess "$freshInstall/ThuVien.exe" "--test-reopen $freshId"
  $shellResult = (Get-Content -LiteralPath "$freshRoot/explorer-result.txt" -Raw).Trim()
  Write-Host "PASS saved XLSX and imported a signed catalog. Explorer selection request: $shellResult"
  if (!(Test-Path -LiteralPath "$freshRoot/phieu-muon-mau.pdf") -or !(Test-Path -LiteralPath "$freshRoot/phieu-tra-mau.pdf")) {
    throw 'Fresh installation did not render both kinds of slip.'
  }
  Write-Host 'PASS fresh install: blank onboarding, only school name required, saved school and logo shown after relaunch, loan and return PDFs with branding, manager and reader names, without email and phone.'
  Invoke-LibraryTestProcess "$freshInstall/ThuVien.exe" '--test'
  Invoke-LibraryTestProcess "$freshInstall/unins000.exe" $silent

  Invoke-LibraryTestProcess $baseline ($silent+' /DIR="'+$upgradeInstall+'"')
  $oldVersion = (Get-Item -LiteralPath "$upgradeInstall/ThuVien.exe").VersionInfo.FileVersion
  if ($oldVersion.Trim() -ne '1.6.0.0') { throw "Expected installed 1.6.0, got $oldVersion" }
  New-Item -ItemType Directory -Force -Path "$upgradeRoot/Data" | Out-Null
  $ledger = "$upgradeRoot/Data/thu-vien.json"
  Copy-Item -LiteralPath 'desktop/fixtures/ledger-1.6.0.json' -Destination $ledger
  $priorDigest = (Get-FileHash -LiteralPath $ledger -Algorithm SHA256).Hash

  # Use Setup the same way as an existing user: no uninstall and no replacement installation directory.
  $skipLog = Join-Path $workRoot "skip-$upgradeId.log"
  Invoke-LibraryTestProcess $installer ($silent+' /LOG="'+$skipLog+'"')
  if (!(Select-String -LiteralPath $skipLog -SimpleMatch 'WebView2 available; skipping offline installer.' -Quiet)) { throw 'Expected to reuse the installed runtime' }
  Write-Host 'PASS existing WebView2 was reused.'
  $newVersion = (Get-Item -LiteralPath "$upgradeInstall/ThuVien.exe").VersionInfo.FileVersion
  if ($newVersion.Trim() -ne '1.7.1.0') { throw "Setup did not update the previous installation directory: $newVersion" }
  if (!(Test-Path -LiteralPath "$upgradeInstall/legacy-install.flag")) { throw 'The old installation was not detected.' }
  if ((Get-FileHash -LiteralPath $ledger -Algorithm SHA256).Hash -ne $priorDigest) { throw 'Setup wrote to the test ledger.' }
  Invoke-LibraryTestProcess "$upgradeInstall/ThuVien.exe" "--test-upgrade $upgradeId"
  Invoke-LibraryTestProcess "$upgradeInstall/ThuVien.exe" "--test-empty-upgrade $emptyUpgradeId"
  Write-Host 'PASS in-place 1.6.0 upgrade: same installation directory and identical ledger before first open; preserved books, readers, circulation, campuses, photos, and logo. Saved a JSON backup and restored a deleted sample loan. No forced onboarding.'
  Invoke-LibraryTestProcess "$upgradeInstall/unins000.exe" $silent
} finally {
  foreach ($runRoot in @($freshRoot,$upgradeRoot,$emptyUpgradeRoot)) {
    if (Test-Path -LiteralPath $runRoot) {
      Remove-Item -LiteralPath $runRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
  }
}

$sha = (Get-FileHash -LiteralPath $installer -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content release/SHA256.txt "$sha  ThuVien-Setup.exe" -Encoding ascii
Write-Host "Installer SHA256: $sha"
if ($env:GITHUB_STEP_SUMMARY) {
  @"
### Thư viện 1.7.1 cho Windows x64

- Cài mới, thiết lập trường mẫu, mở lại và kết xuất PDF phiếu mượn lẫn phiếu trả.
- Cài đè từ 1.6.0, đối chiếu sổ cũ, thử sao lưu và phục hồi từ JSON.
- Kiểm tra các chức năng mượn, trả và quản lý sổ.

SHA-256 của ThuVien-Setup.exe

    $sha
"@ >> $env:GITHUB_STEP_SUMMARY
}
