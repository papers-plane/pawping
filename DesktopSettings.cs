using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PawPing {
    static class SettingsFile {
        #if TEST_SANDBOX
        // Only run inside a fresh test sandbox. No probing or rewriting user settings.
        internal static int Preflight(string folder){
            string path=Path.Combine(folder,"probe-"+Guid.NewGuid().ToString("N")+".ini");
            string stage="create";
            try{
                Write(path,new[]{"before"});stage="replace";
                Write(path,new[]{"after"});
                if(File.ReadAllLines(path)[0]!="after")throw new InvalidDataException();
                stage="rollback";
                bool refused=false;
                using(File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
                    try{Write(path,new[]{"invalid"});}
                    catch(IOException){refused=true;}
                    catch(UnauthorizedAccessException){refused=true;}
                }
                if(!refused || File.ReadAllLines(path)[0]!="after")throw new InvalidDataException();
                stage="cleanup";File.Delete(path);
                Console.WriteLine("PREFLIGHT OK create replace rollback");return 0;
            }catch(Exception ex){
                int code=ex is UnauthorizedAccessException || ex is System.Security.SecurityException || stage=="create"?2:3;
                Console.Error.WriteLine("{0} {1} {2} 0x{3:X8}",code==2?"ENVIRONMENT":"PRECONDITION",stage,ex.GetType().Name,ex.HResult);
                return code;
            }
        }
        #endif
        // ERROR_UNABLE_TO_REMOVE_REPLACED leaves both names in place. Never fall
        // back to delete + move. Retry only the identical file pair, not other I/O
        // failures or a newer writer's data. The journal caller keeps its lock.
        internal static void Replace(string tmp,string path){
            const int limit=512*1024;
            if(new FileInfo(path).Length>limit || new FileInfo(tmp).Length>limit){File.Replace(tmp,path,null);return;}
            byte[] before=File.ReadAllBytes(path),pending=File.ReadAllBytes(tmp);
            for(int attempt=0;;attempt++){
                try{File.Replace(tmp,path,null);return;}
                catch(IOException ex){
                    if(ex.HResult!=unchecked((int)0x80070497) || attempt>=3)throw;
                    System.Threading.Thread.Sleep(10<<attempt);
                    if(!Unchanged(path,before) || !Unchanged(tmp,pending))throw;
                }
            }
        }
        static bool Unchanged(string path,byte[] expected){
            return new FileInfo(path).Length==expected.Length && System.Linq.Enumerable.SequenceEqual(expected,File.ReadAllBytes(path));
        }
        public static void Write(string path,string[] lines){
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp=path+"."+Guid.NewGuid().ToString("N");
            try{
                File.WriteAllLines(tmp,lines);
                if(File.Exists(path))Replace(tmp,path);else File.Move(tmp,path);
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
    }
    // Store a fraction of the usable travel on each axis, not desktop pixels.
    sealed class DesktopSettings {
        const int Units=1000000;
        public static readonly int[] Sizes={75,100,150};
        public int Percent=100;
        public Posture Mode=Posture.Peek;
        public int PeekWidth=72,BodyWidth=112;
        public bool SetupDone,CompanionOnly;
        public int Logical {get{return Mode==Posture.Peek?PeekWidth:BodyWidth;}}
        public static int Preset(int percent,Posture mode){return mode==Posture.Peek?(percent==75?40:percent==150?112:72):(percent==75?80:percent==150?168:112);}
        public bool Fade=true;
        public string Display="";
        int x,y;
        public static string DefaultFile {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PawPing","desktop311.ini");}}
        public static DesktopSettings Load(string path){
            try{
                if(!File.Exists(path) && path==DefaultFile){
                    string folder=Path.GetDirectoryName(path);
                    string previous=Path.Combine(folder,"desktop231.ini"),legacy=Path.Combine(folder,"desktop.ini");
                    if(File.Exists(previous))path=previous;
                    else if(File.Exists(legacy))path=legacy;
                    else if(File.Exists(Path.Combine(folder,"pair.bin")) || File.Exists(Path.Combine(folder,"reminders.ini")))return new DesktopSettings{SetupDone=true};
                }
                if(!File.Exists(path) || new FileInfo(path).Length>2048)return new DesktopSettings();
                string[] lines=File.ReadAllLines(path);
                int size,left,top;bool fade;
                bool current=lines.Length==11 && lines[0]=="PawPing:311";
                if((current || (lines.Length==6 && lines[0]=="PawPing:1") || (lines.Length==7 && lines[0]=="PawPing:231")) && int.TryParse(lines[1],out size) && Array.IndexOf(Sizes,size)>=0
                    && bool.TryParse(lines[2],out fade) && int.TryParse(lines[4],out left) && int.TryParse(lines[5],out top)
                    && left>=0 && left<=Units && top>=0 && top<=Units)
                    {
                        var cfg=new DesktopSettings{Percent=size,Fade=fade,Display=lines[3],x=left,y=top,SetupDone=true};
                        if(current){
                            int mode;
                            if(!int.TryParse(lines[6],out mode) || mode<0 || mode>2 || !int.TryParse(lines[7],out cfg.PeekWidth) || cfg.PeekWidth<40 || cfg.PeekWidth>128 ||
                                !int.TryParse(lines[8],out cfg.BodyWidth) || cfg.BodyWidth<40 || cfg.BodyWidth>192 || !bool.TryParse(lines[9],out cfg.SetupDone) || !bool.TryParse(lines[10],out cfg.CompanionOnly))return new DesktopSettings();
                            cfg.Mode=(Posture)mode;
                        }else{
                            if(lines.Length==7 && lines[6]=="full")cfg.Mode=Posture.Rest;
                            cfg.PeekWidth=Preset(size,Posture.Peek);cfg.BodyWidth=Preset(size,Posture.Rest);
                        }
                        return cfg;
                    }
            }catch(IOException){}catch(UnauthorizedAccessException){}
            return new DesktopSettings();
        }
        public DesktopSettings Snapshot(){return (DesktopSettings)MemberwiseClone();}
        public void RestoreFrom(DesktopSettings v){
            Percent=v.Percent;Mode=v.Mode;PeekWidth=v.PeekWidth;BodyWidth=v.BodyWidth;
            SetupDone=v.SetupDone;CompanionOnly=v.CompanionOnly;Fade=v.Fade;
            Display=v.Display;x=v.x;y=v.y;
        }
        public void Save(string path){
            SettingsFile.Write(path,new[]{"PawPing:311",Percent.ToString(),Fade.ToString(),Display,x.ToString(),y.ToString(),((int)Mode).ToString(),PeekWidth.ToString(),BodyWidth.ToString(),SetupDone.ToString(),CompanionOnly.ToString()});
        }
        static int Fraction(int distance,int travel){
            if(travel<=0)return 0;
            return (int)Math.Round(Math.Max(0,Math.Min(travel,distance))*(double)Units/travel);
        }
        public void Remember(string display,Rectangle area,Rectangle bounds){
            Display=display;
            x=Fraction(bounds.Left-area.Left,area.Width-bounds.Width);
            y=Fraction(bounds.Top-area.Top,area.Height-bounds.Height);
        }
        public Rectangle Restore(string display,Rectangle area,int dpi){
            var size=Character.Measure(Mode,Logical,dpi,area.Size);
            int dx=area.Width-size.Width,dy=area.Height-size.Height;
            bool found=Display!="" && String.Equals(Display,display,StringComparison.OrdinalIgnoreCase);
            int left=found?(int)Math.Round(dx*(double)x/Units):Math.Max(0,dx-24*dpi/96);
            int top=found?(int)Math.Round(dy*(double)y/Units):dy;
            return new Rectangle(area.Left+left,area.Top+top,size.Width,size.Height);
        }
    }

    // Only a user click may change the current user's Startup shortcut.
    sealed class LoginShortcut {
        public enum State { Off, Current, Previous, Conflict }
        const string Marker="PawPing - Desktop companion";
        readonly string folder,link,exe;
        public LoginShortcut(string directory,string executable){
            folder=directory;link=Path.Combine(folder,"PawPing.lnk");exe=executable;
        }
        State ReadOrCreate(string path,bool create){
            object shell=null,shortcut=null;
            try{
                shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
                shortcut=((dynamic)shell).CreateShortcut(path);
                dynamic item=shortcut;
                if(create){
                    item.TargetPath=exe;item.WorkingDirectory=Path.GetDirectoryName(exe);
                    item.Description=Marker;item.Save();
                }
                if(item.Description!=Marker || !String.IsNullOrEmpty((string)item.Arguments))return State.Conflict;
                return String.Equals((string)item.TargetPath,exe,StringComparison.OrdinalIgnoreCase)?State.Current:State.Previous;
            }finally{
                if(shortcut!=null)Marshal.FinalReleaseComObject(shortcut);
                if(shell!=null)Marshal.FinalReleaseComObject(shell);
            }
        }
        public State Inspect(){
            if(String.IsNullOrEmpty(folder))throw new DirectoryNotFoundException();
            return File.Exists(link)?ReadOrCreate(link,false):State.Off;
        }
        public void Set(bool enabled){
            State state=Inspect();
            if(state==State.Conflict)throw new IOException("Shortcut name in use");
            if(!enabled){if(state!=State.Off)File.Delete(link);return;}
            if(state==State.Current)return;
            Directory.CreateDirectory(folder);
            string tmp=Path.Combine(folder,"PawPing-"+Guid.NewGuid().ToString("N")+".lnk");
            try{
                if(ReadOrCreate(tmp,true)!=State.Current)throw new IOException();
                if(state==State.Previous)File.Replace(tmp,link,null);else File.Move(tmp,link);
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
    }
}
