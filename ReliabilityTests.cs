// Standalone test executable. Sessions use only 127.0.0.1 and temporary test profiles.
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;

namespace PawPing {
    // Drive the same UI-thread handler as the product, with a virtual clock and no external windows.
    partial class Probe {
        internal PhoneRequests TestRequests {get{return phoneRequests;}}
        internal void TestSample(Lan link,int index,Signal state,int sec){
            tray.Visible=false;lan=link;rules.Always=true;
            ApplyReading(index,new Reading(state,"fixture",(IntPtr)(index+1),Prompt.Question),sec*1000L,new Activity(1,0),true,sec*1000L);
        }
        internal static void VerifyReminders(string folder,Lan server,Action<string> receive){
            using(var f=new Probe(false,true,folder)){
                f.tray.Visible=false;f.lan=server;
                try{
                    f.rules.Always=true;f.rules.Repeat=true;f.rules.RepeatMinutes=1;
                    Action<int,Signal,int> sample=(i,s,sec)=>{
                        var reading=new Reading(s,"fixture",(IntPtr)(i+1),Prompt.Question);
                        f.ApplyReading(i,reading,sec*1000L,new Activity(1,0),true,sec*1000L);
                    };
                    for(int sec=0;sec<=46;sec+=2){
                        sample(0,sec<40?Signal.Busy:Signal.Idle,sec);
                        if(sec==44 && !f.mergeTimer.Enabled)throw new Exception("finish did not arm merge timer");
                        sample(1,sec<42?Signal.Busy:Signal.Idle,sec);
                    }
                    if(f.mergeTimer.Enabled)throw new Exception("merge timer left running");
                    receive("PawPing|均已恢复空闲：ChatGPT 00:00:40、Cherry Studio 00:00:42");
                    for(int sec=48;sec<=92;sec+=2){
                        sample(0,sec<88?Signal.Busy:Signal.Idle,sec);sample(1,Signal.Busy,sec);
                    }
                    sample(1,Signal.Waiting,93);
                    receive("Cherry Studio|有问题等你回答");
                    receive("ChatGPT|已恢复空闲，请查看结果 · 00:00:40");
                    for(int sec=94;sec<=154;sec+=2)sample(1,Signal.Waiting,sec);
                    receive("Cherry Studio|再次提醒：有问题等你回答");
                    for(int sec=156;sec<=222;sec+=2)sample(1,Signal.Waiting,sec);
                    sample(1,Signal.Busy,224);sample(1,Signal.Waiting,226);
                    receive("Cherry Studio|有问题等你回答");
                    f.rules.Always=false;
                    for(int sec=228;sec<=274;sec+=2){
                        var r=new Reading(sec<268?Signal.Busy:Signal.Idle,"fixture",(IntPtr)1);
                        f.ApplyReading(0,r,sec*1000L,new Activity((uint)sec,0),true,sec*1000L);
                    }
                    // A marker makes an extra delivery fail immediately instead of relying on a quiet socket timeout.
                    f.SendNotice(null,"PawPing","mark","end");receive("PawPing|end");
                    if(!server.OriginalNetwork())throw new Exception("missing loopback adapter");
                    f.DetachNetwork();
                    if(f.lan!=null || !f.restoreOnChange)throw new Exception("original listener not detached");
                    // Hold the exact loopback port during simulated wake. Do not alter Windows networking.
                    var busy=new TcpListener(IPAddress.Loopback,int.Parse(server.Pair.Split('|')[2]));
                    try{
                        busy.Start();
                        foreach(int delay in new[]{5000,15000,30000,60000}){
                            f.CheckNetwork();
                            if(f.lan!=null || !f.networkTimer.Enabled || f.networkTimer.Interval!=delay)throw new Exception("missing bounded retry");
                        }
                        f.CheckNetwork();
                        if(f.networkTimer.Enabled || f.lan!=null)throw new Exception("retry budget not exhausted");
                        f.PowerChanged(true);f.PowerChanged(false);f.CheckNetwork();
                        if(!f.networkTimer.Enabled || f.networkTimer.Interval!=5000)throw new Exception("resume did not reset retry budget");
                    }finally{busy.Stop();}
                    f.CheckNetwork();
                    if(f.lan==null || !f.lan.Paired || server.Pair!=f.lan.Pair || f.networkTimer.Enabled)throw new Exception("expected original loopback binding");
                    Console.WriteLine("PASS port busy: bounded backoff, reset on wake, reuse original port only");
                    f.RevokePair();f.CheckNetwork();
                    if(f.lan!=null || f.restoreOnChange || f.profile.Exists)throw new Exception("revoked profile reopened");
                    Console.WriteLine("PASS simulated network loss, exact address and port restored, no reopen after revocation");
                }finally{
                    f.lan=null;f.tray.ContextMenuStrip.Dispose();f.tray.Dispose();
                }
            }
        }
    }
    static class ReliabilityTests {
        static void Require(bool ok,string label){if(!ok)throw new InvalidOperationException(label);}
        static void Wait(Func<bool> done,string label,int timeout=4000){Require(SpinWait.SpinUntil(done,timeout),label);}
        static void Pass(string label){Console.WriteLine("PASS "+label);}

