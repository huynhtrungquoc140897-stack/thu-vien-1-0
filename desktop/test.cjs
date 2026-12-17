const fs=require('node:fs'),assert=require('node:assert/strict'),path=require('node:path');
const source=fs.readFileSync(path.join(__dirname,'../build/ThuVien.html'),'utf8').split('<script>')[1].split('</script>')[0];
const elem={};
let reply,db='',fail=false,archivedCopy='',excel,fieldValues={};
const webview={
 addEventListener(k,listener){if(k==='message')reply=listener},
 postMessage(raw){
  const cut=raw.indexOf('\n'),k=raw.slice(0,cut),body=raw.slice(cut+1);
  let result='OK\n';
  if(k==='load')result+=db;
  else if(k==='save'){if(fail)result='ERR\nDisk full';else db=body}
  else if(k==='backup'){archivedCopy=body;result+='saved'}
  else if(k==='excel'){excel=Buffer.from(body.split('\n')[1],'base64');result+='saved'}
  else throw Error('Unexpected operation '+k);
  queueMicrotask(()=>reply({data:result}));
 }
};
const node=()=>({style:{},setAttribute(){},after(){},querySelector(){return null},value:'',classList:{add(){},remove(){}}});
global.document={body:{dataset:{},classList:{add(){},remove(){}}},createElement:node,querySelector:node,
 getElementById:id=>elem[id]??=node(),addEventListener(){},querySelectorAll:()=>[]};
