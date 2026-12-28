using System;
using System.IO;
using System.Net;
using System.Text;
using System.Security.Cryptography;
using System.Diagnostics;
using static System.IO.Path;
using static Sync;

class UpdateService {
 public const int Build=2;
 public const string Repo="WissDark/TFG-Aero-Updater";
 const string Raw="https://raw.githubusercontent.com/"+Repo+"/main/";
 const string Key="<RSAKeyValue><Modulus>ysi7rCQVZhSr/Om3zqnoUI0/kUx7vqffu6eyYO9sluCMm3Quqm6m9yVO0wGZci9jMC+uVNN847uIN6jac49yi5wgv0odK92Jm9AnNLbbxKo03LjxsXi5YSCT8kJLM/gZkgupooBleWXZczeGc3DQJElcSLAbYIZnYQsXu07vbOTj+Bw01C7aVmQRu0auChUr69IUuXpQr8/ZuLZPWVffrI0E6CxMDstBWOlxfnWG0UYLaMYtdoMs4Y6ouIAkdTErub6mJ5inzrp3VdOGs/4EBoLAScA13xlGswu1PpIpIzkx+a65VFlSCPAeppoB4p05kwEBI/npkTYBF4UoBXcPmsg2ATOBjtz54QwCey0o/As86PKMlW+77TCfhC6epykAgMDENguTvQ978gOGg9xGjW+xw4Ex2I3vf7WgY9jkh88LEIktEsUn83Xki7ksXNlyn25ZHkwumP/O2VQixUdYaCRnQgiiFATpEiNVjxaGnrQ80O4z/9rGg3UM6/aqtxcR</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";
 public class Release {public int build{get;set;} public string sha256{get;set;} public string signature{get;set;}}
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
 public static bool Refresh(Action<string> log){
  ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
  var exe=System.Windows.Forms.Application.ExecutablePath;
  var tmp=Combine(home,".update-"+Guid.NewGuid().ToString("N"));
  try{
   string body;
   var request=(HttpWebRequest)WebRequest.Create(Raw+"updater.json?check="+DateTime.UtcNow.Ticks);
   request.Timeout=request.ReadWriteTimeout=6000;request.UserAgent="TFGAeroUpdater/2";
   using(var response=request.GetResponse())
   using(var reader=new StreamReader(response.GetResponseStream()))body=reader.ReadToEnd();
   var r=json.Deserialize<Release>(body);
   Verify(r);
   if(r.build<=Build){log("Обновлятор v"+Build+" • последняя версия");return false;}
   log("Устанавливаю обновлятор v"+r.build);
   Download(Raw+"TFG-Aero.exe?v="+r.sha256,tmp);
   Install(exe,tmp,r);
   try{Process.Start(new ProcessStartInfo(exe,"--restart"){UseShellExecute=false});}
   catch{File.Move(exe,tmp);File.Move(exe+".previous",exe);throw;}
   return true;
  }finally{try{File.Delete(tmp);}catch{}}
 }
 public static string FetchPrivate(Entry e,string work,Action<string> log,string folder){
  var config=Combine(folder,"local-source.txt");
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
