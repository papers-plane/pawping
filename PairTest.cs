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
            bool loss=args[1]=="loss";
            bool first=args[1]=="new" || loss;
            if(first==store.Exists)throw new InvalidOperationException("Unexpected profile state");
            var ready=new ManualResetEvent(false);var ack=new ManualResetEvent(false);
            var ledger=new PhoneRequests(args[0]+".journal");
            using(var lan=new Lan(first?IPAddress.Loopback:null,delegate(string msg){
                if(msg.Contains("已发送，等待回执"))Console.Error.WriteLine("Sent; awaiting ACK");
                if(msg=="手机已连接")ready.Set();
                if(msg.StartsWith("手机已提交系统通知") && (args[1]!="restore" || msg.Contains("勿扰")))ack.Set();
            },store,ledger)){
                if(loss){
                    bool added;string peer=lan.Pair.Split('|')[3];
                    if(ledger.Reserve(1,peer,out added,true)==null || ledger.Track(2,peer)==null || !ledger.Retire(1) || !ledger.Retire(2))return 13;
                }
                if(first){
                    // Emulator alias for host loopback. Credentials never enter argv or logs.
                    string qr=lan.Pair.Replace("|127.0.0.1|","|10.0.2.2|");
                    using(var bmp=Probe.PairBitmap(qr))using(var m=new MemoryStream()){
                        bmp.Save(m,System.Drawing.Imaging.ImageFormat.Png);
                        Console.WriteLine(Convert.ToBase64String(m.ToArray()));
                    }
                }
                if(!ready.WaitOne(90000))return 1;
                if(loss){
                    // A legacy connection can only drop the second item. A subsequent
                    // successful ordered connection must drain the head as well.
                    int expected=args[2]=="1"?0:1;
                    SpinWait.SpinUntil(()=>ledger.Count==expected,3000);
                    int left=ledger.Count;
                    Console.WriteLine("pending(beforeReset)="+left);
                    if(left==1 && !ledger.Next(lan.Pair.Split('|')[3]).StartsWith("x"))return 14;
                    ready.Reset();lan.ResetConnection();
                    if(!ready.WaitOne(12000))return 15;
                    SpinWait.SpinUntil(()=>ledger.Count==0,3000);
                    Console.WriteLine("pending(afterReset)="+ledger.Count);
                    return left==expected && ledger.Count==0?0:16;
                }
                if(args[1]=="scoped"){
                    for(int id=1;id<=2;id++){
                        ack.Reset();
                        var item=new Delivery("ChatGPT","等待回答","待处理测试 "+id){NoticeId=id};
                        if(lan.Submit(item)!=Submission.Accepted || !ack.WaitOne(8000) || item.WireId==null)return 9;
                        File.WriteAllText(args[0]+".id"+id,item.WireId);
                    }
                    ack.Reset();
                    var repeat=new Delivery("ChatGPT","再次提醒","再提醒测试"){NoticeId=1,Again=true};
                    if(lan.Submit(repeat)!=Submission.Accepted || !ack.WaitOne(8000) || repeat.WireId!=File.ReadAllText(args[0]+".id1") || !repeat.WireId.StartsWith("x"))return 12;
                    File.WriteAllText(args[0]+".repeat","");
                    if(!SpinWait.SpinUntil(()=>File.Exists(args[0]+".retire"),15000))return 10;
                    lan.ResetConnection();ledger.Retire(1);
                    string pin=lan.Pair.Split('|')[3];
                    if(!SpinWait.SpinUntil(()=>lan.Connected && ledger.Next(pin)==null,25000))return 11;
                    return 0;
                }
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
