using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Diagnostics;
using System.Text;
using System.Threading;
using static System.IO.Path;

public class Entry { public string id,path,sha256,asset,mode; }
public class Rules { public int schema; public string revision; public string[] exclude; public Entry[] files; }
public class Pack { public string name,version; public Game minecraft; public class Game { public string version; public Loader[] modLoaders; } public class Loader {public string id;} public Item[] files; public class Item { public int projectID,fileID; public bool required; } }
public class State {public string version; public string[] mods; public Dictionary<string,string> hashes=new Dictionary<string,string>();}
public class Sync {
 public static string home=AppDomain.CurrentDomain.BaseDirectory;
 public static JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=32000000};
 public static T Read<T>(string p)=>json.Deserialize<T>(File.ReadAllText(p));
 public static void Write(string p,object o)=>File.WriteAllText(p,json.Serialize(o));
 public static string Hash(string p){using(var s=File.OpenRead(p))using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(s)).Replace("-","");}
 public static string[] IDs(string file){
 using(var z=ZipFile.OpenRead(file)){
 var e=z.GetEntry("META-INF/mods.toml");if(e==null)return new string[0];
 using(var r=new StreamReader(e.Open())){
 var t=r.ReadToEnd();
 return Regex.Matches(t,@"(?ims)^\s*\[\[mods\]\]([^\[]*)").Cast<Match>().Select(m=>Regex.Match(m.Groups[1].Value,"(?im)^\\s*modId\\s*=\\s*['\"]([\\w.-]+)").Groups[1].Value).Where(v=>v.Length>0).ToArray();
 }}}
 public static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);}
 public static string Safe(string root,string rel){
 Check(!IsPathRooted(rel)&&!rel.Contains(":")&&!rel.Contains("..")&&!rel.Contains("\\")&&!rel.Any(char.IsControl),"Недопустимый путь "+rel);
 var p=GetFullPath(root);bool exists=true;
 foreach(var part in rel.Split('/')){
 Check(part.Length>0&&part.Trim()==part&&!part.EndsWith(".")&&part.IndexOfAny(GetInvalidFileNameChars())<0,"Имя файла "+part);
 p=Combine(p,part);
 if(exists){
  try{Check((File.GetAttributes(p)&FileAttributes.ReparsePoint)==0,"Ссылка в пути "+p);}
  catch(FileNotFoundException){exists=false;}
  catch(DirectoryNotFoundException){exists=false;}
 }
 }return p;}
 public static string Extended(string path){
 var full=GetFullPath(path);
 if(full.StartsWith(@"\\?\"))return full;
 return full.StartsWith(@"\\")?@"\\?\UNC\"+full.Substring(2):@"\\?\"+full;
 }
 public static void Copy(string from,string dest){Directory.CreateDirectory(GetDirectoryName(dest));File.Copy(from,dest,true);}
 public static void Download(string url,string dst){
 Check(url.StartsWith("https://",StringComparison.OrdinalIgnoreCase),"Нужен HTTPS");
 Directory.CreateDirectory(GetDirectoryName(dst));
 var q=(HttpWebRequest)WebRequest.Create(url);q.UserAgent="TFGMPE/7";q.Timeout=30000;q.ReadWriteTimeout=60000;
 using(var response=q.GetResponse())using(var stream=response.GetResponseStream())using(var f=File.Create(dst)){stream.CopyTo(f);}
 }
 public string target,source,repo,loader,work;
 public Action<string> log;
 public Func<string,bool> confirm;
 public bool test;
 public static string Root(string p)=>GetFullPath(p).TrimEnd('\\');
 public static void Closed(){Check(!Process.GetProcesses().Any(p=>p.ProcessName=="javaw"||p.ProcessName=="java"),"Закрой Minecraft и процессы Java перед применением.");}
 public static string Store(string t)=>Combine(t,".tfg-aero");
 // Configs belong to the profile, even when their bytes match a previous release.
 static bool Settings(string rel)=>rel.StartsWith("config/",StringComparison.OrdinalIgnoreCase)||rel.StartsWith("defaultconfigs/",StringComparison.OrdinalIgnoreCase);
 static bool Preserve(string rel,string dst,bool configured)=>Settings(rel)&&(File.Exists(dst)||
  (configured&&rel.StartsWith("config/defaultoptions/",StringComparison.OrdinalIgnoreCase)));
 public void Start(bool apply,bool rollback=false){
 ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
 Check(!string.IsNullOrWhiteSpace(target)&&Directory.Exists(target),"Выбери папку профиля.");
 target=Root(target);Check(Directory.Exists(Combine(target,"mods"))&&Directory.GetFiles(Combine(target,"mods"),"TerraFirmaGreg-Core*.jar").Length>0,"Нужна папка установленной TFG с mods и TerraFirmaGreg-Core.");
 Check((File.GetAttributes(target)&FileAttributes.ReparsePoint)==0,"Выбери реальную папку.");
 Safe(target,".tfg-aero");Safe(target,"mods");
 var meta=Combine(target,"minecraftinstance.json");
 if(loader=="CurseForge")Check(File.Exists(meta),"Нет minecraftinstance.json в профиле CurseForge.");
 else Check(!File.Exists(meta),"Для этой папки выбери CurseForge.");
 var db=Store(target);var statePath=Combine(db,"state.json");
 if(rollback){if(!test)Closed();Restore(target,log);return;}
 Check(!File.Exists(Combine(db,"pending")),"Обновление прервано. Нажми «Откат».");
 work=Combine(GetTempPath(),"TFGMPE-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(work);
 try{
 var cfg=Combine(home,"aero.json");string raw=null;
 if(!string.IsNullOrWhiteSpace(repo)){
 Check(Regex.IsMatch(repo,@"^[a-zA-Z0-9-]+/[a-zA-Z0-9_.-]+$")&&!repo.Contains(".."),"GitHub укажи как владелец/репозиторий");
 raw="https://raw.githubusercontent.com/"+repo+"/main/";cfg=Combine(work,"aero.json");log("Получаю правила GitHub "+repo);Download(raw+"aero.json",cfg);
 }
 var rules=Read<Rules>(cfg);Check(rules.schema==1&&rules.files.Length>0,"Неизвестный формат правил");
 log("Правила "+rules.revision+" • "+loader);
 var old=File.Exists(statePath)?Read<State>(statePath):new State{mods=ModStore.Baseline()};
 var next=new State{version=old.version??Official.Installed(target)};
 var block=new HashSet<string>(rules.exclude,StringComparer.OrdinalIgnoreCase);
 var extra=new HashSet<string>(rules.files.Select(x=>x.id).Where(x=>!string.IsNullOrEmpty(x)));
 var managed=new HashSet<string>(old.mods,StringComparer.OrdinalIgnoreCase);
 var current=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);
 foreach(var f in Directory.GetFiles(Combine(target,"mods"),"*.jar"))current[GetFileName(f)]=IDs(Safe(target,"mods/"+GetFileName(f)));
 var change=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
 var desired=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
 var ids=new Dictionary<string,string>();
 void Mod(string file,bool custom,string targetName=null){
 var name=targetName??GetFileName(file);var list=IDs(file);
 if(list.Any(block.Contains)||(!custom&&list.Any(extra.Contains)))return;
 foreach(var id in list){Check(!ids.ContainsKey(id),"Два мода с ID "+id+" • "+name);ids[id]=name;}
 desired.Add(name,file);
 }
 string pack=null;
 if(source!=null&&source.StartsWith("@"))pack=Official.Latest(this,source.Substring(1));
 else if(test&&!string.IsNullOrWhiteSpace(source)){
 pack=Root(source);Check(!pack.Equals(target,StringComparison.OrdinalIgnoreCase),"База и игровой профиль должны быть разными папками.");
 }
 var configured=File.Exists(Combine(target,"options.txt"));
 var roots=new[]{"config","kubejs","defaultconfigs","resourcepacks","shaderpacks","datapacks","patchouli_books","tacz","fancymenu_data","global_packs","moonlight-global-datapacks"};
 if(pack!=null){
 var main=Read<Pack>(Combine(pack,"manifest.json"));
 Check(main.name=="TerraFirmaGreg-Modern"&&main.minecraft.version=="1.20.1","Поддерживается TerraFirmaGreg-Modern 1.20.1");
 var forge=main.minecraft.modLoaders.First().id;
 Check(forge.StartsWith("forge-47."),"Нужен Forge 47");
 if(File.Exists(meta))Check(File.ReadAllText(meta).Contains("\""+forge+"\""),"Сначала установи "+forge+" в профиле CurseForge.");
 else if(!test){
 var desc=Combine(target,GetFileName(target)+".json");
 Check(File.Exists(desc)&&File.ReadAllText(desc).Contains(forge.Substring(6)),"Проверь или установи "+forge+" в TLauncher. Версия в JSON не подтверждена.");
 }
 next.version=main.version;log("База TFG "+main.version+" • "+forge);
 Check(Directory.GetFiles(Combine(pack,"mods"),"*.jar").Length>=200||test,"Неполная базовая сборка.");
 foreach(var f in Directory.GetFiles(Combine(pack,"mods"),"*.jar"))Mod(f,false);
 Check(ids.ContainsKey("tfg")||desired.Keys.Any(n=>n.StartsWith("TerraFirmaGreg-Core")),"Нет TFG Core");
 foreach(var root in roots){
 log("Проверяю "+root);var dir=Safe(pack,root);if(!Directory.Exists(dir))continue;
 int count=0;foreach(var f in Walk(dir)){if(++count%2000==0)log(root+" • "+count);
 var rel=f.Substring(pack.Length+1).Replace('\\','/');
 if(rel.StartsWith("config/crash_assistant/")||rel.StartsWith("config/xaero")||rel.StartsWith("config/fancymenu/user")||rel.EndsWith(".log")||rel.EndsWith(".bak"))continue;
 var dst=Safe(target,rel);
 if(Settings(rel)){
  if(!Preserve(rel,dst,configured))change[rel]=f;
  continue;
 }
 var hash=Hash(f);next.hashes[rel]=hash;
 if(File.Exists(dst)){
 var before=Hash(dst);if(before==hash)continue;
 if(old.hashes.TryGetValue(rel,out var prev)&&before!=prev){
 if(prev!=hash)log("Конфликт, сохранён локальный файл "+rel);continue;
 }}
 change[rel]=f;
 }}
 foreach(var item in old.hashes)if(!Settings(item.Key)&&!next.hashes.ContainsKey(item.Key)&&roots.Contains(item.Key.Split('/')[0])){
 var p=Safe(target,item.Key);if(File.Exists(p)&&Hash(p)==item.Value)change[item.Key]=null;
 }
 }else{next.hashes=old.hashes;log("Только дополнения. Официальная база не обновляется.");}

 foreach(var e in rules.files){
 var dst=Safe(target,e.path);var jar=e.path.StartsWith("mods/")&&e.path.EndsWith(".jar")&&e.path.Split('/').Length==2;
 Check(jar?(!string.IsNullOrEmpty(e.id)&&!block.Contains(e.id)):Regex.IsMatch(e.path,@"^config/[\w./-]+\.(json|toml|properties|cfg|txt|yaml|yml)$"),"Недопустимый файл "+e.path);
 Check(e.mode=="default"||e.mode=="replace","Режим файла "+e.path);
 if(!jar&&Preserve(e.path,dst,configured)){change.Remove(e.path);continue;}
 if(!jar&&e.mode=="default"&&change.ContainsKey(e.path))continue;
 var paths=new List<string>{dst,Combine(home,GetFileName(e.path)),Combine(home,"local",GetFileName(e.path))};
 if(test)paths.Add(Combine(GetDirectoryName(Root(home)),"local",GetFileName(e.path)));
 if(jar)paths.AddRange(current.Where(c=>c.Value.Contains(e.id)).Select(c=>Combine(target,"mods",c.Key)));
 var src=paths.FirstOrDefault(p=>File.Exists(p)&&Hash(p)==e.sha256.ToUpperInvariant());
 if(src==null&&!string.IsNullOrEmpty(e.asset)&&raw!=null){
 Check(Regex.IsMatch(e.asset,@"^[\w.+-]+$"),"Имя ресурса");
 src=Safe(work,"assets/"+e.asset);log("Загрузка "+e.path);Download(raw+Uri.EscapeDataString(e.asset),src);
 Check(Hash(src)==e.sha256.ToUpperInvariant(),"Неверная SHA-256 "+e.path);
 }
 if(jar&&string.IsNullOrEmpty(e.asset)&&repo==UpdateService.Repo){
  src=src??ModStore.Lookup(e)??UpdateService.FetchPrivate(e,work,log,home);
  if(src==null){
   using(var builder=new PortBuild(target,rules.files,log))src=builder.Resolve(e);
  }
  if(ModStore.Lookup(e)==null)using(var input=File.OpenRead(src))src=ModStore.Save(e,input);
 }
 Check(src!=null,"Нужна новая версия "+GetFileName(e.path)+" • распакуй полный комплект рядом с EXE или настрой local-source.txt.");
 if(jar){Check(IDs(src).Contains(e.id),"Неверный ID "+e.id);Mod(src,true,GetFileName(e.path));}
 else{change.Remove(e.path);if(src!=dst)change[e.path]=src;}
 }
 foreach(var c in current){
 if(desired.ContainsKey(c.Key))continue;
 if(c.Value.Any(block.Contains)||c.Value.Any(extra.Contains)||(pack!=null&&(managed.Contains(c.Key)||c.Value.Any(ids.ContainsKey))))change["mods/"+c.Key]=null;
 }
 foreach(var item in desired){
 var rel="mods/"+item.Key;var dst=Safe(target,rel);
 if(!File.Exists(dst)||(!dst.Equals(item.Value,StringComparison.OrdinalIgnoreCase)&&Hash(dst)!=Hash(item.Value)))change[rel]=item.Value;
 }
 next.mods=pack==null?managed.Union(desired.Keys).ToArray():desired.Keys.ToArray();
 foreach(var c in change.Where(x=>x.Key.StartsWith("mods/")))log((c.Value==null?"− ":"+ ")+c.Key);
 log("Изменений файлов: "+change.Count+" • отключений и удалений: "+change.Values.Count(v=>v==null));
 var same=File.Exists(statePath)&&File.ReadAllText(statePath)==json.Serialize(next);
 if(change.Count==0&&same){log("Синхронизация не требуется.");return;}
 if(!apply){log("Проверка завершена. Профиль не изменён.");return;}
 if(!confirm("Профиль: "+target+"\nИзменений: "+change.Count+". Сделать резервную копию и применить?")){log("Отменено. Профиль не изменён.");return;}
 if(!test)Closed();
 var stamp=DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6);
 var backup=Extended(Safe(target,".tfg-aero/"+stamp));
 var tmp=Combine(work,"new-state.json");Write(tmp,next);change[".tfg-aero/state.json"]=tmp;
 log("Проверяю место для резервной копии…");
 var bytes=change.Sum(kv=>{
  var dst=Safe(target,kv.Key);
  return (kv.Value==null?0L:new FileInfo(kv.Value).Length)+(File.Exists(dst)?new FileInfo(dst).Length:0L);
 });
 Check(new DriveInfo(GetPathRoot(target)).AvailableFreeSpace>bytes+100000000,"Недостаточно места для копии.");
 Directory.CreateDirectory(backup);var undo=new Dictionary<string,bool>();int done=0;
 foreach(var kv in change){
 if(done++%500==0)log("Подготовка файлов • "+done+" / "+change.Count);
 var p=Safe(target,kv.Key);undo[kv.Key]=File.Exists(p);
 if(undo[kv.Key])Copy(p,Safe(backup,"old/"+kv.Key));
 if(kv.Value!=null)Copy(kv.Value,Safe(backup,"stage/"+kv.Key));
 }
 Write(Combine(backup,"undo.json"),undo);
 if(!test)Closed();
 File.WriteAllText(Combine(db,"pending"),stamp);
 try{
 done=0;
 foreach(var kv in change){
 if(done++%500==0)log("Установка • "+done+" / "+change.Count);
 var dst=Safe(target,kv.Key);
 if(Settings(kv.Key)){
  // Never overwrite a file created after preview, even during staging.
  if(kv.Value!=null&&!Preserve(kv.Key,dst,File.Exists(Combine(target,"options.txt")))){
   Directory.CreateDirectory(GetDirectoryName(dst));File.Move(Safe(backup,"stage/"+kv.Key),dst);
  }
  continue;
 }
 if(kv.Value==null)File.Delete(dst);else{var stage=Safe(backup,"stage/"+kv.Key);Directory.CreateDirectory(GetDirectoryName(dst));if(File.Exists(dst))File.Replace(stage,dst,null);else File.Move(stage,dst);}
 }
 File.WriteAllText(Combine(db,"last"),stamp);File.Delete(Combine(db,"pending"));
 }catch{Restore(target,log);throw;}
 log("Готово. Копия изменённых файлов: "+backup);
 }finally{try{Directory.Delete(work,true);}catch{}}
 }
 public static IEnumerable<string> Walk(string dir){
 foreach(var f in Directory.GetFiles(dir))if((File.GetAttributes(f)&FileAttributes.ReparsePoint)==0)yield return f;
 foreach(var d in Directory.GetDirectories(dir))if((File.GetAttributes(d)&FileAttributes.ReparsePoint)==0)foreach(var f in Walk(d))yield return f;
 }
 static void Restore(string t,Action<string> log){
 var db=Store(t);var pending=Combine(db,"pending");var last=Combine(db,"last");var ptr=File.Exists(pending)?pending:last;
 Check(File.Exists(ptr),"Нет обновления для отката.");
 var id=File.ReadAllText(ptr);Check(Regex.IsMatch(id,@"^\d{8}-\d{6}-[a-f0-9]{6}$"),"Некорректный архив");
 var b=Extended(Safe(db,id));var undo=Read<Dictionary<string,bool>>(Safe(b,"undo.json"));
 foreach(var kv in undo){
 if(Settings(kv.Key))continue; // Includes backups written by older updaters.
 Check(Regex.IsMatch(kv.Key,@"^(mods|config|kubejs|defaultconfigs|resourcepacks|shaderpacks|datapacks|patchouli_books|tacz|fancymenu_data|global_packs|moonlight-global-datapacks)/")||kv.Key==".tfg-aero/state.json","Некорректный путь");
 var dst=Safe(t,kv.Key);
 if(File.Exists(dst))Copy(dst,Safe(b,"before-undo/"+kv.Key));
 if(kv.Value)Copy(Safe(b,"old/"+kv.Key),dst);else File.Delete(dst);
 }
 if(File.Exists(last)&&File.ReadAllText(last)==id)File.Delete(last);
 File.Delete(pending);log("Откат выполнен. Миры не менялись.");
 }
}

