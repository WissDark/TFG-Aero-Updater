using System;
using System.IO;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Drawing;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using static System.IO.Path;
public class Prefs {public string cf,tl,repo,src;public int launcher,mode;}
class Window:Form {
 TextBox target=new TextBox(),src=new TextBox(),repo=new TextBox(),output=new TextBox();
 ComboBox launcher=new ComboBox(),mode=new ComboBox();
 Panel top=new Panel(),buttons=new Panel();
 bool busy=false;
 string settings=Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TFG-Aero","settings.json");
 Prefs prefs=new Prefs();int previous=-1;
 Color dark=Color.FromArgb(21,31,43),ink=Color.FromArgb(220,232,241),accent=Color.FromArgb(98,221,189);
 void Add(Control c,int x,int y,int w,int h,Control parent){
 c.SetBounds(x,y,w,h);parent.Controls.Add(c);
 }
 void Caption(string label,int x,int y,int w){Add(new Label{Text=label,ForeColor=ink},x,y,w,23,top);}
 Button Btn(string label,int x,int y,int w,Control parent,Action click,bool primary=false){
 var c=new Button{Text=label,FlatStyle=FlatStyle.Flat,ForeColor=primary?dark:ink,BackColor=primary?accent:Color.FromArgb(46,65,84),Cursor=Cursors.Hand};
 c.FlatAppearance.BorderSize=0;c.Click+=(s,e)=>click();Add(c,x,y,w,34,parent);return c;
 }
 void Choose(TextBox box){using(var d=new FolderBrowserDialog{SelectedPath=box.Text,ShowNewFolderButton=false})if(d.ShowDialog()==DialogResult.OK)box.Text=d.SelectedPath;}
 void Log(string msg){if(InvokeRequired){BeginInvoke(new Action<string>(Log),msg);return;}output.AppendText(msg+Environment.NewLine);}
 bool Ask(string text)=> (bool)Invoke(new Func<bool>(()=>MessageBox.Show(this,text,"TFG Aero",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes));
 void Remember(){if(previous==0)prefs.cf=target.Text;if(previous==1)prefs.tl=target.Text;}
 async void Run(bool apply,bool undo){
 if(busy)return;
 if(undo&&MessageBox.Show(this,"Вернуть файлы последнего обновления в "+target.Text+"?","Откат",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
 busy=true;top.Enabled=buttons.Enabled=false;output.Clear();
 try{
 Remember();prefs.launcher=launcher.SelectedIndex;prefs.repo=repo.Text.Trim();prefs.src=src.Text.Trim();prefs.mode=mode.SelectedIndex;
 Directory.CreateDirectory(GetDirectoryName(settings));Sync.Write(settings,prefs);
 if(prefs.mode==1&&!undo)Sync.Check(prefs.src.Length>0,"Выбери папку официальной TFG.");
 var sync=new Sync{target=target.Text.Trim(),source=prefs.mode==0?"":prefs.mode==1?prefs.src:"@latest",repo=prefs.repo,loader=launcher.Text,log=Log,confirm=Ask};
 await Task.Run(()=>sync.Start(apply,undo));
 }catch(Exception e){Log("Остановлено • "+e.GetBaseException().Message);}
 finally{busy=false;top.Enabled=buttons.Enabled=true;}
 }
 public Window(){
 Text="TFG Aero v"+UpdateService.Build+"  /  Обновление профиля";Font=new Font("Segoe UI",10);ClientSize=new Size(780,584);FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;BackColor=dark;ForeColor=ink;
 Add(top,0,0,780,304,this);Add(buttons,0,304,780,56,this);
 Add(new Label{Text="TFG  /  Aeronautics",Font=new Font("Segoe UI",19,FontStyle.Bold),ForeColor=accent},23,15,440,48,top);
 Caption("Minecraft 1.20.1   •   Forge 47",535,30,225);
 Caption("Лаунчер",26,70,160);Caption("Игровой профиль",210,70,430);
 launcher.DropDownStyle=mode.DropDownStyle=ComboBoxStyle.DropDownList;launcher.Items.AddRange(new[]{"CurseForge","TLauncher"});
 Add(launcher,26,94,164,30,top);Add(target,210,94,488,30,top);Btn("…",706,90,48,top,()=>Choose(target));
 Caption("Источник официальной сборки",26,134,350);Caption("Папка чистой TFG с manifest.json",335,134,390);
 mode.Items.AddRange(new[]{"Только дополнения","Локальный профиль TFG","Последний релиз • API CurseForge"});
 Add(mode,26,158,295,30,top);Add(src,335,158,363,30,top);var select=Btn("…",706,154,48,top,()=>Choose(src));
 Caption("GitHub  •  владелец/репозиторий  (пусто — локальные правила)",26,199,725);Add(repo,26,224,728,30,top);
 Caption("Перед обновлением закрой игру. Сохранения и options.txt остаются в игровом профиле.",26,267,735);
 Btn("Проверить",26,5,148,buttons,()=>Run(false,false));Btn("Обновить",185,5,175,buttons,()=>Run(true,false),true);Btn("Откат",371,5,110,buttons,()=>Run(false,true));
 Btn("Открыть папку",492,5,160,buttons,()=>{if(Directory.Exists(target.Text))Process.Start("explorer.exe","\""+GetFullPath(target.Text)+"\"");});
 Btn("Копия",663,5,91,buttons,()=>{if(output.TextLength>0)Clipboard.SetText(output.Text);});
 output.Multiline=true;output.ReadOnly=true;output.ScrollBars=ScrollBars.Vertical;output.Font=new Font("Consolas",10);output.BackColor=Color.FromArgb(13,21,30);output.ForeColor=ink;output.BorderStyle=BorderStyle.None;Add(output,26,364,728,196,this);
 var cf=Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),@"curseforge\minecraft\Instances");
 var normal=Combine(cf,"TerraFirmaGreg-Modern");
 prefs.cf=Combine(cf,"TerraFirmaGreg - Aeronautics");prefs.src=normal;prefs.mode=Directory.Exists(normal)?1:0;
 foreach(var root in new[]{Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),@".minecraft\versions"),@"D:\.minecraft\versions"})if(Directory.Exists(root))prefs.tl=Directory.GetDirectories(root,"TerraFirmaGreg*").OrderByDescending(Directory.GetLastWriteTime).FirstOrDefault()??prefs.tl;
 try{if(File.Exists(settings))prefs=Sync.Read<Prefs>(settings);}catch{}
 launcher.SelectedIndexChanged+=(s,e)=>{Remember();previous=launcher.SelectedIndex;target.Text=previous==0?prefs.cf:prefs.tl;};
 mode.SelectedIndexChanged+=(s,e)=>src.Enabled=select.Enabled=mode.SelectedIndex==1;
 launcher.SelectedIndex=prefs.launcher;mode.SelectedIndex=prefs.mode;src.Text=prefs.src;repo.Text=prefs.repo;
 if(prefs.repo==null&&File.Exists(Combine(Sync.home,"repository.txt")))repo.Text=File.ReadAllText(Combine(Sync.home,"repository.txt")).Trim();
 Shown+=async (sender,args)=>{
  if(repo.Text.Trim()!=UpdateService.Repo)return;
  busy=true;top.Enabled=buttons.Enabled=false;
  Log("Проверяю версию обновлятора…");
  bool restart=false;
  try{restart=await Task.Run(()=>UpdateService.Refresh(Log));}
  catch(Exception e){Log("Автообновление пропущено • "+e.GetBaseException().Message);}
  finally{busy=false;top.Enabled=buttons.Enabled=true;}
  if(restart)Close();
 };
 Log("Выбери профиль и нажми «Проверить». Кнопка «Копия» копирует журнал.");
 FormClosing+=(s,e)=>{if(busy)e.Cancel=true;};
 }
 [STAThread] static int Main(string[] args){
 using(var m=new Mutex(true,"Local\\TFGAeroUpdater",out var first)){
 if(!first){
  if(args.Length!=1||args[0]!="--restart")return 1;
  try{if(!m.WaitOne(15000))return 1;}catch(AbandonedMutexException){}
 }
 if(args.Length==1&&args[0]=="--test")return Tests.Run();
 Application.EnableVisualStyles();Application.Run(new Window());m.ReleaseMutex();return 0;
 }}
}

