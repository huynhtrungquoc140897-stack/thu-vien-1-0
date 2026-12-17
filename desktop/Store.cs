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
            if ((version!=2&&version!=3) ||
                (version==3&&(!obj.ContainsKey("journal")||!(obj["journal"] is object[]))) ||
                new []{"records","readers","catalog"}.Any(k => !obj.ContainsKey(k) || !(obj[k] is object[])))
                throw new InvalidDataException("Tệp dữ liệu không đúng định dạng.");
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
        internal void BeforeUpdate() {
            string current=Load();
            if(string.IsNullOrEmpty(current))return;
            string dir=Path.Combine(Root,"TruocCapNhat");
            Directory.CreateDirectory(dir);
            string dest=Path.Combine(dir,"ThuVien-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+"-"+Guid.NewGuid().ToString("N").Substring(0,8)+".json");
            WriteAtomic(dest,Utf.GetBytes(current));
            if(File.ReadAllText(dest,Utf)!=current)
                throw new IOException("Không kiểm tra được bản sao. Đã dừng cập nhật.");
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
        }
        internal static void Test(string root){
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
