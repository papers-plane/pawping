using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace PawPing {
    // Identifies a window owner, never a session or task. Conflicting evidence fails closed.
    internal static class AppIdentity {
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
        static extern int GetPackageFamilyName(IntPtr process, ref uint length, StringBuilder name);
        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
        struct FileInfoW { internal uint size; internal string path; internal IntPtr handle, subject; }
        [StructLayout(LayoutKind.Sequential)]
        struct TrustData {
            internal uint size; internal IntPtr policy, sip; internal uint ui, revocation, choice;
            internal IntPtr file; internal uint action; internal IntPtr state, url; internal uint flags, context; internal IntPtr settings;
        }
        [DllImport("wintrust.dll", ExactSpelling=true)]
        static extern int WinVerifyTrust(IntPtr window, ref Guid action, ref TrustData data);
        static bool Trusted(string path){
            var action=new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
            var info=new FileInfoW{size=(uint)Marshal.SizeOf(typeof(FileInfoW)),path=path};
            var data=new TrustData{size=(uint)Marshal.SizeOf(typeof(TrustData)),ui=2,choice=1,
                flags=0x1000, // WTD_CACHE_ONLY_URL_RETRIEVAL: no network fetch on a sample
                file=Marshal.AllocHGlobal((int)info.size)};
            try{
                Marshal.StructureToPtr(info,data.file,false);
                try{return WinVerifyTrust(new IntPtr(-1),ref action,ref data)==0;}
                finally{Marshal.DestroyStructure(data.file,typeof(FileInfoW));}
            }finally{Marshal.FreeHGlobal(data.file);}
        }
        internal static string Decide(string exe,string product,string family,string publisher,string version,bool trusted){
            Version v;
            if(!trusted || !Version.TryParse(version,out v) || v.Major<1 || family==null)return null;
            if(exe=="Cherry Studio" && product==exe && publisher=="上海千彗科技有限公司" && family=="")return exe;
            if(publisher!="OpenAI OpCo, LLC" || !String.Equals(exe,product,StringComparison.OrdinalIgnoreCase))return null;
            if(product=="Codex" && (family=="" || family=="OpenAI.Codex_2p2nqsd0c76g0"))return product;
            if(product=="ChatGPT" && (family=="" || family=="OpenAI.ChatGPT-Desktop_2p2nqsd0c76g0"))return product;
            return null;
        }
        internal static string Resolve(Process p){
            try{
                uint owner;
                if(p==null || GetWindowThreadProcessId(p.MainWindowHandle,out owner)==0 || owner!=p.Id)return null;
                var name=new StringBuilder(128);uint length=(uint)name.Capacity;
                int rc=GetPackageFamilyName(p.Handle,ref length,name);
                if(rc!=0 && rc!=15700)return null; // APPMODEL_ERROR_NO_PACKAGE
                var path=p.MainModule.FileName;
                using(var file=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
                    var f=FileVersionInfo.GetVersionInfo(path);
                    if(!Trusted(path))return null;
                    using(var raw=X509Certificate.CreateFromSignedFile(path))
                    using(var cert=new X509Certificate2(raw)){
                        var id=Decide(p.ProcessName,f.ProductName,rc==0?name.ToString():"",
                            cert.GetNameInfo(X509NameType.SimpleName,false),f.FileVersion,true);
                        return p.HasExited?null:id;
                    }
                }
            }catch(Exception){return null;}
        }
    }
}
