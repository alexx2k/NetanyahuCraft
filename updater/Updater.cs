using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyVersion("1.1.1.0")]

// Minecraft Java 1.20.1 stores servers as a list of compounds in uncompressed NBT.
// Keep existing entries byte-for-byte, including icons and mod-specific tags.
internal sealed class ServerList {
    internal const string Address="play.alexbalsillie.com";
    readonly byte[] bytes;
    int pos;
    ServerList(byte[] data) { bytes=data; }
    int Take(int n) {
        if(n<0 || n>bytes.Length-pos) throw new InvalidDataException("Invalid servers.dat");
        pos+=n;
        return pos-n;
    }
    int Next() { return bytes[Take(1)]; }
    int Count() {
        int n=(Next()<<24)|(Next()<<16)|(Next()<<8)|Next();
        if(n<0 || n>bytes.Length-pos) throw new InvalidDataException();
        return n;
    }
    string Text() {
        int size=(Next()<<8)|Next();
        return Encoding.UTF8.GetString(bytes,Take(size),size);
    }
    void Skip(int tag,int depth) {
        if(depth>64) throw new InvalidDataException();
        switch(tag) {
            case 1: Take(1); break;
            case 2: Take(2); break;
            case 3: case 5: Take(4); break;
            case 4: case 6: Take(8); break;
            case 7: case 11: case 12:
                int width=tag==7?1:tag==11?4:8;
                int length=Count();
                if(length>(bytes.Length-pos)/width) throw new InvalidDataException();
                Take(length*width); break;
            case 8: Text(); break;
            case 9:
                int type=Next(), count=Count();
                for(int i=0;i<count;i++) Skip(type,depth+1);
                break;
            case 10:
                int child;
                while((child=Next())!=0) { Text(); Skip(child,depth+1); }
                break;
            default: throw new InvalidDataException();
        }
    }
    static void WriteText(BinaryWriter w,string s) {
        byte[] data=Encoding.UTF8.GetBytes(s);
        w.Write((byte)(data.Length>>8)); w.Write((byte)data.Length); w.Write(data);
    }
    internal static byte[] Add(byte[] data) {
        return new ServerList(data??new byte[]{10,0,0,0}).Merge();
    }
    byte[] Merge() {
        if(Next()!=10) throw new InvalidDataException();
        Text();
        int tag, start=-1, end=-1, count=0, hidden=-1;
        bool visible=false;
        while((tag=Next())!=0) {
            if(Text()!="servers") { Skip(tag,0); continue; }
            if(tag!=9 || start>=0) throw new InvalidDataException();
            start=pos;
            int element=Next();
            count=Count();
            if(element!=10 && !(element==0 && count==0)) throw new InvalidDataException();
            for(int i=0;i<count;i++) {
                string ip="";
                int flag=-1, field;
                while((field=Next())!=0) {
                    string name=Text();
                    if(field==8 && name=="ip") ip=Text().Trim();
                    else if(field==1 && name=="hidden") flag=Take(1);
                    else Skip(field,0);
                }
                if(String.Equals(ip,Address,StringComparison.OrdinalIgnoreCase) ||
                   String.Equals(ip,Address+":25565",StringComparison.OrdinalIgnoreCase)) {
                    if(flag<0 || bytes[flag]==0) visible=true;
                    else hidden=flag;
                }
            }
            end=pos;
        }
        if(pos!=bytes.Length) throw new InvalidDataException();
        if(visible) return null;
        if(hidden>=0) {
            var copy=(byte[])bytes.Clone();
            copy[hidden]=0;
            return copy;
        }
        using(var stream=new MemoryStream())
        using(var w=new BinaryWriter(stream)) {
            if(start<0) {
                w.Write(bytes,0,pos-1);
                w.Write((byte)9); WriteText(w,"servers");
                end=pos-1;
            } else w.Write(bytes,0,start);
            w.Write((byte)10);
            w.Write(IPAddress.HostToNetworkOrder(count+1));
            if(start>=0) w.Write(bytes,start+5,end-start-5);
            w.Write((byte)8); WriteText(w,"name"); WriteText(w,"NetanyahuCraft");
            w.Write((byte)8); WriteText(w,"ip"); WriteText(w,Address);
            w.Write((byte)0);
            w.Write(bytes,end,bytes.Length-end);
            return stream.ToArray();
        }
    }
}

