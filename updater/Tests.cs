using System;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

class Tests {
    static void Check(bool good,string message) {
        if(!good) throw new Exception(message);
        Console.WriteLine("PASS "+message);
    }
    static void Main(string[] args) {
        string scratch=Path.GetFullPath("test-"+Guid.NewGuid().ToString("N"));
        string instance=Path.Combine(scratch,"instances","Copy");
        string game=Path.Combine(instance,"minecraft");
        var json=new JavaScriptSerializer();
        var sync=new Sync {Local=args[0],Confirm=s=>true, Extras=files=>new string[0]};
        try {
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
