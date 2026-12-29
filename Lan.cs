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
using System.Text;
using System.Threading;
namespace PawPing {
    sealed class Lan : IDisposable {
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
        public Lan(IPAddress address,Action<string> status,PairStore store){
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
        public void ResetConnection(){
            TcpClient client;
            lock(pairingLock){client=current;current=null;channel=null;}
            if(client!=null)client.Close();
        }
        static bool Match(Stream stream,string expected){
            foreach(byte b in Encoding.ASCII.GetBytes(expected+"\n"))if(stream.ReadByte()!=b)return false;
            return true;
        }
        void Exchange(TcpClient client,SslStream tls,StreamWriter writer){
            using(var q=new BlockingCollection<Delivery>(12)){
                lock(pairingLock){
                    if(closed || current!=client)return;
                    Restrictions=0;channel=q;
                }
                int previous=-1;
                Delivery item=null;
                try{
                    report("手机已连接");
                    var heartbeat=System.Diagnostics.Stopwatch.StartNew();
                    while(!closed && current==client){
                        if(!q.TryTake(out item,500)){
                            if(client.Client.Poll(0,SelectMode.SelectRead) && client.Client.Available==0)break;
                            if(heartbeat.ElapsedMilliseconds<12000 && !listener.Pending())continue;
                        }
                        lock(pairingLock){
                            if(closed || current!=client)break;
                            if(item!=null && !item.Start(Environment.TickCount)){
                                report(item.Describe());item=null;continue;
                            }
                        }
                        heartbeat.Restart();writer.WriteLine(item==null?"PING":item.Line);
                        if(item!=null){item.Sent();report(item.Describe());}
                        if(!Match(tls,"ACK"))break;
                        int flags=0;
                        if(Remembered){
                            flags=tls.ReadByte()-'A';
                            if(flags<0 || flags>15 || tls.ReadByte()!='\n')break;
                        }
                        Restrictions=flags&7;
                        if(item!=null){
                            item.Acknowledge(Remembered,flags);report(item.Describe(flags));item=null;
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
                        if(!Match(tls,key))continue;
                        lock(pairingLock){
                            if(closed)break;
                            if(current!=client)continue;
                            if(pendingProfile!=null){
                                profile.Save(pendingProfile);pendingProfile=null;
                            }
                            Paired=true;
                        }
                        var writer=new StreamWriter(tls,new UTF8Encoding(false)){AutoFlush=true,NewLine="\n"};
                        writer.WriteLine("OK");established=true;Exchange(client,tls,writer);
                    }
                }}catch(Exception){if(!closed && !established && current!=null)report("连接失败，请检查配对或重试");}
                finally{current=null;}
            }}finally{cert.Dispose();}
        }
        public void Dispose(){lock(pairingLock){closed=true;}listener.Stop();ResetConnection();}
    }
    partial class Probe {
        Lan lan;
        readonly PairStore profile;
        void StartLan(IPAddress address,bool remember){
            Lan instance=null;
            instance=new Lan(address,delegate(string msg){
                try{if(!exiting)BeginInvoke(new Action(delegate{if(instance==lan)Status(msg);}));}
                catch(InvalidOperationException){}
            },remember?profile:null);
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
        internal static Bitmap PairBitmap(string value){
            using(var gen=new QRCoder.QRCodeGenerator())using(var data=gen.CreateQrCode(value,QRCoder.QRCodeGenerator.ECCLevel.M))using(var qr=new QRCoder.QRCode(data))return qr.GetGraphic(8);
        }
    }
}