        // Seven days, two independent rounds, 2 s per tick, one scenario per minute per app.
        // Check each round against its own expected outcomes, not just the final totals.
        static void Week(){
            int samples=0,completed=0,prompts=0;
            var rounds=new[]{new Round(),new Round()};var deferred=new[]{new Pending(),new Pending()};
            var rules=new ReminderSettings{Merge=false}; // isolate per-client counts; paired runs are checked separately
            const int minutes=7*24*60;
            for(int minute=0;minute<minutes;minute++){
                int[] ends={0,0},sent={0,0},questions={0,0};
                for(int step=0;step<30;step++)for(int i=0;i<2;i++){
                    int mode=(minute+3*i)%8;
                    if(mode==6 && step>=13 && step<20)continue; // gap across sleep
                    long now=minute*60000L+step*2000;
                    var state=step<20?Signal.Busy:Signal.Idle;Prompt request=Prompt.None;
                    if(mode==1 && step>=4 && step<10)request=step<7?Prompt.Approval:Prompt.Question;
                    if(mode==2 && step>=4 && step<10)request=Prompt.Question;
                    if(mode==5 && (step==18 || step==19))request=Prompt.Approval;
                    if(request!=Prompt.None)state=Signal.Waiting;
                    if(mode==3 && step==19 || mode==7 && step==9)state=Signal.Unknown;
                    if(mode==7 && step==5)state=Signal.Idle;
                    var r=new Reading(state,"",(IntPtr)(i+1),request);
                    if(mode==4 && step>=18)r.Selection="changed";
                    var t=rounds[i];t.Update(r,now);samples++;
                    if(t.Notify && t.Elapsed>=30000)ends[i]++;
                    bool away=mode!=7 || step>=26;
                    var input=new Activity(1,away?100u:45u);int delay;
                    deferred[i].Observe(t,false,input,rules,now);
                    if((Pending.Due(deferred,rounds,input,rules,now,out delay)&(1<<i))!=0){
                        Require(step==(mode==7?26:22),"premature or late completion");sent[i]++;
                        deferred[i].Submitted(null,false);
                    }
                    if(t.NeedsPhone(away) && !(mode==2 && step<7)){
                        Require(state==Signal.Waiting && t.Request==request,"stale request");
                        var notice=new Delivery("Test","prompt","sample",0);t.MarkQueued(notice);
                        notice.Start(1);notice.Sent();notice.Acknowledge(true,0);questions[i]++;
                    }
                }
                for(int i=0;i<2;i++){
                    int mode=(minute+3*i)%8;
                    int expected=mode<3 || mode==7?1:0,expectedPrompts=mode==1?2:mode==2 || mode==5?1:0;
                    Require(ends[i]==expected && sent[i]==expected && questions[i]==expectedPrompts,"unexpected count in scenario "+mode+" at minute "+minute);
                    completed+=sent[i];prompts+=questions[i];
                }
            }
            Pass("simulated 7 days: "+(minutes*2)+" rounds, "+samples+" samples, "+completed+" completions, "+prompts+" approval/question attempts");
        }

