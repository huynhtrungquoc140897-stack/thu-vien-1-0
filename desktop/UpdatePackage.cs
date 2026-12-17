using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Windows.Forms;

namespace ThuVien {
    // Only the known installer is staged, never the ZIP's paths or command-line data.
    internal sealed class UpdatePackage {
        const string Setup = "ThuVien-Setup.exe";
        internal const string Product = "Quản lý Thư viện";
        const int MaxSetup = 48 * 1024 * 1024;
        readonly byte[] image;
        readonly string digest;
        internal readonly Version Release;
        internal string Display => Release.ToString(Release.Revision==0?3:4);
        internal static Version Current => typeof(UpdatePackage).Assembly.GetName().Version;
        UpdatePackage(byte[] image,string digest,Version release){
            this.image=image;this.digest=digest;Release=release;
        }
        static string Hash(byte[] data){
            using(var sha=SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","").ToLowerInvariant();
        }
        static byte[] ReadLimited(ZipArchiveEntry item,int max) {
            if(item.Length<=0||item.Length>max)throw new InvalidDataException("Tệp trong gói vượt quá dung lượng cho phép.");
            byte[] data=new byte[(int)item.Length];
            using(var stream=item.Open()){
                int pos=0;
                while(pos<data.Length){
                    int n=stream.Read(data,pos,data.Length-pos);
                    if(n==0)throw new InvalidDataException("Gói cập nhật bị thiếu dữ liệu.");
                    pos+=n;
                }
                if(stream.ReadByte()!=-1)throw new InvalidDataException("Gói không đúng kích thước.");
            }
            return data;
        }
        static Version GetVersion(string path){
            var v=FileVersionInfo.GetVersionInfo(path);
            // Inno Setup pads the version resource with spaces up to its fixed field length.
            if(!String.Equals((v.ProductName??"").TrimEnd(' ','\0'),Product,StringComparison.Ordinal))throw new InvalidDataException("Bộ cài không thuộc phần mềm Quản lý Thư viện.");
            return new Version(v.FileMajorPart,v.FileMinorPart,v.FileBuildPart,v.FilePrivatePart);
        }
        internal static UpdatePackage Inspect(string path,Version current) {
            if(!string.Equals(Path.GetExtension(path),".zip",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Hãy chọn tệp ZIP cập nhật Thư viện.");
            byte[] bytes;
            string fingerprint;
            using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
                if(input.Length>MaxSetup+1048576||input.Length<22)
                    throw new InvalidDataException("Dung lượng gói ZIP không hợp lệ.");
                using(var zip=new ZipArchive(input,ZipArchiveMode.Read)){
                    var files=new Dictionary<string,ZipArchiveEntry>(StringComparer.Ordinal);
                    foreach(var item in zip.Entries){
                        string name=item.FullName;
                        if((name!=Setup && name!="SHA256.txt" && name!="Huong-dan.txt") ||
                            files.ContainsKey(name) || (item.ExternalAttributes & 0x400)!=0 ||
                            ((item.ExternalAttributes >> 16)&0xf000)==0xa000 ||
                            (name=="Huong-dan.txt"&&item.Length>262144))
                            throw new InvalidDataException("Gói ZIP có mục lạ hoặc trùng tên.");
                        files.Add(name,item);
                    }
                    if(!files.ContainsKey(Setup)||!files.ContainsKey("SHA256.txt"))
                        throw new InvalidDataException("Thiếu bộ cài hoặc tệp kiểm tra SHA256.txt.");
                    string check=Store.Utf.GetString(ReadLimited(files["SHA256.txt"],512)).Trim().TrimStart('\uFEFF');
                    var match=Regex.Match(check,@"\A([0-9a-fA-F]{64})[ \t]+ThuVien-Setup\.exe\z");
                    if(!match.Success)throw new InvalidDataException("Tệp kiểm tra không đúng định dạng.");
                    bytes=ReadLimited(files[Setup],MaxSetup);
                    fingerprint=Hash(bytes);
                    if(!string.Equals(match.Groups[1].Value,fingerprint,StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Bộ cài đã thay đổi hoặc bị hỏng. Hãy tải lại gói ZIP.");
                }
            }
            string probe=Path.Combine(Path.GetTempPath(),"ThuVien-"+Guid.NewGuid().ToString("N")+".bin");
            Version version;
            try{
                using(var output=new FileStream(probe,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    output.Write(bytes,0,bytes.Length);
                version=GetVersion(probe);
            } finally {if(File.Exists(probe))File.Delete(probe);}
            if(version<=current)throw new InvalidDataException(version==current?
                "Máy đã dùng phiên bản "+current.ToString(3)+". Không cần cập nhật lại.":
                "Gói này cũ hơn phiên bản đang dùng. Hãy chọn bản mới hơn.");
            return new UpdatePackage(bytes,fingerprint,version);
        }
        // A checksum inside an unsigned ZIP detects corruption only. Check an independent
        // fingerprint from the trusted release message before starting the installer.
        internal bool Matches(string sourceCode) {
            var clean=Regex.Replace(sourceCode??"",@"[\s-]","").ToLowerInvariant();
            return (clean.Length==24||clean.Length==64) && digest.StartsWith(clean,StringComparison.Ordinal);
        }
        internal string Stage(string sourceCode,Store store,string baseDir) {
            if(!Matches(sourceCode))throw new InvalidDataException("Mã đối chiếu không khớp. Không chạy bộ cài.");
            string unique=Guid.NewGuid().ToString("N");
            string dir=Path.Combine(baseDir,"Updates",unique);
            Directory.CreateDirectory(dir);
            string installer=Path.Combine(dir,Setup);
            try {
                Store.WriteAtomic(installer,image);
                if(Hash(File.ReadAllBytes(installer))!=digest||GetVersion(installer)!=Release)
                    throw new InvalidDataException("Không kiểm tra được bộ cài vừa giải nén.");
                store.BeforeUpdate();
                return installer;
            } catch {
                if(File.Exists(installer))File.Delete(installer);
                throw;
            }
        }
        internal void Run(string sourceCode,Store db,string baseDir) {
            string installer=Stage(sourceCode,db,baseDir);
            string target=AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
            var info=new ProcessStartInfo{
                FileName=installer,UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(installer),
                Arguments="/NORESTART /DIR=\""+target+"\""
            };
            // Keep the Windows setup visible. Do not close the ledger if launch failed.
            using(var handle=File.Open(installer,FileMode.Open,FileAccess.Read,FileShare.Read)){
                using(var sha=SHA256.Create()){
                    string actual=BitConverter.ToString(sha.ComputeHash(handle)).Replace("-","").ToLowerInvariant();
                    if(actual!=digest)throw new InvalidDataException("Bộ cài đã thay đổi. Hãy chọn lại tệp ZIP.");
                }
                using(var process=Process.Start(info)){
                    if(process==null)throw new IOException("Windows chưa mở được trình cài đặt.");
                }
            }
        }
        internal static void CleanStaging(string root) {
            string dir=Path.Combine(root,"Updates");
            try {
                if(!Directory.Exists(dir)||(File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)return;
                foreach(var folder in Directory.GetDirectories(dir)) {
                    Guid token;
                    if(!Guid.TryParseExact(Path.GetFileName(folder),"N",out token)||
                       (File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0)continue;
                    string file=Path.Combine(folder,Setup);
                    if(File.Exists(file)&&File.GetLastWriteTimeUtc(file)<DateTime.UtcNow.AddDays(-1)){
                        File.Delete(file);
                        Directory.Delete(folder,false);
                    }
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        internal static UpdatePackage Select(IWin32Window parent){
            using(var pick=new OpenFileDialog()){
                pick.Title="Chọn gói cập nhật Thư viện";
                pick.Filter="Gói cập nhật Thư viện (*.zip)|*.zip";
                pick.CheckFileExists=true;pick.RestoreDirectory=true;pick.Multiselect=false;
                if(pick.ShowDialog(parent)!=DialogResult.OK)return null;
                try{return Inspect(pick.FileName,Current);}
                catch(InvalidDataException ex){throw new InvalidDataException("Không thể cập nhật. "+ex.Message);}
            }
        }
    }
}
