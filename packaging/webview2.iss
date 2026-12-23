[Files]
Source: "..\build\RuntimeProbe.exe"; Flags: dontcopy
Source: "..\build\app\WebView2Loader.dll"; Flags: dontcopy
Source: "..\build\MicrosoftEdgeWebView2RuntimeInstallerX64.exe"; Flags: dontcopy nocompression solidbreak

[Code]
function CheckWebView: Integer;
var Code: Integer;
begin
  Result := 23;
  if Exec(ExpandConstant('{tmp}\RuntimeProbe.exe'), '', ExpandConstant('{tmp}'), SW_HIDE, ewWaitUntilTerminated, Code) then
    Result := Code;
  Log('WebView2 x64 probe result = ' + IntToStr(Result));
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code, Probe, Attempts: Integer;
  OldText: String;
begin
  Result := '';
  if not IsDotNetInstalled(net48, 0) then begin
    Result := 'Máy cần Microsoft .NET Framework 4.8. Hãy cài thành phần này rồi chạy lại bộ cài Thư viện.';
    Exit;
  end;
  ExtractTemporaryFile('RuntimeProbe.exe');
  ExtractTemporaryFile('WebView2Loader.dll');
  Probe := CheckWebView;
  if (Probe = 0) and (ExpandConstant('{param:REPAIRWEBVIEW2|0}') <> '1') then begin
    Log('WebView2 available; skipping offline installer.');
    Exit;
  end;
  if (Probe <> 0) and (Probe <> 22) then begin
    Result := 'Không kiểm tra được WebView2 x64. Hãy kiểm tra quyền chạy ứng dụng trên máy. Mã ' + IntToStr(Probe);
    Exit;
  end;
  OldText := WizardForm.PreparingLabel.Caption;
  try
    WizardForm.PreparingLabel.Caption := 'Đang cài Microsoft Edge WebView2 từ bộ cài ngoại tuyến. Vui lòng chờ…';
    WizardForm.Update;
    ExtractTemporaryFile('MicrosoftEdgeWebView2RuntimeInstallerX64.exe');
    if not Exec(ExpandConstant('{tmp}\MicrosoftEdgeWebView2RuntimeInstallerX64.exe'), '/silent /install', ExpandConstant('{tmp}'), SW_SHOW, ewWaitUntilTerminated, Code) then begin
      Result := 'Không chạy được bộ cài Microsoft WebView2. Mã ' + IntToStr(Code);
      Exit;
    end;
    Log('WebView2 offline installer exited with ' + IntToStr(Code));
    if Code = 3010 then begin
      NeedsRestart := True;
      Result := 'Hãy khởi động lại Windows rồi chạy lại bộ cài Thư viện.';
      Exit;
    end;
    for Attempts := 1 to 10 do begin
      if CheckWebView = 0 then begin
        Log('WebView2 available after offline installer.');
        Exit;
      end;
      Sleep(1000);
    end;
    Result := 'Máy chưa chạy được Microsoft Edge WebView2 x64. Mã cài đặt ' + IntToStr(Code) + '. Hãy liên hệ quản trị viên. Sổ thư viện được giữ nguyên.';
  finally
    WizardForm.PreparingLabel.Caption := OldText;
  end;
end;