internal static class SelfUpdate {
    internal static readonly Version Current = typeof(SelfUpdate).Assembly.GetName().Version;
    internal class Metadata {
        public string Version {get;set;}
        public string Sha256 {get;set;}
    }
    sealed class Client : WebClient {
        protected override WebRequest GetWebRequest(Uri address) {
            var request=base.GetWebRequest(address);
            request.Timeout=12000;
            request.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            return request;
        }
    }
    internal static bool Check(Action<string> report) {
        const string latest=Sync.Releases+"latest/download/";
        using(var client=new Client()) {
            client.Headers["User-Agent"]="NetanyahuCraft-Updater";
            var info=new JavaScriptSerializer().Deserialize<Metadata>(client.DownloadString(latest+"updater.json").TrimStart('\uFEFF'));
            return Install(info,Current,Application.ExecutablePath,stage=>{
                report("Downloading updater "+info.Version+"...");
                client.DownloadFile(latest+"NetanyahuCraft.exe",stage);
            },(exe,id)=>{
                using(var child=Process.Start(new ProcessStartInfo(exe,"--restarted "+id) {
                    UseShellExecute=false, WorkingDirectory=Path.GetDirectoryName(exe)
                })) {
                    if(child==null) throw new IOException("Could not restart updater.");
                }
            });
        }
    }
    internal static bool Install(Metadata info,Version current,string exe,Action<string> download,Action<string,string> restart) {
        var version=Version.Parse(info.Version);
        if(version<=current) return false;
        if(!Regex.IsMatch(info.Sha256??"",@"\A[a-fA-F0-9]{64}\z")) throw new InvalidDataException("Invalid updater checksum.");
        string id=Guid.NewGuid().ToString("N");
        string stage=exe+"."+id+".tmp", previous=exe+"."+id+".old";
        try {
            download(stage);
            if(!String.Equals(Sync.Digest(stage),info.Sha256,StringComparison.OrdinalIgnoreCase) ||
               System.Reflection.AssemblyName.GetAssemblyName(stage).Version!=version)
                throw new InvalidDataException("Updater verification failed.");
            // Windows allows renaming a running image, but locks it against overwrites.
            File.Move(exe,previous);
            try {
                File.Move(stage,exe);
                restart(exe,id);
            } catch {
                if(!File.Exists(stage) && File.Exists(exe)) File.Move(exe,stage);
                File.Move(previous,exe);
                throw;
            }
            return true;
        } finally { if(File.Exists(stage)) File.Delete(stage); }
    }
    internal static void Cleanup(string exe,string id) {
        if(!Regex.IsMatch(id,@"\A[0-9a-f]{32}\z")) return;
        for(int i=0;i<20;i++) {
            try { File.Delete(exe+"."+id+".old"); return; }
            catch(IOException) {}
            catch(UnauthorizedAccessException) {}
            System.Threading.Thread.Sleep(100);
        }
    }
}

