using System;
using System.IO;
using System.Drawing;
using System.Net;
using System.Net.Sockets;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text;
using System.Threading;
namespace PawPing {
    sealed class Lan : IDisposable {
        readonly PhoneRequests requests;
        readonly string pin;
        internal string NoticeScope {get{return pin;}}
        readonly TcpListener listener;
        readonly X509Certificate2 cert;
        readonly string key;
        readonly Action<string> report;
        public readonly string Pair;
        public readonly IPAddress Address;
        readonly string adapter;
        public bool OriginalNetwork(){
            try{return PairStore.Adapter(Address)==adapter;}
            catch(Exception){return false;}
        }
        public volatile int Restrictions;
        volatile bool closed;
        volatile TcpClient current;
        volatile BlockingCollection<Delivery> channel;
        public bool Connected {get{return !closed && channel!=null;}}
        public static bool Private(IPAddress address){
            byte[] b=address.GetAddressBytes();return b.Length==4 && (b[0]==10 || b[0]==192 && b[1]==168 || b[0]==172 && b[1]>=16 && b[1]<=31);
        }
        readonly object pairingLock=new object();
        readonly PairStore profile;
        byte[] pendingProfile;
        public readonly bool Remembered;
        public volatile bool Paired;
        public Lan(IPAddress address,Action<string> status):this(address,status,null){}
        public Lan(IPAddress address,Action<string> status,PairStore store,PhoneRequests ledger=null){
            requests=ledger??new PhoneRequests();
            report=status;profile=store;Remembered=store!=null;
            int port=0;byte[] pfx=null;
            if(address==null){
                cert=store.Load(out address,out port,out key);Paired=true;
            } else {
                byte[] random=new byte[32];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(random);
                key=Convert.ToBase64String(random);
                using(var rsa=new RSACng(2048)){
                    var req=new CertificateRequest("CN=PawPing",rsa,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
                    using(var c=req.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-10),DateTimeOffset.UtcNow.AddDays(Remembered?365:30)))
                        pfx=c.Export(X509ContentType.Pfx);
                    cert=new X509Certificate2(pfx);
                }
            }
            try{
                adapter=PairStore.Adapter(address);Address=address;listener=new TcpListener(address,port);listener.Start(3);
                port=((IPEndPoint)listener.LocalEndpoint).Port;
                using(var hash=SHA256.Create())Pair=(Remembered?"PP2|":"PP1|")+address+"|"+port+"|"+Convert.ToBase64String(hash.ComputeHash(cert.RawData))+"|"+key;
                pin=Pair.Split('|')[3];
                if(Remembered && !Paired)pendingProfile=store.Seal(address,port,key,pfx);
                new Thread(Run){IsBackground=true}.Start();
            }catch{if(listener!=null)listener.Stop();cert.Dispose();throw;}
            finally{if(pfx!=null)Array.Clear(pfx,0,pfx.Length);}
        }
        public bool Send(string app,string text){return Submit(new Delivery(app,"测试",text))==Submission.Accepted;}
        public Submission Submit(Delivery item){
            // Closing a session detaches its queue under this same lock before draining it.
            lock(pairingLock){
                var q=channel;
                if(closed || q==null)return Submission.Offline;
                return q.TryAdd(item)?Submission.Accepted:Submission.Full;
            }
        }
#if R48
        internal void Withdraw(Delivery item){lock(pairingLock)item.Cancel();}
#endif
        public void ResetConnection(){
            TcpClient client;
            lock(pairingLock){client=current;current=null;channel=null;}
            if(client!=null)client.Close();
        }
        static bool Match(Stream stream,string expected){
            foreach(byte b in Encoding.ASCII.GetBytes(expected+"\n"))if(stream.ReadByte()!=b)return false;
            return true;
        }
        static int Reply(Stream stream){
            if(!Match(stream,"ACK"))throw new IOException();
            int flags=stream.ReadByte()-'A';
            if(flags<0 || flags>15 || stream.ReadByte()!='\n')throw new IOException();
            return flags;
        }
        // A v3 phone opts in before authentication, inside pinned TLS. Legacy clients still
        // send just the key. No status or journal data is returned before authentication.
        static bool Authenticate(Stream stream,string expected,bool remembered,out bool v3){
            int first=stream.ReadByte();v3=remembered && first=='!';
            if(v3)return Match(stream,"3|"+expected);
            return first==expected[0] && Match(stream,expected.Substring(1));
        }
        void Reconcile(SslStream tls,StreamWriter writer){
            var frame=requests.Snapshot(pin);if(frame==null)return;
            writer.WriteLine(frame);
            if((Reply(tls)&8)!=0)throw new IOException();
            var data=new StringBuilder();int b;
            while((b=tls.ReadByte())!='\n'){
                if(b<0 || data.Length>=30)throw new IOException();
                data.Append((char)b);
            }
            var fields=data.ToString().Split('|');int n;
            if(fields.Length!=3)throw new IOException();
            foreach(string f in fields)if(!int.TryParse(f,out n) || n<0 || n>16384)throw new IOException();
            report("通知集合核对 · 手机缺失 "+fields[0]+" · 额外 "+fields[1]+" · 未确认 "+fields[2]+" · 不自动清理");
        }
        void Exchange(TcpClient client,SslStream tls,StreamWriter writer,bool v3){
            using(var q=new BlockingCollection<Delivery>(12)){
                lock(pairingLock){
                    if(closed || current!=client)return;
                    Restrictions=0;channel=q;
                }
                int previous=-1;
                bool probed=v3,scoped=v3,added=false,deferred=false;
                Delivery item=null;
                try{
                    report(requests.Unavailable?"手机已连接 · 通知账本不可用，暂停定向提醒与撤销":"手机已连接");
                    if(v3)Reconcile(tls,writer);
                    var heartbeat=System.Diagnostics.Stopwatch.StartNew();
                    while(!closed && current==client){
                        if(Remembered && requests.Unavailable && requests.Recover(Environment.TickCount)){
                            report("通知账本已恢复");if(v3)Reconcile(tls,writer);
                        }
                        // Keep incompatible retirements durable but never let them prevent
                        // subsequent legacy DROP operations, including newly enqueued ones.
                        string token=Remembered?requests.Next(pin,!deferred):null;
                        if(token!=null && (!probed || scoped)){
                            if(!probed){writer.WriteLine("PING");scoped=(Reply(tls)&8)!=0;probed=true;}
                            if(!scoped){report("旧版手机 · 无法撤销过期提醒");continue;}
                            if(token.StartsWith("x")){
                                if(!v3){report("旧版连接 · 无法核对新版通知");deferred=true;continue;}
                                long order=requests.Sequence();if(order==0)continue;
                                writer.WriteLine("N3|"+order+"|D|"+token);
                            }else writer.WriteLine("DROP|"+token);
                            if((Reply(tls)&8)!=0)break;
                            requests.Acknowledged(token);report("手机已请求系统撤销对应提醒 · 不代表回复已被采纳");continue;
                        }
                        if(!q.TryTake(out item,500)){
                            if(client.Client.Poll(0,SelectMode.SelectRead) && client.Client.Available==0)break;
                            if(heartbeat.ElapsedMilliseconds<12000 && !listener.Pending())continue;
                        }
                        // Bit 3 on a PING only (no delivery to reject) advertises WAIT/DROP.
                        if(Remembered && item!=null && item.NoticeId!=0 && !probed){
                            writer.WriteLine("PING");scoped=(Reply(tls)&8)!=0;probed=true;
                            report(scoped?"旧版手机 · 不支持主动再次提醒或集合核对":"旧版手机 · 不支持自动撤销、再次提醒去重或集合核对");
                        }
                        lock(pairingLock){
                            if(closed || current!=client)break;
                            added=false;
#if R48
                        if(item!=null && !v3){item.Unsupported();report("仅支持试用版有序通知");item=null;continue;}
#endif
                            if(item!=null && item.Again && !scoped && requests.Tracked(item.NoticeId,pin)){
                                item.Unsupported();report(item.Describe());item=null;continue;
                            }
                            if(item!=null && item.NoticeId!=0 && scoped && item.State==Receipt.Queued){
                                item.WireId=requests.Reserve(item.NoticeId,pin,out added,v3);
                                if(item.Again && (!v3 || added || item.WireId!=null && !item.WireId.StartsWith("x"))){
                                    if(added)requests.NotSent(item.WireId);
                                    item.Unsupported();report(item.Describe());item=null;continue;
                                }
                                if(v3 && item.WireId!=null){
                                    if(!item.WireId.StartsWith("x") || !added && !item.Again){
                                        item.Unsupported();report(item.Describe());item=null;continue;
                                    }
                                    long seq=item.Again?requests.Sequence():Convert.ToInt64(item.WireId.Substring(1,15),16);
                                    if(seq==0)item.WireId=null;
                                    else item.Operation="N3|"+seq+"|"+(item.Again?"R":"W")+"|"+item.WireId+"|";
                                }
                                if(item.WireId==null){
                                    item.Block(requests);report(item.Describe());item=null;continue;
                                }
                            }
                            if(item!=null && !item.Start(Environment.TickCount)){
                                if(added)requests.NotSent(item.WireId);
                                report(item.Describe());item=null;continue;
                            }
                        }
                        heartbeat.Restart();writer.WriteLine(item==null?"PING":item.Frame);
                        if(item!=null){item.Sent();report(item.Describe());}
                        if(!Match(tls,"ACK"))break;
                        int flags=0;
                        if(Remembered){
                            flags=tls.ReadByte()-'A';
                            if(flags<0 || flags>15 || tls.ReadByte()!='\n')break;
                        }
                        Restrictions=flags&7;
                        if(item!=null){
                            item.Acknowledge(Remembered,flags);
                            if(added && item.State==Receipt.Rejected)requests.NotSent(item.WireId);
                            report(item.Describe(flags));item=null;
                        }else if(Remembered && previous!=Restrictions)report("手机已连接"+Delivery.Limits(Restrictions));
                        previous=Restrictions;
                    }
                }finally{
                    lock(pairingLock){channel=null;}
                    if(item!=null){item.Disconnect();report(item.Describe());}
                    while(q.TryTake(out item)){item.Disconnect();report(item.Describe());}
                    if(!closed)report("手机已断开，等待重连");
                }
            }
        }
        void Run(){
            try{while(!closed){
                bool established=false;
                try{using(var client=listener.AcceptTcpClient()){
                    lock(pairingLock){if(closed)break;current=client;}
                    var ip=((IPEndPoint)client.Client.RemoteEndPoint).Address;
                    if(!Private(ip) && !IPAddress.IsLoopback(ip))continue;
                    using(var tls=new SslStream(client.GetStream(),false)){
                        tls.ReadTimeout=tls.WriteTimeout=6000;
                        tls.AuthenticateAsServer(cert,false,SslProtocols.Tls12,false);
                        bool v3;if(!Authenticate(tls,key,Remembered,out v3))continue;
                        lock(pairingLock){
                            if(closed)break;
                            if(current!=client)continue;
                            if(pendingProfile!=null){
                                profile.Save(pendingProfile);pendingProfile=null;
                            }
                            Paired=true;
                        }
                        var writer=new StreamWriter(tls,new UTF8Encoding(false)){AutoFlush=true,NewLine="\n"};
                        writer.WriteLine("OK");established=true;Exchange(client,tls,writer,v3);
                    }
                }}catch(Exception){if(!closed && !established && current!=null)report("连接失败，请检查配对或重试");}
                finally{current=null;}
            }}finally{cert.Dispose();}
        }
        public void Dispose(){lock(pairingLock){closed=true;}listener.Stop();ResetConnection();}
    }
