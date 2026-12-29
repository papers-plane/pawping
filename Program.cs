using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace PawPing {
    partial class Probe : Form {
        static readonly string[] Apps = { "ChatGPT", "Cherry Studio" };
        readonly Round[] rounds = {new Round(),new Round()};
        readonly Pending[] pending = {new Pending(),new Pending()};
        readonly Label[] rows = new Label[2];
        readonly Label presence = new Label();
        readonly ListBox events = new ListBox();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly CheckBox muteShort = new CheckBox();
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly Label footer = new Label();
        volatile bool exiting;
        int revision;
        bool paused;
        public Probe() {
            Setup();
            pause.Click += delegate {
                paused = !paused; Interlocked.Increment(ref revision);
                pause.Text=paused?"继续监控":"暂停监控";
                for(int i=0;i<2;i++){rounds[i]=new Round();pending[i]=new Pending();waitSent[i]=false;rows[i].Text=paused?"已暂停":"重新采样中";}
                Log(paused?"监控已暂停":"重新监控，不补发旧通知");
            };
            pause.Name="PauseButton"; test.Name="TestButton";
            test.Click += delegate { Alert("测试", "本机通知测试，不是真实任务"); };
            tray.Icon=SystemIcons.Information; tray.Text="PawPing · 双击打开"; tray.Visible=true;
            var menu = new ContextMenuStrip(); menu.Items.Add("打开",null,delegate {Restore();});
            menu.Items.Add("退出",null,delegate {Close();}); tray.ContextMenuStrip=menu;
            tray.DoubleClick+=delegate {Restore();};
            Resize+=delegate {if(WindowState==FormWindowState.Minimized) Hide();};
            FormClosed+=delegate {exiting=true;if(lan!=null)lan.Dispose();tray.Visible=false;tray.Dispose();};
            Shown+=delegate {
                Log("开始检测 · 最小化到托盘，关闭窗口退出");
                for(int i=0;i<2;i++) {int index=i; var w=new Thread(new ThreadStart(delegate {Loop(index);}));
                    w.IsBackground=true;w.SetApartmentState(ApartmentState.MTA);w.Start();}
            };
        }
        void Restore(){Show();WindowState=FormWindowState.Normal;Activate();}
        void Log(string msg){events.Items.Insert(0,DateTime.Now.ToString("HH:mm:ss")+"    "+msg);if(events.Items.Count>100)events.Items.RemoveAt(100);}
        void Alert(string app,string message){tray.ShowBalloonTip(4000,"PawPing · "+app,message,ToolTipIcon.Info);Log(app+" · 已请求本机提醒："+message);}
        void Loop(int index) {
            int retries=0;
            while(!exiting){
                int id=Interlocked.CompareExchange(ref revision,0,0);
                if((id&1)==0){
                    var r=Sensor.Read(Apps[index]); long at=clock.ElapsedMilliseconds;
                    retries=r.State==Signal.Unknown && retries<2 ? retries+1 : 0;
                    try { Invoke(new Action(delegate {if(!exiting && id==revision) Apply(index,r,at);})); }
                    catch(InvalidOperationException){return;}
                }
                Thread.Sleep((id&1)==0 && retries>0 ? 450 : 1700);
            }
        }
        static readonly string[] Names={"未检测到","未知","空闲","工作中","等待确认","确认结束中","已回到空闲","重新检测中"};
        void Apply(int i,Reading r,long at){
            var t=rounds[i]; var before=t.State; t.Update(r,at);
            if(t.Switched) Log(Apps[i]+" · 选中项变化，重置计时");
            string name=Names[(int)t.State]; string app=Apps[i];
            string duration=TimeSpan.FromMilliseconds(t.Elapsed).ToString(@"hh\:mm\:ss");
            rows[i].Text=name+"   ·   "+duration+"   ·   "+r.Hint+"   ("+DateTime.Now.ToString("HH:mm:ss")+")";
            rows[i].ForeColor=t.State==Signal.Busy?Color.SeaGreen:t.State==Signal.Waiting?Color.DarkOrange:Color.FromArgb(50,70,89);
            if (before!=t.State && !(before==Signal.Ended && t.State==Signal.Idle)) Log(app+" · "+name+" · "+r.Hint+" · "+duration);
            var away=Sensor.AwaySeconds(); presence.Text="键鼠空闲 "+away+" 秒    ·    "+(away>=awayLimit?"可能已离开":"近期有操作");
            footer.Text="当前窗口   ·   约 2 秒采样   ·   缩放 "+Math.Round(dpi*100.0/96)+"%";
            bool eligible=t.Notify && (!muteShort.Checked || t.Elapsed>=minTime*1000L);
            bool active=Sensor.GetForegroundWindow()==r.Window;
            bool reset=t.Discontinuous || (t.State!=Signal.Idle && t.State!=Signal.Ended);
            bool remote=always || away>=awayLimit;
            bool send=pending[i].Check(eligible,reset,active,remote);
            if(t.Discontinuous || (t.State!=Signal.Waiting && t.State!=Signal.Recovering))waitSent[i]=false;
            bool waiting=t.State==Signal.Waiting && remote && !waitSent[i];
            if(waiting)waitSent[i]=true;
            if(!send && !waiting && !t.WaitingNotice && !eligible)return;
            string text=(waiting || t.WaitingNotice)?(r.Hint=="等待回答"?"有问题等你回答":"可能正在等待授权，请查看"):"已恢复空闲，请查看结果 · "+duration;
            if(send || waiting){
                if(lan!=null) Log(lan.Send(app,text)?"已排队 · "+app:"未发送 · 手机离线或队列已满");
            }
            if((eligible || t.WaitingNotice) && (away>=awayLimit || !active)) Alert(app,text);
        }
        [STAThread] static int Main(string[] args){
            AppDomain.CurrentDomain.AssemblyResolve+=delegate(object sender, ResolveEventArgs e){
                if(!e.Name.StartsWith("QRCoder,"))return null;
                using(var stream=typeof(Probe).Assembly.GetManifestResourceStream("QRCoder.dll"))using(var mem=new System.IO.MemoryStream()){stream.CopyTo(mem);return System.Reflection.Assembly.Load(mem.ToArray());}
            };
            if(args.Length==1 && args[0]=="--test") return Tests.Run();
            if(args.Length==1 && args[0]=="--probe") {
                for(int j=0;j<4;j++) {foreach(string app in Apps){var r=Sensor.Read(app); Console.WriteLine(app+" "+r.State+" "+r.Hint);}Thread.Sleep(1600);}return 0;
            }
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Probe());return 0;
        }
    }
    static class Tests {
        static int count;
        static void Check(bool ok,string title){if(!ok)throw new Exception(title);Console.WriteLine("PASS "+title);count++;}
        static void RecoveryTests(){
            var h=(IntPtr)1;var b=new Reading(Signal.Busy,"",h);var u=new Reading(Signal.Unknown,"COMException",h);
            var w=new Reading(Signal.Waiting,"",h);var idle=new Reading(Signal.Idle,"",h);
            var t=new Round();t.Update(b,0);t.Update(b,3000);t.Update(u,4700);
            Check(t.State==Signal.Recovering && !t.Notify && t.Elapsed==3000,"transient loss holds elapsed");
            t.Update(b,6100);Check(t.Elapsed==6100 && !t.Discontinuous,"same round recovered");
            t.Update(u,7200);t.Update(idle,8000);t.Update(idle,13000);Check(!t.Notify && t.Elapsed==0,"no completion on loss to idle");
            t.Update(b,14000);t.Update(u,15700);t.Update(u,20100);t.Update(b,21000);Check(t.Elapsed==0,"grace expiry");
            t.Update(w,23000);t.Update(u,24500);t.Update(w,25500);Check(!t.WaitingNotice && t.Elapsed==4500,"approval survives outage");
            t.Update(u,27000);b.Selection="new";t.Update(b,28000);Check(t.Switched && t.Elapsed==0,"identity changed during loss");
            var c=new Signals(true);c.Add("仅允许本次",true);Check(c.Result(h,false).State==Signal.Waiting,"local approval");
            c=new Signals(true);c.Add("提交",false);Check(c.Result(h,false).State==Signal.Unknown,"unrelated submit ignored");
            c.Add("先讨论",true);Check(c.Result(h,false).Hint=="等待回答","question pair");
            c=new Signals(true);c.Add("拒绝",true);c.Add("允许",true);Check(c.Result(h,false).State==Signal.Waiting,"allow deny pair");
            c=new Signals(false);for(int j=0;j<60;j++)c.Add("跳转到用户消息 "+j,true);c.Add("停止",false);Check(c.Result(h,false).State==Signal.Busy,"disabled stop in long chat");
            c.Add("发送",true);Check(c.Result(h,false).State==Signal.Unknown,"conflicting composer");
        }
        public static int Run(){try {
            var t=new Round();var busy=new Reading(Signal.Busy,"",(IntPtr)1);var idle=new Reading(Signal.Idle,"",(IntPtr)1);
            t.Update(idle,0); Check(!t.Notify,"startup");
            t.Update(busy,1000);t.Update(idle,3000);t.Update(busy,5000);Check(!t.Notify && t.Elapsed==4000,"short pause");
            t.Update(idle,6000);t.Update(idle,10000);Check(t.Notify && t.Elapsed==5000,"stable return");
            t.Update(idle,12000);Check(!t.Notify,"dedupe");
            foreach(var s in new[]{Signal.Unknown,Signal.Offline}){ t=new Round(); t.Update(busy,0);t.Update(new Reading(s,"",(IntPtr)1),1000);t.Update(idle,2000);t.Update(idle,8000);Check(!t.Notify,s.ToString()); }
            t.Update(busy,9000);t.Update(new Reading(Signal.Idle,"",(IntPtr)2),11000);Check(t.State==Signal.Idle,"window change");
            t.Update(busy,12000);t.Update(idle,40000);Check(t.State==Signal.Idle,"sleep gap");
            var wait=new Reading(Signal.Waiting,"",(IntPtr)1);t.Update(wait,41000);Check(t.WaitingNotice,"approval");t.Update(wait,42000);Check(!t.WaitingNotice,"approval dedupe");
            t.Update(idle,44000);t.Update(idle,49000);Check(!t.Notify,"approval disappeared");
            Check(Sensor.Identify("暂停",true)==Signal.Busy && Sensor.Identify("暂停",false)==Signal.Unknown,"app labels");
            Check(Sensor.Identify("开启语音聊天",false)==Signal.Idle && Sensor.Identify("开启语音聊天",true)==Signal.Unknown,"voice chat idle");
            Check(Sensor.IsJump("跳转到用户消息 12") && Sensor.IsJump("Jump to user message 21") && !Sensor.IsJump("停止"),"navigation excluded");
            t=new Round();busy.Selection="a";idle.Selection="b";t.Update(busy,0);t.Update(idle,2000);
            Check(t.Switched && t.State==Signal.Idle && !t.Notify,"selection changed");
            var p=new Pending();Check(!p.Check(true,false,false,false) && p.Check(false,false,false,true) && !p.Check(false,false,false,true),"late departure once");
            p.Check(true,false,false,false);p.Check(false,false,true,false);Check(!p.Check(false,false,false,true),"foreground clears pending");
            p.Check(true,false,false,false);p.Check(false,true,false,false);Check(!p.Check(false,false,false,true),"unknown clears pending");
            RecoveryTests();
            Check(Lan.Private(System.Net.IPAddress.Parse("192.168.1.1")) && !Lan.Private(System.Net.IPAddress.Parse("8.8.8.8")),"LAN only");
            Check(Probe.LayoutTests()==14,"14 layout cases");
            Console.WriteLine(count+" passed");return 0;
        }catch(Exception e){Console.WriteLine("FAIL "+e.Message);return 1;}}
    }
}
