using System;
using System.IO;
using System.Net;
using System.Linq;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Threading.Tasks;
using static System.IO.Path;
using static Sync;

public class Official {
 public class F { public int id,modId,releaseType; public string fileName,downloadUrl; public string[] gameVersions; public H[] hashes; }
 public class H { public int algo; public string value; }
 public class Result<T> {public T data;}
 static T Api<T>(string path){
 var key=Environment.GetEnvironmentVariable("CURSEFORGE_API_KEY");
 Check(!string.IsNullOrWhiteSpace(key),"Для онлайн-базы задай CURSEFORGE_API_KEY или выбери локальную папку официальной TFG.");
 var req=(HttpWebRequest)WebRequest.Create("https://api.curseforge.com/v1/"+path);
 req.Headers.Add("x-api-key",key);req.AllowAutoRedirect=false;req.Timeout=30000;
 using(var r=req.GetResponse())using(var s=new StreamReader(r.GetResponseStream()))
 return new System.Web.Script.Serialization.JavaScriptSerializer{MaxJsonLength=32000000}.Deserialize<Result<T>>(s.ReadToEnd()).data;
 }
 static bool Matches(string p,F f){
 if(!File.Exists(p))return false;
 var sha=f.hashes.First(h=>h.algo==1).value;
 using(var h=SHA1.Create())using(var s=File.OpenRead(p))
 return sha.Equals(BitConverter.ToString(h.ComputeHash(s)).Replace("-",""),StringComparison.OrdinalIgnoreCase);
 }
 static void Fetch(F f,string p,string local){
 if(local!=null&&Matches(local,f)){Copy(local,p);return;}
 Check(!string.IsNullOrWhiteSpace(f.downloadUrl),"Недоступно через API: "+f.fileName+". Используй базу CurseForge.");
 Download(f.downloadUrl,p);Check(Matches(p,f),"Ошибка проверки "+f.fileName);
 }
 public static string Latest(Sync sync,string[] names){
 sync.log("Ищу релиз CurseForge для Forge 1.20.1…");
 var releases=Api<F[]>("mods/385053/files?gameVersion=1.20.1&modLoaderType=1&pageSize=50");
 var release=releases.Where(x=>x.releaseType==1&&x.fileName.EndsWith("-curseforge.zip",StringComparison.OrdinalIgnoreCase)).OrderByDescending(x=>x.id).FirstOrDefault();
 Check(release!=null,"Нет подходящего стабильного релиза.");
 var zip=Combine(sync.work,"official.zip");sync.log(release.fileName);Fetch(release,zip,null);
 var root=Combine(sync.work,"pack");Directory.CreateDirectory(root);
 using(var z=ZipFile.OpenRead(zip)){
 z.GetEntry("manifest.json").ExtractToFile(Combine(root,"manifest.json"));
 var pack=Read<Pack>(Combine(root,"manifest.json"));
 Check(pack.name=="TerraFirmaGreg-Modern"&&pack.minecraft.version=="1.20.1"&&pack.files.Length>200,"Неверный манифест TFG.");
 foreach(var e in z.Entries.Where(x=>x.FullName.StartsWith("overrides/")&&x.Name.Length>0)){
 var rel=e.FullName.Substring(10);if(!rel.Contains("/"))continue;
 var dst=Safe(root,rel);Directory.CreateDirectory(GetDirectoryName(dst));e.ExtractToFile(dst);
 }
 }
 var files=Read<Pack>(Combine(root,"manifest.json")).files.Where(i=>i.required).ToArray();
 var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);int n=0;
 Parallel.ForEach(files,new ParallelOptions{MaxDegreeOfParallelism=4},item=>{
 var f=Api<F>("mods/"+item.projectID+"/files/"+item.fileID);
 Check(f.id==item.fileID&&f.modId==item.projectID&&GetFileName(f.fileName)==f.fileName,"Неожиданный файл");
 string dir;
 if(f.fileName.EndsWith(".jar",StringComparison.OrdinalIgnoreCase))dir="mods";
 else{
 var cls=Api<Info>("mods/"+item.projectID).classId;
 Check(cls==12||cls==6552||cls==6945,"Неизвестный тип файла "+f.fileName+". Используй локальную базу.");
 dir=cls==12?"resourcepacks":cls==6552?"shaderpacks":"datapacks";
 }
 var rel=dir+"/"+f.fileName;
 lock(seen){Check(seen.Add(rel),"Дубликат "+rel);}
 Fetch(f,Safe(root,rel),Safe(sync.target,rel));
 var i=System.Threading.Interlocked.Increment(ref n);if(i%20==0)sync.log(i+" / "+files.Length);
 });
 return root;
 }
 public class Info {public int classId;}
}