public class Entry {
    public string Path, Hash;
    public long Size;
}
public class Pack {
    public string Version;
    public string SettingsHash;
    public Entry[] Files;
}
public class Profile {
    public class Component { public string uid, version; }
    public Component[] components;
}
public class Sync {
    internal const string Releases = "https://github.com/alexx2k/NetanyahuCraft/releases/";
    const string State = ".netanyahucraft.json";
    const string ServerSetup = ".netanyahucraft-server";
    static readonly StringComparer CI = StringComparer.OrdinalIgnoreCase;
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    public Action<string> Report = delegate {};
    public Func<string,bool> Confirm;
    public Func<string[],string[]> Extras;
    public string Local;
    internal static string Digest(string path) {
        if (!File.Exists(path)) return null;
        using (var h = SHA256.Create())
        using (var stream = File.OpenRead(path))
            return BitConverter.ToString(h.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
    }
    static string Safe(string root, string relative) {
        foreach (string part in relative.Split('/')) {
            if (String.IsNullOrWhiteSpace(part) || part.EndsWith(".") || part.EndsWith(" ") ||
                part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                Regex.IsMatch(part, @"^(con|prn|aux|nul|com\d|lpt\d)(\.|$)",RegexOptions.IgnoreCase))
                throw new IOException("Invalid file name: " + relative);
            root = Path.Combine(root, part);
            if ((File.Exists(root) || Directory.Exists(root)) && (File.GetAttributes(root) & FileAttributes.ReparsePoint)!=0)
                throw new IOException("Linked path: " + root);
        }
        return root;
    }
    static Dictionary<string,Entry> Index(Pack p, string game) {
        if (p == null || p.Files == null || !Regex.IsMatch(p.Version??"", @"\A[A-Za-z0-9][\w.-]{0,49}\z") ||
            !p.Files.Any(e=>e.Path.StartsWith("mods/"))) throw new IOException("Invalid pack");
        var map = new Dictionary<string,Entry>(CI);
        foreach (var e in p.Files) {
            if (!Regex.IsMatch(e.Path,@"\A(mods/[^/]+\.jar|legends/ability-hud\.json|(kubejs|scripts|config|defaultconfigs)/.+\.(js|zs|json5?|properties|png|snbt|toml|cfg|ini|local|mcmeta|txt))\z",RegexOptions.IgnoreCase)
                || !Regex.IsMatch(e.Hash,@"\A[a-f0-9]{64}\z") || e.Size<0) throw new IOException("Invalid entry: "+e.Path);
            Safe(game,e.Path);
            map.Add(e.Path,e);
        }
        return map;
    }
    void Fetch(string url, string file, string dest) {
        if (Local != null) File.Copy(Path.Combine(Local,file),dest);
        else using (var web = new WebClient()) {
            web.Headers["User-Agent"]="NetanyahuCraft-Updater";
            web.DownloadFile(Releases+url+"/"+file,dest);
        }
    }
    public string Run(string root) {
        root = Path.GetFullPath(root);
        bool fresh = !Directory.Exists(root);
        string gameName = Directory.Exists(Path.Combine(root,".minecraft"))?".minecraft":"minecraft";
        string game = Safe(root,gameName);
        if (!fresh) {
            var profile = Json.Deserialize<Profile>(File.ReadAllText(Safe(root,"mmc-pack.json")));
            if (!profile.components.Any(c=>c.uid=="net.minecraft" && c.version=="1.20.1") ||
                !profile.components.Any(c=>c.uid=="net.minecraftforge" && c.version=="47.4.32"))
                throw new IOException("Select a Minecraft 1.20.1 / Forge 47.4.32 Prism instance.");
        }
        string state = Safe(root,State);
        string temp = Path.Combine(Path.GetDirectoryName(root),".nc-"+Guid.NewGuid().ToString("N"));
        // Keep temporary downloads outside the instance list when possible.
        temp = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(root)),Path.GetFileName(temp));
        Directory.CreateDirectory(temp);
        try {
            Report("Checking the latest release...");
            string manifest = Path.Combine(temp,State);
            Fetch("latest/download","pack.json",manifest);
            var pack = Json.Deserialize<Pack>(File.ReadAllText(manifest));
            var current = Index(pack,game);
            var old = File.Exists(state)?Index(Json.Deserialize<Pack>(File.ReadAllText(state)),game):new Dictionary<string,Entry>(CI);
            Report("Comparing installed files...");
            var changes = current.Values.Where(e=>{
                string installed=Digest(Safe(game,e.Path));
                if (installed==e.Hash) return false;
                // Keep personal preferences once installed, even when mods rewrite them.
                if (installed!=null && Regex.IsMatch(e.Path,@"^(legends/|config/(xaero/|embeddium-options\.json|.*[-_/]client[./_-]))",RegexOptions.IgnoreCase))
                    return old.ContainsKey(e.Path) && installed==old[e.Path].Hash;
                return true;
            }).ToList();
            var remove = old.Values.Where(e=>!current.ContainsKey(e.Path) && Digest(Safe(game,e.Path))==e.Hash).Select(e=>e.Path).ToList();
            string mods = Safe(game,"mods");
            if (Directory.Exists(mods)) {
                var extra = Directory.GetFiles(mods).Where(f=>CI.Equals(Path.GetExtension(f),".jar"))
                    .Select(f=>"mods/"+Path.GetFileName(f)).Where(f=>!current.ContainsKey(f)&&!remove.Contains(f,CI)).ToArray();
                if (extra.Length>0) remove.AddRange(Extras(extra));
            }
            bool setup=!File.Exists(Safe(root,ServerSetup));
            byte[] servers=null;
            string serverPath=Safe(game,"servers.dat");
            string before=null;
            string warning="";
            if(setup) {
                try {
                    before=Digest(serverPath);
                    servers=ServerList.Add(before==null?null:File.ReadAllBytes(serverPath));
                } catch(InvalidDataException) {
                    setup=false;
                    warning=" Could not read servers.dat. Left it unchanged.";
                }
            }
            if (!setup && changes.Count==0 && remove.Count==0 && File.Exists(state) &&
                File.ReadAllText(state)==File.ReadAllText(manifest)) return "Already up to date ("+pack.Version+")."+warning;
            string summary = String.Format("{0} {1}\n{2}\n\n{3} files to install or replace ({4:N1} MB)\n{5} files to move to backup\n\nClose Minecraft and Prism before continuing.",
                fresh?"Install":"Update",pack.Version,root,changes.Count,changes.Sum(e=>e.Size)/1048576.0,remove.Count);
            if(servers!=null) summary+="\n\nAdd NetanyahuCraft ("+ServerList.Address+") to Multiplayer.";
            if (!Confirm(summary+warning)) return "Cancelled. No changes made.";
            var bundled=changes.Where(e=>pack.SettingsHash!=null && !e.Path.StartsWith("mods/",StringComparison.OrdinalIgnoreCase)).ToList();
            if (bundled.Count>0) {
                Report("Downloading configs and scripts...");
                string zip=Path.Combine(temp,"settings.zip");
                Fetch("download/"+pack.Version,"settings.zip",zip);
                if (Digest(zip)!=pack.SettingsHash) throw new IOException("Failed verification: settings.zip");
                using (var archive=new ZipArchive(File.OpenRead(zip),ZipArchiveMode.Read)) {
                    foreach (var e in bundled) {
                        var item=archive.GetEntry(e.Path);
                        if (item==null || item.Length!=e.Size) throw new IOException("Missing or invalid setting: "+e.Path);
                        string target=Safe(temp,gameName+"/"+e.Path);
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        using (var source=item.Open())
                        using (var output=File.Create(target)) source.CopyTo(output);
                        if (Digest(target)!=e.Hash) throw new IOException("Failed verification: "+e.Path);
                    }
                }
                File.Delete(zip);
            }
            int count=bundled.Count;
            foreach (var e in changes.Except(bundled)) {
                Report(String.Format("{0}/{1}  {2}",++count,changes.Count,Path.GetFileName(e.Path)));
                string target = Safe(temp,gameName+"/"+e.Path);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                Fetch("download/"+pack.Version,e.Hash+".bin",target);
                if (new FileInfo(target).Length!=e.Size || Digest(target)!=e.Hash) throw new IOException("Failed verification: "+e.Path);
            }
            var extraFiles=new List<string>();
            if(setup) {
                if(servers!=null) {
                    if(Digest(serverPath)!=before) throw new IOException("Server list changed. Close Minecraft and try again.");
                    Directory.CreateDirectory(Path.Combine(temp,gameName));
                    File.WriteAllBytes(Path.Combine(temp,gameName,"servers.dat"),servers);
                    extraFiles.Add(gameName+"/servers.dat");
                }
                File.WriteAllText(Path.Combine(temp,ServerSetup),ServerList.Address);
                extraFiles.Add(ServerSetup);
            }
            if (fresh) {
                File.WriteAllText(Path.Combine(temp,"instance.cfg"),"InstanceType=OneSix\nname=NetanyahuCraft\n");
                File.WriteAllText(Path.Combine(temp,"mmc-pack.json"),Json.Serialize(new {
                    formatVersion=1, components=new[] {new {uid="net.minecraft",version="1.20.1",important=true},
                        new {uid="net.minecraftforge",version="47.4.32",important=true}}
                }));
                Directory.CreateDirectory(Path.GetDirectoryName(root));
                Directory.Move(temp,root);
            } else {
                string backup = Path.Combine(Safe(root,"NetanyahuCraft-backups"),DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
                var undo = new Stack<Action>();
                try {
                    foreach (string rel in remove.Concat(changes.Select(e=>e.Path)).Select(f=>gameName+"/"+f).Concat(extraFiles).Concat(new[]{State})) {
                        string target=Safe(root,rel), staged=Safe(temp,rel), prior=Safe(backup,rel);
                        if (File.Exists(target)) {
                            Directory.CreateDirectory(Path.GetDirectoryName(prior));
                            File.Move(target,prior);
                            undo.Push(()=>File.Move(prior,target));
                        }
                        if (File.Exists(staged)) {
                            Directory.CreateDirectory(Path.GetDirectoryName(target));
                            File.Move(staged,target);
                            undo.Push(()=>File.Delete(target));
                        }
                    }
                } catch {
                    while (undo.Count>0) undo.Pop()();
                    throw;
                }
            }
            return "Ready! Open Prism and launch "+Path.GetFileName(root)+" ("+pack.Version+")."+warning;
        } finally { if (Directory.Exists(temp)) Directory.Delete(temp,true); }
    }
}

