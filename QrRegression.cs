using System;
using System.IO;
using System.Net;
using System.Windows.Forms;
namespace PawPing {
 partial class Probe {
  // Avoid attaching real samplers or a pet. No real adapter, profile or desktop capture.
  sealed class TestForm:Probe {internal TestForm(string path):base(false,false,path){Opacity=0;ShowInTaskbar=false;} protected override void OnShown(EventArgs args){} }
  static void Assert(bool condition,string text){Console.WriteLine((condition?"PASS ":"FAIL ")+text);if(!condition)throw new Exception(text);}
  [STAThread] internal static int CheckLegacy(){
   UseEmbeddedQr();var dir=Path.Combine(Path.GetTempPath(),"qr-isolated-"+Guid.NewGuid().ToString("N"));
   try {using(var f=new TestForm(dir)){
    f.tray.Visible=false;f.Show();Application.DoEvents();f.Navigate(Page.Phone);
    f.ips.Items.Clear();f.ips.Items.Add(new NetworkChoice("Loopback",IPAddress.Loopback));f.ips.SelectedIndex=0;
    f.toggle.PerformClick();var source=f.lan;
    Assert(source!=null && f.qr.Image!=null,"explicit loopback start renders a code");
    try {
     f.Navigate(Page.Home);f.Navigate(Page.Phone);f.RefreshPhone();
     Assert(f.qr.Image==null,"legacy re-entry must not reveal the pending code");
     f.retry.PerformClick();Assert(f.qr.Image!=null,"explicit reveal works");
     f.retry.PerformClick();Assert(f.qr.Image==null && source==f.lan,"hide leaves connection intact");
     var timer=(Timer)typeof(Probe).GetField("legacyQrTimer",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(f);
     Assert(timer.Interval==60000,"QR lifetime 60s");timer.Interval=20;f.retry.PerformClick();
     for(int i=0;i<50 && f.qr.Image!=null;i++){System.Threading.Thread.Sleep(10);Application.DoEvents();}f.RefreshPhone();
     Assert(f.qr.Image==null && source==f.lan,"timer expiry survives refresh, listener retained");
     f.retry.PerformClick();f.WindowState=FormWindowState.Minimized;Application.DoEvents();Assert(f.qr.Image==null,"minimize hides code");
    }finally{f.RevokePair();f.Close();}
    Assert(f.lan==null,"revoke closes listener");
   }}catch(Exception e){Console.WriteLine(e.Message);return 1;}return 0;
  }
 }
 class QrRegression { [STAThread] static int Main(){return Probe.CheckLegacy();} }
}
