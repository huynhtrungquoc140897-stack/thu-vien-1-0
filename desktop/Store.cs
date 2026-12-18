using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Collections.Generic;

namespace ThuVien {
    // The installed application is read-only. User records live outside the installation.
    internal sealed class Store : IDisposable {
        internal static readonly UTF8Encoding Utf = new UTF8Encoding(false, true);
        internal const int Limit = 30 * 1024 * 1024;
        const int LedgerVersion = 6;
        static readonly string[] SchoolFields={"name","contact","email","phone"};
        readonly FileStream gate;
        internal readonly string Root, FileName;
        string Previous => Path.Combine(Root,"truoc-do.json");
        internal Store(string root) {
            Root = Path.GetFullPath(root);
            Directory.CreateDirectory(Root);
            try {
                gate = new FileStream(Path.Combine(Root,"thu-vien.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
            } catch(IOException ex) {
                throw new IOException("Không thể mở sổ. Nếu Thư viện đang chạy, hãy chuyển đến cửa sổ đã mở.",ex);
            }
            FileName = Path.Combine(Root,"thu-vien.json");
        }
        public void Dispose() { gate.Dispose(); }
        internal static void Validate(string text) {
            if (Utf.GetByteCount(text) > Limit) throw new InvalidDataException("Sổ vượt giới hạn 30 MB. Hãy sao lưu và liên hệ người phụ trách.");
            var serializer = new JavaScriptSerializer { MaxJsonLength = Limit, RecursionLimit = 25 };
            var obj = serializer.DeserializeObject(text) as Dictionary<string, object>;
            int version=obj!=null&&obj.ContainsKey("version")?Convert.ToInt32(obj["version"]):0;
            if ((version<2||version>LedgerVersion) ||
                (version>=4&&(!obj.ContainsKey("campuses")||!(obj["campuses"] is object[]))) ||
                (version>=5&&(!obj.TryGetValue("schoolLogo",out var logo)||!(logo is string logoText)||logoText.Length>24000)) ||
                (version>=3&&(!obj.ContainsKey("journal")||!(obj["journal"] is object[]))) ||
                new []{"records","readers","catalog"}.Any(k => !obj.ContainsKey(k) || !(obj[k] is object[])))
                throw new InvalidDataException("Tệp dữ liệu không đúng định dạng.");
            if(version==LedgerVersion&&
                (!obj.TryGetValue("school",out var value)||!(value is Dictionary<string,object> info)||
                 SchoolFields.Any(key=>!info.TryGetValue(key,out var field)||!(field is string textField)||textField.Length>180)))
                throw new InvalidDataException("Thông tin trường trong sổ không hợp lệ.");
        }
        internal string Load() {
            if (!File.Exists(FileName)) {
                if (File.Exists(Previous) || Directory.EnumerateFiles(Root,"ngay-*.json").Any())
                    throw new IOException("Không tìm thấy sổ chính. Vẫn có bản sao trong thư mục dữ liệu.");
                return "";
            }
            string text = File.ReadAllText(FileName,Utf);
            Validate(text);
            return text;
        }
        internal static void WriteAtomic(string dest, byte[] bytes,string previous=null) {
            string temp = Path.Combine(Path.GetDirectoryName(dest),"tv-"+Guid.NewGuid().ToString("N")+".tmp");
            try {
                using (var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                    stream.Write(bytes,0,bytes.Length);
                    stream.Flush(true);
                }
                if (File.Exists(dest)) File.Replace(temp,dest,previous);
                else File.Move(temp,dest);
            } finally { if(File.Exists(temp))File.Delete(temp); }
        }
        internal void Save(string text) {
            Validate(text);
            if (File.Exists(FileName)) {
                var daily = Path.Combine(Root, "ngay-"+DateTime.Now.ToString("yyyy-MM-dd")+".json");
                if(!File.Exists(daily)){
                    WriteAtomic(daily,File.ReadAllBytes(FileName));
                    var old=Directory.GetFiles(Root,"ngay-????-??-??.json").OrderByDescending(f=>f).Skip(7);
                    foreach(var f in old) {
                        DateTime date;
                        if(DateTime.TryParseExact(Path.GetFileNameWithoutExtension(f),"\'ngay-\'yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out date))
                            try { File.Delete(f); } catch(IOException) {} catch(UnauthorizedAccessException) {}
                    }
                }
            }
            WriteAtomic(FileName,Utf.GetBytes(text),Previous);
            openedRevision=text;ForgetReset();
        }
        // A reset requires a new, verified backup of the exact ledger revision.
        // No backup files are removed by this operation.
        string clearFile, clearCopy, clearRevision, openedRevision;
        internal string OpenLedger(){
            ForgetReset();
            openedRevision=Load();
            return openedRevision;
        }
        internal void ForgetReset(){
            clearFile=null;clearCopy=null;clearRevision=null;
        }
        internal void PrepareReset(string target,string text){
            ForgetReset();
            Validate(text);
            string path=Path.GetFullPath(target);
            if(!path.EndsWith(".json",StringComparison.OrdinalIgnoreCase) ||
               path.StartsWith(Root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                throw new IOException("Chọn tên tệp .json mới bên ngoài thư mục dữ liệu.");
            if(File.Exists(path))throw new IOException("Tên tệp đã tồn tại. Hãy lưu thành một bản sao mới.");
            string current=Load();
            if(current!=openedRevision)throw new IOException("Sổ trên máy đã thay đổi. Hãy mở lại phần mềm và kiểm tra dữ liệu.");
            if(String.IsNullOrEmpty(current))throw new IOException("Không tìm thấy sổ hiện tại.");
            // CreateNew also protects an existing file if a name collision occurs after the dialog.
            var bytes=Utf.GetBytes(text);
            using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                output.Write(bytes,0,bytes.Length);output.Flush(true);
            }
            if(File.ReadAllText(path,Utf)!=text)throw new IOException("Không đọc lại được bản sao vừa tạo.");
            clearFile=path;clearCopy=text;clearRevision=current;
        }
        internal void CommitReset(string empty){
            string backupFile=clearFile,snapshot=clearCopy,prior=clearRevision;
            ForgetReset();
            if(String.IsNullOrEmpty(backupFile)||String.IsNullOrEmpty(snapshot)||Load()!=prior)
                throw new IOException("Sổ thay đổi hoặc chưa được sao lưu. Vui lòng bắt đầu lại.");
            Validate(empty);
            var js=new JavaScriptSerializer { MaxJsonLength=Limit, RecursionLimit=25 };
            var next=(Dictionary<string,object>)js.DeserializeObject(empty);
            var source=(Dictionary<string,object>)js.DeserializeObject(snapshot);
            if(Convert.ToInt32(next["version"])!=LedgerVersion||Convert.ToInt32(source["version"])!=LedgerVersion||
                SchoolFields.Any(key=>!Equals(((Dictionary<string,object>)next["school"])[key],((Dictionary<string,object>)source["school"])[key]))||
                !Equals(next["schoolLogo"],source["schoolLogo"])||
                new[]{"readers","records","catalog","journal"}.Any(k=>((object[])next[k]).Length!=0)||
                !((object[])source["campuses"]).SequenceEqual((object[])next["campuses"]))
                throw new InvalidDataException("Thông tin trường, logo và danh sách điểm trường phải được giữ nguyên.");
            using(var input=new FileStream(backupFile,FileMode.Open,FileAccess.Read,FileShare.Read)){
                if(input.Length!=Utf.GetByteCount(snapshot))throw new IOException("Bản sao đã thay đổi.");
                using(var reader=new StreamReader(input,Utf,false)){
                    if(reader.ReadToEnd()!=snapshot)throw new IOException("Bản sao đã thay đổi.");
                    // Normal saves rotate daily copies. A reset must preserve existing backups.
                    WriteAtomic(FileName,Utf.GetBytes(empty),File.Exists(Previous)?null:Previous);
                    openedRevision=empty;
                }
            }
        }
        static void TestReset(string root){
            string folder=Path.Combine(root,"ResetTest");
            string target=Path.Combine(root,"before-reset.json");
            const string clean="{\"version\":6,\"school\":{\"name\":\"Trường Kiểm thử\",\"contact\":\"\",\"email\":\"\",\"phone\":\"\"},\"schoolLogo\":\"\",\"campuses\":[\"Cơ sở thử\"],\"records\":[],\"readers\":[],\"catalog\":[],\"journal\":[]}";
            string full=clean.Replace("\"catalog\":[]","\"catalog\":[{\"code\":\"X\",\"book\":\"Mẫu\"}]");
            using(var db=new Store(folder)){
                db.Save(full);
                try{db.CommitReset(clean);throw new Exception("Missing backup accepted.");}catch(IOException){}
                db.PrepareReset(target,full);
                File.WriteAllText(target,"changed");
                try{db.CommitReset(clean);throw new Exception("Changed backup accepted.");}catch(IOException){}
                if(db.Load()!=full)throw new Exception("Reset changed the source before verification.");
                try{db.PrepareReset(target,full);throw new Exception("Backup overwritten.");}catch(IOException){}
                string good=target+"-good.json";
                db.PrepareReset(good,full);
                db.CommitReset(clean);
                if(db.Load()!=clean||File.ReadAllText(good,Utf)!=full||File.ReadAllText(db.Previous,Utf)!=full)
                    throw new Exception("Bad reset or missing recovery copy.");
                db.Save(File.ReadAllText(good,Utf));
                if(db.Load()!=full)throw new Exception("Reset restore failed.");
                var before=File.ReadAllText(db.Previous,Utf);
                string stale=target+"-stale.json";
                File.WriteAllText(db.FileName,clean,Utf);
                try{db.PrepareReset(stale,full);throw new Exception("Outdated ledger accepted.");}catch(IOException){}
                if(File.Exists(stale)||db.OpenLedger()!=clean)throw new Exception("External change was ignored.");
                File.WriteAllText(db.FileName,full,Utf);
                if(db.OpenLedger()!=full)throw new Exception("Could not reload the ledger.");
                db.PrepareReset(stale,full);
                File.WriteAllText(db.FileName,clean,Utf);
                try{db.CommitReset(clean);throw new Exception("Changed ledger accepted.");}catch(IOException){}
                File.WriteAllText(db.FileName,full,Utf);
                db.OpenLedger();
                db.PrepareReset(target+"-identity.json",full);
                try{db.CommitReset(clean.Replace("Trường Kiểm thử","Trường khác"));throw new Exception("School settings changed during reset.");}
                catch(InvalidDataException){}
                string last=target+"-final.json";
                db.PrepareReset(last,full);
                try{db.CommitReset(clean.Replace("Cơ sở thử","Điểm khác"));throw new Exception("Campus changed.");}
                catch(InvalidDataException){}
                for(int k=1;k<=7;k++)File.WriteAllText(Path.Combine(folder,"ngay-2020-02-0"+k+".json"),full,Utf);
                var copies=Directory.GetFiles(folder,"*.json").Where(x=>x!=db.FileName).ToDictionary(x=>x,x=>File.ReadAllText(x,Utf));
                db.PrepareReset(target+"-keep.json",full);
                db.CommitReset(clean);
                if(db.Load()!=clean||copies.Any(x=>!File.Exists(x.Key)||File.ReadAllText(x.Key,Utf)!=x.Value)||File.ReadAllText(db.Previous,Utf)!=before)
                    throw new Exception("Reset rotated or removed a previous backup.");
            }
        }

        internal static void Test(string root){
            Directory.CreateDirectory(root);TestReset(root);
            const string emp="{\"version\":2,\"records\":[],\"catalog\":[],\"readers\":[]}";
            var a=emp.Replace("\"catalog\":[]","\"catalog\":[{\"code\":\"S001\",\"book\":\"Dế Mèn\"}]");
            using(var db=new Store(root)){
                if(db.Load()!="")throw new Exception("Expected empty first run.");
                db.Save(emp);
                db.Save(a);
                if(db.Load()!=a || File.ReadAllText(db.Previous,Utf)!=emp)throw new Exception("Backup mismatch.");
                try{db.Save("{}");throw new Exception("Bad JSON accepted.");}catch(InvalidDataException){}
                if(db.Load()!=a)throw new Exception("Rollback failed.");
                try{using(var other=new Store(root))throw new Exception("Double open allowed.");}catch(IOException){}
                db.Save(emp);
                if(File.ReadAllText(db.Previous,Utf)!=a)throw new Exception("Previous not updated.");
                db.Save(a);
            }
            using(var db=new Store(root)){
                if(db.Load()!=a)throw new Exception("Restart lost data.");
            }
        }
    }
}
