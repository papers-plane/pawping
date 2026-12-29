using System;
using System.IO;
using System.Drawing;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Collections.Concurrent;
using System.Text;
using System.Threading;
using System.Windows.Forms;
namespace PawPing {
    sealed class Lan : IDisposable {
        readonly TcpListener listener;
        readonly X509Certificate2 cert;
        readonly string key;
        readonly Action<string> report;
        public readonly string Pair;
        volatile bool closed;
        volatile TcpClient current;
        volatile BlockingCollection<string> channel;
        public bool Connected {get{return channel!=null;}}
        public static bool Private(IPAddress address){
            byte[] b=address.GetAddressBytes();return b.Length==4 && (b[0]==10 || b[0]==192 && b[1]==168 || b[0]==172 && b[1]>=16 && b[1]<=31);
        }
        public Lan(IPAddress address,Action<string> status){
            report=status;
            byte[] random=new byte[32];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(random);
            key=Convert.ToBase64String(random);
            using(var rsa=new RSACng(2048)){
                var req=new CertificateRequest("CN=PawPing",rsa,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
                using(var c=req.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-10),DateTimeOffset.UtcNow.AddDays(30)))
                    cert=new X509Certificate2(c.Export(X509ContentType.Pfx));
            }
            listener=new TcpListener(address,0);listener.Start(3);
            using(var hash=SHA256.Create())Pair="PP1|"+address+"|"+((IPEndPoint)listener.LocalEndpoint).Port+"|"+Convert.ToBase64String(hash.ComputeHash(cert.RawData))+"|"+key;
            new Thread(Run){IsBackground=true}.Start();
        }
        public bool Send(string app,string text){var q=channel;return q!=null && q.TryAdd(app+"|"+text);}
        static bool Match(Stream stream,string expected){
            foreach(byte b in Encoding.ASCII.GetBytes(expected+"\n"))if(stream.ReadByte()!=b)return false;
            return true;
        }
        void Run(){
            try{while(!closed){
                try{using(var client=listener.AcceptTcpClient()){
                    current=client;if(closed)break;
                    var ip=((IPEndPoint)client.Client.RemoteEndPoint).Address;
                    if(!Private(ip) && !IPAddress.IsLoopback(ip))continue;
                    using(var tls=new SslStream(client.GetStream(),false)){
                        tls.ReadTimeout=tls.WriteTimeout=6000;
                        tls.AuthenticateAsServer(cert,false,SslProtocols.Tls12,false);
                        if(!Match(tls,key))continue;
                        var q=new BlockingCollection<string>(12);channel=q;
                        var writer=new StreamWriter(tls,new UTF8Encoding(false)){AutoFlush=true,NewLine="\n"};
                        writer.WriteLine("OK");report("手机已连接");
                        var heartbeat=System.Diagnostics.Stopwatch.StartNew();
                        while(!closed){
                            string line;bool sent=q.TryTake(out line,500);if(closed)break;
                            if(!sent){
                                // Detect a closed socket or a queued reconnect without increasing Wi-Fi heartbeat traffic.
                                if(client.Client.Poll(0,SelectMode.SelectRead) && client.Client.Available==0)break;
                                if(heartbeat.ElapsedMilliseconds<12000 && !listener.Pending())continue;
                            }
                            heartbeat.Restart();
                            writer.WriteLine(sent?line:"PING");
                            if(!Match(tls,"ACK"))break;
                            if(sent)report("手机已提交系统通知");
                        }
                    }
                }}catch(Exception){if(!closed && !Connected)report("连接失败，请检查配对或重试");}
                finally{current=null;if(channel!=null){channel=null;if(!closed)report("手机已断开，等待重连");}}
            }}finally{cert.Dispose();}
        }
        public void Dispose(){closed=true;listener.Stop();var c=current;if(c!=null)c.Close();var q=channel;if(q!=null)q.TryAdd("");}
    }
    partial class Probe {
        Lan lan;
        int awayLimit=90,minTime=30;
        bool always;
        readonly bool[] waitSent=new bool[2];
        readonly Button phone=new Button{Text="连接手机"};
        Label linkStatus;
        void Status(string s){
            phone.Text=lan==null?"连接手机":lan.Connected?"手机在线":"等待手机";
            if(linkStatus!=null)linkStatus.Text=s;
            note.Text=s+" · 不发送聊天内容";Log(s);
        }
        void Options(){
            using(var f=new Form{Text="PawPing · 局域网配对",Font=Font,AutoScaleMode=AutoScaleMode.None,StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(Px(400),Px(494)),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}){
                Action<Control,int,int,int,int> add=(c,x,y,w,h)=>{c.SetBounds(Px(x),Px(y),Px(w),Px(h));f.Controls.Add(c);};
                var ips=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};add(ips,14,12,196,32);
                foreach(var nic in NetworkInterface.GetAllNetworkInterfaces())if(nic.OperationalStatus==OperationalStatus.Up)
                    foreach(var a in nic.GetIPProperties().UnicastAddresses)if(Lan.Private(a.Address))ips.Items.Add(a.Address);
                if(ips.Items.Count>0)ips.SelectedIndex=0;
                var toggle=new Button();add(toggle,220,10,165,32);
                var qr=new PictureBox{SizeMode=PictureBoxSizeMode.Zoom};add(qr,80,51,240,240);
                linkStatus=new Label{TextAlign=ContentAlignment.MiddleCenter};add(linkStatus,6,294,388,28);
                var any=new CheckBox{Text="在电脑前也推送",Checked=always};add(any,16,325,365,28);
                any.CheckedChanged+=delegate{always=any.Checked;};
                var away=new NumericUpDown{Minimum=5,Maximum=3600,Value=awayLimit};var limit=new NumericUpDown{Minimum=1,Maximum=3600,Value=minTime};
                add(new Label{Text="离开秒数"},16,365,78,28);add(away,95,362,86,30);add(new Label{Text="短任务秒数"},200,365,95,28);add(limit,301,362,84,30);
                away.ValueChanged+=delegate{awayLimit=(int)away.Value;};limit.ValueChanged+=delegate{minTime=(int)limit.Value;muteShort.Text="忽略不足 "+minTime+" 秒的结束提醒";};
                var send=new Button{Text="发一条手机测试"};add(send,16,406,181,35);
                send.Click+=delegate{linkStatus.Text=lan!=null && lan.Send("PawPing","连接成功，可以接收提醒了。")?"等待手机确认":"手机未连接或队列已满";};
                var done=new Button{Text="回到监控",DialogResult=DialogResult.OK};add(done,208,406,177,35);
                add(new Label{Text="仅限可信内网，二维码请保密。停止或退出后需重扫。"},12,450,376,44);
                Action update=delegate{
                    if(qr.Image!=null){qr.Image.Dispose();qr.Image=null;}
                    ips.Enabled=lan==null;toggle.Text=lan==null?"开启局域网配对":"停止并撤销配对";
                    linkStatus.Text=lan==null?"选择电脑的内网地址，点击开启":lan.Connected?"手机已连接":"请使用手机 PawPing 扫码";
                    if(lan!=null){ips.SelectedItem=IPAddress.Parse(lan.Pair.Split('|')[1]);qr.Image=PairBitmap(lan.Pair);}
                };
                toggle.Click+=delegate{
                    if(lan!=null){lan.Dispose();lan=null;Status("已关闭局域网");}
                    else if(ips.SelectedItem!=null){
                        Lan instance=null;
                        try{instance=new Lan((IPAddress)ips.SelectedItem,delegate(string msg){try{if(!exiting)BeginInvoke(new Action(delegate{if(instance==lan)Status(msg);}));}catch(InvalidOperationException){}});lan=instance;Status("等待手机扫码");}
                        catch(Exception e){linkStatus.Text="无法开启："+e.GetType().Name;return;}
                    }else{linkStatus.Text="未找到内网 IPv4 地址";return;}
                    update();
                };
                update();f.ShowDialog(this);linkStatus=null;if(qr.Image!=null)qr.Image.Dispose();
            }
        }
        internal static Bitmap PairBitmap(string value){
            using(var gen=new QRCoder.QRCodeGenerator())using(var data=gen.CreateQrCode(value,QRCoder.QRCodeGenerator.ECCLevel.M))using(var qr=new QRCoder.QRCode(data))return qr.GetGraphic(8);
        }
    }
}
