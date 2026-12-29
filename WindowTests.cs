using System;
using System.Windows.Forms;
using System.Threading;
using System.Reflection;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
namespace PawPing {
    // Test-only views. No screen capture, saved profile, real adapter or QR payload is used for artwork.
    partial class Probe {
        Probe(string sandbox){
            profile=new PairStore(Path.Combine(sandbox,"pair.bin"));
            Setup();ShowInTaskbar=false;Opacity=0;
        }
        // Exercise the production WndProc on this test form only. Never change the machine's power state.
        void TestPowerMessage(int reason){
            var m=Message.Create(Handle,0x0218,(IntPtr)reason,IntPtr.Zero);WndProc(ref m);
        }
        internal void CheckDashboard(Action<bool,string> check){
            check(page==Page.Home && !events.Visible && !ips.Visible && !test.Visible,"home hides diagnostic details");
            var start=Bounds;
            Hide();Location=new Point(SystemInformation.VirtualScreen.Left-Width-100,SystemInformation.VirtualScreen.Top-Height-100);
            Restore();
            check(Screen.FromHandle(Handle).WorkingArea.Contains(Bounds),"restore brings a stranded hidden panel back into the work area");
            Bounds=start;
            var currentFont=pause.Font;
            Fit(dpi,Screen.FromHandle(Handle).WorkingArea,Bounds);
            check(ReferenceEquals(currentFont,pause.Font) && pause.Font.GetHeight(dpi)>0,"same DPI refit preserves button font for next paint");
            var queued=new Delivery("ChatGPT","休眠测试","test");rounds[0].MarkQueued(queued);
            var input=new Activity(1,100);int delay;
            pending[0].Observe(new Round{State=Signal.Ended,Notify=true,Elapsed=40000},false,input,rules,0);
            mergeTimer.Start();var before=rounds[0];
            PowerChanged(true);PowerChanged(false);
            check(!suspended && before!=rounds[0] && !paused && queued.State==Receipt.Cancelled && !mergeTimer.Enabled && Pending.Due(pending,rounds,input,rules,6000,out delay)==0,"simulated suspend/resume invalidates samples and queue");
            pause.PerformClick();PowerChanged(true);PowerChanged(false);
            check(paused && !pet.Animating,"simulated wake respects pause");pause.PerformClick();
            SendNotice(rounds[0],"ChatGPT","等待回答","test");int afterSkip=events.Items.Count;
            SendNotice(rounds[0],"ChatGPT","等待回答","test");
            check(events.Items.Count==afterSkip && events.Items[0].ToString().Contains("未发送 · 未开启连接 · ChatGPT"),"missing phone reason logged once");
            check(cards[0].Text.Contains("ChatGPT") && cards[1].Text.Contains("Cherry Studio") && !cards[0].Text.Contains("00:00:00"),"idle placeholder is not elapsed time");
            rounds[0]=new Round{State=Signal.Busy,Elapsed=90061000};
            rounds[1].Update(new Reading(Signal.Waiting,"",(IntPtr)1,Prompt.Question),0);RefreshHome();
            check(cards[0].Text.Contains("25:01:01") && cards[1].Text.Contains("等你回答") && brand.Text.Contains("等你回答"),"parallel question and duration beyond 24 hours");
            rounds[1].Update(new Reading(Signal.Waiting,"",(IntPtr)1,Prompt.Approval),1300);RefreshHome();
            check(brand.Text.Contains("授权") && cards[1].Text.Contains("等你授权"),"dashboard distinguishes approval");
            rounds[0]=new Round{State=Signal.Offline};rounds[1]=new Round{State=Signal.Idle};RefreshHome();
            check(cards[0].Text.Contains("未找到窗口") && cards[1].Text.Contains("空闲"),"missing window differs from idle");
            var h=(IntPtr)7;var signals=new Signals(false);
            rounds[0].Update(signals.Result(h,false),0);RefreshHome();
            check(cards[0].Text.Contains("正在识别") && !cards[0].Text.Contains("请还原"),"no restore advice for an ordinary unknown sample");
            rounds[0].Update(signals.Result(h,true),1000);RefreshHome();
            check(cards[0].Text.Contains("最小化，暂无信号") && cards[0].Text.Contains("请还原窗口") && brand.Text.Contains("请还原"),"missing minimized controls explain how to resume monitoring");
            signals.Add("停止生成",true);rounds[0].Update(signals.Result(h,true),2000);RefreshHome();
            check(cards[0].Text.Contains("工作中") && !cards[0].Text.Contains("请还原"),"a minimized window with usable controls is still monitored");
            var missing=new Signals(false).Result(h,true);
            rounds[0].Update(missing,3000);RefreshHome();
            check(cards[0].Text.Contains("重试中") && !rounds[0].Notify,"brief minimized signal loss keeps the recovery grace period");
            rounds[0].Update(missing,9000);RefreshHome();
            check(cards[0].Text.Contains("请还原窗口") && !rounds[0].Notify,"sustained minimized signal loss is not completion");
            rounds[0].Update(new Reading(Signal.Idle,"发送",h),10000);RefreshHome();
            check(!rounds[0].Notify && !cards[0].Text.Contains("请还原") && !brand.Text.Contains("请还原"),"restored idle clears advice without a false completion");
            about.PerformClick();check(page==Page.About && notices.Text.Contains("The MIT License") && badge.Image!=null && appName.Text.Contains(VersionName),"about, icon and embedded licenses");back.PerformClick();
            settingsButton.PerformClick();
            check(page==Page.Settings && test.Visible && !phone.Visible && !events.Visible && !always && awayLimit==90 && muteShort.Checked && minTime==30,"settings opened with original defaults");
            check(!desktop.Checked && desktop.Enabled && desktop.Visible,"desktop finish opt-in defaults to off");
            desktop.Checked=true;
            check(rules.Desktop && ReminderSettings.Load(reminderFile).Desktop,"desktop opt-in persists immediately");
            rounds[0]=new Round();rounds[1]=new Round{State=Signal.Idle};
            string original=Apps[0];
            try{
                Apps[0]="本机测试（模拟任务）";
                for(int n=0;n<=18;n++)ApplyReading(0,new Reading(n<15?Signal.Busy:Signal.Idle,"test",(IntPtr)7),n*2000,new Activity((uint)n,1),false,n*2000);
            }finally{Apps[0]=original;}
            int alerts=0;
            foreach(var entry in events.Items)if(entry.ToString().Contains("本机测试（模拟任务） · 已请求本机提醒：已恢复空闲，请查看结果 · 00:00:30"))alerts++;
            check(alerts==1 && !mergeTimer.Enabled,"offline desktop pipeline requests exactly one local notification for a 30 s background task");
            away.Value=155;limit.Value=44;any.Checked=true;muteShort.Checked=false;
            check(always && !desktop.Enabled && !away.Enabled && !limit.Enabled && awayLimit==155 && minTime==44,"phone override wins without losing the desktop preference");
            back.PerformClick();settingsButton.PerformClick();
            check(!muteShort.Checked && any.Checked && away.Value==155 && limit.Value==44,"rules survive navigation");
            check(merge.Checked && !repeat.Checked && !minutes.Enabled && minutes.Value==5,"merge default on, repeat opt-in");
            merge.Checked=false;repeat.Checked=true;minutes.Value=7;
            var loaded=ReminderSettings.Load(reminderFile);
            check(loaded.AwaySeconds==155 && loaded.MinimumSeconds==44 && loaded.Always && !loaded.FilterShort
                && !loaded.Merge && loaded.Repeat && loaded.RepeatMinutes==7 && minutes.Enabled && rulesNote.Text.Contains("已保存"),"seven notification preferences saved in sandbox");
            // Hold the fixture with a Windows share lock. A failed atomic replace must leave the previous values intact.
            using(var locked=File.Open(reminderFile,FileMode.Open,FileAccess.Read,FileShare.Read)){
                minutes.Value=8;
                check(rulesNote.Text.Contains("保存失败") && rules.RepeatMinutes==8 && ReminderSettings.Load(reminderFile).RepeatMinutes==7,"save failure keeps original and warns about session-only edit");
            }
            minutes.Value=7;check(rulesNote.Text.Contains("已保存"),"next edit recovers after settings lock");
            var key=new Message();check(ProcessCmdKey(ref key,Keys.Escape) && page==Page.Home && phone.Visible,"Escape returns from settings");
            history.PerformClick();check(events.Visible && diagnosis.Visible && !phone.Visible,"diagnosis is in history only");back.PerformClick();
            phone.PerformClick();check(page==Page.Phone && stage==PhoneStage.Start && !remember.Checked && lan==null && qr.Image==null,"guide starts offline without remembering");
            ips.Items.Clear();ShowPhone(PhoneStage.Start,0);
            check(!toggle.Enabled && linkStatus.Text.Contains("刷新网络"),"no address disables pairing with recovery hint");
            // Only the test executable can supply a loopback choice; no adapter from the machine is used.
            ips.Items.Add(new NetworkChoice("Local test",System.Net.IPAddress.Loopback));ips.SelectedIndex=0;
            remember.Checked=true;
            try{
                toggle.PerformClick();
                check(lan!=null && System.Net.IPAddress.IsLoopback(lan.Address) && stage==PhoneStage.Scan && qr.Visible && qr.Image!=null,"embedded QR rendered for isolated listener");
                check(!profile.Exists,"no credentials saved before authentication");
                TestPowerMessage(4);
                check(suspended && page==Page.Home && qr.Image==null && !mergeTimer.Enabled,"suspend hides a visible pairing code");
                TestPowerMessage(18);var resumed=rounds[0];TestPowerMessage(7);
                check(!suspended && !paused && rounds[0]==resumed && page==Page.Home && qr.Image==null,"automatic and manual resume reset once and never redisplay a QR");
                phone.PerformClick();
                back.PerformClick();check(page==Page.Home && qr.Image==null && lan!=null,"back clears QR but leaves chosen pairing open");
                phone.PerformClick();check(qr.Image!=null && stage==PhoneStage.Scan,"reopening guide restores pending QR");
                Hide();check(page==Page.Home && qr.Image==null,"hiding panel clears QR");Show();
                phone.PerformClick();toggle.PerformClick();
                check(lan==null && !profile.Exists && qr.Image==null && !remember.Checked,"cancel closes listener and clears QR");
            }finally{if(lan!=null)RevokePair();}
            ShowPhone(PhoneStage.Online,6);Arrange();
            check(mobile.Text.Contains("勿扰") && mobile.Text.Contains("声振受限") && send.Visible && !qr.Visible,"online restrictions displayed without QR");
            // Exercise the actual restore error path, not a real saved profile.
            using(var file=new FileStream(profile.FileName,FileMode.CreateNew,FileAccess.Write))file.WriteByte(0);
            try{
                RestorePair();
                check(lan==null && retry.Visible && !send.Visible && !qr.Visible && !ips.Visible,"failed restore offers retry without switching networks");
                retry.PerformClick();
                check(stage==PhoneStage.Retry && linkStatus.Text.Contains("未恢复") && profile.Exists,"retry shows failure and preserves saved profile");
            }finally{profile.Forget();}
            back.PerformClick();
        }
        // Opt-in hardware test: use native DPI messages, never move the cursor or change display settings.
        internal static void CheckScreens(string folder,Action<bool,string> check){
            var screens=Screen.AllScreens;
            if(screens.Length<2){Console.WriteLine("SKIP cross-monitor checks: only one screen");return;}
            string path=Path.Combine(folder,"desktop.ini");
            var prefs=new DesktopSettings();
            using(var panel=new Probe(folder))
            using(var cat=new Companion(delegate{},delegate{},null,prefs,()=>prefs.Save(path))){
                panel.Show();
                cat.RestorePosition(screens[0],96);cat.Show();
                // Return to the starting screen so the last transition is also exercised.
                for(int i=0;i<=screens.Length;i++){
                    var screen=screens[i%screens.Length];var area=screen.WorkingArea;
                    panel.Location=new Point(area.Left+12,area.Top+12);
                    cat.Location=new Point(area.Left+area.Width/3,area.Top+area.Height/3);
                    Application.DoEvents();
                    int d=GetDpiForWindow(panel.Handle);
                    string label=screen.DeviceName+" "+d+" DPI";
                    check(d>0 && d==panel.dpi && Screen.FromHandle(panel.Handle).DeviceName==screen.DeviceName && area.Contains(panel.Bounds),
                        label+" panel bounds and scale "+panel.Bounds);
                    var originalFont=panel.pause.Font;
                    for(int pass=0;pass<10;pass++){
                        panel.Fit(d,area,panel.Bounds);
                        panel.Navigate(pass%2==0?Page.Settings:Page.Home);
                        panel.Refresh();
                    }
                    check(ReferenceEquals(panel.pause.Font,originalFont) && panel.pause.Font.GetHeight(d)>0 && panel.Visible,
                        label+" ten same-DPI refits and page redraws retain usable fonts");
                    check(GetDpiForWindow(cat.Handle)==d && area.Contains(cat.Bounds) && cat.Size==Companion.Place(area.Location,d,area,prefs.Percent).Size,
                        label+" moved pet "+cat.Bounds);
                    cat.DockCorner(screen);
                    foreach(int percent in DesktopSettings.Sizes){
                        cat.ResizePet(percent);
                        var saved=DesktopSettings.Load(path);
                        using(var reopened=new Companion(delegate{},delegate{},null,saved,delegate{})){
                            reopened.RestorePosition(screens[(i+1)%screens.Length],96);reopened.Show();
                            Application.DoEvents();
                            check(saved.Display==screen.DeviceName && saved.Percent==percent && area.Contains(cat.Bounds)
                                && cat.Size==Companion.Place(area.Location,d,area,percent).Size && reopened.Bounds==cat.Bounds
                                && GetDpiForWindow(reopened.Handle)==d,label+" pet "+percent+"% saved "+cat.Bounds+" restored "+reopened.Bounds);
                        }
                    }
                }
            }
        }
        internal static void ExamplePanels(string folder){
            Directory.CreateDirectory(folder);
            using(var f=new Probe(folder)){
                f.Show();
                f.Fit(144,new Rectangle(0,0,1920,1080),Rectangle.Empty);
                Action<string> render=delegate(string file){
                    if(f.qr.Image!=null)throw new Exception("Refuse to export pairing data");
                    f.Arrange();
                    using(var b=new Bitmap(f.sheet.Width,f.sheet.Height)){
                        f.sheet.DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));
                        b.Save(Path.Combine(folder,file+".png"),System.Drawing.Imaging.ImageFormat.Png);
                    }
                };
                f.rounds[0].State=Signal.Busy;f.rounds[0].Elapsed=522000;
                f.rounds[1].Update(new Reading(Signal.Waiting,"",(IntPtr)1,Prompt.Question),0);
                f.rounds[1].Elapsed=114000;f.RefreshHome();render("home");
                f.ShowPhone(PhoneStage.Online,6);render("online");
                f.page=Page.Phone;
                f.ips.Items.Add("家庭 Wi-Fi   ·   示例网络");f.ips.SelectedIndex=0;
                f.ShowPhone(PhoneStage.Start,0);render("pairing");
                f.page=Page.About;render("about");
                f.page=Page.Settings;render("settings");
                Size normal=f.ClientSize;f.ClientSize=new Size(f.Px(375),f.Px(400));render("settings-narrow");f.ClientSize=normal;
                f.page=Page.History;f.samples[0]="工作中  ·  停止  ·  10:16:35";f.samples[1]="等待回答  ·  先讨论  ·  10:16:34";
                f.UpdateDiagnosis();f.presence.Text="键鼠空闲 135 秒    ·    可能已离开";
                Action<string,string,string,int> example=delegate(string stamp,string app,string kind,int flags){
                    var d=new Delivery(app,kind,"",0);
                    f.events.Items.Insert(0,stamp+"    "+d.Describe());d.Start(1);d.Sent();
                    f.events.Items.Insert(0,stamp+"    "+d.Describe());
                    if(flags<0)d.Disconnect();else d.Acknowledge(true,flags);
                    f.events.Items.Insert(0,stamp+"    "+d.Describe(Math.Max(0,flags)));
                };
                f.events.Items.Add("10:06:51    未发送 · 手机离线 · ChatGPT · 恢复空闲");
                example("10:09:02","ChatGPT","等待授权",-1);
                example("10:10:25","ChatGPT","恢复空闲",9);
                example("10:16:34","Cherry Studio","等待回答",2);render("history");
                f.page=Page.Home;f.rounds[1]=new Round{State=Signal.Idle};f.RefreshHome();
                f.ShowPhone(PhoneStage.Start,0);f.ClientSize=new Size(f.Px(375),f.Px(400));render("narrow");
                f.page=Page.Home;f.rounds[0].Update(new Signals(false).Result((IntPtr)7,true),0);
                f.rounds[1]=new Round{State=Signal.Idle};f.RefreshHome();render("minimized");
                f.tray.Dispose();
            }
        }
    }
    // Separate entry point: compile with /main:PawPing.WindowTests. No external apps are controlled.
    class WindowTests {
        static void Assert(bool ok,string label){if(!ok)throw new Exception(label); Console.WriteLine("PASS "+label);}
        static void PetChecks(){
            var a=new Round();var b=new Round();var pair=new[]{a,b};var h=(IntPtr)1;
            var m=new PetMotion();
            var busy=new Reading(Signal.Busy,"",h);var idle=new Reading(Signal.Idle,"",h);
            var approval=new Reading(Signal.Waiting,"",h);var question=new Reading(Signal.Waiting,"",h,Prompt.Question);
            var loss=new Reading(Signal.Unknown,"",h);
            m.Update(pair,false,false,0);
            Assert(Enum.GetValues(typeof(Mood)).Length==3 && m.Pose==Mood.Rest,"three poses, startup at rest");
            a.Update(busy,100);m.Update(pair,false,false,100);int speed=m.Interval(100);
            Assert(m.Pose==Mood.Work && !m.Fast,"one worker");
            b.Update(busy,200);m.Update(pair,false,false,200);
            Assert(m.Pose==Mood.Work && m.Fast && m.Interval(200)<speed,"parallel work changes tempo only");
            b.Update(loss,500);m.Update(pair,false,false,500);
            Assert(m.Fast && m.Pose==Mood.Work,"brief detection loss holds typing");
            b.Update(busy,900);b.Update(idle,1000);m.Update(pair,false,false,1000);
            Assert(m.Fast && !m.Hopping(1000),"ending is not confirmed yet");
            b.Update(idle,3000);b.Update(idle,5000);m.Update(pair,false,b.Notify,5000);
            Assert(m.Hopping(5000) && m.Pose==Mood.Work && !m.Fast,"one finish leaves one worker");
            m.Update(pair,false,false,5250);
            Assert(m.Hopping(5559) && !m.Hopping(5560) && m.Pose==Mood.Work,"single hop then resume work");
            a.Update(idle,6000);a.Update(idle,8000);a.Update(idle,10000);m.Update(pair,false,a.Notify,10000);
            Assert(m.Hopping(10000) && !m.Hopping(10560) && m.Pose==Mood.Rest,"last finish returns to rest");
            b.Update(busy,11000);a.Update(question,11000);m.Update(pair,false,false,11000);
            Assert(m.Pose==Mood.Attention,"question over work");
            a.Update(approval,12000);m.Update(pair,false,true,12000);
            Assert(m.Pose==Mood.Attention && !m.Hopping(12000),"approval overrides completion");
            a.Update(loss,12500);m.Update(pair,false,false,12500);
            Assert(m.Pose==Mood.Attention,"recovering request stays visible");
            a.Update(busy,13000);m.Update(pair,false,false,13000);
            Assert(!m.Hopping(13000) && m.Pose==Mood.Work,"no delayed celebration after approval");
            b.Update(idle,14000);b.Update(idle,16000);b.Update(idle,18000);m.Update(pair,false,b.Notify,18000);
            a.Update(question,18200);m.Update(pair,false,false,18200);
            Assert(m.Pose==Mood.Attention && !m.Hopping(18200),"new request interrupts hop");
            m.Update(pair,true,true,18500);
            Assert(m.Paused && m.Pose==Mood.Rest && !m.Hopping(18500),"pause at rest");
            var area=new System.Drawing.Rectangle(-1920,-120,1920,1040);
            foreach(int dpi in new[]{96,120,144,192,240})foreach(int edge in new[]{-4000,4000}){
                if(!area.Contains(Companion.Place(new System.Drawing.Point(edge,edge),dpi,area)))throw new Exception("pet clipping");
            }
            Assert(true,"pet clamped at 5 scales on negative monitor");
        }
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int index);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
        static void DesktopChecks(string folder){
            string file=Path.Combine(folder,"desktop.ini");
            var cfg=DesktopSettings.Load(file);
            Assert(cfg.Percent==100 && cfg.Fade && cfg.Display=="","first launch settings");
            string prefs=Path.Combine(folder,"reminders.ini");
            var rules=ReminderSettings.Load(prefs);
            Assert(!File.Exists(prefs) && !rules.Always && !rules.Repeat && rules.Merge && rules.FilterShort,"no preference writes on first load");
            const string oldRules="PawPing reminders:1\n75\n18\n9\nFalse\nFalse\nFalse\nTrue";
            File.WriteAllText(prefs,oldRules);rules=ReminderSettings.Load(prefs);
            Assert(rules.AwaySeconds==75 && rules.MinimumSeconds==18 && rules.RepeatMinutes==9 && rules.Repeat && !rules.Merge && !rules.FilterShort
                && !rules.Desktop && File.ReadAllText(prefs)==oldRules,"read v1 reminder settings without rewriting or enabling desktop alerts");
            foreach(string broken in new[]{"",new string('X',2049),"PawPing reminders:2\n75\n18\n9\nFalse\nFalse\nFalse\nTrue\ninvalid","PawPing reminders:1\n0\n5\n5\nTrue\nFalse\nFalse\nTrue",
                "PawPing reminders:1\n90\n34\n61\nTrue\nTrue\nFalse\nTrue","PawPing reminders:2\n155\n44\n7\nTrue\nFalse\nFalse\nTrue"}){
                File.WriteAllText(prefs,broken);rules=ReminderSettings.Load(prefs);
                if(rules.Always || rules.Repeat || !rules.Merge || !rules.FilterShort || rules.AwaySeconds!=90 || rules.MinimumSeconds!=30)throw new Exception("unsafe reminder defaults");
            }
            File.Delete(prefs);Assert(true,"invalid or future rules never enable phone overrides");
            var left=new Rectangle(-2560,-300,2560,1400);
            var position=new Rectangle(-2017,315,168,144);
            cfg.Remember("secondary",left,position);cfg.Fade=false;cfg.Percent=150;cfg.Save(file);
            cfg=DesktopSettings.Load(file);
            Assert(cfg.Restore("secondary",left,96)==position && !cfg.Fade,"position and preferences round-trip");
            var other=new Rectangle(0,0,1280,720);
            var moved=cfg.Restore("secondary",other,144);
            Assert(other.Contains(moved) && moved.Width==252 && Math.Abs(moved.X-233)<=1,"same monitor, changed resolution and DPI");
            var fallback=cfg.Restore("primary",other,96);
            Assert(other.Contains(fallback) && fallback.Right==1256 && fallback.Bottom==700,"unplugged monitor falls back inside work area");
            Assert(cfg.Restore("secondary",left,96)==position,"temporary fallback preserves original location");
            cfg.Percent=75;cfg.Save(file);
            Assert(DesktopSettings.Load(file).Percent==75,"atomic settings replacement");
            File.WriteAllText(file,"PawPing:1\n99999\nFalse\nother\n0\n0");
            Assert(DesktopSettings.Load(file).Percent==100,"invalid settings safely ignored");
            File.Delete(file);
            foreach(var area in new[]{left,other,new Rectangle(5,12,160,140)})
                foreach(int percent in DesktopSettings.Sizes)foreach(int dpi in new[]{96,120,144,192,240}){
                    var rect=Companion.Place(new Point(6000,-4000),dpi,area,percent);
                    if(!area.Contains(rect) || rect.Right!=area.Right || rect.Top!=area.Top)throw new Exception("size overflow");
                }
            Assert(true,"3 sizes x 5 scales x 3 work areas");
            var idle=new PetMotion();int redraws=0;
            for(int t=0;t<60000;t+=idle.Delay(t))redraws++;
            Assert(redraws==31,"rest animation: initial paint and 30 changes in 60 seconds");
            Assert(!idle.Update(new[]{new Round()},false,false,50),"same-state samples do not request redraws");
            var req=new Round();req.Update(new Reading(Signal.Waiting,"",(IntPtr)1),0);
            idle.Update(new[]{req},false,false,0);
            Assert(idle.Delay(1200)==2800,"waving skips identical hold frames");
            var old=new LoginShortcut(folder,Path.Combine(folder,"Old version.exe"));
            var next=new LoginShortcut(folder,Application.ExecutablePath);
            Assert(next.Inspect()==LoginShortcut.State.Off,"login disabled by default");
            old.Set(true);Assert(next.Inspect()==LoginShortcut.State.Previous,"detect older shortcut in temporary folder");
            next.Set(true);Assert(next.Inspect()==LoginShortcut.State.Current,"repoint owned test shortcut");
            next.Set(false);Assert(next.Inspect()==LoginShortcut.State.Off,"remove test shortcut");
            string name=Path.Combine(folder,"PawPing.lnk");File.WriteAllText(name,"unrelated");
            bool refused=false;
            try{next.Set(true);}catch(IOException){refused=true;}catch(COMException){refused=true;}
            Assert(refused && File.ReadAllText(name)=="unrelated","preserve unrelated startup file");
            File.Delete(name);
        }
        static void PetMenuChecks(Companion pet,string folder){
            var items=pet.ContextMenuStrip.Items;
            var sizes=((ToolStripMenuItem)items["PetSize"]).DropDownItems;
            var original=pet.Bounds;
            sizes[0].PerformClick();Assert(pet.Width<original.Width && pet.Bottom==original.Bottom,"mini keeps bottom anchor");
            sizes[2].PerformClick();Assert(pet.Width>original.Width && Screen.FromHandle(pet.Handle).WorkingArea.Contains(pet.Bounds),"large stays visible");
            sizes[1].PerformClick();Assert(pet.Size==original.Size,"restore standard size");
            var enter=typeof(Companion).GetMethod("OnMouseEnter",BindingFlags.NonPublic|BindingFlags.Instance);
            var leave=typeof(Companion).GetMethod("OnMouseLeave",BindingFlags.NonPublic|BindingFlags.Instance);
            enter.Invoke(pet,new object[]{EventArgs.Empty});Assert(pet.Opacity<0.5,"fade on hover");
            leave.Invoke(pet,new object[]{EventArgs.Empty});Assert(pet.Opacity==1,"opaque on leave");
            items["Fade"].PerformClick();enter.Invoke(pet,new object[]{EventArgs.Empty});Assert(pet.Opacity==1,"disabled fade stays opaque");
            var saved=DesktopSettings.Load(Path.Combine(folder,"desktop.ini"));
            Assert(!saved.Fade && saved.Percent==100 && saved.Display!="","menu choices persist in sandbox");
            // Keep the hit-test point away from the Windows notification stack in the corner.
            var area=Screen.FromRectangle(pet.Bounds).WorkingArea;
            pet.Location=new Point(area.Left+(area.Width-pet.Width)/2,area.Top+(area.Height-pet.Height)/2);
            pet.Refresh();var hit=pet.PointToScreen(new Point(pet.Width/2,pet.Height*2/3));
            Assert((GetWindowLong(pet.Handle,-20)&8)!=0,"window stays topmost after hover and show");
            Assert(WindowFromPoint(hit)==pet.Handle,"visible sprite accepts input");
            items["PassThrough"].PerformClick();
            Assert(pet.PassThrough && (GetWindowLong(pet.Handle,-20)&0x80020)==0x80020 && WindowFromPoint(hit)!=pet.Handle,"Windows hit test passes through sprite");
            items["PassThrough"].PerformClick();
            Assert(!pet.PassThrough && WindowFromPoint(hit)==pet.Handle,"tray menu restores input");
            items["PassThrough"].PerformClick();items[1].PerformClick();
            Assert(!pet.Animating && !pet.PassThrough,"hide stops timer and clears temporary passthrough");items[1].PerformClick();
            Assert(pet.Animating,"show restarts animation");
            items["Login"].PerformClick();Assert(File.Exists(Path.Combine(folder,"PawPing.lnk")),"menu creates isolated login link");
            items["Login"].PerformClick();Assert(!File.Exists(Path.Combine(folder,"PawPing.lnk")),"menu removes isolated login link");
        }
        static Rectangle SimulateMove(Companion pet){
            var menu=pet.ContextMenuStrip.Items;
            ((ToolStripMenuItem)menu["PetSize"]).DropDownItems[2].PerformClick();
            var area=Screen.FromRectangle(pet.Bounds).WorkingArea;
            var target=new Point(area.Left+(area.Width-pet.Width)/3,area.Top+(area.Height-pet.Height)/2);
            var mouse=new MouseEventArgs(MouseButtons.Left,1,15,20,0);
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            // Move the test window only; never reposition the user's cursor.
            typeof(Companion).GetMethod("OnMouseDown",flags).Invoke(pet,new object[]{mouse});
            var c=Cursor.Position;
            typeof(Companion).GetField("down",flags).SetValue(pet,new Point(c.X-target.X+pet.Left,c.Y-target.Y+pet.Top));
            typeof(Companion).GetMethod("OnMouseMove",flags).Invoke(pet,new object[]{mouse});
            typeof(Companion).GetMethod("OnMouseUp",flags).Invoke(pet,new object[]{mouse});
            Assert(area.Contains(pet.Bounds) && Math.Abs(target.X-pet.Left)<50,"drag ends in work area");
            menu["PassThrough"].PerformClick();
            return pet.Bounds;
        }
        static int Reopen(string folder,Rectangle expected){
            int result=0;
            using(var probe=new Probe(false,true,folder)){
                probe.Shown+=delegate{
                    try{
                        var pet=(Companion)typeof(Probe).GetField("pet",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(probe);
                        var menu=pet.ContextMenuStrip.Items;
                        var boxes=probe.Controls;
                        Assert(((CheckBox)boxes.Find("DesktopFinish",true)[0]).Checked && ((CheckBox)boxes.Find("AlwaysSend",true)[0]).Checked && !((CheckBox)boxes.Find("FilterShort",true)[0]).Checked &&
                            !((CheckBox)boxes.Find("MergeFinishes",true)[0]).Checked && ((CheckBox)boxes.Find("RepeatOnce",true)[0]).Checked &&
                            ((NumericUpDown)boxes.Find("RepeatMinutes",true)[0]).Value==7 && ((NumericUpDown)boxes.Find("AwaySeconds",true)[0]).Value==155 &&
                            ((NumericUpDown)boxes.Find("ShortSeconds",true)[0]).Value==44,"all reminder controls restored after reopening");
                        Assert(pet.Bounds==expected,"fresh window restores dragged bounds");
                        Assert(((ToolStripMenuItem)((ToolStripMenuItem)menu["PetSize"]).DropDownItems[2]).Checked,"large selected after reopen");
                        Assert(!((ToolStripMenuItem)menu["Fade"]).Checked && !pet.PassThrough,"fade choice persists but passthrough resets");
                    }catch(Exception e){Console.WriteLine("FAIL "+e.Message);result=1;}
                    probe.BeginInvoke(new Action(probe.Close));
                };
                Application.Run(probe);
            }
            return result;
        }
        static void SizePreview(string file){
            using(var img=new Bitmap(600,238))using(var g=Graphics.FromImage(img))
            using(var title=new Font("Microsoft YaHei UI",16,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var sub=new Font("Microsoft YaHei UI",13,GraphicsUnit.Pixel))
            using(var ink=new SolidBrush(Color.FromArgb(51,39,58)))
            using(var hint=new SolidBrush(Color.FromArgb(102,85,85)))
            using(var align=new StringFormat{Alignment=StringAlignment.Center}){
                g.Clear(Color.FromArgb(255,249,235));
                for(int i=0;i<DesktopSettings.Sizes.Length;i++){
                    int pct=DesktopSettings.Sizes[i];int x=100+200*i;
                    var size=Companion.Place(Point.Empty,96,new Rectangle(0,0,600,238),pct).Size;
                    Companion.Draw(g,new Rectangle(x-size.Width/2,160-size.Height,size.Width,size.Height),Mood.Work,0,false);
                    g.DrawString(new[]{"迷你","标准","大号"}[i]+"  "+pct+"%",title,ink,x,173,align);
                    g.DrawString(size.Width+" × "+size.Height+" px",sub,hint,x,201,align);
                }
                img.Save(file,System.Drawing.Imaging.ImageFormat.Png);
            }
        }
        static void Preview(string file){
            using(var image=new System.Drawing.Bitmap(480,152))
            using(var g=System.Drawing.Graphics.FromImage(image))
            using(var font=new System.Drawing.Font("Microsoft YaHei UI",16,System.Drawing.FontStyle.Bold,System.Drawing.GraphicsUnit.Pixel))
            using(var text=new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(51,39,58)))
            using(var center=new System.Drawing.StringFormat{Alignment=System.Drawing.StringAlignment.Center}){
                g.Clear(System.Drawing.Color.FromArgb(255,249,235));
                for(int i=0;i<3;i++){
                    Companion.Draw(g,new System.Drawing.Rectangle(i*160+24,9,112,96),(Mood)i,0,false);
                    g.DrawString(Companion.Titles[i],font,text,i*160+80,113,center);
                }
                image.Save(file,System.Drawing.Imaging.ImageFormat.Png);
            }
        }
        // Accelerated scenario, rendered with the same animation clock as the desktop.
        static void Frames(string path){
            var a=new Round();var b=new Round();var pair=new[]{a,b};var motion=new PetMotion();
            var h=(IntPtr)1;var work=new Reading(Signal.Busy,"",h);
            var idle=new Reading(Signal.Idle,"",h);
            using(var image=new System.Drawing.Bitmap(360,208))
            using(var g=System.Drawing.Graphics.FromImage(image))
            using(var font=new System.Drawing.Font("Microsoft YaHei UI",17,System.Drawing.FontStyle.Bold,System.Drawing.GraphicsUnit.Pixel))
            using(var text=new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(51,39,58)))
            using(var center=new System.Drawing.StringFormat{Alignment=System.Drawing.StringAlignment.Center}){
                for(int n=0;n<120;n++){
                    if(n==16)a.Update(work,1000);
                    if(n==36)a.Update(new Reading(Signal.Waiting,"",h,Prompt.Approval),4000);
                    if(n==58){a.Update(work,5500);b.Update(work,5500);}
                    if(n==78){b.Update(idle,7000);b.Update(idle,9000);b.Update(idle,11000);}
                    if(n==105){a.Update(idle,12000);a.Update(idle,14000);a.Update(idle,16000);}
                    int now=n*PetMotion.HopStep;
                    motion.Update(pair,false,(n==78 && b.Notify) || (n==105 && a.Notify),now);
                    g.Clear(System.Drawing.Color.FromArgb(255,249,235));
                    Companion.Draw(g,new System.Drawing.Rectangle(96,12,168,144),motion.Pose,motion.Frame(now),motion.Hopping(now));
                    string label=n<16?"休息":n<36?"ChatGPT 工作中":n<58?"ChatGPT 正在等你授权":n<78?"两个 AI 同时工作":n<105?"ChatGPT 还在工作":"回到空闲";
                    g.DrawString(label,font,text,180,166,center);
                    image.Save(System.IO.Path.Combine(path,n+".png"),System.Drawing.Imaging.ImageFormat.Png);
                }
            }
        }
        // Isolate the real layered window and animation timers. No Probe, UIA or network worker.
        sealed class PaintCounter:IMessageFilter {
            public IntPtr Target;
            public int Count;
            public bool PreFilterMessage(ref Message message){
                if(message.HWnd==Target && message.Msg==15)Count++;
                return false;
            }
        }
        static int AnimationCost(){
            using(var process=System.Diagnostics.Process.GetCurrentProcess())
            using(var menu=new ContextMenuStrip())
            using(var pet=new Companion(delegate{},delegate{},menu,new DesktopSettings(),delegate{}))
            using(var timer=new System.Windows.Forms.Timer()){
                var counter=new PaintCounter{Target=pet.Handle};Application.AddMessageFilter(counter);
                pet.RestorePosition(Screen.FromPoint(Cursor.Position),96);
                var states=new[]{"hidden","rest","typing","parallel","waiting"};
                int step=0;bool measuring=false;TimeSpan start=TimeSpan.Zero;
                var elapsed=new System.Diagnostics.Stopwatch();
                Action prepare=delegate{
                    var r=new[]{new Round{State=step==4?Signal.Waiting:step>=2?Signal.Busy:Signal.Idle},
                                new Round{State=step==3?Signal.Busy:Signal.Idle}};
                    pet.UpdateView(r,false,false,false,"");
                    if(step>0)pet.Show();
                    measuring=false;timer.Interval=2000;timer.Start();
                };
                timer.Tick+=delegate{
                    timer.Stop();process.Refresh();
                    if(!measuring){
                        measuring=true;counter.Count=0;start=process.TotalProcessorTime;elapsed.Restart();timer.Interval=12000;timer.Start();return;
                    }
                    double cpu=(process.TotalProcessorTime-start).TotalMilliseconds,ms=elapsed.Elapsed.TotalMilliseconds;
                    Console.WriteLine("{0}: {1:F2}s, WM_PAINT={2}, CPU_ms={3:F1}, total_CPU={4:F3}%, working_set={5:F1} MiB, private={6:F1} MiB",
                        states[step],ms/1000,counter.Count,cpu,100*cpu/ms/Environment.ProcessorCount,process.WorkingSet64/1048576.0,process.PrivateMemorySize64/1048576.0);
                    if(++step==states.Length)Application.ExitThread();else prepare();
                };
                Console.WriteLine("Logical CPUs={0}, sprite={1}x{2}",Environment.ProcessorCount,pet.Width,pet.Height);
                try{prepare();Application.Run();}finally{Application.RemoveMessageFilter(counter);}
                return step==states.Length?0:1;
            }
        }
        static void BlockedProvider(){
            // Hold one worker across a timeout, then release its obsolete result after a replacement has succeeded.
            using(var gate=new ManualResetEvent(false))using(var limit=new System.Windows.Forms.Timer{Interval=5500}){
                int calls=0,timeouts=0,fresh=0,stale=0;
                using(var sampler=new Sampler(delegate{
                    if(Interlocked.Increment(ref calls)==1){gate.WaitOne(4000);return new Reading(Signal.Idle,"old",(IntPtr)1);}
                    return new Reading(Signal.Busy,"current",(IntPtr)1);
                },delegate(Reading r){
                    if(r.State==Signal.Unknown)timeouts++;
                    if(r.State==Signal.Idle)stale++;
                    if(r.State==Signal.Busy){gate.Set();if(++fresh==2)Application.ExitThread();}
                },350)){
                    limit.Tick+=delegate{Application.ExitThread();};limit.Start();sampler.Restart(true);
                    try{Application.Run();}finally{gate.Set();limit.Stop();}
                    Assert(timeouts==1 && fresh==2 && stale==0,"blocked UIA replaced; late stale observation ignored");
                }
            }
        }
        [STAThread] static int Main(string[] args){
            // Surface native callback failures on stderr instead of hanging unattended on a modal dialog.
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            try{return Run(args);}catch(Exception ex){Console.Error.WriteLine("FAIL "+ex);return 1;}
        }
        static int Run(string[] args){
            Probe.UseEmbeddedQr();
            if(args.Length==1 && args[0]=="--screens"){
                Application.EnableVisualStyles();
                string sandbox=Path.Combine(Path.GetTempPath(),"PawPing Screens "+Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(sandbox);
                try{Probe.CheckScreens(sandbox,Assert);return 0;}
                catch(Exception ex){Console.WriteLine("FAIL "+ex.Message);return 1;}
                finally{Directory.Delete(sandbox,true);}
            }
            if(args.Length==1 && args[0]=="--cost"){Application.EnableVisualStyles();return AnimationCost();}
            if(args.Length==2 && args[0]=="--panels"){Application.EnableVisualStyles();Probe.ExamplePanels(args[1]);return 0;}
            if(args.Length==2 && args[0]=="--sizes"){SizePreview(args[1]);return 0;}
            if(args.Length==2 && args[0]=="--preview"){Preview(args[1]);return 0;}
            if(args.Length==2 && args[0]=="--frames"){Frames(args[1]);return 0;}
            PetChecks();
            Application.EnableVisualStyles();
            BlockedProvider();
            var form=new Form{Text="PawPing UIA test",ShowInTaskbar=false};
            var a=new Button{Text="暂停"};var b=new Button{Left=110};form.Controls.AddRange(new Control[]{a,b});
            int code=0;
            form.Shown+=delegate {
                var h=form.Handle;
                ThreadPool.QueueUserWorkItem(delegate {
                    try{
                        var round=new Round();
                        Action<string,string,long> step=(x,y,ms)=>{
                            form.Invoke(new Action(delegate{a.Text=x;b.Text=y;}));
                            Thread.Sleep(150);
                            var r=Sensor.Inspect(h,true);
                            Console.WriteLine(ms+" "+r.State+" "+r.Hint);
                            round.Update(r,ms);
                        };
                        step("暂停","",0);step("暂停","",2000);step("","",3500);
                        Assert(round.State==Signal.Recovering,"UIA loss");
                        step("暂停","",5000);Assert(round.Elapsed==5000,"UIA resumed timer");
                        step("拒绝","仅允许本次",6500);Assert(round.WaitingNotice,"UIA permission");
                        step("先讨论","提交",8000);Assert(round.WaitingNotice && round.Request==Prompt.Question,"UIA approval to question");
                        step("先讨论","提交",10000);Assert(!round.WaitingNotice,"UIA question dedupe");
                        step("暂停","",12000);step("发送","",14000);step("发送","",16500);step("发送","",19000);
                        Assert(round.Notify && round.Elapsed==14000,"UIA end");
                        step("发送","",21000);Assert(!round.Notify,"UIA no duplicate");
                        step("暂停","",23000);
                        form.Invoke(new Action(delegate{form.WindowState=FormWindowState.Minimized;}));
                        step("暂停","",24500);Assert(!round.Notify && (round.State==Signal.Busy || round.State==Signal.Recovering),"UIA minimized work not completed");
                        step("","",26000);Assert(!round.Notify && round.State==Signal.Recovering,"UIA minimized missing buttons");
                        form.Invoke(new Action(delegate{form.WindowState=FormWindowState.Normal;}));
                        step("发送","",27500);step("发送","",29500);step("发送","",31500);
                        Assert(!round.Notify && round.State==Signal.Idle,"UIA restored idle after loss is not completion");
                    }catch(Exception e){code=1;Console.WriteLine("FAIL "+e.Message);}
                    finally{form.BeginInvoke(new Action(form.Close));}
                });
            };
            Application.Run(form);
            if(code!=0)return code;
            string folder=Path.Combine(Path.GetTempPath(),"PawPing Tests "+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try{
                DesktopChecks(folder);
                return PanelChecks(folder);
            }finally{Directory.Delete(folder,true);}
        }
        static int PanelChecks(string folder){
            int code=0;Rectangle expected=Rectangle.Empty;
            using(var probe=new Probe(false,true,folder)){
                try{
                    var pause=(Button)probe.Controls.Find("PauseButton",true)[0];var test=(Button)probe.Controls.Find("TestButton",true)[0];
                    var list=(ListBox)typeof(Probe).GetField("events",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(probe);
                    probe.Shown+=delegate {
                        try{
                            var pet=(Companion)typeof(Probe).GetField("pet",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(probe);
                            Assert(!probe.Visible && pet.Visible && !pet.ShowInTaskbar,"compact startup");
                            var items=pet.ContextMenuStrip.Items;
                            items[1].PerformClick();Assert(!pet.Visible,"hide pet");
                            items[1].PerformClick();Assert(pet.Visible,"restore pet");
                            PetMenuChecks(pet,folder);
                            items[3].PerformClick();Assert(!pet.Animating && pause.Text=="继续监控" && items[3].Text=="继续监控","pause while panel hidden");items[3].PerformClick();
                            typeof(Companion).GetMethod("OnMouseUp",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(pet,new object[]{new MouseEventArgs(MouseButtons.Left,1,30,30,0)});
                            Assert(probe.Visible,"pet click opens panel");
                            probe.WindowState=FormWindowState.Minimized;
                            Assert(!probe.Visible && pet.Visible,"minimizing leaves only the pet");
                            typeof(Companion).GetMethod("OnMouseUp",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(pet,new object[]{new MouseEventArgs(MouseButtons.Left,1,30,30,0)});
                            Assert(probe.Visible && probe.WindowState==FormWindowState.Normal && pause.Visible,"pet restores minimized panel and actions");
                            probe.CheckDashboard(Assert);
                            int n=list.Items.Count; pause.PerformClick();
                            ((Button)probe.Controls.Find("SettingsButton",true)[0]).PerformClick();test.PerformClick();
                            ((Button)probe.Controls.Find("BackButton",true)[0]).PerformClick();pause.PerformClick();
                            Assert(list.Items.Count>=n+3 && pause.Text=="暂停监控","pause, notification request, resume");
                            expected=SimulateMove(pet);}
                        catch(Exception e){Console.WriteLine("FAIL "+e.Message);code=1;}
                        probe.BeginInvoke(new Action(probe.Close));
                    };
                    Application.Run(probe);
                }catch(Exception e){Console.WriteLine(e.Message);return 1;}
            }
            return code==0?Reopen(folder,expected):code;
        }
    }
}