#if R48
    static class TrialQr {
#else
    partial class Probe {
        readonly PhoneRequests phoneRequests;
        Lan lan;
        readonly PairStore profile;
        void StartLan(IPAddress address,bool remember){
            Lan instance=null;
            instance=new Lan(address,delegate(string msg){
                try{if(!exiting)BeginInvoke(new Action(delegate{if(instance==lan)Status(msg);}));}
                catch(InvalidOperationException){}
            },remember?profile:null,phoneRequests);
            lan=instance;restoreOnChange=remember;networkTimer.Stop();retryIndex=0;
            Status(address==null?"已恢复配对，等待手机":"等待手机扫码");
        }
        internal void RestorePair(){
            if(!profile.Exists || lan!=null || suspended || exiting)return;
            networkTimer.Stop();
            try{StartLan(null,true);}
            catch(Exception ex){
                bool temporary=ex is SocketException || ex is System.Net.NetworkInformation.NetworkInformationException
                    || (ex is IOException && !(ex is EndOfStreamException));
                if(temporary && restoreOnChange && retryIndex<RetryDelays.Length){
                    networkTimer.Interval=RetryDelays[retryIndex++];networkTimer.Start();
                    Status("原网络暂不可用，"+(networkTimer.Interval/1000)+" 秒后重试原地址");
                }else Status("配对未恢复，请检查原网卡、地址或端口");
            }
        }
#endif
        internal static Bitmap PairBitmap(string value){
            using(var gen=new QRCoder.QRCodeGenerator())using(var data=gen.CreateQrCode(value,QRCoder.QRCodeGenerator.ECCLevel.M))using(var qr=new QRCoder.QRCode(data))return qr.GetGraphic(8);
        }
    }
}
