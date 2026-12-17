// Build the installed UI from the approved dashboard. Fail if the template changes.
const fs=require('fs'),path=require('path');
const file=p=>path.join(__dirname,p);
let s=fs.readFileSync(file('../index.html'),'utf8').replace(/\r\n/g,'\n');
function patch(a,b){
 if(typeof a==='string'? !s.includes(a): !a.test(s))throw Error('Missing anchor: '+a);
 s=s.replace(a,()=>b)
}
patch('<meta charset="UTF-8">', '<meta charset="UTF-8"><meta http-equiv="Content-Security-Policy" content="default-src \'none\'; img-src data:; script-src \'unsafe-inline\'; style-src \'unsafe-inline\'; connect-src \'none\'; object-src \'none\'; frame-src \'none\'; form-action \'none\'; base-uri \'none\'">');
patch('v1.2 — Bản mẫu','v1.2');
patch('Bản thử • Chỉ dùng dữ liệu mẫu','Ngoại tuyến · Lưu trên máy');
patch(/<div class="window-right"[^>]*>.*?<\/div>/,'<button type="button" id="zipUpdate">Cập nhật từ ZIP</button>');
patch(/<noscript>.*?<\/noscript>/,'<div class="card">Đang mở sổ thư viện…</div>');
patch('</style>',[
'.app{border:0;border-radius:0}.deskNote{background:#f1f7ff;color:#284664;padding:20px;border-radius:12px;margin-top:12px;line-height:1.6}',
'.deskNote b{color:#0e3368;display:block;margin-bottom:4px;font-size:17px}.deskNote .primary{margin-top:12px}',
'#saving:not([hidden]){position:fixed;inset:0;display:grid;place-items:center;background:rgba(241,247,255,.5);z-index:1000;cursor:progress}',
'#saving span{background:#fff;border:1px solid #ccdff4;border-radius:14px;box-shadow:0 10px 30px #1631531f;color:#15315b;padding:16px 24px}',
'@media print {#saving{display:none!important}}',
'</style>'].join('\n'));
patch("case 'backup':saveBackup();break;", "case 'zipUpdate':chooseUpdate();break;case 'backup':saveBackup();break;");
patch("if(ev.key==='Escape')closeModal();","if(ev.key==='Escape'&&!outstanding)closeModal();");
patch('<div id="report"></div>','<div id="report"></div><div id="saving" hidden><span>Đang xử lý…</span></div>');
patch(/const make=.*?\nfunction seed\(\).*?\nlet data=seed\(\)/,'let data=[]');
patch(/function makeDemo\(\)[\s\S]*?makeDemo\(\);/,'');
patch('const today=day();','let today=day();');
patch('// All demo changes stay in this tab until a file is explicitly downloaded.','// Offline edition for Windows.');
patch('<div class="table-wrap"><table class="table home-table">','$'+'{!data.length?welcome():\'\'}<div class="table-wrap" $'+'{!data.length?\'hidden\':\'\'}><table class="table home-table">');
patch(/function downloadXlsx\(sheets,name\).*?\n/,'');
patch(/function saveBackup\(\)\{[\s\S]*?\n\}\nfunction readBackup/,'function readBackup');
patch('Dữ liệu thử chỉ có trong phiên này.','Dữ liệu sẽ được lưu trên máy này.');
patch('Chỉ dùng dữ liệu mẫu. Chọn','Chọn');
patch('THƯ VIỆN TRƯỜNG TIỂU HỌC · BẢN THỬ','THƯ VIỆN TRƯỜNG TIỂU HỌC');
patch('Thay dữ liệu thử hiện có bằng','Thay toàn bộ sổ hiện có bằng');
patch('Giữ danh mục, độc giả và giao dịch trong một tệp JSON để phục hồi sau khi đóng bản thử.','Lưu danh mục sách, độc giả và lịch sử vào tệp JSON. Nên lưu thêm một bản trên USB an toàn.');
patch('dữ liệu của phiên này','toàn bộ dữ liệu hiện tại');
patch('Bản thử chỉ lưu thay đổi trong phiên đang mở. Hãy tạo bản sao lưu trước khi tải lại trang nếu cần giữ dữ liệu thử.','Dữ liệu tự lưu trên tài khoản Windows này. Hãy tạo bản sao lưu trước khi đổi máy hoặc cài lại Windows. Giữ tệp sao lưu ở nơi riêng tư.');
patch("for(const d of valid){d.returned=today;", "commitEdit(()=>{for(const d of valid){d.returned=today;");
patch('!valid.includes(d))];checked.clear();render();notify(', '!valid.includes(d))]},()=>{checked.clear();render();notify(');
patch("+' cuốn sách.');},'Xác nhận trả')","+' cuốn sách.');})},'Xác nhận trả')");
patch('for(const x of r.add)dest.set','commitEdit(()=>{for(const x of r.add)dest.set');
patch("go(kind);notify('Đã thêm '+r.add.length+' '+label+'.');","},()=>{go(kind);notify('Đã thêm '+r.add.length+' '+label+'.')});");
patch("data=x.ledger;catalog=x.repo;readers=x.people;lastBackup='Chưa tạo bản sao';go('backup');notify('Đã phục hồi dữ liệu thử.');","commitEdit(()=>{data=x.ledger;catalog=x.repo;readers=x.people;lastBackup='Chưa tạo bản sao'},()=>{go('backup');notify('Đã phục hồi dữ liệu.')});");
patch("if(!b)catalog.set(x.code,bookInfo(x));","commitEdit(()=>{if(!b)catalog.set(x.code,bookInfo(x));");
patch("data.unshift({...x,id:Date.now(),returned:'',time:nowTime()});go('home');notify('Đã tạo phiếu mượn sách.');","data.unshift({...x,id:newId(),returned:'',time:nowTime()})},()=>{go('home');notify('Đã tạo phiếu mượn sách.')});");
patch("if(![1,2].includes(obj.version)", "if(!obj||![1,2].includes(obj.version)");
patch("if(!repo.has(x.code))repo.set", "if(!validDates(x))fail();if(!repo.has(x.code))repo.set");
patch("const x=readBackup(JSON.parse(await file.text()));","const x=readBackup(JSON.parse((await file.text()).replace(/^\\uFEFF/,'')));");
patch(/window\.addEventListener\('resize',fit\);fit\(\);[^\n]*\n/,fs.readFileSync(file('storage.js'),'utf8')+'\n');
if(/Bản thử|BẢN THỬ|makeDemo|seed\(|bản thử|dữ liệu thử|QA mobile/.test(s))throw Error('Unexpected demo content');
new Function(s.split('<script>')[1].split('</script>')[0]);
fs.mkdirSync(file('../build'),{recursive:true});
fs.writeFileSync(file('../build/ThuVien.html'),s);

