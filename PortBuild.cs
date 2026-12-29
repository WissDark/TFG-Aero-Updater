using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.IO.Compression;
using System.Collections.Generic;
using static System.IO.Path;
using static Sync;

sealed class PortBuild : IDisposable {
    readonly string temp=Combine(GetTempPath(),"TFG-"+Guid.NewGuid().ToString("N").Substring(0,12));
    readonly string downloads=Combine(GetDirectoryName(ModStore.Cache),"port-downloads");
    readonly Action<string> log;
    readonly string target;
    readonly Entry[] entries;
    string java,launcher;
    static readonly Encoding Utf8=new UTF8Encoding(false,true);

    public PortBuild(string profile,Entry[] rules,Action<string> report){
        target=profile;
        entries=rules;
        log=report;
        Directory.CreateDirectory(temp);
        Directory.CreateDirectory(downloads);
    }

    string Fetch(string name,string url,string expected){
        string path=Combine(downloads,name);
        if(File.Exists(path)&&Hash(path)==expected)return path;
        log("Загрузка • "+name);
        string part=path+".part";
        for(int attempt=1;;attempt++){
            try{
                Download(url,part);
                Check(Hash(part)==expected,"SHA-256 не совпадает • "+name);
                if(File.Exists(path))File.Replace(part,path,null);
                else File.Move(part,path);
                return path;
            }catch(System.Net.WebException) when(attempt<3){
                System.Threading.Thread.Sleep(1500*attempt);
            }finally{if(File.Exists(part))File.Delete(part);}
        }
    }

    void Tools(){
        if(java!=null)return;
        var installed=Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Eclipse Adoptium","jdk-17.0.21.9-hotspot");
        if(!File.Exists(Combine(installed,"bin","javac.exe"))){
            var archive=Fetch("jdk17.zip",
                "https://github.com/adoptium/temurin17-binaries/releases/download/jdk-17.0.21%2B9/OpenJDK17U-jdk_x64_windows_hotspot_17.0.21_9.zip",
                "98518ECF554465057EE5509462631DEEEE374BC368C12A411D225CD29381F84B");
            ZipFile.ExtractToDirectory(archive,Combine(temp,"jdk"));
            installed=Directory.GetDirectories(Combine(temp,"jdk")).Single();
        }
        var gradle=Fetch("gradle-8.14.3.zip","https://services.gradle.org/distributions/gradle-8.14.3-bin.zip",
            "BD71102213493060956EC229D946BEEE57158DBD89D0E62B91BCA0FA2C5F3531");
        ZipFile.ExtractToDirectory(gradle,temp);
        launcher=Combine(temp,"gradle-8.14.3","lib","gradle-launcher-8.14.3.jar");
        using(var input=typeof(PortBuild).Assembly.GetManifestResourceStream("PackPort.java"))
        using(var output=File.Create(Combine(temp,"PackPort.java")))input.CopyTo(output);
        java=Combine(installed,"bin","java.exe");
    }

    sealed class Recipe {
        public string[] windows {get;set;}
        public Dictionary<string,object[][]> edits {get;set;}
    }

    static string Edit(string text,object[][] edits){
        var lines=text.Split('\n').ToList();
        foreach(var edit in edits.Reverse()){
            int start=(int)edit[0];
            lines.RemoveRange(start,(int)edit[1]-start);
            lines.InsertRange(start,((System.Collections.IEnumerable)edit[2]).Cast<string>());
        }
        return string.Join("\n",lines);
    }