class Window : Form {
    static string Instances = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"PrismLauncher","instances");
    TextBox path = new TextBox {Left=24,Top=123,Width=465,ReadOnly=true,Text=Path.Combine(Instances,"NetanyahuCraft")};
    Label status = new Label {Left=24,Top=268,Width=564,Height=65,Text="Close Minecraft and Prism before updating.",AutoEllipsis=true};
    Button apply = new Button {Left=24,Top=203,Width=330,Height=46,Text="Check for updates",BackColor=Color.FromArgb(20,91,114),ForeColor=Color.White,FlatStyle=FlatStyle.Flat};
    bool busy;
    Window(bool restarted) {
        Font=new Font("Segoe UI",10);
        Text="NetanyahuCraft Updater "+SelfUpdate.Current.ToString(3);
        ClientSize=new Size(612,340);
        StartPosition=FormStartPosition.CenterScreen;
        FormBorderStyle=FormBorderStyle.FixedDialog;
        MaximizeBox=false;
        BackColor=Color.White;
        var browse=new Button {Left=495,Top=120,Width=93,Height=31,Text="Browse..."};
        var install=new Button {Left=365,Top=203,Width=223,Height=46,Text="Install Prism Launcher"};
        Controls.AddRange(new Control[]{
            new Label {Left=22,Top=16,Width=550,Height=44,Text="NetanyahuCraft",Font=new Font("Segoe UI",21,FontStyle.Bold)},
            new Label {Left=24,Top=60,Width=550,Text="Minecraft 1.20.1    /    Forge 47.4.32    /    Prism Launcher"},
            new Label {Left=24,Top=96,Width=550,Text="Prism instance folder"},
            path,browse,apply,install,status,
            new Label {Left=24,Top=156,Width=565,Text="Already installed under a different name? Choose the folder with mmc-pack.json."}
        });
        Action refresh=()=>apply.Text=Directory.Exists(path.Text)?"Check for updates":"Install NetanyahuCraft";
        refresh();
        Shown+=async delegate {
            if(restarted) {
                status.Text="Now running version "+SelfUpdate.Current.ToString(3)+". Ready to check your pack.";
                return;
            }
            busy=true; apply.Enabled=install.Enabled=browse.Enabled=false;
            status.Text="Checking for a newer updater...";
            bool restart=false;
            try {
                restart=await Task.Run(()=>SelfUpdate.Check(s=>BeginInvoke(new Action(()=>status.Text=s))));
                status.Text="Close Minecraft and Prism before updating.";
            } catch(Exception ex) {
                status.Text="Self-update unavailable. You can still check the pack. "+ex.Message;
            } finally { busy=false; apply.Enabled=install.Enabled=browse.Enabled=true; }
            if(restart) Close();
        };
        browse.Click+=delegate {
            using(var dlg=new FolderBrowserDialog {Description="Select an existing Prism instance or a Prism instances folder for a new installation.",SelectedPath=Instances}) {
                if(dlg.ShowDialog()!=DialogResult.OK) return;
                string folder=dlg.SelectedPath;
                if(File.Exists(Path.Combine(folder,"mmc-pack.json"))) path.Text=folder;
                else if(String.Equals(Path.GetFileName(folder),"instances",StringComparison.OrdinalIgnoreCase)) path.Text=Path.Combine(folder,"NetanyahuCraft");
                else { MessageBox.Show("Choose an instance containing mmc-pack.json or the instances folder."); return; }
                refresh();
            }
        };
        install.Click+=async delegate {
            if(MessageBox.Show("Install Prism Launcher using Windows Package Manager?","Prism Launcher",MessageBoxButtons.YesNo)!=DialogResult.Yes) return;
            busy=true; apply.Enabled=install.Enabled=browse.Enabled=false;
            try {
                status.Text="Complete setup in the installer window.";
                using(var p=Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Microsoft","WindowsApps","winget.exe"),"install --exact --id PrismLauncher.PrismLauncher --source winget") {UseShellExecute=false})) {
                    await Task.Run(()=>p.WaitForExit());
                    if(p.ExitCode!=0) throw new IOException();
                }
                status.Text="Open Prism, sign in, then close Prism and install the pack.";
            } catch { status.Text="If Prism isn't installed, get it at prismlauncher.org/download/windows/"; }
            finally { busy=false; apply.Enabled=install.Enabled=browse.Enabled=true; }
        };
        apply.Click+=async delegate {
            busy=true; apply.Enabled=install.Enabled=browse.Enabled=false;
            string root=path.Text;
            try {
                if (!Directory.Exists(Instances) && root==Path.Combine(Instances,"NetanyahuCraft") &&
                    MessageBox.Show(this,"Prism's default instances folder doesn't exist yet. Install and run Prism first, or use Browse for portable installations. Create the default folder anyway?","Check Prism location",MessageBoxButtons.YesNo)!=DialogResult.Yes) return;
                string local=null;
                if (File.Exists(Path.Combine(Application.StartupPath,"pack.json"))) {
                    var choice=MessageBox.Show(this,"Install from the local pack next to this updater? Only accept files from someone you trust. Choose No for the latest GitHub release.","Local package",MessageBoxButtons.YesNoCancel);
                    if(choice==DialogResult.Cancel) return;
                    if(choice==DialogResult.Yes) local=Application.StartupPath;
                }
                var sync=new Sync {
                    Local=local,
                    Report=s=>BeginInvoke(new Action(()=>status.Text=s)),
                    Confirm=s=>(bool)Invoke(new Func<bool>(()=>MessageBox.Show(this,s,"Confirm changes",MessageBoxButtons.OKCancel)==DialogResult.OK)),
                    Extras=files=>(string[])Invoke(new Func<string[]>(()=>Choose(files)))
                };
                status.Text=await Task.Run(()=>sync.Run(root));
            } catch(OperationCanceledException) { status.Text="Cancelled."; }
            catch(Exception ex) { status.Text=ex.Message; MessageBox.Show(this,ex.Message,"Update failed"); }
            finally { busy=false; apply.Enabled=install.Enabled=browse.Enabled=true; refresh(); }
        };
        FormClosing+=(s,e)=>e.Cancel=busy;
    }
    string[] Choose(string[] files) {
        using(var d=new Form {Text="Review extra mods",ClientSize=new Size(580,400),StartPosition=FormStartPosition.CenterParent,Font=Font}) {
            var list=new CheckedListBox {Left=15,Top=75,Width=550,Height=260,CheckOnClick=true,HorizontalScrollbar=true};
            list.Items.AddRange(files);
            var ok=new Button {Left=390,Top=350,Width=175,Height=34,Text="Continue",DialogResult=DialogResult.OK};
            d.Controls.AddRange(new Control[]{list,ok,new Label {Left=15,Top=12,Width=550,Height=60,Text="Check old versions or unwanted mods to move them to backup. Unchecked mods stay active. Keeping two versions of a mod can prevent startup."}});
            if(d.ShowDialog(this)!=DialogResult.OK) throw new OperationCanceledException();
            return list.CheckedItems.Cast<string>().ToArray();
        }
    }
    [STAThread] static void Main(string[] args) {
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        Application.EnableVisualStyles();
        using(var mutex=new System.Threading.Mutex(false,"Local\\NetanyahuCraftUpdater")) {
            bool restarted=args.Length==2 && args[0]=="--restarted" && Regex.IsMatch(args[1],@"\A[0-9a-f]{32}\z");
            try { if(!mutex.WaitOne(restarted?15000:0)) return; } catch(System.Threading.AbandonedMutexException) {}
            try {
                if(restarted) SelfUpdate.Cleanup(Application.ExecutablePath,args[1]);
                Application.Run(new Window(restarted));
            } finally { mutex.ReleaseMutex(); }
        }
    }
}