global.window={chrome:{webview},innerWidth:1200,innerHeight:800,scrollTo(){},addEventListener(){}};
global.FormData=class{[Symbol.iterator](){return Object.entries(fieldValues)[Symbol.iterator]()}};
const setInterval=()=>{};
const tick=()=>new Promise(resolve=>setImmediate(resolve));
const run=async()=>{
 await tick();
 assert.equal(document.body.dataset.ready,'true');assert.equal(data.length,0);
 assert.equal(catalog.size,0);assert.equal(readers.size,0);assert.equal(menu.length,7);
 for(const [k] of menu){go(k);assert.ok(elem.screen.innerHTML.length>200)}
 const books=planImport(extractSheet({name:'Sách',rows:[templates.catalog,['001','Tập đọc','Tác giả','Tham khảo'],['001','Trùng mã','','']]},'catalog').rows,'catalog');
 assert.equal(books.add.length,1);assert.equal(books.conflicts,1);
 await commitEdit(()=>catalog.set('001',books.add[0]),()=>{});
 assert.equal(JSON.parse(db).catalog[0].code,'001');
 go('borrow');
 fieldValues={pid:'HS001',name:'Học sinh An',unit:'5A1',campus:'Điểm A',code:'001',book:'Tập đọc',date:today,due:day(7)};
 const submit=async()=>{$('loan').onsubmit({preventDefault(){}});await tick()};
 await submit();
 assert.equal(JSON.parse(db).records.length,1);assert.equal(page,'home');
 go('borrow');await submit();assert.equal(data.length,1);
 go('return');returns([data[0].id]);closeModal()();await tick();
 assert.equal(JSON.parse(db).records[0].returned,today);
 data=[];readers.clear();catalog.clear();await startDesktop();
 assert.equal(data[0].returned,today);assert.equal(readers.size,1);assert.equal(catalog.size,1);
 go('borrow');mode='Giáo viên';render();
 Object.assign(fieldValues,{pid:'GV001',name:'Giáo viên Bình',unit:'Tổ 2'});
 fail=true;const keep=db;await submit();
 assert.equal(db,keep);assert.equal(data.length,1);assert.equal(readers.size,1);
 fail=false;closeModal();await submit();
 assert.equal(data.length,2);assert.equal(JSON.parse(db).readers[1].type,'Giáo viên');
 go('search');assert.equal(rowsFor('search',{grade:'5',campus:'Điểm A'}).length,1);
 assert.equal(rowsFor('history',{q:'giao vien binh'}).length,1);
 await saveBackup();assert.equal(JSON.parse(archivedCopy).records.length,2);
 await downloadXlsx([{name:'Lịch sử',rows:reportRows('history',data)}],'test');
 assert.equal(excel.readUInt32LE(0),0x04034b50);
 // Correct a returned record from the profile and from the history list.
 const prior=JSON.parse(db),open=data.find(d=>!d.returned),doneRow=data.find(d=>d.returned);
 const stamp=JSON.stringify(data);
 assert.match(listbody('history'),/data-edit="loan"/);
 selected=doneRow.pid;
 const html=detail();
 assert.match(html,/data-remove="loan"/);
 assert.ok(!html.includes('data-return='));
 selected=null;
 assert.throws(()=>prepareChange('loan',doneRow.id,{...doneRow,returned:''}),/chưa trả/);
 assert.throws(()=>prepareChange('loan',doneRow.id,{...doneRow,returned:day(-1)}),/Ngày trả/);
 assert.throws(()=>prepareChange('loan',doneRow.id,{...doneRow,due:day(-1)}),/Hạn trả/);
 assert.throws(()=>prepareChange('loan',doneRow.id,{...doneRow,code:'unknown'}),/Không có mã/);
 assert.throws(()=>prepareChange('loan',doneRow.id,{...doneRow,pid:'unknown'}),/độc giả/);
 assert.throws(()=>prepareRemove('book','001'),/phiếu/);
 assert.throws(()=>prepareRemove('reader','HS001'),/phiếu/);
 assert.throws(()=>prepareChange('reader','HS001',{...readers.get('HS001'),pid:'GV001'}),/đã được sử dụng/);
 assert.equal(JSON.stringify(data),stamp);
 const save=async change=>persistRecord(change,()=>{});
 const makeChange=async(kind,key,f)=>save(prepareChange(kind,key,f));
 await makeChange('book',null,{code:'AB12',book:'Bài đọc mới',author:'',category:'TN'});
 assert.throws(()=>prepareChange('book','AB12',{code:'001',book:'Bản trùng'}));
 await makeChange('loan',doneRow.id,{code:'AB12',pid:'HS001',date:day(-1),due:day(6),returned:''});
 assert.equal(data.filter(x=>!x.returned).length,2);
 await makeChange('book','AB12',{code:'AB13',book:'Tên chính xác',author:'An',category:'TN'});
 await makeChange('reader','HS001',{pid:'HS002',name:'An Bình',type:'Học sinh',unit:'4A4',campus:'Điểm B'});
 await startDesktop();
 assert.equal(data.find(d=>d.code==='AB13').book,'Tên chính xác');
 assert.equal(data.find(d=>d.pid==='HS002').name,'An Bình');
 assert.equal(data.find(d=>d.pid==='HS002').due,day(6));
 assert.ok(!readers.has('HS001')&&!catalog.has('AB12'));
 assert.equal(rowsFor('history',{q:'An Binh'}).length,1);
 assert.equal(rowsFor('return',{}).length,2);
 assert.equal(reportRows('history',rowsFor('history',{q:'AB13'}))[1][2],'An Bình');
 await makeChange('loan',doneRow.id,{code:'AB13',pid:'HS002',date:day(-1),due:day(6),returned:day()});
 assert.equal(data.find(x=>x.id===doneRow.id).returned,day());
 const beforeDelete=db;
 fail=true;await save(prepareRemove('loan',doneRow.id));fail=false;closeModal();
 assert.equal(db,beforeDelete);assert.equal(data.length,2);
 await save(prepareRemove('loan',doneRow.id));assert.equal(data.length,1);
 assert.equal(rowsFor('catalog',{q:'AB13'})[0].state,'Có sẵn');
 assert.equal(readers.size,2);assert.equal(catalog.size,2);
 await save(prepareRemove('book','AB13'));await save(prepareRemove('reader','HS002'));
 await makeChange('reader',null,{pid:'TA1',name:'Cô Mai',type:'Giáo viên',unit:'Tổ 3',campus:'Điểm A'});
 await startDesktop();
 assert.equal(catalog.size,1);assert.ok(!readers.has('HS002'));assert.ok(readers.has('TA1'));
 assert.equal(data.length,1);assert.equal(data[0].id,open.id);
 await save(prepareRemove('loan',open.id));assert.equal(rowsFor('catalog',{})[0].state,'Có sẵn');
 assert.equal(rowsFor('return',{}).length,0);
 db=JSON.stringify(prior);await startDesktop();
 console.log('PASS: edit/delete for loans, books and readers, linked data, dates, rollback, duplicate codes, summaries and restart.');
 const good=db;
 db=JSON.stringify({version:2,readers:[],catalog:[],records:[]});await startDesktop();assert.equal(readers.size,0);
 await $('restoreFile').onchange({target:{files:[{size:archivedCopy.length,text:async()=>archivedCopy}]}});
 closeModal()();await tick();assert.equal(JSON.parse(db).records.length,2);
 assert.throws(()=>readBackup({version:2,records:[{}],catalog:[],readers:[]}));
 db='{broken';await startDesktop();assert.equal(locked,true);assert.equal(db,'{broken');
 assert.equal(JSON.parse(good).catalog.length,1);
 console.log('PASS: clean start, 7 tabs, import, loans, duplicate rejection, returns, failure rollback, restart, backup, restore, XLSX, damaged file guard.');
};
eval(source+'\n('+run.toString()+')().catch(e=>{console.error(e);process.exitCode=1})');