    string Sources(string project){
        var zip=project=="sable"
            ?Fetch("sable.zip","https://codeload.github.com/NotAsher999/sable-1.20.1/zip/e4d2ab3724a9f5820e758646447d3a571761db11",
                "AE3841E65B08C64D403666E59D2D776388792DD34061AA13D701719180169113")
            :Fetch("simulated.zip","https://codeload.github.com/NotAsher999/Simulated-Project-1.20.1/zip/50c1a6ae9508b66142ac026cbf671de170dbfde1",
                "4BF3800D7C7A0333775CB180B7BD11F3C119426A133B1917D0DDCD0FCB8E2B7B");
        var root=Combine(temp,project);
        using(var data=typeof(PortBuild).Assembly.GetManifestResourceStream("ports.zip"))
        using(var recipe=new ZipArchive(data,ZipArchiveMode.Read))
        using(var reader=new StreamReader(recipe.GetEntry(project+".json").Open(),Utf8))
        using(var src=ZipFile.OpenRead(zip)){
            var changes=json.Deserialize<Recipe>(reader.ReadToEnd());
            var windows=new HashSet<string>(changes.windows);
            recipe.GetEntry(project+".layout").ExtractToFile(root+".layout");
            foreach(var item in src.Entries){
                if(item.Name.Length==0)continue;
                string name=item.FullName.Substring(item.FullName.IndexOf('/')+1);
                string output=GetFullPath(Combine(root,name));
                Check(output.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase),"Недопустимый путь исходников");
                Directory.CreateDirectory(GetDirectoryName(output));
                if(!windows.Contains(name)&&!changes.edits.ContainsKey(name)){
                    item.ExtractToFile(output);
                    continue;
                }
                using(var buffer=new MemoryStream()){
                    using(var input=item.Open())input.CopyTo(buffer);
                    var text=Utf8.GetString(buffer.ToArray());
                    if(changes.edits.TryGetValue(name,out var edits)){
                        text=Edit(text,edits);
                        changes.edits.Remove(name);
                    }
                    if(windows.Contains(name))text=text.Replace("\n","\r\n");
                    File.WriteAllText(output,text,Utf8);
                }
            }
            foreach(var added in changes.edits){
                string output=Safe(root,added.Key);
                Directory.CreateDirectory(GetDirectoryName(output));
                var text=Edit("",added.Value);
                if(windows.Contains(added.Key))text=text.Replace("\n","\r\n");
                File.WriteAllText(output,text,Utf8);
            }
        }
        return root;
    }

    static string Quote(string value)=>"\""+value+"\"";

    int Run(string args,string label){
        var info=new ProcessStartInfo(java,args){
            WorkingDirectory=temp,UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardError=true,RedirectStandardOutput=true
        };
        info.EnvironmentVariables["JAVA_HOME"]=GetDirectoryName(GetDirectoryName(java));
        using(var writer=new StreamWriter(Combine(downloads,"build.log"),true,Utf8))
        using(var process=new Process{StartInfo=info}){
            DataReceivedEventHandler record=(sender,e)=>{
                if(e.Data==null)return;
                lock(writer)writer.WriteLine(e.Data);
                if(e.Data.StartsWith("> Task :"))log(label+" • "+e.Data.Substring(7));
            };
            process.OutputDataReceived+=record;
            process.ErrorDataReceived+=record;
            var elapsed=Stopwatch.StartNew();
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            while(!process.WaitForExit(30000)){
                log("Сборка "+label+" продолжается • "+elapsed.Elapsed.ToString(@"hh\:mm\:ss"));
            }
            // Flush asynchronous stdout and stderr before closing the log.
            process.WaitForExit();
            return process.ExitCode;
        }
    }

    string Compile(Entry entry,bool sable,string dependency){
        Tools();
        string label=sable?"Sable":"Aeronautics";
        log("Подготовка исходников • "+label);
        var root=Sources(sable?"sable":"simulated");
        var args="-cp "+Quote(launcher)+" org.gradle.launcher.GradleMain -p "+Quote(root)
            +" --no-daemon --max-workers=3 --console=plain "
            +Quote((sable?"-PmtsJar=":"-Psable_jar=")+dependency)
            +(sable?" :forge:build":" :aeronautics-bundled:build")+" -x test";
        log("Сборка "+label+" • первая загрузка зависимостей может занять несколько минут");
        var trace=Combine(downloads,"build.log");
        if(Run(args+" --offline",label)!=0){
            log("Загружаю зависимости Gradle • "+label);
            Check(Run(args,label)==0,"Ошибка сборки "+label+" • "+trace);
        }
        var jar=Combine(root,sable?"forge":"aeronautics-bundled","build","libs",GetFileName(entry.path));
        var result=root+".jar";
        Check(Run("-Xmx768m -Dfile.encoding=UTF-8 PackPort.java "+Quote(jar)+" "+Quote(root+".layout")+" "+Quote(result),label)==0,
              "Ошибка упаковки "+label+" • "+trace);
        using(var input=File.OpenRead(result))return ModStore.Save(entry,input);
    }

    public string Resolve(Entry entry){
        var cached=ModStore.Lookup(entry);
        if(cached!=null)return cached;
        Check(ModStore.Entries().Any(x=>x.id==entry.id&&x.sha256==entry.sha256),"Обнови программу для сборки "+entry.id);
        if(entry.id=="veil"){
            var path=Fetch("Veil-1.0.0.296.jar",
                "https://maven.blamejared.com/foundry/veil/Veil-forge-1.20.1/1.0.0.296/Veil-forge-1.20.1-1.0.0.296-slim.jar",entry.sha256);
            using(var input=File.OpenRead(path))return ModStore.Save(entry,input);
        }
        if(entry.id=="sable"){
            var iv=Safe(target,"mods/Immersive-Vehicles-1.20.1-25.0.0.jar");
            Check(File.Exists(iv)&&Hash(iv)=="8205BE492CB27899A72F802F8F402A0296F5C876E6B9B3A3EA350E1C413A9684",
                  "Для сборки Sable требуется Immersive Vehicles 25.0.0 из TFG 0.13.21");
            return Compile(entry,true,iv);
        }
        Check(entry.id=="aeronautics_bundled","Неизвестный порт");
        var sable=entries.Single(x=>x.id=="sable");
        var installed=Safe(target,sable.path);
        string dependency=File.Exists(installed)&&Hash(installed)==sable.sha256?installed:Resolve(sable);
        return Compile(entry,false,dependency);
    }

    public void Dispose(){
        try{Directory.Delete(temp,true);}catch(IOException){}catch(UnauthorizedAccessException){}
    }
}
