// Windows host. Only the installed copy connects to the local data file.
let outstanding=null,locked=false;
const host=window.chrome&&window.chrome.webview;
function encodeState(){return JSON.stringify(stateObject())}
function applyState(x){
 const checkedState=readBackup(x);
 applyLedger(checkedState);
 lastBackup=typeof x.lastBackup==='string'?x.lastBackup:'Chưa tạo bản sao';
}
function saving(value){
 const panel=$('saving');
 panel.hidden=!value;
 document.querySelector('.app').inert=value;
 $('dialog').inert=value;
}
function callHost(cmd,content=''){
 if(outstanding || !host) return Promise.reject(Error('Không kết nối được với bộ lưu dữ liệu.'));
 return new Promise((resolve,reject)=>{
  outstanding={resolve,reject};saving(true);
  try{host.postMessage(cmd+'\n'+content)}
  catch(ex){outstanding=null;saving(false);reject(ex)}
 });
}
if(host)host.addEventListener('message',ev=>{
 if(!outstanding || typeof ev.data!=='string')return;
 const done=outstanding;outstanding=null;saving(false);
 if(ev.data.startsWith('OK\n'))done.resolve(ev.data.slice(3));
 else done.reject(Error(ev.data.slice(4)||'Không lưu được dữ liệu.'));
});
function warn(msg){
 modal('Thông báo',msg,()=>{},'Đóng');
 $('cancel').hidden=true;
}
async function commitEdit(edit,success){
 if(outstanding||locked)return;
 const previous=encodeState();
 try{
  edit();
  const raw=encodeState();
  if(new Blob([raw]).size>30*1024*1024)throw Error('Sổ đã chạm giới hạn 30 MB. Hãy bỏ bớt ảnh để tiếp tục lưu.');
  readBackup(JSON.parse(raw));
  await callHost('save',raw);
 }catch(error){
  applyState(JSON.parse(previous));checked.clear();
  if(!needsSchoolSetup)render();
  warn('Thay đổi chưa được lưu. Dữ liệu cũ vẫn được giữ nguyên. '+error.message);
  return;
 }
 success();
}

async function beginVerifiedReset(){
 if(locked||outstanding)return false;
 const backup=stateObject();
 backup.lastBackup=fmt(day())+' '+nowTime();
 readBackup(backup);
 return (await callHost('prepare-reset',JSON.stringify(backup)))==='verified';
}
async function confirmVerifiedReset(empty){
 if(locked||outstanding)throw Error('Vui lòng đợi lưu sổ xong.');
 const raw=JSON.stringify(empty);
 readBackup(JSON.parse(raw));
 if(await callHost('commit-reset',raw)!=='cleared')throw Error('Hãy sao lưu và thử lại.');
 applyState(empty);
}

async function saveBackup(){
 try{
  const stamp=fmt(day())+' '+nowTime();
  const value=JSON.parse(encodeState());value.lastBackup=stamp;
  if(await callHost('backup',JSON.stringify(value))!=='saved')return;
  await commitEdit(()=>{lastBackup=stamp},()=>{render();notify('Đã tạo bản sao lưu.')});
 }catch(err){warn(err.message)}
}
async function downloadXlsx(sheets,name){
 try{
  const bytes=new Uint8Array(await workbookBlob(sheets).arrayBuffer());
  let binary='';
  for(let i=0;i<bytes.length;i+=24576)binary+=btoa(String.fromCharCode(...bytes.subarray(i,i+24576)));
  if(await callHost('excel',name+'.xlsx\n'+binary)==='saved')notify('Đã xuất tệp Excel.');
 }catch(err){warn('Chưa xuất được tệp Excel. '+err.message)}
}
async function startDesktop(){
 locked=true;
 try{
  const saved=await callHost('load');
  if(saved)applyState(JSON.parse(saved));
  needsSchoolSetup=!saved&&(await callHost('legacy-install'))!=='yes';
  locked=false;render();
  document.body.dataset.ready='true';
 }catch(err){
  document.querySelector('.app').inert=true;
  $('screen').innerHTML='<section class="card"><h2>Không thể mở sổ thư viện</h2><p>'+e(err.message)+'</p><p>Ứng dụng đã ngừng ghi để bảo vệ dữ liệu. Đóng ứng dụng và kiểm tra thư mục %LOCALAPPDATA%\\ThuVienTanThanh\\Data theo hướng dẫn.</p></section>';
  document.body.dataset.ready='error';
 }
}
$('winlogo').innerHTML=icon('book');
startDesktop();
setInterval(()=>{
 if(today!==day()&&!outstanding&&!locked){
  today=day(); header();
  // Preserve the current form and focus when the date rolls over.
  if(!needsSchoolSetup&&page==='home'&&!$('dialog').innerHTML)render();
 }
 const t=$('clock').lastElementChild;if(t)t.textContent=nowTime()
},30000);

function welcome(){
 const text=catalog.size?'Chọn Mượn sách để lập phiếu đầu tiên. Có thể nhập mã độc giả hoặc thêm người mới ngay trên phiếu.':'Nhập danh mục từ Excel hoặc lập phiếu mượn đầu tiên. Mỗi cuốn sách cần có một mã riêng.';
 return '<div class="deskNote"><b>Chưa có giao dịch</b>'+text+'<br>'+btn(catalog.size?'Mượn sách':'Danh mục sách','primary',catalog.size?'data-page="borrow"':'data-page="catalog"','book')+'</div>';
}
