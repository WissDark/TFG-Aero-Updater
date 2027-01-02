using System;
using System.IO;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Drawing;
using System.Linq;
using System.Threading;
using static System.IO.Path;

public class Prefs {public string cf,tl,path;public int launcher;}
class Window:Form {
 readonly Color bg=Color.FromArgb(17,24,34),surface=Color.FromArgb(30,42,57),ink=Color.FromArgb(235,242,250),muted=Color.FromArgb(166,185,205),mint=Color.FromArgb(100,229,190);
 readonly string settings=Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TFG-Aero","settings.json");
 Label profile,current,cf,tl,common,status,upgradeLabel;
 Button choose,apply,refresh,undo,details,program;
 CheckBox upgrade=new CheckBox();
 TextBox output=new TextBox();
 ToolTip tip=new ToolTip();
 string path,version;
 Official.Catalog catalog;
 bool busy;
 Label TextAt(string text,int x,int y,int w,int h,Color color,int size=10,bool bold=false){
  var l=new Label{Text=text,ForeColor=color,TextAlign=ContentAlignment.MiddleLeft,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),AutoEllipsis=true,UseMnemonic=false};
  l.SetBounds(x,y,w,h);Controls.Add(l);return l;
 }
 Button ButtonAt(string text,int x,int y,int w,Action action,bool primary=false){
  var b=new Button{Text=text,FlatStyle=FlatStyle.Flat,ForeColor=primary?bg:ink,BackColor=primary?mint:surface,Cursor=Cursors.Hand};
  b.FlatAppearance.BorderSize=0;b.SetBounds(x,y,w,38);b.Click+=(s,e)=>action();Controls.Add(b);return b;
 }
 Label VersionAt(string title,int x){
  TextAt(title,x,126,140,24,muted,9);
  return TextAt("…",x,150,140,36,ink,15,true);
 }
 void Log(string msg){
  if(InvokeRequired){BeginInvoke(new Action<string>(Log),msg);return;}
  output.AppendText(msg+Environment.NewLine);
  if(!msg.StartsWith("+")&&!msg.StartsWith("−"))status.Text=msg;
 }
 bool Ask(string text)=>(bool)Invoke(new Func<bool>(()=>MessageBox.Show(this,text,"TFG-Modern-Pivandark-Edition",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes));
 static bool Valid(string dir){
  try{return !string.IsNullOrEmpty(dir)&&Directory.Exists(Combine(dir,"mods"))&&Directory.GetFiles(Combine(dir,"mods"),"TerraFirmaGreg-Core*.jar").Any();}
  catch{return false;}
 }
 static bool CF(string dir)=>File.Exists(Combine(dir,"minecraftinstance.json"));
 string Detect(){
  try{
   var old=Sync.Read<Prefs>(settings);
   var p=old.path??(old.launcher==1?old.tl:old.cf);
   if(Valid(p))return p;
  }catch{}
  var instances=Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),@"curseforge\minecraft\Instances");
  foreach(var folder in new[]{"TFG-Modern-Pivandark-Edition","TFGMPE","TerraFirmaGreg - Aeronautics"}){
   var candidate=Combine(instances,folder);
   if(Valid(candidate))return candidate;
  }
  foreach(var root in new[]{Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),@".minecraft\versions"),@"D:\.minecraft\versions"}){
   try{
    if(!Directory.Exists(root))continue;
    var paths=Directory.GetDirectories(root).Where(Valid).Take(2).ToArray();
    if(paths.Length==1)return paths[0];
   }catch{}
  }
  return null;
 }
 void Choose(){
  using(var d=new FolderBrowserDialog{SelectedPath=path??"",ShowNewFolderButton=false,Description="Выбери папку игровой сборки, в которой лежит mods"}){
   if(d.ShowDialog()!=DialogResult.OK)return;
   if(!Valid(d.SelectedPath)){MessageBox.Show("В папке нужен установленный профиль TFG с папкой mods.");return;}
   path=d.SelectedPath;
   try{Directory.CreateDirectory(GetDirectoryName(settings));Sync.Write(settings,new Prefs{path=path});}catch(Exception e){Log(e.Message);}
   ShowVersions();
  }
 }
 void LockUI(bool value){
  busy=value;program.Enabled=choose.Enabled=refresh.Enabled=!busy;
  apply.Enabled=!busy&&path!=null;
  undo.Enabled=apply.Enabled&&(File.Exists(Combine(Sync.Store(path),"last"))||File.Exists(Combine(Sync.Store(path),"pending")));
  upgrade.Enabled=!busy&&catalog!=null&&catalog.Newer(version);
 }
 void ShowVersions(){
  version=Official.Installed(path);
  profile.Text=path==null?"Выбери игровую папку":(CF(path)?"CurseForge":"TLauncher")+"   /   "+(GetFileName(path)=="TerraFirmaGreg - Aeronautics"?"TFGMPE":GetFileName(path));
  tip.SetToolTip(profile,path??"Папка с mods");
  current.Text=version??"—";cf.Text=catalog?.cf??"—";tl.Text=catalog?.tl??"—";common.Text=catalog?.common??"—";
  upgrade.Checked=false;
  bool newer=catalog!=null&&catalog.Newer(version);
  upgradeLabel.Text=newer?"Обновить официальную сборку до "+catalog.common:"Обновить официальную сборку";
  upgradeLabel.ForeColor=newer?ink:muted;
  status.Text=path==null?"Выбери папку установленной игры.":version==null?"Версия профиля неизвестна. Доступны только дополнения.":
   catalog?.common==null?"Общая версия не подтверждена. Доступны только дополнения.":
   newer?"Доступна новая версия. Без галочки обновятся только дополнения.":
   version==catalog.common?"Установлена последняя общая версия.":"Твоя версия новее общей. Понижать её не будем.";
  LockUI(busy);
 }
 async void RefreshProgram(){
  if(busy)return;
  LockUI(true);bool restart=false;
  try{
   Log("Проверяю обновлятор…");
   restart=await Task.Run(()=>UpdateService.Refresh(Log,manual:true));
  }catch(Exception e){Log("Программа не заменена • "+e.GetBaseException().Message);}
  finally{LockUI(false);if(restart)Close();}
 }
 async void Scan(bool startup){
  if(busy)return;
  LockUI(true);bool restart=false;
  try{
   if(startup){
    Log("Проверяю обновлятор…");
    try{
     if(await Task.Run(()=>ModStore.Import(Application.ExecutablePath)))Log("Встроенные моды проверены.");
    }catch(Exception error){Log("Кеш модов • "+error.GetBaseException().Message);}
    try{restart=await Task.Run(()=>UpdateService.Refresh(Log));}
    catch(Exception e){Log("Автообновление • "+e.GetBaseException().Message);}
    if(restart)return;
   }
   Log("Проверяю CurseForge и TLauncher…");
   catalog=await Task.Run(()=>Official.Scan());
   Log(catalog.details);ShowVersions();
  }catch(Exception e){Log(e.GetBaseException().Message);}
  finally{LockUI(false);if(restart)Close();}
 }
 async void Run(bool rollback){
  if(busy||path==null)return;
  if(rollback&&MessageBox.Show(this,"Вернуть последнее обновление в "+path+"?","Откат",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
  bool full=!rollback&&upgrade.Checked&&upgrade.Enabled;
  if(full&&MessageBox.Show(this,"Обновить TFG с "+version+" до "+catalog.common+"? Закрой игру и сохрани копию миров перед обновлением.","Обновление TFG",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
  LockUI(true);
  try{
   var sync=new Sync{target=path,source=full?"@"+catalog.common:"",repo=UpdateService.Repo,loader=CF(path)?"CurseForge":"TLauncher",log=Log,confirm=Ask};
   await Task.Run(()=>sync.Start(true,rollback));
   var result=status.Text;ShowVersions();
   status.Text=result.StartsWith("Готово")?"Готово. Можно запускать игру.":result;
  }catch(Exception e){Log("Остановлено • "+e.GetBaseException().Message);tip.SetToolTip(status,status.Text);}
  finally{LockUI(false);}
 }
 public Window(){
  Text="TFG-Modern-Pivandark-Edition  /  v"+UpdateService.Build;Font=new Font("Segoe UI",10);ClientSize=new Size(604,368);
  FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;BackColor=bg;ForeColor=ink;
  TextAt("TFGMPE  /  Pivandark Edition",22,13,348,42,mint,15,true);
  program=ButtonAt("Обновить программу",374,15,206,RefreshProgram);
  profile=TextAt("",24,67,410,38,ink,11,true);
  choose=ButtonAt("Выбрать папку",436,67,144,Choose);
  current=VersionAt("Установлено",24);cf=VersionAt("CurseForge",165);tl=VersionAt("TLauncher",306);common=VersionAt("Общая версия",447);common.ForeColor=mint;
  upgrade.SetBounds(24,199,21,30);Controls.Add(upgrade);
  upgradeLabel=TextAt("",46,199,533,30,muted);
  upgradeLabel.Click+=(s,e)=>{if(upgrade.Enabled)upgrade.Checked=!upgrade.Checked;};
  upgrade.CheckedChanged+=(s,e)=>apply.Text=upgrade.Checked?"Обновить всё":"Обновить дополнения";
  status=TextAt("",24,231,558,48,muted);
  apply=ButtonAt("Обновить дополнения",24,299,213,()=>Run(false),true);
  refresh=ButtonAt("Проверить",247,299,117,()=>Scan(false));
  details=ButtonAt("Подробности",374,299,206,()=>{
   bool open=ClientSize.Height<450;ClientSize=new Size(604,open?578:347);details.Text=open?"Скрыть":"Подробности и откат";
  });
  details.Text="Подробности и откат";
  undo=ButtonAt("Откат",24,350,95,()=>Run(true));
  ButtonAt("Копировать журнал",130,350,201,()=>{if(output.TextLength>0)Clipboard.SetText(output.Text);});
  output.Multiline=true;output.ReadOnly=true;output.ScrollBars=ScrollBars.Vertical;output.Font=new Font("Consolas",9);output.BackColor=surface;output.ForeColor=ink;output.BorderStyle=BorderStyle.None;output.SetBounds(24,401,556,154);Controls.Add(output);
  ClientSize=new Size(604,347);
  path=Detect();ShowVersions();
  Shown+=(s,e)=>Scan(true);
  FormClosing+=(s,e)=>{if(busy)e.Cancel=true;};
 }
 [STAThread] static int Main(string[] args){
 // Deep pack paths gain another directory level in rollback backups.
 AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling",false);
 AppContext.SetSwitch("Switch.System.IO.BlockLongPaths",false);
 bool testing=args.Length==1&&args[0]=="--test";
 string mutexName=testing ? "Local\\TFGAeroUpdaterTests" : "Local\\TFGAeroUpdater";
 using(var m=new Mutex(true,mutexName,out var first)){
 if(!first){
  if(args.Length!=1||(args[0]!="--restart"&&args[0]!="--renamed"))return 1;
  try{if(!m.WaitOne(15000))return 1;}catch(AbandonedMutexException){}
 }
 if(testing)return Tests.Run();
 if(args.Length==1&&args[0]=="--restart")try{UpdateService.ArchivePrevious();}catch(IOException){}catch(UnauthorizedAccessException){}
 if(UpdateService.MigrateName(Application.ExecutablePath,path=>{
  using(var child=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path,"--renamed"){UseShellExecute=false})){}
 })){m.ReleaseMutex();return 0;}
 Application.EnableVisualStyles();Application.Run(new Window());m.ReleaseMutex();return 0;
 }}
}
