using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PawPing {
    static class SettingsFile {
        public static void Write(string path,string[] lines){
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp=path+"."+Guid.NewGuid().ToString("N");
            try{
                File.WriteAllLines(tmp,lines);
                if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
    }
    // Store a fraction of the usable travel on each axis, not desktop pixels.
    sealed class DesktopSettings {
        const int Units=1000000;
        public static readonly int[] Sizes={75,100,150};
        public int Percent=100;
        public bool Fade=true;
        public string Display="";
        int x,y;
        public static string DefaultFile {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PawPing","desktop.ini");}}
        public static DesktopSettings Load(string path){
            try{
                if(!File.Exists(path) || new FileInfo(path).Length>2048)return new DesktopSettings();
                string[] lines=File.ReadAllLines(path);
                int size,left,top;bool fade;
                if(lines.Length==6 && lines[0]=="PawPing:1" && int.TryParse(lines[1],out size) && Array.IndexOf(Sizes,size)>=0
                    && bool.TryParse(lines[2],out fade) && int.TryParse(lines[4],out left) && int.TryParse(lines[5],out top)
                    && left>=0 && left<=Units && top>=0 && top<=Units)
                    return new DesktopSettings{Percent=size,Fade=fade,Display=lines[3],x=left,y=top};
            }catch(IOException){}catch(UnauthorizedAccessException){}
            return new DesktopSettings();
        }
        public void Save(string path){
            SettingsFile.Write(path,new[]{"PawPing:1",Percent.ToString(),Fade.ToString(),Display,x.ToString(),y.ToString()});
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
            var size=Companion.Place(area.Location,dpi,area,Percent).Size;
            int dx=area.Width-size.Width,dy=area.Height-size.Height;
            bool found=Display!="" && String.Equals(Display,display,StringComparison.OrdinalIgnoreCase);
            int left=found?(int)Math.Round(dx*(double)x/Units):Math.Max(0,dx-24*dpi/96);
            int top=found?(int)Math.Round(dy*(double)y/Units):Math.Max(0,dy-20*dpi/96);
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
