using System;
using System.IO;
using System.Net;
using System.Text;
using System.Security.Cryptography;
using System.Diagnostics;
using static System.IO.Path;
using static Sync;

class UpdateService {
 public const int Build=8;
 // v5/v6 install the signed update under their own filename before restarting.
 public static bool MigrateName(string exe,Action<string> launch){
  if(!System.Text.RegularExpressions.Regex.IsMatch(GetFileName(exe),
    @"^TFG-Aero(?:-v\d+)?(?: \(\d+\))?\.exe$",System.Text.RegularExpressions.RegexOptions.IgnoreCase))return false;
  var dir=GetDirectoryName(exe);
  for(int n=1;n<=100;n++){
   var dest=Combine(dir,n==1?"TFGMPE.exe":"TFGMPE ("+n+").exe");
   if(File.Exists(dest)||Directory.Exists(dest))continue;
   try{File.Move(exe,dest);}
   catch(IOException){return false;}
   catch(UnauthorizedAccessException){return false;}
   try{launch(dest);return true;}
   catch{
    File.Move(dest,exe);
    return false;
   }
  }
  return false;
 }
 public const string Repo="WissDark/TFG-Modern-Pivandark-Edition";
 const string Raw="https://raw.githubusercontent.com/"+Repo+"/main/";
 const string Key="<RSAKeyValue><Modulus>ysi7rCQVZhSr/Om3zqnoUI0/kUx7vqffu6eyYO9sluCMm3Quqm6m9yVO0wGZci9jMC+uVNN847uIN6jac49yi5wgv0odK92Jm9AnNLbbxKo03LjxsXi5YSCT8kJLM/gZkgupooBleWXZczeGc3DQJElcSLAbYIZnYQsXu07vbOTj+Bw01C7aVmQRu0auChUr69IUuXpQr8/ZuLZPWVffrI0E6CxMDstBWOlxfnWG0UYLaMYtdoMs4Y6ouIAkdTErub6mJ5inzrp3VdOGs/4EBoLAScA13xlGswu1PpIpIzkx+a65VFlSCPAeppoB4p05kwEBI/npkTYBF4UoBXcPmsg2ATOBjtz54QwCey0o/As86PKMlW+77TCfhC6epykAgMDENguTvQ978gOGg9xGjW+xw4Ex2I3vf7WgY9jkh88LEIktEsUn83Xki7ksXNlyn25ZHkwumP/O2VQixUdYaCRnQgiiFATpEiNVjxaGnrQ80O4z/9rGg3UM6/aqtxcR</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";
 public class Release {
  public int build{get;set;} public string sha256{get;set;} public string signature{get;set;}
  public Release full{get;set;} public string[] mods{get;set;}
 }
 public static void Verify(Release r){
  using(var rsa=RSA.Create()){
   rsa.FromXmlString(Key);
   var data=Encoding.ASCII.GetBytes("TFG-Aero/"+r.build.ToString(System.Globalization.CultureInfo.InvariantCulture)+"/"+r.sha256);
   Check(rsa.VerifyData(data,Convert.FromBase64String(r.signature),HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1),"Неверная подпись обновления");
  }
 }
 public static void Install(string exe,string stage,Release release){
  Verify(release);
  Check(Hash(stage)==release.sha256,"Контрольная сумма EXE не совпадает");
  var backup=exe+".previous";
  if(File.Exists(backup))File.Delete(backup);
  File.Move(exe,backup);
  try{File.Move(stage,exe);}
  catch{File.Move(backup,exe);throw;}
 }
 public static void CheckFull(Release r){
  Check(r.full!=null&&r.full.build==r.build&&r.mods!=null,"Не найден подписанный комплект");
  Verify(r.full);
 }
 public static void ArchivePrevious(){
  var old=System.Windows.Forms.Application.ExecutablePath+".previous";
  if(!File.Exists(old))return;
  var dir=Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TFG-Aero");
  Directory.CreateDirectory(dir);
  var backup=Combine(dir,"previous.exe");
  File.Copy(old,backup,true);
  if(Hash(old)==Hash(backup))File.Delete(old);
 }
 // A private bundle is optional. Keep the verified public download intact.
 public static Release PreparePackage(string stage, Release release, Action<string> log){
  if(release.full==null || release.mods==null)return release;
  var candidate=stage+".bundle";
  try{
   var entries=ModStore.Entries();
   var hashes=Array.ConvertAll(entries,e=>e.sha256);
   if(!System.Linq.Enumerable.SequenceEqual(release.mods,hashes))return release;
   if(!Array.TrueForAll(entries,e=>ModStore.Lookup(e)!=null))return release;
   CheckFull(release);
   File.Copy(stage,candidate);
   ModStore.Append(candidate,entries);
   Check(Hash(candidate)==release.full.sha256,"Контрольная сумма комплекта не совпала");
   File.Replace(candidate,stage,null);
   return release.full;
  }catch(Exception error){
   log("Устанавливаю версию с GitHub. Сборка из кеша пропущена • "+error.Message);
   return release;
  }finally{
   try{File.Delete(candidate);}catch(IOException){}catch(UnauthorizedAccessException){}
  }
 }
 public static bool Refresh(Action<string> log, bool manual = false){
  ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
  var exe=System.Windows.Forms.Application.ExecutablePath;
  var tmp=Combine(home,".update-"+Guid.NewGuid().ToString("N"));
  try{
   string body;
   var request=(HttpWebRequest)WebRequest.Create(Raw+"updater.json?check="+DateTime.UtcNow.Ticks);
   request.Timeout=request.ReadWriteTimeout=6000;request.UserAgent="TFGMPE/7";
   using(var response=request.GetResponse())
   using(var reader=new StreamReader(response.GetResponseStream()))body=reader.ReadToEnd();
   var r=json.Deserialize<Release>(body);
   Verify(r);
   if(r.build < Build || (r.build == Build && !manual)){
    log("Установлена версия v"+Build);
    return false;
   }

   log("Скачиваю обновлятор v"+r.build+" с GitHub…");
   Download(Raw+"TFGMPE.exe?v="+r.sha256,tmp);
   Check(Hash(tmp)==r.sha256,"Контрольная сумма загрузки не совпала. Повтори проверку.");
   var installedHash=Hash(exe);
   if(installedHash==r.sha256 || (r.full!=null && installedHash==r.full.sha256)){
    log("Установлена последняя версия v"+Build);
    return false;
   }

   var selected=PreparePackage(tmp,r,log);
   Install(exe,tmp,selected);
   try{Process.Start(new ProcessStartInfo(exe,"--restart"){UseShellExecute=false});}
   catch{File.Move(exe,tmp);File.Move(exe+".previous",exe);throw;}
   return true;
  }finally{try{File.Delete(tmp);}catch{}}
 }
 public static string FetchPrivate(Entry e,string work,Action<string> log,string folder){
  var config=Combine(folder,"local-source.txt");
  if(!File.Exists(config))config=ModStore.Source;
  if(!File.Exists(config))return null;
  var root=File.ReadAllText(config).Trim();
  Uri uri;
  var name=GetFileName(e.path);
  var dest=Safe(work,"private/"+name);
  log("Получаю из личного источника • "+name);
  if(IsPathRooted(root)&&Directory.Exists(root))Copy(Combine(root,name),dest);
  else{
   Check(Uri.TryCreate(root,UriKind.Absolute,out uri)&&uri.Scheme=="https"&&uri.UserInfo==""&&uri.Query==""&&uri.Fragment=="","В local-source.txt нужен путь к папке или её HTTPS-адрес");
   Download(root.TrimEnd('/')+"/"+Uri.EscapeDataString(name),dest);
  }
  Check(Hash(dest)==e.sha256.ToUpperInvariant(),"Личный источник • неверная SHA-256 "+name);
  return dest;
 }
}
