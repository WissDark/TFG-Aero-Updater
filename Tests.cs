using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using static System.IO.Path;
using static Sync;
class Tests {
 public static int Run(){
 var tmp=Combine(GetTempPath(),"TFGMPE-Test-"+Guid.NewGuid().ToString("N"));
 var report=Combine(GetTempPath(),"TFGMPE-test.log");
 File.WriteAllText(report,"");
 Action<string> log=s=>File.AppendAllText(report,s+"\r\n");
 try{
 var deep=Combine(Extended(tmp),new string('d',120),new string('e',120),"before-undo","test.txt");
 Copy(Combine(home,"updater.json"),deep);Check(File.Exists(deep),"long backup paths");
 var r=Read<UpdateService.Release>(Combine(home,"updater.json"));
 UpdateService.CheckFull(r);
 Check(Hash(Combine(home,"TFG-Aero.exe"))==r.sha256,"legacy download");
 ModStore.Cache=Combine(tmp,"cache");
 var legacy=Combine(tmp,"TFG-Aero.exe");
 var migrated=Combine(tmp,"TFGMPE.exe");
 Copy(Combine(home,"TFGMPE.exe"),legacy);
 Check(!UpdateService.MigrateName(legacy,p=>{throw new IOException();})&&File.Exists(legacy)&&!File.Exists(migrated),"restore failed launch");
 string launched=null;
 Check(UpdateService.MigrateName(legacy,p=>launched=p)&&launched==migrated&&!File.Exists(legacy)&&Hash(migrated)==r.sha256,"v6 rename");
 Check(!UpdateService.MigrateName(migrated,p=>{}),"rename loop");
 File.WriteAllText(migrated,"keep");
 Copy(Combine(home,"TFGMPE.exe"),legacy);
 Check(UpdateService.MigrateName(legacy,p=>launched=p)&&Hash(launched)==r.sha256&&File.ReadAllText(migrated)=="keep","name conflict");
 log("v6 migration / collision / launch recovery PASS");
 var download=Combine(tmp,"download.exe");
 Copy(Combine(home,"TFGMPE.exe"),download);
 Check(UpdateService.PreparePackage(download,r,log)==r&&Hash(download)==r.sha256,"empty cache");
 var bundle=Combine(GetDirectoryName(Root(home)),"TFGMPE-v"+r.build+".exe");
 Check(Hash(bundle)==r.full.sha256&&ModStore.Import(bundle),"full package");
 Check(ModStore.Baseline().Length>200,"embedded baseline");
 var entries=ModStore.Entries();
 Check(entries.Length==3&&entries.All(e=>ModStore.Lookup(e)!=null),"cached mods");
 var standalone=Combine(tmp,"standalone.exe");
 Copy(Combine(home,"TFGMPE.exe"),standalone);
 Check(!ModStore.Import(standalone),"public binary contains private payload");
 var savedHash=r.mods[0];
 r.mods[0]=new string('0',64);
 Check(UpdateService.PreparePackage(download,r,log)==r&&Hash(download)==r.sha256,"changed private mods");
 r.mods[0]=savedHash;
 Check(UpdateService.PreparePackage(standalone,r,log)==r.full,"cached upgrade");
 log("Empty / changed / compatible mod cache PASS");
 Check(Hash(standalone)==r.full.sha256,"rebuilt package");
 var altered=new Entry{id=entries[0].id,path=entries[0].path,sha256=new string('0',64)};
 Check(ModStore.Lookup(altered)==null,"same filename with changed hash");
 File.WriteAllText(ModStore.Lookup(entries[0]),"damaged");
 Check(ModStore.Lookup(entries[0])==null&&ModStore.Import(standalone)&&ModStore.Lookup(entries[0])!=null,"repair");
 var swap=Combine(tmp,"upgrade.exe");
 Copy(Combine(home,"TFGMPE.exe"),swap);
 UpdateService.Install(swap,standalone,r.full);
 Check(Hash(swap)==r.full.sha256,"install full EXE");
 log("Bundle import / rebuild / changed hash / repair / install PASS");
 var old=Combine(tmp,"client.exe");var stage=old+".tmp";
 Copy(Combine(home,"TFGMPE.exe"),stage);
 File.WriteAllText(old,"old");
 Check(r.build==UpdateService.Build,"release version");
 r.build++;
 bool rejected=false;
 try{UpdateService.Install(old,stage,r);}catch{rejected=true;}
 Check(rejected&&File.ReadAllText(old)=="old","signature");
 r.build--;
 UpdateService.Install(old,stage,r);
 Check(Hash(old)==r.sha256&&File.ReadAllText(old+".previous")=="old","install");
 File.WriteAllText(stage,"corrupt");rejected=false;
 try{UpdateService.Install(old,stage,r);}catch{rejected=true;}
 Check(rejected&&Hash(old)==r.sha256,"invalid exe");
 log("Signature, install, backup, corrupt EXE PASS");
 File.WriteAllText(Combine(tmp,"local-source.txt"),Combine(GetDirectoryName(Root(home)),"local"));
 foreach(var e in Read<Rules>(Combine(home,"aero.json")).files.Where(x=>string.IsNullOrEmpty(x.asset))){
  var fetched=UpdateService.FetchPrivate(e,tmp,log,tmp);
  Check(IDs(fetched).Contains(e.id),"private source");
 }
 var cat=Official.Compare(new[]{"0.13.12","0.13.10","0.13.9"},new[]{"0.13.11","0.13.9","0.13.10"});
 Check(cat.common=="0.13.10"&&cat.Newer("0.13.9")&&!cat.Newer("0.13.11")&&!cat.Newer(null),"intersection");
 Check(Official.Compare(new[]{"0.13.9"},new string[0]).common==null,"offline");
 Check(Official.Compare(new[]{"0.13.8"},new[]{"0.13.9"}).common==null,"no common release");
 log("Catalog intersection / offline / downgrade PASS");
 var src=Environment.GetEnvironmentVariable("TFG_TEST_PACK")??Combine(GetDirectoryName(GetDirectoryName(Root(home))),@"..\TerraFirmaGreg-Modern");
 Check(Directory.Exists(src),"Для теста нужен профиль TFG.");
 var target=Combine(tmp,"Test");Directory.CreateDirectory(Combine(target,"mods"));
 foreach(var f in Directory.GetFiles(Combine(src,"mods"),"*.jar").Where(x=>new[]{"TerraFirmaGreg-Core","radium-mc","colorwheel","entityculling","immersive_optimization"}.Any(n=>GetFileName(x).StartsWith(n))))Copy(f,Combine(target,"mods",GetFileName(f)));
 Directory.CreateDirectory(Combine(target,"saves"));File.WriteAllText(Combine(target,"saves","keep"),"keep");
 Directory.CreateDirectory(Combine(target,"config"));File.WriteAllText(Combine(target,"config","decklight-common.toml"),"euPerTick = 42");
 var options=Combine(target,"options.txt");var keys=Combine(target,"config","defaultoptions","keybindings.txt");
 var controls=Combine(target,"config","mtsconfigclient.json");
 Directory.CreateDirectory(GetDirectoryName(keys));
 File.WriteAllText(options,"key_key.jump:key.keyboard.j");File.WriteAllText(keys,"custom");File.WriteAllText(controls,"custom controls");
 var subsetTest=Environment.GetEnvironmentVariable("TFG_FULL_TEST")!="1";
 if(subsetTest){
 var subset=Combine(tmp,"Official");
 Directory.CreateDirectory(Combine(subset,"config","defaultoptions"));
 File.WriteAllText(Combine(subset,"config","defaultoptions","keybindings.txt"),"replacement");
 File.WriteAllText(Combine(subset,"config","defaultoptions","options.txt"),"replacement");
 Write(Combine(tmp,"previous.json"),new State{mods=ModStore.Baseline(),hashes={
  {"config/defaultoptions/keybindings.txt",Hash(keys)},{"config/mtsconfigclient.json",Hash(controls)}}});
 Copy(Combine(src,"manifest.json"),Combine(subset,"manifest.json"));
 foreach(var f in Directory.GetFiles(Combine(target,"mods")))Copy(f,Combine(subset,"mods",GetFileName(f)));
 Directory.CreateDirectory(Combine(subset,"kubejs"));
 File.WriteAllText(Combine(subset,"kubejs","example.txt"),"test");src=subset;
 }
 var s=new Sync{target=target,source=src,repo="",loader="TLauncher",test=true,confirm=x=>true,log=x=>{if(!x.StartsWith("+")&&!x.StartsWith("Конфликт"))log(x);}};
 s.Start(false);Check(!Directory.Exists(Store(target)),"preview");
 if(subsetTest)Copy(Combine(tmp,"previous.json"),Combine(Store(target),"state.json"));
 void SettingsCheck(){
  Check(File.ReadAllText(options)=="key_key.jump:key.keyboard.j"&&File.ReadAllText(keys)=="custom"&&File.ReadAllText(controls)=="custom controls","preserve keybindings and controls");
  Check(!File.Exists(Combine(target,"config","defaultoptions","options.txt")),"do not seed defaults over existing options");
 }
 s.Start(true);SettingsCheck();var rules=Read<Rules>(Combine(home,"aero.json"));
 var jars=Directory.GetFiles(Combine(target,"mods"),"*.jar");
 var ids=jars.SelectMany(IDs).ToArray();
 Check(!ids.Intersect(rules.exclude).Any()&&rules.files.Where(e=>e.id!="").All(e=>ids.Contains(e.id)),"mods");
 Check(File.ReadAllText(Combine(target,"config","decklight-common.toml")).Contains("42"),"config");
 var client=Combine(target,"config","sable-client.toml");
 Check(File.Exists(client),"seed missing client config");
 File.WriteAllText(client,"edited after update");
 log("JAR: "+jars.Length);s.confirm=x=>throw new Exception("Повторное изменение");s.Start(true);s.confirm=x=>true;s.Start(true,true);
 SettingsCheck();Check(File.ReadAllText(client)=="edited after update","keep edits on rollback");
 Check(Directory.GetFiles(Combine(target,"mods"),"*.jar").Length==5&&File.ReadAllText(Combine(target,"saves","keep"))=="keep","rollback");
 File.WriteAllText(Combine(target,"minecraftinstance.json"),"{\"name\":\"forge-47.4.13\"}");s.loader="CurseForge";s.source="";s.Start(true);s.confirm=x=>throw new Exception("Повторное изменение");s.Start(true);s.confirm=x=>true;s.Start(true,true);
 SettingsCheck();Check(File.ReadAllText(client)=="edited after update","keep edits in addons mode");
 log("Settings / bindings / rollback PASS");
 try{Safe(tmp,"config/../../bad");throw new Exception("path test");}catch(Exception e){if(e.Message=="path test")throw;}
 log("PASS");return 0;
 }catch(Exception e){log(e.ToString());return 2;}finally{if(Directory.Exists(tmp))Directory.Delete(Extended(tmp),true);}
 }
}


