using System;
using System.IO;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace ThuVien {
    internal static class Program {
        [STAThread]
        static int Main(string[] args) {
            bool testing = args.Length==1 && args[0]=="--test";
            string root = testing ? Path.Combine(Path.GetTempPath(),"ThuVienTest."+Guid.NewGuid().ToString("N")) :
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ThuVienTanThanh");
            try {
                if(testing)Store.Test(Path.Combine(root,"StorageTest"));
                try {
                    if (string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString()))
                        throw new InvalidOperationException("Không tìm thấy Microsoft Edge WebView2 Runtime.");
                } catch(WebView2RuntimeNotFoundException) {
                    if(testing)return 22;
                    throw new InvalidOperationException("Máy thiếu Microsoft Edge WebView2 Runtime. Hãy nhờ người quản trị cài bộ WebView2 x64 của Microsoft rồi mở lại.");
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using(var db=new Store(Path.Combine(root,"Data")))
                using(var ui=new MainWindow(db,root,testing)){
                    Application.Run(ui);
                    return ui.Result;
                }
            } catch(Exception ex) {
                if(testing) Console.Error.WriteLine(ex);
                else MessageBox.Show(ex.Message,"Quản lý Thư viện",MessageBoxButtons.OK,MessageBoxIcon.Error);
                return 1;
            } finally {
                if(testing && Directory.Exists(root))try{Directory.Delete(root,true);}catch{}
            }
        }
    }

    internal sealed class MainWindow:Form {
        readonly WebView2 view=new WebView2{Dock=DockStyle.Fill};
        readonly Label loading=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,Text="Đang mở Thư viện…",ForeColor=Color.FromArgb(20,73,150),BackColor=Color.AliceBlue};
        readonly Uri page = new Uri(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ThuVien.html"));
        readonly bool testing;
        readonly Store db;
        readonly string profile;
        bool busy, started;
        internal int Result {get; private set;}
        internal MainWindow(Store data,string root,bool test) {
            db=data;testing=test;profile=Path.Combine(root,"WebView2");
            Result=test?2:0;
            Text="Quản lý Thư viện 1.1";
            Icon=System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            StartPosition=FormStartPosition.CenterScreen;
            Size=new Size(1280,800);MinimumSize=new Size(700,510);
            WindowState=FormWindowState.Maximized;
            Controls.Add(view);Controls.Add(loading);
            Shown += Start;
            FormClosing += (s,a)=>{if(busy)a.Cancel=true;};
        }
        void Fail(Exception error) {
            Result=1;
            if(testing)Console.Error.WriteLine(error);
            else MessageBox.Show(this,error.Message,"Không thể mở ứng dụng",MessageBoxButtons.OK,MessageBoxIcon.Error);
            busy=false;Close();
        }
        async void Start(object sender,EventArgs args) {
            try {
                if(!File.Exists(page.LocalPath))throw new IOException("Thiếu giao diện Thư viện. Hãy chạy lại bộ cài.");
                var env=await CoreWebView2Environment.CreateAsync(null,profile);
                await view.EnsureCoreWebView2Async(env);
                var w=view.CoreWebView2;
                w.Settings.AreDevToolsEnabled=false;
                w.Settings.AreDefaultContextMenusEnabled=false;
                w.Settings.AreBrowserAcceleratorKeysEnabled=false;
                w.Settings.IsStatusBarEnabled=false;
                w.Settings.IsWebMessageEnabled=true;
                w.Settings.AreHostObjectsAllowed=false;
                w.NavigationStarting += (s,e)=>{e.Cancel=started || !SamePage(e.Uri);};
                w.NewWindowRequested += (s,e)=>{e.Handled=true;};
                w.PermissionRequested += (s,e)=>{e.State=CoreWebView2PermissionState.Deny;};
                w.DownloadStarting += (s,e)=>{e.Cancel=true;};
                w.WebMessageReceived += OnRequest;
                w.NavigationCompleted += (s,e)=>{
                    if(started)return;
                    if(!e.IsSuccess){BeginInvoke(new Action(()=>Fail(new IOException("Không đọc được giao diện ngoại tuyến."))));return;}
                    started=true;loading.Visible=false;
                };
                w.Navigate(page.AbsoluteUri);
                if(testing)await TestUI(w);
            } catch(Exception ex) { if(!IsDisposed)Fail(ex); }
        }
        bool SamePage(string raw) {
            Uri candidate;
            return Uri.TryCreate(raw,UriKind.Absolute,out candidate) && candidate.IsFile &&
              string.Equals(page.LocalPath,candidate.LocalPath,StringComparison.OrdinalIgnoreCase);
        }
        void OnRequest(object sender,CoreWebView2WebMessageReceivedEventArgs args){
            if(busy || !SamePage(args.Source))return;
            string request=args.TryGetWebMessageAsString();
            int split=request.IndexOf('\n');
            if(split<1)return;
            busy=true;
            string key=request.Substring(0,split), content=request.Substring(split+1);
            // Return from the WebView2 callback before showing a Windows file picker.
            BeginInvoke(new Action(()=>HandleRequest(key,content)));
        }
        void HandleRequest(string key,string content) {
            string answer;
            try{
                string value="";
                switch(key) {
                    case "load": value=db.Load();break;
                    case "save": db.Save(content);break;
                    case "backup":
                        Store.Validate(content);
                        value=Export("ThuVien-sao-luu-"+DateTime.Now.ToString("yyyy-MM-dd")+".json",Store.Utf.GetBytes(content),false);
                        break;
                    case "excel":
                        int i=content.IndexOf('\n');
                        if(i<1||i>200)throw new InvalidDataException();
                        value=Export(Path.GetFileName(content.Substring(0,i)),Convert.FromBase64String(content.Substring(i+1)),true);
                        break;
                    default: throw new InvalidOperationException("Yêu cầu không hợp lệ.");
                }
                answer="OK\n"+value;
            } catch(Exception ex){ answer="ERR\n"+ex.Message; }
            finally{busy=false;}
            if(!IsDisposed)view.CoreWebView2.PostWebMessageAsString(answer);
        }
        string Export(string name,byte[] data,bool excel) {
            string extension=excel?".xlsx":".json";
            using(var dialog=new SaveFileDialog()){
                dialog.Title=excel?"Xuất Excel":"Tạo bản sao lưu";
                dialog.FileName=name;dialog.Filter=excel?"Excel (*.xlsx)|*.xlsx":"Thư viện (*.json)|*.json";
                dialog.DefaultExt=extension.TrimStart('.');dialog.AddExtension=true;
                dialog.OverwritePrompt=true;dialog.RestoreDirectory=true;
                if(dialog.ShowDialog(this)!=DialogResult.OK)return "cancelled";
                string target=Path.GetFullPath(dialog.FileName);
                if(!target.EndsWith(extension,StringComparison.OrdinalIgnoreCase) ||
                   target.StartsWith(db.Root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Hãy chọn tệp "+extension+" bên ngoài thư mục dữ liệu của ứng dụng.");
                Store.WriteAtomic(target,data);
                return "saved";
            }
        }
        async Task TestUI(CoreWebView2 w) {
            for(int n=0;n<150;n++){
                await Task.Delay(100);
                if(started && await w.ExecuteScriptAsync("document.body.dataset.ready")=="\"true\""){
                    if(await w.ExecuteScriptAsync("document.querySelectorAll('nav button').length")!="7")
                        throw new Exception("Missing tabs.");
                    await w.ExecuteScriptAsync("go('borrow');$('pid').value='T1';$('name').value='Mẫu An';$('unit').value='5A1';$('code').value='S1';$('book').value='Sách kiểm tra';$('loan').requestSubmit();");
                    for(int k=0;k<70;k++){
                        await Task.Delay(100);
                        if(await w.ExecuteScriptAsync("page==='home'&&data.length===1&&!outstanding")=="true"){
                            if(!db.Load().Contains("Sách kiểm tra"))throw new Exception("Loan was not saved.");
                            await w.ExecuteScriptAsync("go('return');returns([data[0].id]);$('confirm').click()");
                            for(int j=0;j<70;j++){
                                await Task.Delay(100);
                                if(await w.ExecuteScriptAsync("!outstanding&&data[0].returned===today")=="true"){
                                    if(db.Load().Contains("\"returned\":\"\""))throw new Exception("Return was not saved.");
                                    Result=0; Close();return;
                                }
                            }
                            throw new Exception("Return test timed out.");
                        }
                    }
                    throw new Exception("Loan test timed out.");
                }
            }
            throw new Exception("Interface did not start.");
        }
    }
}
