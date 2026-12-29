using System;
using System.IO;
using System.Net;
using System.Linq;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using static System.IO.Path;
using static Sync;

public class Official {
 public class Item { public int id,releaseType; public string name,type,fileName,version;public string[] versions,gameVersions; }
 public class Feed { public int id; public Item[] files,data; }
 public class Catalog {
  public string cf,tl,common,details;
  public bool Newer(string version)=>version!=null&&common!=null&&new Version(common)>new Version(version);
 }
 public class Asset {public string name,digest,browser_download_url;public long size;}
 public class Release {public string tag_name;public bool prerelease,draft; public Asset[] assets;}
 const string Prefix="TerraFirmaGreg-Modern-";
 const string Number=@"(\d{1,4}\.\d{1,4}\.\d{1,4})";
 const string Git="https://github.com/TerraFirmaGreg-Team/Modpack-Modern/releases/download/";
 static string Get(string url,string key=null){
  ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
  var req=(HttpWebRequest)WebRequest.Create(url);
  req.UserAgent="TFG-Aero/3";req.Timeout=req.ReadWriteTimeout=15000;
  req.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
  if(key!=null){req.Headers.Add("x-api-key",key);req.AllowAutoRedirect=false;}
  using(var response=req.GetResponse())using(var s=new StreamReader(response.GetResponseStream()))return s.ReadToEnd();
 }
 static T Parse<T>(string text)=>new JavaScriptSerializer{MaxJsonLength=8000000}.Deserialize<T>(text);
 static string Max(IEnumerable<string> versions)=>versions.OrderByDescending(x=>new Version(x)).FirstOrDefault();
 public static Catalog Compare(IEnumerable<string> cf,IEnumerable<string> tl){
  return new Catalog{cf=Max(cf),tl=Max(tl),common=Max(cf.Intersect(tl))};
 }
 public static string[] Curse(string text,bool api){
  var feed=Parse<Feed>(text);
  Check(api||feed.id==385053,"Не тот проект CurseForge");
  return (api?feed.data:feed.files)
   .Where(f=>api?f.releaseType==1&&f.gameVersions.Contains("1.20.1")&&f.gameVersions.Contains("Forge"):
    f.type=="release"&&f.versions.Contains("1.20.1")&&f.versions.Contains("Forge"))
   .Select(f=>Regex.Match((api?f.fileName:f.name)??"","^"+Prefix+Number+@"-curseforge\.zip$"))
   .Where(m=>m.Success).Select(m=>m.Groups[1].Value).ToArray();
 }
 public static string[] TL(string html){
  return Regex.Matches(html,@"(?is)<tr\b[^>]*>.*?</tr>").Cast<Match>().Select(m=>m.Value)
   .Where(row=>Regex.IsMatch(row,@"(?i)>\s*forge\s*<")&&Regex.IsMatch(row,@">\s*R\s*<")&&row.Contains(">1.20.1<"))
   .Select(row=>Regex.Match(row,@"/modpacks/385053/\d+/TerraFirmaGreg-Modern-"+Number+@"-curseforge\.zip"))
   .Where(m=>m.Success).Select(m=>m.Groups[1].Value).ToArray();
 }
 static string TLPage(){
  const string url="https://tlmods.org/en/modpacks/terrafirmagreg-modern/";
  string curl=Combine(Environment.SystemDirectory,"curl.exe");
  if(File.Exists(curl)){
   var start=new System.Diagnostics.ProcessStartInfo(curl,"-q -fsS --max-time 12 --max-filesize 3000000 -A TFG-Aero/3 "+url){
    UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true
   };
   using(var p=System.Diagnostics.Process.Start(start)){
    string page=p.StandardOutput.ReadToEnd();
    p.WaitForExit();if(p.ExitCode==0&&page.Contains("385053"))return page;
   }
  }
  return Get(url);
 }
 public static Catalog Scan(){
  string[] cf={},tl={};string c="",t="";
  Parallel.Invoke(()=>{
   try{
    var key=Environment.GetEnvironmentVariable("CURSEFORGE_API_KEY");
    if(!string.IsNullOrWhiteSpace(key)){
     try{cf=Curse(Get("https://api.curseforge.com/v1/mods/385053/files?gameVersion=1.20.1&modLoaderType=1&pageSize=50",key),true);}catch{}
    }
    if(cf.Length==0){cf=Curse(Get("https://api.cfwidget.com/385053"),false);c="CurseForge через CFWidget";}
    else c="CurseForge API";
    Check(cf.Length>0,"нет стабильных версий");
   }catch(Exception e){c="CurseForge • "+e.Message;}
  },()=>{
   try{tl=TL(TLPage());Check(tl.Length>0,"нет стабильных версий");t="TLauncher через TLMods";}
   catch(Exception e){t="TLMods • "+e.Message;}
  });
  var result=Compare(cf,tl);result.details=c+Environment.NewLine+t;return result;
 }
 public static string Installed(string path){
  if(string.IsNullOrEmpty(path)||!Directory.Exists(path))return null;
  try{
   var state=Combine(Store(path),"state.json");
   if(File.Exists(state)){
    var v=Read<State>(state).version;
    if(v!=null&&Regex.IsMatch(v,"^"+Number+"$"))return v;
   }
  }catch{}
  foreach(var file in new[]{@"config\fancymenu\customization\gui_main_menu.txt","manifest.json","minecraftinstance.json",GetFileName(path)+".json"}){
   try{
    var p=Combine(path,file);if(!File.Exists(p))continue;
    var text=File.ReadAllText(p);
    if(file=="manifest.json"){
     var pack=Parse<Pack>(text);
     if(pack.name=="TerraFirmaGreg-Modern"&&Regex.IsMatch(pack.version,"^"+Number+"$"))return pack.version;
    }
    var m=Regex.Match(text,@"(?:Modpack Version:\s*(?:&.)?|TerraFirmaGreg-Modern-)"+Number+@"(?![\d.])");
    if(m.Success)return m.Groups[1].Value;
   }catch{}
  }
  return null;
 }
 public static Asset Find(string version){
  Check(Regex.IsMatch(version,"^"+Number+"$"),"Неверная версия");
  var release=Parse<Release>(Get("https://api.github.com/repos/TerraFirmaGreg-Team/Modpack-Modern/releases/tags/"+version));
  Check(release.tag_name==version&&!release.prerelease&&!release.draft,"Релиз TFG не подтверждён");
  var name=Prefix+version+"-multimc.zip";
  var a=release.assets.FirstOrDefault(x=>x.name==name);
  Check(a!=null&&a.browser_download_url==Git+version+"/"+name&&Regex.IsMatch(a.digest??"","^sha256:[a-f0-9]{64}$"),"Нет полного архива TFG с контрольной суммой");
  return a;
 }
 public static string Extract(string zip,string root,string version,Asset asset){
  Check(new FileInfo(zip).Length==asset.size&&Hash(zip)==asset.digest.Substring(7).ToUpperInvariant(),"Архив TFG повреждён");
  Directory.CreateDirectory(root);
  using(var z=ZipFile.OpenRead(zip)){
   var manifest=z.GetEntry("flame/manifest.json");
   Check(manifest!=null,"В архиве отсутствует манифест TFG");
   manifest.ExtractToFile(Combine(root,"manifest.json"));
   foreach(var e in z.Entries.Where(x=>x.FullName.StartsWith(".minecraft/",StringComparison.Ordinal)&&x.Name.Length>0)){
    var rel=e.FullName.Substring(11);
    if(rel!="manifest.json"&&!rel.Contains("/"))continue;
    var dst=Safe(root,rel);Directory.CreateDirectory(GetDirectoryName(dst));e.ExtractToFile(dst);
   }
  }
  var pack=Read<Pack>(Combine(root,"manifest.json"));
  Check(pack.version==version&&pack.name=="TerraFirmaGreg-Modern"&&pack.minecraft.version=="1.20.1","Версия манифеста TFG не совпала");
  return root;
 }
 public static string Latest(Sync sync,string version){
  var catalog=Scan();
  Check(catalog.common==version&&catalog.Newer(Installed(sync.target)),"Общая версия изменилась или недоступна. Повтори проверку.");
  var asset=Find(version);
  var zip=Combine(sync.work,"official.zip");
  sync.log("Загружаю TFG "+version+" • "+asset.size/1048576+" МБ");
  var req=(HttpWebRequest)WebRequest.Create(asset.browser_download_url);
  req.UserAgent="TFG-Aero/3";req.Timeout=30000;req.ReadWriteTimeout=60000;
  using(var response=req.GetResponse())using(var stream=response.GetResponseStream())using(var f=File.Create(zip)){
   byte[] buffer=new byte[131072];int count;long last=0;
   while((count=stream.Read(buffer,0,buffer.Length))>0){
    f.Write(buffer,0,count);
    Check(f.Length<=asset.size,"Размер архива TFG не совпал");
    if(f.Length-last>=8388608){last=f.Length;sync.log("Загрузка TFG • "+(100*last/asset.size)+"%");}
   }
  }
  sync.log("Проверяю и распаковываю TFG "+version);
  return Extract(zip,Combine(sync.work,"pack"),version,asset);
 }
}
