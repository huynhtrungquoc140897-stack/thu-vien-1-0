using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace ThuVien {
    internal static class Program {
        [STAThread]
        static int Main(string[] args) {
            string mode=args.Length>0?args[0]:"";
            bool regression=mode=="--test"&&args.Length==1;
            bool lifecycle=mode=="--test-fresh"||mode=="--test-reopen"||mode=="--test-upgrade"||mode=="--test-empty-upgrade";
            Guid runId=Guid.NewGuid();
            if(lifecycle&&(args.Length!=2||!Guid.TryParseExact(args[1],"N",out runId)))return 2;
            bool testing=regression||lifecycle;
            string root=testing?Path.Combine(Path.GetTempPath(),"ThuVienTest."+runId.ToString("N")):
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ThuVienTanThanh");
            try {
                if(regression)Store.Test(Path.Combine(root,"StorageTest"));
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
                using(var ui=new MainWindow(db,root,testing?mode:null)){
                    Application.Run(ui);
                    return ui.Result;
                }
            } catch(Exception ex) {
                if(testing) Console.Error.WriteLine(ex);
                else MessageBox.Show(ex.Message,"Quản lý Thư viện",MessageBoxButtons.OK,MessageBoxIcon.Error);
                return 1;
            } finally {
                if(regression && Directory.Exists(root))try{Directory.Delete(root,true);}catch{}
            }
        }
    }

    internal sealed partial class MainWindow:Form {
        readonly WebView2 view=new WebView2{Dock=DockStyle.Fill};
        readonly Label loading=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,Text="Đang mở Thư viện…",ForeColor=Color.FromArgb(20,73,150),BackColor=Color.AliceBlue};
        readonly Uri page = new Uri(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ThuVien.html"));
        readonly bool testing;
        readonly Store db;
        readonly string profile, userRoot;
        readonly string testMode;
        bool busy, started;
        internal int Result {get; private set;}
        internal MainWindow(Store data,string root,string test) {
            db=data;testMode=test;testing=test!=null;userRoot=root;profile=Path.Combine(root,"WebView2");
            Result=testing?2:0;
            Text="Quản lý Thư viện "+Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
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
                if(testMode=="--test")await TestUI(w);
                else if(testing)await RunLifecycleTest(w);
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
                    case "load": value=db.OpenLedger();break;
                    case "legacy-install":
                        value=File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"legacy-install.flag"))?"yes":"";
                        break;
                    case "save": db.Save(content);break;
                    case "prepare-reset":
                        db.ForgetReset();
                        using(var choose=new SaveFileDialog()){
                            choose.Title="Lưu bản sao trước khi làm sạch sổ";
                            choose.FileName="ThuVien-truoc-khi-xoa-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".json";
                            choose.Filter="Thư viện (*.json)|*.json";
                            choose.DefaultExt="json";choose.AddExtension=true;choose.OverwritePrompt=false;
                            if(choose.ShowDialog(this)!=DialogResult.OK){value="cancelled";break;}
                            db.PrepareReset(choose.FileName,content);
                            value="verified";
                        }
                        break;
                    case "commit-reset":
                        db.CommitReset(content);value="cleared";break;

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
        [DllImport("shell32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
        static extern int SHParseDisplayName(string path, IntPtr context, out IntPtr item, uint attributes, IntPtr result);
        [DllImport("shell32.dll", ExactSpelling=true)]
        static extern int SHOpenFolderAndSelectItems(IntPtr item, uint count, IntPtr children, uint flags);
        static bool SelectInExplorer(string path) {
            IntPtr item=IntPtr.Zero;
            try {
                if(!File.Exists(path)||SHParseDisplayName(path,IntPtr.Zero,out item,0,IntPtr.Zero)<0||item==IntPtr.Zero)return false;
                // A full item PIDL and zero children select the file in its containing folder.
                return SHOpenFolderAndSelectItems(item,0,IntPtr.Zero,0)==0;
            } catch(Exception) { return false; }
            finally { if(item!=IntPtr.Zero)Marshal.FreeCoTaskMem(item); }
        }
        string Export(string name,byte[] data,bool excel) {
            string extension=excel?".xlsx":".json";
            string file;
            if(testMode=="--test-reopen"&&excel){
                file=Path.Combine(userRoot,"Báo cáo, mượn trả.xlsx");
            }else if(testMode=="--test-upgrade"&&!excel){
                file=Path.Combine(userRoot,"backup-test.json");
            }else{
                using(var dialog=new SaveFileDialog()){
                    dialog.Title=excel?"Xuất Excel":"Tạo bản sao lưu";
                    dialog.FileName=name;dialog.Filter=excel?"Excel (*.xlsx)|*.xlsx":"Thư viện (*.json)|*.json";
                    dialog.DefaultExt=extension.TrimStart('.');dialog.AddExtension=true;
                    dialog.OverwritePrompt=true;dialog.RestoreDirectory=true;
                    if(dialog.ShowDialog(this)!=DialogResult.OK)return "cancelled";
                    file=dialog.FileName;
                }
            }
            string target=Path.GetFullPath(file);
            if(!target.EndsWith(extension,StringComparison.OrdinalIgnoreCase) ||
               target.StartsWith(db.Root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                throw new IOException("Hãy chọn tệp "+extension+" bên ngoài thư mục dữ liệu của ứng dụng.");
            Store.WriteAtomic(target,data);
            // Opening Explorer is optional. A shell failure must never invalidate a completed backup.
            if(!testing || (testMode=="--test-reopen"&&excel)) {
                bool selected=SelectInExplorer(target);
                if(testing)File.WriteAllText(Path.Combine(userRoot,"explorer-result.txt"),selected?"accepted":"unavailable");
                else if(!selected)MessageBox.Show(this,"Đã lưu tệp tại:\r\n"+target+
                    "\r\n\r\nWindows chưa mở được thư mục. Bạn có thể mở theo đường dẫn trên.",
                    "Đã lưu tệp",MessageBoxButtons.OK,MessageBoxIcon.Information);
            }
            return "saved";
        }
        async Task TestRecordActions(CoreWebView2 w) {
            string start=await w.ExecuteScriptAsync(@"(()=>{
                go('history');
                if($('zipUpdate')||!document.querySelector('[data-edit=loan]'))return false;
                document.querySelector('button.person').click();
                if(document.querySelector('[data-return]'))return false;
                document.querySelector('[data-edit=loan]').click();
                $('ed-due').value=day(10);
                $('submitRecord').click();return true;
            })()");
            if(start!="true")throw new Exception("Missing controls in history.");
            await WaitFor(w,"!outstanding && data[0].due===day(10)");
            await w.ExecuteScriptAsync(@"document.querySelector('[data-remove=loan]').click();$('cancel').click()");
            if(await w.ExecuteScriptAsync("data.length===1&&!$('dialog').firstElementChild")!="true")
                throw new Exception("Cancel did not keep the record.");
            await w.ExecuteScriptAsync(@"document.querySelector('[data-remove=loan]').click();$('confirm').click()");
            await WaitFor(w,"!outstanding && !data.length && catalog.size===1 && readers.size===1");
            if(!db.Load().Contains("\"records\":[]"))throw new Exception("Deletion was not saved.");
            await w.ExecuteScriptAsync(@"go('catalog');document.querySelector('[data-edit=book]').click();$('ed-book').value='Tên sách mới';$('submitRecord').click()");
            await WaitFor(w,"!outstanding && catalog.get('S1').book==='Tên sách mới'");
            await w.ExecuteScriptAsync(@"go('search');document.querySelector('[data-edit=reader]').click();$('ed-name').value='Tên mới';$('submitRecord').click()");
            await WaitFor(w,"!outstanding && readers.get('T1').name==='Tên mới'");
            if(!db.Load().Contains("Tên mới")||!db.Load().Contains("Tên sách mới"))
                throw new Exception("Updated data not saved.");
        }
        async Task Test13(CoreWebView2 w) {
            string startedOK=await w.ExecuteScriptAsync(@"(()=>{
                if(!document.querySelector('.credit').textContent.includes('Huỳnh Trung Quốc'))return false;
                go('borrow');$('pid').value='HS13';$('name').value='Minh mẫu';$('unit').value='5A2';
                menuSize(false);$('menuSwitch').click();
                if(!document.querySelector('.app.navSmall')||$('menuSwitch').getAttribute('aria-expanded')!=='false')return false;
                $('menuSwitch').click();
                if(document.querySelector('.app.navSmall')||$('pid').value!=='HS13')return false;
                $('code').value='A01';$('book').value='Tập đọc';$('stageCopy').click();
                if(basket.length!==1)return false;
                $('code').value='A02';$('book').value='Tập đọc';
                $('loan').requestSubmit();return true;
            })()");
            if(startedOK!="true")throw new Exception("Sidebar, credit or multi-book control unavailable.");
            await WaitFor(w,"!outstanding&&page==='home'&&data.length===2&&ticketLines(data[0]).length===2");
            await w.ExecuteScriptAsync(@"go('history');document.querySelector('[data-renew]').click();$('saveOp').click()");
            await WaitFor(w,"!outstanding&&data.some(r=>r.renewals===1)");
            await w.ExecuteScriptAsync(@"document.querySelector('[data-ticket]').click();document.querySelector('#dialog [data-return]').click();$('confirm').click()");
            await WaitFor(w,"!outstanding&&data.filter(r=>r.returned).length===1&&receiptHTML(data[0],true).includes('PHIẾU TRẢ SÁCH')");
            await w.ExecuteScriptAsync(@"go('catalog');document.querySelector('[data-condition=A02]').click();$('cond').value='Mất';$('cond').onchange();$('saveOp').click()");
            await WaitFor(w,"!outstanding&&catalog.get('A02').condition==='Mất'&&data.some(x=>!!x.lostDate)");
            string verified=await w.ExecuteScriptAsync(@"(()=>{
                document.querySelector('[data-view=titles]').click();
                if(!document.querySelector('.volumes')||!document.querySelector('[data-volume=A01]'))return false;
                go('stats');
                const metric=computeReport(reportFilter);
                if(metric.total!==2||metric.received!==1||metric.count!==1||metric.lost!==1)return false;
                if(!document.querySelector('.rankItem')||!resultHTML().includes('Tập đọc'))return false;
                go('journal');
                return document.querySelectorAll('details.auditItem').length>=5&&journal.some(x=>x.action==='Gia hạn');
            })()");
            if(verified!="true"||!db.Load().Contains("Gia hạn"))throw new Exception("Catalog, report or journal did not reflect transactions.");
        }


        async Task Test14(CoreWebView2 w) {
            string initial=await w.ExecuteScriptAsync(@"(()=>{
              go('home');
              if(!$('academicYear')||!$('academicYear').value)return false;
              document.querySelector('nav [data-page=campuses]').click();
              if(sites.length!==4||!document.querySelector('.campusTable')||
                 !document.querySelector('.campusTable').textContent.includes('Điểm thử số 4'))return false;
              document.querySelector('[data-site-op=add]').click();
              $('siteName').value='Điểm kiểm thử';
              $('saveSite').click();return true;
            })()");
            if(initial!="true")throw new Exception("Menu or campus directory missing.");
            await WaitFor(w,"!outstanding&&sites.length===5");
            await w.ExecuteScriptAsync(@"go('search');showEditor('reader','HS13');$('ed-campus').value='Điểm kiểm thử';$('submitRecord').click()");
            await WaitFor(w,"!outstanding&&data.every(x=>x.campus==='Điểm kiểm thử')");
            string check=await w.ExecuteScriptAsync(@"(()=>{
              go('campuses');
              const hit=kind=>Array.from(document.querySelectorAll('[data-site-op]')).find(b=>b.dataset.siteOp===kind&&b.dataset.site==='Điểm kiểm thử').click();
              hit('delete');
              if(!$('dialog').textContent.includes('Chưa thể xóa'))return false;
              $('confirm').click();hit('merge');$('siteName').value=sites[2];$('saveSite').click();
              if(!$('dialog').textContent.includes('Xác nhận gộp'))return false;
              $('confirm').click();return true;
            })()");
            if(check!="true")throw new Exception("Campus delete guard or merge confirmation failed.");
            await WaitFor(w,"!outstanding&&sites.length===4&&readers.get('HS13').campus===sites[2]&&data.every(x=>x.campus===sites[2])");
            string end=await w.ExecuteScriptAsync(@"(()=>{
              go('borrow');$('pid').value='HS13';$('pid').oninput();
              if($('campus').value!==sites[2]||$('campus').options.length!==5||!$('loanYear').textContent.includes('Năm học'))return false;
              go('history');$('campusF').value=sites[2];$('campusF').dispatchEvent(new Event('change',{bubbles:true}));
              if(rowsFor('history').length!==2||filters.campus!==sites[2])return false;
              go('backup');$('clearData').click();
              if(!$('verifyReset')||$('executeReset'))return false;
              $('cancel').click();return data.length===2&&!$('dialog').firstElementChild;
            })()");
            if(end!="true"||!db.Load().Contains("Gộp điểm trường"))throw new Exception("Campus filters, audit, date or cancel failed.");
        }
        async Task TestNavigation(CoreWebView2 w) {
            string checkedUI=await w.ExecuteScriptAsync(@"(()=>{
              const check=(val,tag)=>{if(!val)throw Error(tag)};
              const nav=key=>document.querySelector('nav [data-page='+key+']').click();
              const change=(target,val)=>{target.value=val;target.dispatchEvent(new Event('change',{bubbles:true}))};
              try{
                for(const [key] of menu){
                 nav(key);
                 check(page===key&&document.querySelector('nav button.on').dataset.page===key&&$('screen').textContent.trim().length>10,'tab '+key);
                }
                nav('backup');
                check($('heading').textContent.includes('Hệ thống')&&$('backup')&&$('restore')&&$('exportAll')&&$('clearData'),'system');
                document.querySelector('#screen [data-page=campuses]').click();
                check(page==='campuses'&&$('heading').textContent.includes('Cài đặt trường')&&document.querySelector('.campusTable'),'settings');
                nav('borrow');$('pid').value='HS13';$('pid').oninput();
                nav('return');check(page==='borrow'&&$('dialog').textContent.includes('chưa lưu'),'draft');
                $('cancel').click();check($('pid').value==='HS13','cancel draft');
                nav('return');$('confirm').click();check(page==='return','leave draft');
                nav('home');document.querySelector('.stat.green').click();
                check(page==='history'&&rowsFor(page).length===1,'returned link');
                $('originBack').click();check(page==='home','home back');
                const current=String(yearOf(day())),old=String(Number(current)-1);
                const prior={...data[0],id:1701,ticket:1701,code:'K1701',date:old+'-09-01',due:old+'-09-09',returned:'',incident:'',lostDate:''};
                const other={...prior,id:1702,ticket:1702,code:'K1702',pid:'H-OTHER',campus:sites[0]};
                data.push(prior,other);
                nav('campuses');
                change($('academicYear'),old);
                const schoolButton=()=>Array.from(document.querySelectorAll('[data-view-site=history]')).find(x=>x.dataset.site===sites[2]);
                check(schoolButton().textContent==='1','campus in prior year');
                schoolButton().click();check(page==='history'&&rowsFor(page).length===1&&focusYear===old,'campus link');
                $('originBack').click();change($('academicYear'),current);
                check(schoolButton().textContent==='3','current with debt');
                schoolButton().click();check(rowsFor(page).length===3,'current campus link');
                document.querySelector('.person').click();
                const priorLink=document.querySelector('.priorLink');
                check(priorLink.textContent.includes('1 cuốn'),'debt in profile');
                priorLink.click();check(page==='return'&&rowsFor(page).length===1&&rowsFor(page)[0].code==='K1701','reader debt');
                nav('stats');change($('r-campus'),sites[2]);document.querySelector('.priorLink').click();
                check(page==='return'&&rowsFor(page).length===1,'report link');
                $('originBack').click();check(page==='stats'&&$('r-campus').value===sites[2],'restore report');
                nav('history');change($('academicYear'),'');nav('stats');
                check($('r-period').value==='all'&&computeReport(reportFilter).total===4,'all years');
                data.splice(-2);focusYear=current;nav('home');return true;
              }catch(e){return e.message}
            })()");
            if(checkedUI!="true")throw new Exception("Navigation check failed "+checkedUI);
        }

        async Task TestLayout(CoreWebView2 w) {
            WindowState=FormWindowState.Normal;
            foreach(var width in new[]{1280,960,704}) {
                ClientSize=new Size(width,720);
                await Task.Delay(200);
                string result=await w.ExecuteScriptAsync(@"(()=>{
                  const measure=selector=>{
                   const r=document.querySelector(selector).getBoundingClientRect();
                   return [r.left,r.top+window.scrollY,r.width,r.height];
                  };
                  const stable=(a,b)=>a.every((v,i)=>Math.abs(v-b[i])<1);
                  const withinViewport=()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth+1;
                  const input=(node,value,composing=false)=>{
                   node.value=value;
                   node.dispatchEvent(new InputEvent('input',{bubbles:true,isComposing:composing}));
                  };
                  const check=(ok,message)=>{if(!ok)throw Error(message+' @ '+innerWidth)};
                  try {
                   go('catalog');
                   showEditor('book');
                   const field=$('ed-book');
                   const editor=measure('.editPanel');
                   input(field,'Sách tiếng Việt có tên dài '.repeat(25));
                   check(stable(editor,measure('.editPanel'))&&withinViewport(),'add book editor moved');
                   $('cancel').click();

                   const code='D-TEST',title='Thư viện '+('Tên sách rất dài '.repeat(30))+'Kết thúc';
                   catalog.set(code,bookInfo({code,book:title,author:'Tên tác giả '.repeat(25),category:'Tham khảo'}));
                   go('catalog');
                   const nextRowWidth=()=>document.querySelector('.rows-catalog tbody tr').getBoundingClientRect().width;
                   const wide=nextRowWidth(),controls=measure('#controls'),app=measure('.window');
                   const search=$('q');
                   search.focus();
                   input(search,'Tên sách rất dài',true);
                   check(!filters.q,'IME repainted before completion');
                   search.dispatchEvent(new CompositionEvent('compositionend',{bubbles:true}));
                   check(rowsFor('catalog').length===1,'Vietnamese query not applied: '+filters.q+' / '+rowsFor('catalog').length);
                   const widthAfterSearch=nextRowWidth();
                   check(Math.abs(widthAfterSearch-wide)<1,'result columns resized '+wide+' to '+widthAfterSearch);
                   input(search,'Không có sách này');
                   check(!rowsFor('catalog').length&&stable(controls,measure('#controls'))&&stable(app,measure('.window')),'no results moved controls');
                   input(search,'Thư viện');
                   check(document.activeElement===search&&document.body.contains(search)&&withinViewport(),'search lost focus or overflowed');

                   go('borrow');
                   const pid=$('pid'),id='TB-TEST';
                   readers.set(id,{pid:id,name:'Họ và tên '.repeat(45),type:'Học sinh',unit:'5A1',campus:sites[2]});
                   const loanForm=measure('#loan .section-grid'),box=measure('#name');
                   input(pid,id);input($('code'),code);
                   check($('book').value===title&&$('name').value.length>100,'loan did not autofill');
                   check(stable(loanForm,measure('#loan .section-grid'))&&stable(box,measure('#name'))&&withinViewport(),'loan form moved');
                   catalog.delete(code);readers.delete(id);

                   go('backup');
                   check(document.querySelectorAll('.systemAction').length===3&&withinViewport(),'system overflow');
                   check(['backup','restore','exportAll','clearData'].every(id=>$(id).offsetWidth>0),'system action hidden');
                   $('clearData').click();
                   check($('verifyReset')&&withinViewport(),'reset confirmation overflow');
                   $('cancel').click();
                   go('home');return true;
                  }catch(error){return error.message}
                })()");
                if(result!="true")throw new Exception("Layout check failed "+result);
            }
            Console.WriteLine("PASS: layout, Vietnamese composition, table width, loan autofill and system controls at three window sizes.");
        }

        async Task TestSidebarArtwork(CoreWebView2 w) {
            WindowState=FormWindowState.Normal;
            ClientSize=new Size(1220,710);
            double zoom=view.ZoomFactor;
            try {
                view.ZoomFactor=0.80;
                await WaitFor(w,"innerWidth>=1060");
                string result=await w.ExecuteScriptAsync(@"(()=>{
                 const check=(ok,tag)=>{if(!ok)throw Error(tag+' @ '+innerWidth+'x'+innerHeight)};
                 const aside=document.querySelector('.side'),art=document.querySelector('.side-art');
                 const bounds=()=>{
                  const r=art.getBoundingClientRect();
                  return [r.x,r.y,r.width,r.height];
                 };
                 const same=(a,b)=>a.every((v,i)=>Math.abs(v-b[i])<1.1);
                 try {
                  menuSize(false);go('home');window.scrollTo(0,0);
                  const first=bounds();
                  check(first[2]>0&&first[3]>0,'art missing');
                  const sys=()=>document.querySelector('nav [data-page=backup]').click();
                  sys();
                  // A short dashboard and a long system page must share the same sidebar geometry.
                  const extra=document.createElement('div');
                  extra.style.height='120vh';
                  $('screen').appendChild(extra);
                  check(page==='backup'&&same(first,bounds()),'art moved when switching to System');
                  window.scrollTo(0,220);
                  check(window.scrollY>0&&same(first,bounds()),'art moved when scrolling System');
                  const navigation=$('nav');
                  if(matchMedia('(forced-colors: none)').matches){
                   const thumb=node=>getComputedStyle(node,'::-webkit-scrollbar-thumb');
                   check(thumb(navigation).backgroundColor==='rgb(145, 181, 220)'&&thumb(navigation).borderTopLeftRadius==='9px','menu scrollbar style missing');
                   check(getComputedStyle(document.documentElement).scrollbarColor==='rgb(128, 155, 183) rgb(232, 239, 248)','page scrollbar style missing');
                  }
                  navigation.scrollTop=navigation.scrollHeight;
                  check(navigation.querySelector('button:last-child').getBoundingClientRect().bottom<=navigation.getBoundingClientRect().bottom+1,'last tab clipped');
                  const savedScroll=navigation.scrollTop;
                  render();
                  check(Math.abs(savedScroll-navigation.scrollTop)<1.1,'menu scroll reset on update');
                  go('campuses');window.scrollTo(0,0);
                  check(same(first,bounds())&&aside.getBoundingClientRect().bottom<=innerHeight+1,'art moved in school settings');
                  $('menuSwitch').click();
                  check(getComputedStyle(art).display==='none','collapsed menu artwork visible');
                  $('menuSwitch').click();
                  check(same(first,bounds()),'art moved after expanding menu');
                  return true;
                 }catch(error){return error.message}
                })()");
                if(result!="true")throw new Exception("Sidebar layout failed "+result);
            } finally {
                view.ZoomFactor=zoom;
            }
        }

        async Task TestPhotos(CoreWebView2 w) {
            // Exercise the actual image picker handler with a synthetic PNG, without opening a file dialog.
            await w.ExecuteScriptAsync(@"window.pickTestPhoto=(wrong=false)=>{
              const canvas=document.createElement('canvas');canvas.width=640;canvas.height=480;
              const ctx=canvas.getContext('2d');ctx.fillStyle='#2475a3';ctx.fillRect(0,0,640,480);
              ctx.fillStyle='#fff';ctx.fillRect(70,55,240,245);
              const input=$('photoFile');
              canvas.toBlob(blob=>{
                const transfer=new DataTransfer();
                transfer.items.add(wrong?new File(['test'],'mau.txt',{type:'text/plain'}):new File([blob],'mau.png',{type:'image/png'}));
                input.files=transfer.files;input.dispatchEvent(new Event('change',{bubbles:true}));
              });
            };
            go('campuses');$('editSchoolLogo').click();pickTestPhoto(true);");
            await WaitFor(w,"$('photoHint').textContent.includes('Chỉ dùng ảnh')");
            await w.ExecuteScriptAsync("pickTestPhoto();");
            await WaitFor(w,"!!document.querySelector('#photoPreview img')&&!$('saveSchoolLogo').disabled");
            await w.ExecuteScriptAsync("$('logoEditor').requestSubmit()");
            await WaitFor(w,"!outstanding&&validPhoto(schoolLogo,'logo')&&schoolLogo.length>0&&document.querySelector('.brand img').getAttribute('src')===schoolLogo");
            await w.ExecuteScriptAsync(@"go('catalog');showEditor('book');
              $('ed-code').value='BIA-TEST';$('ed-book').value='Bìa sách mẫu';pickTestPhoto();");
            await WaitFor(w,"!!document.querySelector('#photoPreview img')&&!$('submitRecord').disabled");
            await w.ExecuteScriptAsync("$('recordEditor').requestSubmit()");
            await WaitFor(w,"!outstanding&&!!catalog.get('BIA-TEST')?.photo&&!!document.querySelector('.rows-catalog img')");
            await w.ExecuteScriptAsync(@"go('search');showEditor('reader');
              $('ed-pid').value='GV-MAU';$('ed-name').value='Giáo viên mẫu';
              $('ed-type').value='Giáo viên';$('ed-type').onchange();
              $('ed-unit').value='Tổ 4';$('ed-phone').value='+84 901 234 567';pickTestPhoto();");
            await WaitFor(w,"!!document.querySelector('#photoPreview img')&&!$('submitRecord').disabled&&!$('ed-phone').disabled");
            await w.ExecuteScriptAsync("$('recordEditor').requestSubmit()");
            await WaitFor(w,"!outstanding&&!!readers.get('GV-MAU')?.photo&&readers.get('GV-MAU').phone==='+84 901 234 567'");
            if(!db.Load().Contains("+84 901 234 567")||!db.Load().Contains("data:image/webp;base64,"))
                throw new Exception("Image or phone missing from the Windows store.");
            await w.ExecuteScriptAsync("startDesktop()");
            await WaitFor(w,"!outstanding&&schoolLogo.length>0&&!!catalog.get('BIA-TEST')?.photo&&!!readers.get('GV-MAU')?.photo");
            string checkedUI=await w.ExecuteScriptAsync(@"(()=>{
              go('search');selected='GV-MAU';render();
              if(!document.querySelector('.profile img')||!$('screen').textContent.includes('+84 901 234 567'))return false;
              const printed=JSON.stringify(reportRows('search',rowsFor('search')));
              if(printed.includes('data:image')||printed.includes('901 234'))return false;
              if(freshLedger().schoolLogo!==schoolLogo)return false;
              go('borrow');$('pid').value='GV-MAU';mode='Giáo viên';render();
              $('pid').value='GV-MAU';$('pid').oninput();
              if($('phone').value!=='+84 901 234 567'||!document.querySelector('#loanPortrait img'))return false;
              go('backup');const bin=document.querySelector('.resetPanel h2 svg').getBoundingClientRect();
              if(bin.width>21||bin.height>21)return false;
              go('campuses');$('editSchoolLogo').click();$('removePhoto').click();$('logoEditor').requestSubmit();
              return true;
            })()");
            if(checkedUI!="true")throw new Exception("Photo, contact or reset panel did not render correctly.");
            await WaitFor(w,"!outstanding&&schoolLogo===''&&document.querySelector('.brand img').getAttribute('src')===defaultSchoolLogo");
        }

        static async Task WaitFor(CoreWebView2 w,string expression) {
            for(int t=0;t<60;t++){
                await Task.Delay(100);
                if(await w.ExecuteScriptAsync(expression)=="true")return;
            }
            throw new Exception("UI assertion failed: "+expression);
        }
        async Task TestUI(CoreWebView2 w) {
            for(int n=0;n<150;n++){
                await Task.Delay(100);
                if(started && await w.ExecuteScriptAsync("document.body.dataset.ready")=="\"true\""){
                    await w.ExecuteScriptAsync(@"if(needsSchoolSetup){
                      $('school-name').value='Trường Kiểm thử';
                      $('setupCampuses').value=['Điểm thử số 1','Điểm thử số 2','Điểm thử số 3','Điểm thử số 4'].join(String.fromCharCode(10));
                      $('schoolSetupForm').requestSubmit();
                    }");
                    await WaitFor(w,"!outstanding&&!needsSchoolSetup&&sites.length===4");
                    if(await w.ExecuteScriptAsync("document.querySelectorAll('nav button').length")!="10")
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
                                    await TestRecordActions(w); await Test13(w); await Test14(w); await TestNavigation(w); await TestLayout(w); await TestSidebarArtwork(w); await TestPhotos(w); Result=0; Close();return;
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
