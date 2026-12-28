using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace PawPing {
    class Probe : Form {
        static readonly string[] Apps = { "ChatGPT", "Cherry Studio" };
        readonly Round[] rounds = {new Round(),new Round()};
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
            Text = "PawPing  ·  功能验证版 0.1";
            Font = new Font("Microsoft YaHei UI",10);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(660,465); FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Add(new Label{Text="AI 工作状态    /    当前窗口 · 只读检测",Font=new Font(Font,FontStyle.Bold)},20,16,610,28);
            for(int i=0;i<2;i++) {
                Add(new Label{Text=Apps[i]},20,55+i*35,135,29);
                rows[i]=new Label{Text="等待首次采样…",AutoEllipsis=true}; Add(rows[i],155,55+i*35,485,29);
            }
            Add(presence,20,126,620,30);
            var pause = new Button{Text="暂停监控"}; Add(pause,20,162,110,36);
            pause.Click += delegate {
                paused = !paused; Interlocked.Increment(ref revision);
                pause.Text=paused?"继续监控":"暂停监控";
                for(int i=0;i<2;i++){rounds[i]=new Round();rows[i].Text=paused?"已暂停":"重新采样中";}
                Log(paused?"监控已暂停":"重新监控，不补发旧通知");
            };
            var test = new Button{Text="测试本机提醒"}; Add(test,140,162,134,36);
            pause.Name="PauseButton"; test.Name="TestButton";
            test.Click += delegate { Alert("测试", "本机通知测试，不是真实任务"); };
            muteShort.Text="忽略不足 30 秒的结束提醒"; muteShort.Checked=true; Add(muteShort,295,163,330,34);
            events.HorizontalScrollbar=true; Add(events,20,214,620,162);
            Add(footer,20,384,620,28);
            Add(new Label{Text="仅本机 · 手机推送为模拟记录。切换会话、停止或报错也可能恢复空闲。",ForeColor=Color.DimGray},20,421,635,32);
            tray.Icon=SystemIcons.Information; tray.Text="PawPing · 双击打开"; tray.Visible=true;
            var menu = new ContextMenuStrip(); menu.Items.Add("打开",null,delegate {Restore();});
            menu.Items.Add("退出",null,delegate {Close();}); tray.ContextMenuStrip=menu;
            tray.DoubleClick+=delegate {Restore();};
            Resize+=delegate {if(WindowState==FormWindowState.Minimized) Hide();};
            FormClosed+=delegate {exiting=true;tray.Visible=false;tray.Dispose();};
            Shown+=delegate {
                Log("开始检测 · 最小化到托盘，关闭窗口退出");
                for(int i=0;i<2;i++) {int index=i; var w=new Thread(new ThreadStart(delegate {Loop(index);}));
                    w.IsBackground=true;w.SetApartmentState(ApartmentState.MTA);w.Start();}
            };
        }
        void Restore(){Show();WindowState=FormWindowState.Normal;Activate();}
        void Add(Control c,int x,int y,int w,int h){c.SetBounds(x,y,w,h);Controls.Add(c);}
        void Log(string msg){events.Items.Insert(0,DateTime.Now.ToString("HH:mm:ss")+"    "+msg);if(events.Items.Count>100)events.Items.RemoveAt(100);}
        void Alert(string app,string message){tray.ShowBalloonTip(4000,"PawPing · "+app,message,ToolTipIcon.Info);Log(app+" · 已请求本机提醒："+message);}
        void Loop(int index) {
            while(!exiting){
                int id=Interlocked.CompareExchange(ref revision,0,0);
                if((id&1)==0){
                    var r=Sensor.Read(Apps[index]); long at=clock.ElapsedMilliseconds;
                    try { Invoke(new Action(delegate {if(!exiting && id==revision) Apply(index,r,at);})); }
                    catch(InvalidOperationException){return;}
                }
                Thread.Sleep(1700);
            }
        }
        static readonly string[] Names={"未检测到","未知","空闲","工作中","疑似待授权","确认结束中","已回到空闲"};
        void Apply(int i,Reading r,long at){
            var t=rounds[i]; var before=t.State; t.Update(r,at);
            string name=Names[(int)t.State]; string app=Apps[i];
            string duration=TimeSpan.FromMilliseconds(t.Elapsed).ToString(@"hh\:mm\:ss");
            rows[i].Text=name+"   ·   "+duration+"   ·   "+r.Hint+"   ("+DateTime.Now.ToString("HH:mm:ss")+")";
            rows[i].ForeColor=t.State==Signal.Busy?Color.SeaGreen:t.State==Signal.Waiting?Color.DarkOrange:Color.FromArgb(50,70,89);
            if (before!=t.State && !(before==Signal.Ended && t.State==Signal.Idle)) Log(app+" · "+name+" · "+r.Hint+" · "+duration);
            var away=Sensor.AwaySeconds(); presence.Text="键鼠空闲 "+away+" 秒    ·    "+(away>=90?"可能已离开":"近期有操作");
            footer.Text="采样约每 2 秒一次 · 当前窗口计时，不代表任务成功 · "+DateTime.Now.ToString("HH:mm:ss");
            if(!t.WaitingNotice && !(t.Notify && (!muteShort.Checked || t.Elapsed>=30000))) return;
            string text=t.WaitingNotice?"可能正在等待授权，请查看":"已恢复空闲，请查看结果 · "+duration;
            if(away>=90) Log("[模拟手机推送] "+app+" · "+text);
            if(away>=90 || Sensor.GetForegroundWindow()!=r.Window) Alert(app,text);
        }
        [STAThread] static int Main(string[] args){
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
            Console.WriteLine(count+" passed");return 0;
        }catch(Exception e){Console.WriteLine("FAIL "+e.Message);return 1;}}
    }
}
