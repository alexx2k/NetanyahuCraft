using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Reflection;
using System.Web.Script.Serialization;

class Tests {
    static void TestSelfUpdate(string scratch) {
        string exe=Path.Combine(scratch,"Updater copy (1).exe");
        File.Copy(Assembly.GetExecutingAssembly().Location,exe);
        File.AppendAllText(exe,"old");
        string original=Sync.Digest(exe);
        string source=Path.GetFullPath("bin/NetanyahuCraft.exe");
        var info=new JavaScriptSerializer().Deserialize<SelfUpdate.Metadata>(File.ReadAllText("bin/updater.json"));
        var old=new Version(1,0,0,0);
        Action<string> copy=dest=>File.Copy(source,dest);
        Action<string,string> fail=(path,id)=>{throw new IOException("restart failed");};
        Check(!SelfUpdate.Install(info,SelfUpdate.Current,exe,copy,fail) &&
              !SelfUpdate.Install(info,new Version(99,0),exe,copy,fail),"Skip current and older updater versions");
        bool rejected=false;
        try { SelfUpdate.Install(info,old,exe,f=>File.WriteAllText(f,"bad"),fail); }
        catch(InvalidDataException) { rejected=true; }
        Check(rejected && Sync.Digest(exe)==original,"Reject corrupt updater");
        bool restored=false;
        try { SelfUpdate.Install(info,old,exe,copy,fail); }
        catch(IOException e) { restored=e.Message=="restart failed"; }
        Check(restored && Sync.Digest(exe)==original,"Restore previous EXE on restart failure");
        using(var child=Process.Start(new ProcessStartInfo(exe,"swap") {UseShellExecute=false})) {
            Check(child.WaitForExit(15000) && child.ExitCode==0,"Replace a running EXE");
        }
        string marker=exe+".done";
        for(int i=0;i<150 && !File.Exists(marker);i++) System.Threading.Thread.Sleep(100);
        Check(File.Exists(marker) && Sync.Digest(exe)==Sync.Digest(Assembly.GetExecutingAssembly().Location) &&
            !Directory.GetFiles(scratch,"*.old").Any(),"Restart new executable and remove previous copy");
    }
    static void Check(bool good,string message) {
        if(!good) throw new Exception(message);
        Console.WriteLine("PASS "+message);
    }
    static void Main(string[] args) {
        if(args.Length==1 && args[0]=="swap") {
            string source=Path.GetFullPath("bin/Tests.exe");
            var info=new SelfUpdate.Metadata {Version=SelfUpdate.Current.ToString(),Sha256=Sync.Digest(source)};
            SelfUpdate.Install(info,new Version(1,0),Assembly.GetExecutingAssembly().Location,
                f=>File.Copy(source,f),(path,id)=>Process.Start(new ProcessStartInfo(path,"restarted "+id){UseShellExecute=false}));
            return;
        }
        if(args.Length==2 && args[0]=="restarted") {
            string exe=Assembly.GetExecutingAssembly().Location;
            SelfUpdate.Cleanup(exe,args[1]);
            File.WriteAllText(exe+".done","ok");
            return;
        }
        string scratch=Path.GetFullPath("test-"+Guid.NewGuid().ToString("N"));
        string instance=Path.Combine(scratch,"instances","Copy");
        string game=Path.Combine(instance,"minecraft");
        var json=new JavaScriptSerializer();
        var sync=new Sync {Local=args[0],Confirm=s=>true, Extras=files=>new string[0]};
        try {
            Directory.CreateDirectory(scratch);
            TestSelfUpdate(scratch);
            var pack=json.Deserialize<Pack>(File.ReadAllText(Path.Combine(args[0],"pack.json")));
            sync.Run(instance);
            Check(pack.Files.All(e=>File.Exists(Path.Combine(game,e.Path))),"Fresh install, "+pack.Files.Length+" files");
            Check(sync.Run(instance).StartsWith("Already"),"Repeat scan");
            if (args.Length>1) {
                var prior=Path.Combine(scratch,"instances","Previous");
                sync.Local=args[1];
                sync.Run(prior);
                string client=Path.Combine(prior,"minecraft","config","forge-client.toml");
                File.WriteAllText(client,"personal");
                sync.Local=args[0];
                sync.Run(prior);
                Check(pack.Files.All(e=>File.Exists(Path.Combine(prior,"minecraft",e.Path))) &&
                    File.ReadAllText(client)=="personal","Upgrade previous pack and keep client preferences");
            }
            File.Delete(Path.Combine(instance,".netanyahucraft.json"));
            string options=Path.Combine(game,"options.txt"), extra=Path.Combine(game,"mods","personal.jar");
            File.WriteAllText(options,"mine");
            File.WriteAllText(extra,"mine");
            sync.Confirm=s=>s.Contains("0 files to install");
            Check(sync.Run(instance).StartsWith("Ready") && File.Exists(extra),"Adopt existing instance with zero downloads");
            sync.Confirm=s=>true;
            var entry=pack.Files.First(e=>e.Path.StartsWith("mods/"));
            string path=Path.Combine(game,entry.Path);
            File.WriteAllText(path,"changed");
            string data=Path.Combine(scratch,"payload");
            Directory.CreateDirectory(data);
            sync.Local=data;
            string manifest=Path.Combine(data,"pack.json");
            File.WriteAllText(manifest,json.Serialize(pack));
            if (pack.SettingsHash!=null) {
                string setting=Path.Combine(game,pack.Files.First(e=>e.Path.StartsWith("config/ftbquests/")).Path);
                File.Delete(setting);
                File.WriteAllText(Path.Combine(data,"settings.zip"),"corrupt");
                bool invalid=false;
                try { sync.Run(instance); } catch(IOException e) { invalid=e.Message.Contains("settings.zip"); }
                Check(invalid && !File.Exists(setting),"Reject corrupt settings bundle");
                File.Copy(Path.Combine(args[0],"settings.zip"),Path.Combine(data,"settings.zip"),true);
            }
            File.WriteAllText(Path.Combine(data,entry.Hash+".bin"),"corrupt");
            bool rejected=false;
            try { sync.Run(instance); } catch(IOException e) { rejected=e.Message.Contains("verification"); }
            Check(rejected && File.ReadAllText(path)=="changed","Reject corrupt download before applying");
            sync.Local=args[0];
            sync.Run(instance);
            Check(Directory.GetFiles(Path.Combine(instance,"NetanyahuCraft-backups"),"*",SearchOption.AllDirectories).Any(f=>File.ReadAllText(f)=="changed"),"Backup on repair");
            sync.Local=data;
            pack.Files=pack.Files.Where(e=>e!=entry).ToArray();
            File.WriteAllText(manifest,json.Serialize(pack));
            sync.Run(instance);
            Check(!File.Exists(path) && File.Exists(extra) && File.ReadAllText(options)=="mine","Remove obsolete managed mod, preserve extras and settings");
            pack.Files[0].Path="mods/../../escape.jar";
            File.WriteAllText(manifest,json.Serialize(pack));
            rejected=false;
            try { sync.Run(instance); } catch(IOException) { rejected=true; }
            Check(rejected,"Reject path traversal");
        } finally {
            if (Directory.Exists(scratch) && Path.GetDirectoryName(scratch)==Environment.CurrentDirectory) Directory.Delete(scratch,true);
        }
    }
}
