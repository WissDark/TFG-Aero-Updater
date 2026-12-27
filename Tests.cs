using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using static System.IO.Path;
using static Sync;
class Tests {
 public static int Run(){
 var tmp=Combine(GetTempPath(),"AeroTest-"+Guid.NewGuid().ToString("N"));
 var report=Combine(GetTempPath(),"TFGAero-test.log");
 File.WriteAllText(report,"");
 Action<string> log=s=>File.AppendAllText(report,s+"\r\n");
 try{
 var src=Combine(GetDirectoryName(GetDirectoryName(Root(home))),@"..\TerraFirmaGreg-Modern");
 Check(Directory.Exists(src),"Для теста нужна соседняя официальная сборка.");
 var target=Combine(tmp,"Test");Directory.CreateDirectory(Combine(target,"mods"));
 foreach(var f in Directory.GetFiles(Combine(src,"mods"),"*.jar").Where(x=>new[]{"TerraFirmaGreg-Core","radium-mc","colorwheel","entityculling","immersive_optimization"}.Any(n=>GetFileName(x).StartsWith(n))))Copy(f,Combine(target,"mods",GetFileName(f)));
 Directory.CreateDirectory(Combine(target,"saves"));File.WriteAllText(Combine(target,"saves","keep"),"keep");
 Directory.CreateDirectory(Combine(target,"config"));File.WriteAllText(Combine(target,"config","decklight-common.toml"),"euPerTick = 42");
  if(Environment.GetEnvironmentVariable("TFG_FULL_TEST")!="1"){
 var subset=Combine(tmp,"Official");
 Copy(Combine(src,"manifest.json"),Combine(subset,"manifest.json"));
 foreach(var f in Directory.GetFiles(Combine(target,"mods")))Copy(f,Combine(subset,"mods",GetFileName(f)));
 Directory.CreateDirectory(Combine(subset,"kubejs"));
 File.WriteAllText(Combine(subset,"kubejs","example.txt"),"test");src=subset;
 }
 var s=new Sync{target=target,source=src,repo="",loader="TLauncher",test=true,confirm=x=>true,log=x=>{if(!x.StartsWith("+")&&!x.StartsWith("Конфликт"))log(x);}};
 s.Start(false);Check(!Directory.Exists(Store(target)),"preview");
 s.Start(true);var rules=Read<Rules>(Combine(home,"aero.json"));
 var jars=Directory.GetFiles(Combine(target,"mods"),"*.jar");
 var ids=jars.SelectMany(IDs).ToArray();
 Check(!ids.Intersect(rules.exclude).Any()&&rules.files.Where(e=>e.id!="").All(e=>ids.Contains(e.id)),"mods");
 Check(File.ReadAllText(Combine(target,"config","decklight-common.toml")).Contains("42"),"config");
 log("JAR: "+jars.Length);s.confirm=x=>throw new Exception("Повторное изменение");s.Start(true);s.confirm=x=>true;s.Start(true,true);
 Check(Directory.GetFiles(Combine(target,"mods"),"*.jar").Length==5&&File.ReadAllText(Combine(target,"saves","keep"))=="keep","rollback");
 File.WriteAllText(Combine(target,"minecraftinstance.json"),"{\"name\":\"forge-47.4.13\"}");s.loader="CurseForge";s.source="";s.Start(true);s.confirm=x=>throw new Exception("Повторное изменение");s.Start(true);s.confirm=x=>true;s.Start(true,true);
 try{Safe(tmp,"config/../../bad");throw new Exception("path test");}catch(Exception e){if(e.Message=="path test")throw;}
 log("PASS");return 0;
 }catch(Exception e){log(e.ToString());return 2;}finally{if(Directory.Exists(tmp))Directory.Delete(tmp,true);}
 }
}


