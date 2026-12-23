using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Web.WebView2.Core;

namespace ThuVien {
    internal sealed partial class MainWindow {
        const string FreshSchool = "Trường Tiểu học Minh Hòa (kiểm thử)";
        const string ExampleEmail = "thuvien@minhhoa.example";
        const string ExamplePhone = "0900 000 017";
        const string UpgradedSchool = "Trường Tiểu học Sơn Ca (kiểm thử)";

        static string Js(string value) => new JavaScriptSerializer { MaxJsonLength=Store.Limit }.Serialize(value);

        static async Task Require(CoreWebView2 page,string expression,string message) {
            if(await page.ExecuteScriptAsync(expression)!="true")throw new Exception(message);
        }

        async Task RunLifecycleTest(CoreWebView2 w) {
            await WaitFor(w,"document.body.dataset.ready==='true'");
            switch(testMode) {
                case "--test-fresh":
                    await SetUpSampleSchool(w);
                    break;
                case "--test-reopen":
                    await CheckReopenedSchool(w);
                    break;
                case "--test-upgrade":
                    await CheckInPlaceUpgrade(w);
                    break;
                case "--test-empty-upgrade":
                    await Require(w,"!needsSchoolSetup&&data.length===0&&school.name===''&&!$('schoolSetupForm')","An empty older installation was asked to set up again.");
                    break;
                default:
                    throw new InvalidOperationException("Unknown lifecycle test.");
            }
            Result=0;
            Close();
        }

        async Task SetUpSampleSchool(CoreWebView2 w) {
            await Require(w,@"needsSchoolSetup&&sites.length===0&&data.length===0&&readers.size===0&&catalog.size===0&&
                !$('zipUpdate')&&$('school-name').value===''&&$('setupCampuses').value===''&&
                Array.from($('schoolSetupForm').elements).filter(x=>x.required).map(x=>x.id).join(',')==='school-name'",
                "A clean installation was not blank, or required optional fields.");
            await w.ExecuteScriptAsync("$('school-name').value='  ';$('schoolSetupForm').requestSubmit()");
            await Require(w,"needsSchoolSetup&&!$('schoolSetupError').hidden","A blank school name was accepted.");
            if(File.Exists(db.FileName))throw new Exception("An incomplete setup created a ledger.");
            await w.ExecuteScriptAsync(
                "$('school-name').value="+Js(FreshSchool)+";"+
                "$('school-contact').value='Phụ trách mẫu';"+
                "$('school-email').value="+Js(ExampleEmail)+";"+
                "$('school-phone').value="+Js(ExamplePhone)+";"+
                "$('setupCampuses').value='Điểm Vườn Nhà'+String.fromCharCode(10)+'Điểm Hoa Ban';");
            await w.ExecuteScriptAsync(@"(()=>{
                const canvas=document.createElement('canvas');canvas.width=320;canvas.height=160;
                const c=canvas.getContext('2d');
                c.fillStyle='#14518c';c.fillRect(0,0,320,160);
                c.fillStyle='#8ce4cf';c.fillRect(60,38,132,84);
                canvas.toBlob(blob=>{
                    const transfer=new DataTransfer();
                    transfer.items.add(new File([blob],'logo-mau.png',{type:'image/png'}));
                    const input=$('photoFile');input.files=transfer.files;
                    input.dispatchEvent(new Event('change',{bubbles:true}));
                },'image/png');
            })()");
            await WaitFor(w,"!!document.querySelector('#photoPreview img')&&!$('startLibrary').disabled");
            await w.ExecuteScriptAsync("$('schoolSetupForm').requestSubmit()");
            await WaitFor(w,"!needsSchoolSetup&&!outstanding&&school.name==="+Js(FreshSchool)+"&&!!schoolLogo&&sites.length===2");
            await Require(w,"$('brandSchool').textContent===school.name&&document.querySelector('.brand img').getAttribute('src')===schoolLogo","Branding was not displayed after setup.");
            await w.ExecuteScriptAsync(@"go('borrow');$('pid').value='N17-HS';$('name').value='Học sinh mẫu';$('unit').value='4A1';
                $('campus').value='Điểm Hoa Ban';$('code').value='N17-S';$('book').value='Sách mẫu Minh Hòa';$('loan').requestSubmit();");
            await WaitFor(w,"!outstanding&&data.length===1&&data[0].code==='N17-S'&&data[0].campus==='Điểm Hoa Ban'");
            await w.ExecuteScriptAsync("go('return');returns([data[0].id]);$('confirm').click();");
            await WaitFor(w,"!outstanding&&data[0].returned===today");
        }

