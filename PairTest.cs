// Test-only loopback host. A separate process is used for each server restart.
using System;
using System.Drawing;
using System.IO;
using System.Net;
using System.Reflection;
using System.Threading;
namespace PawPing {
    class PairTest {
        static int Main(string[] args){
            AppDomain.CurrentDomain.AssemblyResolve+=delegate(object sender,ResolveEventArgs e){
                if(!e.Name.StartsWith("QRCoder,"))return null;
                using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("QRCoder.dll"))using(var m=new MemoryStream()){
                    s.CopyTo(m);return Assembly.Load(m.ToArray());
                }
            };
            var store=new PairStore(args[0]);
            bool first=args[1]=="new";
            if(first==store.Exists)throw new InvalidOperationException("Unexpected profile state");
            var ready=new ManualResetEvent(false);var ack=new ManualResetEvent(false);
            using(var lan=new Lan(first?IPAddress.Loopback:null,delegate(string msg){
                if(msg.Contains("已发送，等待回执"))Console.Error.WriteLine("Sent; awaiting ACK");
                if(msg=="手机已连接")ready.Set();
                if(msg.StartsWith("手机已提交系统通知") && (args[1]!="restore" || msg.Contains("勿扰")))ack.Set();
            },store)){
                if(first){
                    // Emulator alias for host loopback. Credentials never enter argv or logs.
                    string qr=lan.Pair.Replace("|127.0.0.1|","|10.0.2.2|");
                    using(var bmp=Probe.PairBitmap(qr))using(var m=new MemoryStream()){
                        bmp.Save(m,System.Drawing.Imaging.ImageFormat.Png);
                        Console.WriteLine(Convert.ToBase64String(m.ToArray()));
                    }
                }
                if(!ready.WaitOne(90000))return 1;
                if(args[1]=="hold"){
                    // Keep both sessions alive until the test clicks pause on the first device.
                    File.WriteAllText(args[0]+".up","");
                    if(!SpinWait.SpinUntil(()=>File.Exists(args[0]+".go"),30000))return 6;
                    if(args[2]=="paused")return SpinWait.SpinUntil(()=>!lan.Connected,5000)?0:7;
                    if(!lan.Send("ChatGPT","独立连接测试") || !ack.WaitOne(8000))return 8;
                    return 0;
                }
                if(!lan.Send("PawPing",args[1]=="restart"?Pending.Summary("00:04:17","00:01:58"):"自动重连验证"))return 2;
                if(!ack.WaitOne(12000))return 3;
                if(args[1]=="restart"){
                    ack.Reset();
                    if(!lan.Send("Cherry Studio","再次提醒：有问题等你回答") || !ack.WaitOne(12000))return 5;
                }
            }
            if(args[1]=="revoke"){store.Forget();if(store.Exists)return 4;}
            return 0;
        }
    }
}
