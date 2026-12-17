using System;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace ThuVien {
    // Checked against the actual build artifact. No installer is launched by this test.
    internal static class UpdateTests {
        static void MustReject(Action fn) {
            try { fn(); }
            catch (InvalidDataException) { return; }
            throw new Exception("An invalid update was accepted.");
        }
        internal static void Check(string root,string zip,string digest) {
            string dir=Path.Combine(root,"Data");
            var older=new Version(1,4,0,0);
            var pack=UpdatePackage.Inspect(zip,older);
            if(pack.Release!=UpdatePackage.Current)throw new Exception("Installer version and application version differ.");
            MustReject(()=>UpdatePackage.Inspect(zip,UpdatePackage.Current));
            MustReject(()=>UpdatePackage.Inspect(zip,new Version(99,0,0,0)));
            if(!pack.Matches(digest)||!pack.Matches(digest.Substring(0,24))||pack.Matches(digest.Substring(0,12)))
                throw new Exception("Release verification failed.");
            using(var db=new Store(dir)){
                const string sample="{\"version\":4,\"campuses\":[\"Điểm A\"],\"journal\":[],\"records\":[],\"catalog\":[{\"code\":\"123\",\"book\":\"Sách cũ\"}],\"readers\":[]}";
                db.Save(sample);
                MustReject(()=>pack.Stage("not-authorized",db,root));
                var staged=pack.Stage(digest.Substring(0,24),db,root);
                string copy=Directory.GetFiles(Path.Combine(dir,"TruocCapNhat"),"*.json").Single();
                if(!File.Exists(staged)||db.Load()!=sample||File.ReadAllText(copy,Store.Utf)!=sample)
                    throw new Exception("Pre-update snapshot mismatch.");
            }
            string bad=Path.Combine(root,"wrong.zip");
            File.Copy(zip,bad);
            using(var z=ZipFile.Open(bad,ZipArchiveMode.Update))z.CreateEntry("../bad.txt");
            MustReject(()=>UpdatePackage.Inspect(bad,older));
            File.Copy(zip,bad,true);
            using(var z=ZipFile.Open(bad,ZipArchiveMode.Update)){
                z.GetEntry("SHA256.txt").Delete();
                using(var writer=new StreamWriter(z.CreateEntry("SHA256.txt").Open()))
                    writer.Write(new string('0',64)+"  ThuVien-Setup.exe");
            }
            MustReject(()=>UpdatePackage.Inspect(bad,older));
            File.Copy(zip,bad,true);
            using(var z=ZipFile.Open(bad,ZipArchiveMode.Update))z.CreateEntry("ThuVien-Setup.exe");
            MustReject(()=>UpdatePackage.Inspect(bad,older));
            File.WriteAllText(bad,"not a zip");
            MustReject(()=>UpdatePackage.Inspect(bad,older));
        }
    }
}