        async Task CheckReopenedSchool(CoreWebView2 w) {
            if(!File.Exists(db.FileName))throw new Exception("The new ledger was not saved.");
            await Require(w,"!needsSchoolSetup&&!$('schoolSetupForm')&&school.name==="+Js(FreshSchool)+
                "&&school.contact==='Phụ trách mẫu'&&school.email==="+Js(ExampleEmail)+"&&school.phone==="+Js(ExamplePhone)+
                "&&sites.includes('Điểm Hoa Ban')&&data.length===1&&!!data[0].returned&&$('brandSchool').textContent===school.name",
                "School identity, campuses or circulation did not survive reopening.");
            await WaitFor(w,"document.querySelector('.brand img').naturalWidth>0&&document.querySelector('.brand img').getAttribute('src')===schoolLogo");
            await w.ExecuteScriptAsync(@"go('history');window.excelResult='';(async()=>{
                const detail={name:'Lịch sử',rows:reportRows('history',data),signer:transactionSigner(data)};
                await downloadXlsx([detail],'ThuVien');
                const imported=await unpackXlsx(workbookBlob([{name:'Sách',rows:reportRows('catalog',rowsFor('catalog'))}]));
                window.excelResult=extractSheet(imported[0],'catalog').rows.length===1?'ok':'error';
            })().catch(()=>window.excelResult='error')");
            await WaitFor(w,"!outstanding&&window.excelResult==='ok'");
            string xlsx=Path.Combine(userRoot,"Báo cáo, mượn trả.xlsx");
            if(!File.Exists(xlsx)||new FileInfo(xlsx).Length<500)throw new Exception("Excel export failed.");
            foreach(bool returned in new[]{false,true}) {
                string pdf=Path.Combine(userRoot,returned?"phieu-tra-mau.pdf":"phieu-muon-mau.pdf");
                await w.ExecuteScriptAsync("customPrint=receiptHTML(data[0],"+(returned?"true":"false")+");preparePrint();");
                await Require(w,@"document.querySelector('#report .schoolPrintName').textContent===school.name&&
                     document.querySelector('#report .schoolPrintBrand img').getAttribute('src')===schoolLogo&&
                     !$('report').textContent.includes(school.email)&&!$('report').textContent.includes(school.phone)&&
                     document.querySelector('#report .managerSign').textContent===school.contact&&
                     document.querySelector('#report .readerSign').textContent===data[0].name", "School name, logo or contact privacy on printed slips was incorrect.");
                await WaitFor(w,"document.querySelector('#report .schoolPrintBrand img').naturalWidth>0");
                if(!await w.PrintToPdfAsync(pdf)||!File.Exists(pdf))
                    throw new Exception("WebView2 failed to render the sample slip to PDF.");
                string document=Encoding.ASCII.GetString(File.ReadAllBytes(pdf));
                if(!document.StartsWith("%PDF",StringComparison.Ordinal)||!document.Contains("/Subtype /Image"))
                    throw new Exception("The sample PDF did not contain the school logo.");
                await w.ExecuteScriptAsync("window.dispatchEvent(new Event('afterprint'))");
            }
        }