        // A local test client controls exactly when each ACK arrives. Never print pairing contents.
        sealed class Peer:IDisposable {
            readonly TcpClient socket=new TcpClient();
            readonly SslStream tls;
            readonly StreamReader reader;
            readonly StreamWriter writer;
            readonly bool detailed;
            public Peer(Lan server){
                Require(IPAddress.IsLoopback(server.Address),"loopback only");
                string[] pair=server.Pair.Split('|');detailed=server.Remembered;
                socket.Connect(IPAddress.Loopback,int.Parse(pair[2]));
                tls=new SslStream(socket.GetStream(),false,delegate(object sender,X509Certificate cert,X509Chain chain,SslPolicyErrors errors){
                    using(var hash=SHA256.Create())return Convert.ToBase64String(hash.ComputeHash(cert.GetRawCertData()))==pair[3];
                });
                tls.ReadTimeout=18000;tls.WriteTimeout=5000;tls.AuthenticateAsClient("PawPing",null,SslProtocols.Tls12,false);
                reader=new StreamReader(tls,Encoding.UTF8);
                writer=new StreamWriter(tls,new UTF8Encoding(false)){AutoFlush=true,NewLine="\n"};
                writer.WriteLine(pair[4]);Require(reader.ReadLine()=="OK","test connection setup");
                Wait(()=>server.Connected,"publish channel");
            }
            public string ExpectRequest(string app){
                var parts=reader.ReadLine().Split('|');
                Require(parts.Length==4 && parts[0]=="WAIT" && parts[1].Length==32 && parts[2]==app && parts[3]=="有问题等你回答","scoped request");
                return parts[1];
            }
            public void Expect(string line){Require(reader.ReadLine()==line,"wrong message, order or unexpected replay");}
            public void Ack(int flags){writer.WriteLine(detailed?"ACK\n"+(char)('A'+flags):"ACK");}
            public void PartialAck(){writer.WriteLine("ACK");}
            public void Dispose(){tls.Dispose();socket.Close();}
        }
        static Delivery Submit(Lan server,string text){
            var d=new Delivery("ChatGPT","测试",text);Require(server.Submit(d)==Submission.Accepted,"enqueue "+text);return d;
        }
        static void Transport(string folder){
            var reports=new ConcurrentQueue<string>();
            var store=new PairStore(Path.Combine(folder,"fixture.bin"));
            using(var server=new Lan(IPAddress.Loopback,reports.Enqueue,store)){
                Require(!server.Send("PawPing","offline"),"offline accepted");
                Delivery first,second;
                var round=new Round();round.Update(new Reading(Signal.Waiting,"",(IntPtr)3),0);
                using(var peer=new Peer(server)){
                    first=Submit(server,"one");peer.Expect(first.Line);
                    second=Submit(server,"two");round.MarkQueued(second);
                    for(int n=0;n<11;n++)Submit(server,"queued"+n);
                    Require(server.Submit(new Delivery("PawPing","test","overflow"))==Submission.Full,"bounded queue");
                    peer.PartialAck(); // No PP2 status byte; do not accept as success.
                }
                Wait(()=>!server.Connected && first.State==Receipt.Unknown && second.State==Receipt.Dropped,"disconnect outcomes");
                Require(round.NeedsPhone(true) && !first.SafeToRetry && second.SafeToRetry,"retry only unsent");
                Pass("bounded queue, incomplete ACK and disconnect before write");
                using(var peer=new Peer(server)){
                    var retry=Submit(server,"still waiting");round.MarkQueued(retry);peer.Expect(retry.Line);
                    var withdrawn=Submit(server,"withdraw");withdrawn.Cancel();
                    var expired=new Delivery("ChatGPT","old","old",unchecked(Environment.TickCount-11000));
                    Require(server.Submit(expired)==Submission.Accepted,"insert expired sample");
                    var activity=Sensor.LastActivity();
                    var stale=new Delivery("PawPing","old input","stale"){RequiredInput=unchecked(activity.Input.GetValueOrDefault()-60000u)};
                    Require(server.Submit(stale)==Submission.Accepted,"queue previous input stamp");
                    var live=Submit(server,"new");peer.Ack(6);peer.Expect(live.Line);
                    Require(stale.State==Receipt.Cancelled,"last input must be checked again at write time");
                    Require(retry.State==Receipt.Submitted && !round.NeedsPhone(true) && server.Restrictions==6,"normal receipt with restrictions");
                    Require(withdrawn.State==Receipt.Cancelled && expired.State==Receipt.Expired,"old queue entries must not be sent");
                    peer.Ack(9);Wait(()=>live.State==Receipt.Rejected,"phone not posted");
                    Wait(()=>Array.Exists(reports.ToArray(),s=>s.Contains(live.Tag) && s.Contains("未提交通知") && s.Contains("通知关闭")),"receipt matches message tag");
                    Pass("no stale replay, cancellation, expiry, restrictions and rejected notification");
                    peer.Expect("PING");peer.Ack(0);Wait(()=>server.Restrictions==0,"heartbeat clears restrictions");
                    var timeout=Submit(server,"no ack");peer.Expect(timeout.Line);
                    Wait(()=>timeout.State==Receipt.Unknown && !server.Connected,"unacknowledged timeout",10000);
                    Pass("real heartbeat and six-second lost-ACK timeout");
                }
                using(var peer=new Peer(server)){
                    var inFlight=Submit(server,"suspend");peer.Expect(inFlight.Line);var pending=Submit(server,"queued before sleep");
                    server.ResetConnection();Wait(()=>inFlight.State==Receipt.Unknown && pending.State==Receipt.Dropped,"reset connection outcomes");
                }
                for(int i=0;i<8;i++){
                    using(var peer=new Peer(server)){
                        for(int m=0;m<10;m++){
                            var item=Submit(server,"round "+i+"-"+m);peer.Expect(item.Line);peer.Ack(m%8);
                            Wait(()=>item.State==Receipt.Submitted,"round trip");
                        }
                    }
                    Wait(()=>!server.Connected,"disconnected");
                }
                Pass("socket reset, eight consecutive reconnects and 80 ordered TLS receipts");
            }
            using(var temporary=new Lan(IPAddress.Loopback,reports.Enqueue))using(var peer=new Peer(temporary)){
                var item=Submit(temporary,"temporary");peer.Expect(item.Line);peer.Ack(0);
                Wait(()=>item.State==Receipt.Received,"PP1 ACK");
                Require(!item.Describe().Contains("已提交"),"legacy ACK must not claim a system notification");
                Pass("PP1 receipt distinguished from PP2 system submission");
            }
        }
        static void ScopedPipeline(string folder){
            using(var f=new Probe(false,true,folder))
            using(var server=new Lan(IPAddress.Loopback,delegate{},new PairStore(Path.Combine(folder,"scoped.bin")),f.TestRequests)){
                string a,b;
                using(var peer=new Peer(server)){
                    f.TestSample(server,0,Signal.Waiting,0);peer.Expect("PING");peer.Ack(8);
                    a=peer.ExpectRequest("ChatGPT");peer.Ack(0);
                    f.TestSample(server,1,Signal.Waiting,1);b=peer.ExpectRequest("Cherry Studio");peer.Ack(0);
                    Require(a!=b,"unique tokens");
                    f.TestSample(server,0,Signal.Unknown,2);
                    Submit(server,"barrier");peer.Expect("ChatGPT|barrier");peer.Ack(0);
                    f.TestSample(server,0,Signal.Busy,3);peer.Expect("DROP|"+a);peer.Ack(0);
                    Submit(server,"sync");peer.Expect("ChatGPT|sync");peer.Ack(0);
                }
                Wait(()=>!server.Connected,"offline prior to resolution");
                foreach(int t in new[]{4,6,8})f.TestSample(server,1,Signal.Idle,t);
                using(var peer=new Peer(server)){
                    peer.Expect("PING");peer.Ack(8);peer.Expect("DROP|"+b);peer.Ack(0);
                    Submit(server,"done");peer.Expect("ChatGPT|done");peer.Ack(0);
                }
                Pass("scoped PP2 TLS: distinct tokens, unknown retained, only A retired, offline B reconciled");
            }
        }
        static void Pipeline(string folder){
            int received=0;
            using(var server=new Lan(IPAddress.Loopback,delegate(string msg){
                if(msg.StartsWith("手机已提交系统通知"))Interlocked.Increment(ref received);
            },new PairStore(Path.Combine(folder,"pair.bin"))))using(var peer=new Peer(server)){
                int expected=0;
                Probe.VerifyReminders(folder,server,delegate(string line){
                    if(expected==1){peer.Expect("PING");peer.Ack(0);} // Old PP2 explicitly lacks scoped support.
                    peer.Expect(line);peer.Ack(0);expected++;
                    Wait(()=>Volatile.Read(ref received)==expected,"missing full receipt");
                });
                Require(expected==6,"unexpected notice count");
                Pass("sampling to real TLS: one merged finish, immediate prompt, one follow-up, new round and foreground silence");
            }
        }
        static void Downgrade(string folder){
            var ledger=new PhoneRequests();
            using(var server=new Lan(IPAddress.Loopback,delegate{},new PairStore(Path.Combine(folder,"mixed.bin")),ledger)){
                bool added;var pin=server.NoticeScope;
                var head=ledger.Reserve(1,pin,out added,true);
                var old=ledger.Track(2,pin);ledger.Retire(1);ledger.Retire(2);
                using(var peer=new Peer(server)){
                    peer.Expect("PING");peer.Ack(8);peer.Expect("DROP|"+old);peer.Ack(0);
                    Wait(()=>ledger.Count==1,"legacy behind ordered");
                    var later=ledger.Track(3,pin);ledger.Retire(3);
                    peer.Expect("DROP|"+later);peer.Ack(0);Wait(()=>ledger.Count==1,"later legacy");
                    Require(ledger.Next(pin)==head,"ordered still pending");
                }
                Wait(()=>!server.Connected,"legacy disconnected");
                ledger.Reserve(4,pin,out added,true);
                using(var peer=new Peer(server)){
                    peer.Expect("PING");peer.Ack(0);
                    var repeat=new Delivery("ChatGPT","test","repeat"){NoticeId=4,Again=true};
                    Require(server.Submit(repeat)==Submission.Accepted,"repeat queued");
                    var barrier=Submit(server,"barrier");peer.Expect(barrier.Line);peer.Ack(0);
                    Require(repeat.State==Receipt.Unsupported,"ordered repeat must not become generic");
                }
                Pass("mixed pending drops: compatible tail and later DROP drain, ordered retained; no generic fallback repeat");
            }
        }
        static void CapacityRecovery(string folder){
            var ledger=new PhoneRequests();
            var wait=new Reading(Signal.Waiting,"fixture",(IntPtr)1,Prompt.Question){Selection="a",ProcessId=1};
            using(var server=new Lan(IPAddress.Loopback,delegate{},new PairStore(Path.Combine(folder,"limit.bin")),ledger))
            using(var peer=new Peer(server)){
                string pin=server.Pair.Split('|')[3];
                for(long id=1000000;id<1001024;id++)Require(ledger.Track(id,pin)!=null,"fill ledger");
                var rounds=new[]{new Round(),new Round(),new Round(),new Round()};
                foreach(var t in rounds){
                    t.Update(wait,0);
                    var d=new Delivery("ChatGPT","test","有问题等你回答"){NoticeId=t.NoticeId};
                    t.MarkQueued(d);Require(server.Submit(d)==Submission.Accepted,"admission");
                    if(t==rounds[0]){peer.Expect("PING");peer.Ack(8);}
                    Wait(()=>d.State==Receipt.Blocked,"full");Require(!t.NeedsPhone(true),"no polling resend");
                }
                rounds[2].Update(new Reading(Signal.Busy,"fixture",(IntPtr)1){Selection="a",ProcessId=1},1);
                rounds[3].Update(new Reading(Signal.Idle,"fixture",(IntPtr)1){Selection="b",ProcessId=1},1);
                for(int i=0;i<2;i++){
                    var t=rounds[i];ledger.Retire(1000000+i);string old=ledger.Next(pin);
                    peer.Expect("DROP|"+old);peer.Ack(0);Wait(()=>ledger.Room,"release");
                    t.Update(wait,2+i);Require(t.HasRequest && !t.NeedsPhone(false) && t.NeedsPhone(true),"re-evaluate on eligible sample");
                    var sent=new Delivery("ChatGPT","test","有问题等你回答"){NoticeId=t.NoticeId};
                    Require(server.Submit(sent)==Submission.Accepted,"admit recovered");t.MarkQueued(sent);
                    peer.ExpectRequest("ChatGPT");peer.Ack(0);Wait(()=>sent.State==Receipt.Submitted,"submitted");
                    Require(!t.NeedsPhone(true) && !ledger.Room,"no duplicate");
                }
                Require(!rounds[2].NeedsPhone(true) && !rounds[3].NeedsPhone(true),"expired and switched requests stay closed");
                Pass("1024 full -> free -> one scoped TLS submission per eligible wait; expired and switched suppressed");
            }
            // Construct a full old journal without doing 1024 physical flushes. The
            // production reader, counters, re-open and subsequent changes are real.
            string fullPath=Path.Combine(folder,"full.bin");string retired=Guid.NewGuid().ToString("N");
            using(var data=new MemoryStream())using(var w=new BinaryWriter(data)){
                w.Write("PP-notices/1");w.Write(1025L);w.Write(1024);
                for(int i=0;i<1024;i++){
                    w.Write("pin");w.Write(i==0?retired:Guid.NewGuid().ToString("N"));w.Write(i==0);
                }
                w.Flush();File.WriteAllBytes(fullPath,ProtectedData.Protect(data.ToArray(),null,DataProtectionScope.CurrentUser));
            }
            var full=new PhoneRequests(fullPath);Require(!full.Room && full.Track(333,"pin")==null,"full before restart");
            full=new PhoneRequests(fullPath);Require(!full.Room && full.Next("pin")==retired,"full after restart");
            full.Acknowledged(retired);full=new PhoneRequests(fullPath);
            Require(full.Room && full.Count==1023 && full.Next("pin")==null,"no inferred closure or blocked replay");
            bool added;string first=full.Reserve(333,"pin",out added,true);
            Require(added && first.StartsWith("x") && full.Snapshot("pin").Contains("A"+first),"ordered admission");
            long seq=full.Sequence();full=new PhoneRequests(fullPath);
            Require(full.Snapshot("pin").Contains("U"+first) && full.Sequence()>seq && full.Snapshot("other").EndsWith("|1|0|"),"ordered journal restart and pairing scope");
            Pass("full ledger reopened: free only acknowledged DROP, no blocked replay, retained identities unknown and sequence advances");
            var available=new PhoneRequests();var round=new Round();round.Update(wait,0);
            for(int i=0;i<4;i++){
                var item=new Delivery("ChatGPT","test","test");round.MarkQueued(item);item.Block(available);
                Require(round.NeedsPhone(true)==(i<3),"bounded after competing admissions");
            }
            var uncertain=new Delivery("ChatGPT","test","test");uncertain.Start(Environment.TickCount);uncertain.Disconnect();round.MarkQueued(uncertain);
            Require(!round.NeedsPhone(true),"ambiguous send never retried");
            string file=Path.Combine(folder,"transient.bin");var disk=new PhoneRequests(file);
            var live=new Round();live.Update(wait,0);var blocked=new Delivery("ChatGPT","test","test");live.MarkQueued(blocked);
            using(new FileStream(file+".lock",FileMode.Create,FileAccess.ReadWrite,FileShare.None)){
                Require(disk.Track(10,"test")==null && disk.Unavailable,"locked disk");blocked.Block(disk);
                Require(!live.NeedsPhone(true) && !disk.Recover(0),"no blind storage retry");
            }
            Require(!disk.Recover(1000) && disk.Recover(15000) && live.NeedsPhone(true),"backoff and recovered disk");
            Require(new PhoneRequests(file).Count==0,"never sent requests not replayed after restart");
            Pass("bounded retries, uncertain delivery retained, storage recovery only after successful durable write");
        }
        static void Ledger(string folder){
            foreach(int n in new[]{1,2,127,128,129,256,1000,1024}){
                var records=new PhoneRequests();string first=records.Track(1,"one");
                for(int i=2;i<=n;i++)Require(records.Track(i,"one")!=null,"admit");
                Require(first!=null && records.Track(1,"one")==first && records.Count==n,"idempotent");
                if(n==1024)Require(records.Track(1025,"one")==null,"backpressure");
                records.Retire(1);Require(records.Next("one")==first && records.Next("two")==null,"pin isolated");
                records.Acknowledged("unknown");Require(records.Count==n,"unknown ACK");
                records.Acknowledged(first);records.Acknowledged(first);
                Require(records.Count==n-1 && records.Track(n+1,"one")!=null,"recycle ACK");
                Pass("ledger first DROP retained n="+n);
            }
            string path=Path.Combine(folder,"journal.bin");
            var psi=new System.Diagnostics.ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location,"--seed \""+path+"\""){UseShellExecute=false};
            using(var child=System.Diagnostics.Process.Start(psi))Require(child.WaitForExit(15000) && child.ExitCode==0,"seed process");
            var r=new PhoneRequests(path);var token=r.Next("one");
            Require(r.Count==2 && token!=null && r.Next("two")==null,"restart");
            Require(r.Track(1,"one")!=token && r.Count==3,"counter reuse");
            r.Retire(2);Require(r.Next("one")==token,"lost ACK");r.Acknowledged(token);
            r=new PhoneRequests(path);Require(r.Count==2 && r.Next("one")==null,"no inferred closure");
            File.WriteAllBytes(path,new byte[]{1,2});r=new PhoneRequests(path);
            Require(r.Unavailable && r.Track(1,"one")==null && new FileInfo(path).Length==2,"corruption fails closed");
            Pass("real child process restart: pending DROP, unknown preserved, reused local IDs isolated, corrupt journal blocked");
        }
        static void Replay(string folder){
            string path=Path.Combine(folder,"replay.bin");var store=new PairStore(Path.Combine(folder,"replay.pair"));
            string token,pin;
            var journal=new PhoneRequests(path);
            using(var server=new Lan(IPAddress.Loopback,delegate{},store,journal))using(var peer=new Peer(server)){
                pin=server.Pair.Split('|')[3];
                var cancelled=new Delivery("ChatGPT","test","x"){NoticeId=1};cancelled.Cancel();server.Submit(cancelled);
                peer.Expect("PING");peer.Ack(8);
                server.Submit(new Delivery("ChatGPT","test","x",unchecked(Environment.TickCount-11000)){NoticeId=2});
                var rejected=new Delivery("ChatGPT","test","有问题等你回答"){NoticeId=3};server.Submit(rejected);
                peer.ExpectRequest("ChatGPT");peer.Ack(8);Submit(server,"barrier");peer.Expect("ChatGPT|barrier");peer.Ack(0);
                Require(journal.Count==0,"unsent reservations released");
                server.Submit(new Delivery("ChatGPT","test","有问题等你回答"){NoticeId=4});
                token=peer.ExpectRequest("ChatGPT");peer.Ack(0);journal.Retire(4);peer.Expect("DROP|"+token);
            }
            journal=new PhoneRequests(path);Require(journal.Next(pin)==token,"pending retry");
            using(var server=new Lan(null,delegate{},store,journal))using(var peer=new Peer(server)){
                peer.Expect("PING");peer.Ack(8);peer.Expect("DROP|"+token);peer.Ack(0);
                Wait(()=>journal.Count==0,"ACK freed");
            }
            Require(new PhoneRequests(path).Count==0,"ACK durable");
            Pass("TLS reconnect from disk: cancelled, expired, rejected, lost DROP ACK and scoped retry");
        }
        [STAThread] static int Main(string[] args){
            if(args.Length==2 && args[0]=="--seed"){
                var r=new PhoneRequests(args[1]);r.Track(1,"one");r.Track(2,"one");return r.Retire(1)?0:1;
            }
            var folder=Path.Combine(Path.GetTempPath(),"PawPing reliability "+Guid.NewGuid().ToString("N"));int preflight=SettingsFile.Preflight(folder);if(preflight!=0)return preflight;
            try{Downgrade(folder);CapacityRecovery(folder);Ledger(folder);Replay(folder);Week();Pipeline(folder);ScopedPipeline(folder);Transport(folder);return 0;}
            catch(Exception e){Console.Error.WriteLine("FAIL "+e.GetType().Name+": "+e.Message);return 1;}
            finally{Directory.Delete(folder,true);}
        }
    }
}
