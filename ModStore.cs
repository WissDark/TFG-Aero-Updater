using System;
using System.IO;

using System.Text;
using System.Linq;

using System.Text.RegularExpressions;
using static System.IO.Path;
using static Sync;

static class ModStore {
 static readonly string root=Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TFG-Aero");
 public static string Cache=Combine(root,"cache");
 public static string Source=>Combine(root,"local-source.txt");
 static Stream Resource(string name)=>typeof(ModStore).Assembly.GetManifestResourceStream(name);
 public static string[] Baseline(){
  using(var s=Resource("baseline.json"))using(var reader=new StreamReader(s))return json.Deserialize<string[]>(reader.ReadToEnd());
 }
 static string Destination(Entry e){
  Check(Regex.IsMatch(e.sha256??"","^[0-9A-Fa-f]{64}$"),"Некорректная SHA-256");
  return Safe(Cache,e.sha256.ToUpperInvariant()+".jar");
 }
 public static string Lookup(Entry e){
  var dst=Destination(e);
  return File.Exists(dst)&&Hash(dst)==e.sha256.ToUpperInvariant()?dst:null;
 }
 public static string Save(Entry e,Stream input){
  var dest=Destination(e);
  Directory.CreateDirectory(Cache);
  var temp=Combine(Cache,Guid.NewGuid().ToString("N")+".tmp");
  try{
   using(var o=new FileStream(temp,FileMode.CreateNew,FileAccess.Write)){
    int n;byte[] b=new byte[131072];
    while((n=input.Read(b,0,b.Length))>0){
     Check(o.Length+n<=100*1024*1024,"Превышен размер файла мода");
     o.Write(b,0,n);
    }
   }
   Check(Hash(temp)==e.sha256.ToUpperInvariant()&&IDs(temp).Contains(e.id),"Не совпала версия или ID мода "+e.id);
   if(File.Exists(dest))File.Replace(temp,dest,null);else File.Move(temp,dest);
   return dest;
  }finally{if(File.Exists(temp))File.Delete(temp);}
 }
 public static Entry[] Entries(){
  using(var s=Resource("bundle.json"))using(var reader=new StreamReader(s))
   return json.Deserialize<Rules>(reader.ReadToEnd()).files.Where(e=>string.IsNullOrEmpty(e.asset)).ToArray();
 }
 public static bool Import(string exe){
  using(var file=File.OpenRead(exe))using(var reader=new BinaryReader(file)){
   if(file.Length<16)return false;
   file.Position=file.Length-16;
   long start=reader.ReadInt64();
   if(Encoding.ASCII.GetString(reader.ReadBytes(8))!="TFGAERO4")return false;
   Check(start>0&&start<file.Length-16,"Повреждён комплект TFG");
   file.Position=start;
   foreach(var e in Entries()){
    int size=reader.ReadInt32();
    Check(size>0&&size<=100*1024*1024&&size<=file.Length-file.Position-16,"Неполный комплект "+e.id);
    if(Lookup(e)!=null){file.Position+=size;continue;}
    using(var stream=new MemoryStream(reader.ReadBytes(size)))Save(e,stream);
   }
   Check(file.Position==file.Length-16,"Неверный размер комплекта");
   return true;
  }
 }
 public static void Append(string exe,Entry[] files){
  using(var file=new FileStream(exe,FileMode.Append,FileAccess.Write))using(var writer=new BinaryWriter(file)){
   long start=file.Position;
   foreach(var e in files){
    var path=Lookup(e);Check(path!=null,"Потребуется новый полный EXE • "+e.id);
    using(var input=File.OpenRead(path)){writer.Write(checked((int)input.Length));input.CopyTo(file);}
   }
   writer.Write(start);writer.Write(Encoding.ASCII.GetBytes("TFGAERO4"));
  }
 }
}