        async Task CheckInPlaceUpgrade(CoreWebView2 w) {
            var serializer=new JavaScriptSerializer { MaxJsonLength=Store.Limit };
            string oldText=db.Load();
            var old=serializer.DeserializeObject(oldText) as System.Collections.Generic.Dictionary<string,object>;
            if(old==null||Convert.ToInt32(old["version"])!=5)throw new Exception("Expected the unchanged version 1.6.0 sample ledger.");
            await w.ExecuteScriptAsync("window.legacySample=JSON.parse("+Js(oldText)+");");
            await w.ExecuteScriptAsync(@"window.sameLegacyCollections=(current,prior)=>{
              const normalize=(key,value)=>value&&typeof value==='object'&&!Array.isArray(value)?
                Object.fromEntries(Object.keys(value).sort().map(k=>[k,value[k]])):value;
              const sort=(items,key)=>[...items].sort((a,b)=>String(a[key]).localeCompare(String(b[key])));
              const equal=(a,b)=>JSON.stringify(a,normalize)===JSON.stringify(b,normalize);
              return equal(current.campuses,prior.campuses)&&current.schoolLogo===prior.schoolLogo&&
                equal(sort(current.catalog,'code'),sort(prior.catalog,'code'))&&
                equal(sort(current.readers,'pid'),sort(prior.readers,'pid'))&&
                equal(current.records,prior.records);
            };");
            await Require(w,"!needsSchoolSetup&&!$('schoolSetupForm')&&!$('zipUpdate')&&school.name===''&&sameLegacyCollections(stateObject(),legacySample)",
                "The older ledger was changed or forced into setup.");
            await w.ExecuteScriptAsync("go('campuses');$('editSchoolInfo').click();$('school-name').value="+Js(UpgradedSchool)+";$('schoolInfoForm').requestSubmit();");
            await WaitFor(w,"!outstanding&&school.name==="+Js(UpgradedSchool)+"&&sameLegacyCollections(stateObject(),legacySample)");
            await w.ExecuteScriptAsync("go('backup');$('backup').click();");
            await WaitFor(w,"!outstanding&&$('toast').textContent.includes('Đã tạo bản sao lưu')");
            string file=Path.Combine(userRoot,"backup-test.json");
            string backup=File.ReadAllText(file,Store.Utf);
            Store.Validate(backup);
            await w.ExecuteScriptAsync("window.testBackup=JSON.parse("+Js(backup)+");");
            await Require(w,"testBackup.version===6&&testBackup.school.name===school.name&&sameLegacyCollections(testBackup,legacySample)",
                "The saved backup did not include the migrated data.");
            await w.ExecuteScriptAsync(@"commitEdit(prepareRemove('loan',data[0].id),()=>{});");
            await WaitFor(w,"!outstanding&&data.length===legacySample.records.length-1");
            await w.ExecuteScriptAsync(@"(()=>{
              const input=$('restoreFile'), transfer=new DataTransfer();
              transfer.items.add(new File([JSON.stringify(testBackup)],'backup-test.json',{type:'application/json'}));
              input.files=transfer.files;input.dispatchEvent(new Event('change',{bubbles:true}));
            })()");
            await WaitFor(w,"!!$('confirm')&&$('dialog').textContent.includes('Phục hồi dữ liệu')");
            await w.ExecuteScriptAsync("$('confirm').click();");
            await WaitFor(w,"!outstanding&&!!journal[0]&&journal[0].action==='Phục hồi'&&sameLegacyCollections(stateObject(),legacySample)");
            await Require(w,"school.name==="+Js(UpgradedSchool)+"&&!needsSchoolSetup&&schoolLogo===legacySample.schoolLogo",
                "Restore did not recover school information and the previous logo.");
            await w.ExecuteScriptAsync("startDesktop();");
            await WaitFor(w,"!outstanding&&!locked&&sameLegacyCollections(stateObject(),legacySample)&&school.name==="+Js(UpgradedSchool));
        }
    }
}
