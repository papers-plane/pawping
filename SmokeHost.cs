// Test-only entry. A GUID, never a path supplied by the caller, scopes the profile and instance event.
using System;
using System.IO;
using System.Windows.Forms;
namespace PawPing {
    static class SmokeHost {
        [STAThread] static int Main(string[] args){
            Guid run;
            if(args.Length!=1 || !Guid.TryParseExact(args[0],"N",out run))return 2;
            var folder=Path.Combine(Path.GetTempPath(),"PawPingSmoke-"+run.ToString("N"));
            if(!Directory.Exists(folder))return 3;
            Probe.UseEmbeddedQr();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            return Probe.RunDesktop(new[]{"--panel","--no-restore"},folder);
        }
    }
}
