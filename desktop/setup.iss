[Setup]
AppId=ThuVienTanThanh.Circulation
AppName=Quản lý Thư viện
AppPublisher=Huỳnh Trung Quốc
VersionInfoCompany=Huỳnh Trung Quốc
AppVersion=1.7.0
AppVerName=Quản lý Thư viện 1.7.0
DefaultDirName={localappdata}\Programs\ThuVienTanThanh
DefaultGroupName=Thư viện
DisableProgramGroupPage=yes
DisableDirPage=yes
DisableWelcomePage=no
DisableReadyPage=yes
DisableFinishedPage=no
PrivilegesRequired=lowest
MinVersion=10.0
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
WizardStyle=modern
SetupIconFile=..\build\ThuVien.ico
UninstallDisplayIcon={app}\ThuVien.exe
OutputDir=..\release
OutputBaseFilename=ThuVien-Setup
Compression=lzma2
SolidCompression=yes
CloseApplications=yes
RestartApplications=no
VersionInfoVersion=1.7.0.0
VersionInfoProductName=Quản lý Thư viện

[Languages]
Name: "vi"; MessagesFile: "compiler:Default.isl"

[Messages]
SetupWindowTitle=Cài đặt %1
SetupAppTitle=Cài đặt Thư viện
WelcomeLabel1=Cài đặt Quản lý Thư viện
WelcomeLabel2=Phiên bản 1.7.0 dùng cho Windows x64. Bộ cài ngoại tuyến sẽ kiểm tra và tự cài Microsoft Edge WebView2 nếu máy còn thiếu.%n%nChương trình sẽ tạo biểu tượng Thư viện trên màn hình và lưu dữ liệu riêng cho tài khoản Windows này.%n%nHãy đóng Thư viện nếu đang mở, sau đó bấm Cài đặt để tiếp tục.
ButtonNext=&Cài đặt
ButtonInstall=&Cài đặt
ButtonCancel=&Hủy
ButtonFinish=&Hoàn tất
ButtonBack=&Quay lại
WizardInstalling=Đang cài đặt
InstallingLabel=Đang cài đặt [name] trên máy tính.
FinishedHeadingLabel=Cài đặt hoàn tất
FinishedLabel=Đã cài [name] trên máy tính. Bấm Hoàn tất để mở ứng dụng.
FinishedLabelNoIcons=Đã cài [name]. Bấm Hoàn tất để kết thúc.
UninstallAppTitle=Gỡ cài đặt Thư viện
ConfirmUninstall=Gỡ %1 khỏi máy này? Dữ liệu thư viện vẫn được giữ lại.
UninstalledAll=Đã gỡ %1. Dữ liệu thư viện vẫn được giữ lại.

#include "..\packaging\webview2.iss"

[Files]
Source: "..\build\app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\release\Huong-dan.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\Thư viện"; Filename: "{app}\ThuVien.exe"
Name: "{group}\Hướng dẫn Thư viện"; Filename: "{app}\Huong-dan.txt"
Name: "{userdesktop}\Thư viện"; Filename: "{app}\ThuVien.exe"

[Run]
Filename: "{app}\ThuVien.exe"; Description: "Mở Thư viện"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: files; Name: "{app}\legacy-install.flag"

[Code]
var MigratingLegacyInstall: Boolean;

procedure CurStepChanged(CurStep: TSetupStep);
var VersionMS, VersionLS: Cardinal;
begin
  if CurStep = ssInstall then begin
    MigratingLegacyInstall := False;
    if GetVersionNumbers(ExpandConstant('{app}\ThuVien.exe'), VersionMS, VersionLS) then
      MigratingLegacyInstall := ((VersionMS shr 16) = 1) and ((VersionMS and $FFFF) < 7);
  end;
  if (CurStep = ssPostInstall) and MigratingLegacyInstall then
    if not SaveStringToFile(ExpandConstant('{app}\legacy-install.flag'), '1', False) then
      Log('Could not save legacy installation marker.');
end;
