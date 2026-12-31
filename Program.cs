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
        readonly System.Windows.Forms.Timer mergeTimer=new System.Windows.Forms.Timer();
        Action playSound=delegate{System.Media.SystemSounds.Asterisk.Play();};
        readonly string reminderFile;
        readonly ReminderSettings rules=new ReminderSettings();
        bool always {get{return rules.Always;}}
        int awayLimit {get{return rules.AwaySeconds;}}
        int minTime {get{return rules.MinimumSeconds;}}
        readonly ListBox events = new ListBox();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly CheckBox muteShort = new CheckBox();
        readonly Stopwatch clock = Stopwatch.StartNew();
        volatile bool exiting,suspended;
        bool paused,manualPause;
        int WaitingCount {get{
            int count=0;
            for(int i=0;i<rounds.Length;i++)if(EnabledSource(i) && rounds[i].HasRequest)count++;
            return count;
        }}
        string MonitorState {get{
            if(suspended)return "电脑休眠";
            if(manualPause)return "手动暂停";
            if(!AnySource)return desktopChoice!=null && desktopChoice.CompanionOnly?"仅陪伴":"无已连接来源";
            for(int i=0;i<rounds.Length;i++)if(EnabledSource(i) && (rounds[i].State==Signal.Unknown || rounds[i].State==Signal.Offline || rounds[i].State==Signal.Recovering))return "部分来源未识别";
            return paused?"仅陪伴":"监控中";
        }}
        Companion pet;
        readonly ToolStripMenuItem pauseItem=new ToolStripMenuItem("暂停监控");
        Icon pauseIcon;
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr icon);
        static Icon CreatePauseIcon(){
            using(var bitmap=new Bitmap(32,32))using(var g=Graphics.FromImage(bitmap)){
                g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using(var bg=new SolidBrush(Color.FromArgb(51,39,58)))g.FillEllipse(bg,1,1,30,30);
                g.DrawEllipse(Pens.White,1,1,30,30);
                g.FillRectangle(Brushes.White,9,9,5,14);g.FillRectangle(Brushes.White,18,9,5,14);
                IntPtr handle=bitmap.GetHicon();
                try{return (Icon)Icon.FromHandle(handle).Clone();}finally{DestroyIcon(handle);}
            }
        }
        void RefreshPet(bool completed=false){
            if(pet==null || pet.IsDisposed)return;
            string detail="";
            for(int i=0;i<rounds.Length;i++){
                var r=rounds[i];
                string status=!preferencesUI.Enabled[i]?"已断开":paused?"暂停":r.NeedsRestore?"最小化无信号，请还原窗口":r.State==Signal.Waiting?(r.Request==Prompt.Question?"有问题等你回答":"正在等你授权"):Names[(int)r.State];
                detail+=(i==0?"":"\n")+Apps[i]+" "+status;
            }
            pet.notice.Sync(rounds,Apps,preferencesUI.Wait && !paused && !suspended,()=>OpenFlyout(8));
            pet.notice.UpdateDone(preferencesUI.Done?completions.Mask:0,rounds,Apps,false,()=>OpenFlyout(8));
            pet.UpdateView(rounds,paused || suspended,completed,lan!=null && lan.Connected,detail);UpdateSurface();
        }
        void StartPet(ContextMenuStrip menu,bool compact,string testFolder,bool onboarding=false){
            var startup=System.Diagnostics.Stopwatch.StartNew();
            string path=testFolder==null?DesktopSettings.DefaultFile:System.IO.Path.Combine(testFolder,"desktop.ini");
            var preferences=DesktopSettings.Load(path);
            bool first=(testFolder==null || onboarding) && !preferences.SetupDone;
            if((first || preferences.CompanionOnly) && !System.IO.File.Exists(surfaceFile))preferencesUI.Enabled[0]=preferencesUI.Enabled[1]=false;
            if(first || preferences.CompanionOnly || !AnySource){paused=true;pauseItem.Text=pause.Text="继续监控";UpdateTrayText();}
            desktopChoice=preferences;RememberDesktop();
            Action save=delegate{SaveDesktop(path);};
            saveChoice=save;
            var toggle=new ToolStripMenuItem("隐藏桌面伙伴");
            var through=new ToolStripMenuItem("临时鼠标穿透（托盘恢复）"){Name="PassThrough",CheckOnClick=true};
            Action hide=delegate{through.Checked=false;pet.Hide();toggle.Text="显示桌面伙伴";};
            pet=new Companion(()=>OpenFlyout(8),hide,menu,preferences,save);
            pet.QuickMenu=()=>OpenFlyout(7);ApplySurface();RestoreKey();
            pet.VisibleChanged+=delegate{if(pet.Visible && !exiting)RefreshPet();};
            through.CheckedChanged+=delegate{pet.PassThrough=through.Checked;UpdateTrayText();};
            toggle.Click+=delegate{if(pet.Visible)hide();else{pet.Show();toggle.Text="隐藏桌面伙伴";}};
            menu.Items.Insert(1,toggle);
            menu.Items.Insert(2,new ToolStripMenuItem("移回屏幕右下角",null,delegate{
                through.Checked=false;
                pet.DockCorner(Screen.FromPoint(Cursor.Position));
                if(!pet.Visible)toggle.PerformClick();
            }));
            pauseItem.Click+=delegate{TogglePause();};
            Action<bool> choose=null;
            choose=connect=>{
                if(connect){ShowSettings(2);return;}
                preferences.SetupDone=true;preferences.CompanionOnly=true;save();
                if(!preferences.SetupDone)pet.notice.Welcome(()=>choose(true),()=>choose(false));
            };
            menu.Items.Insert(3,pauseItem);
            var sizes=new ToolStripMenuItem("桌宠大小"){Name="PetSize"};
            string[] names={"迷你","标准","大号"};
            for(int i=0;i<DesktopSettings.Sizes.Length;i++){
                int percent=DesktopSettings.Sizes[i];
                var option=new ToolStripMenuItem(names[i]){Checked=preferences.Percent==percent};
                option.Click+=delegate{
                    if(option.Checked)return;
                    pet.ResizePet(percent);
                    foreach(ToolStripItem item in sizes.DropDownItems)if(item is ToolStripMenuItem)((ToolStripMenuItem)item).Checked=item==option;
                };
                sizes.DropDownItems.Add(option);
            }
            var fade=new ToolStripMenuItem("鼠标移入时淡化"){Name="Fade",Checked=preferences.Fade,CheckOnClick=true};
            fade.CheckedChanged+=delegate{preferences.Fade=fade.Checked;pet.UpdateOpacity();save();};
            menu.Items.Insert(4,new ToolStripSeparator());
            menu.Items.Insert(5,sizes);menu.Items.Insert(6,fade);menu.Items.Insert(7,through);
            menu.Items.Insert(8,new ToolStripSeparator());
            var shortcut=new LoginShortcut(testFolder??Environment.GetFolderPath(Environment.SpecialFolder.Startup),Application.ExecutablePath);
            menu.Items.Insert(9,LoginItem(menu,shortcut));
            var width=new TrackBar{Minimum=40,Maximum=192,TickStyle=TickStyle.None,AutoSize=false,Width=200,Height=30};
            var readout=new ToolStripMenuItem{Enabled=false};
            sizes.DropDownItems.Add(new ToolStripSeparator());sizes.DropDownItems.Add(readout);sizes.DropDownItems.Add(new ToolStripControlHost(width));
            width.Scroll+=delegate{pet.SetWidth(width.Value);readout.Text=preferences.Logical+" px";};
            sizes.DropDownOpening+=delegate{
                width.Maximum=pet.Mode==Posture.Peek?128:192;width.Value=preferences.Logical;readout.Text=preferences.Logical+" px";
                for(int n=0;n<3;n++){
                    int px=DesktopSettings.Preset(DesktopSettings.Sizes[n],pet.Mode);
                    var opt=(ToolStripMenuItem)sizes.DropDownItems[n];opt.Text=names[n]+"  "+px+" px";opt.Checked=px==preferences.Logical;
                }
            };
            var poses=new ToolStripMenuItem("小猫与外观"){Name="Modes"};
            foreach(Posture mode in Enum.GetValues(typeof(Posture))){
                Posture value=mode;
                poses.DropDownItems.Add(new[]{"贴边探头","桌角坐姿","任务栏趴姿"}[(int)value],null,delegate{pet.SetMode(value);});
            }
            poses.DropDownOpening+=delegate{for(int n=0;n<3;n++)((ToolStripMenuItem)poses.DropDownItems[n]).Checked=n==(int)pet.Mode;};
            menu.Items.Insert(10,poses);
            menu.Items.Insert(11,new ToolStripMenuItem("应用连接",null,delegate{pet.notice.Clear();choose(true);}));
            menu.Items.Insert(12,new ToolStripMenuItem("设置…",null,delegate{ShowSettings(0);}){Name="Settings"});
            menu.Opening+=delegate{through.Enabled=pet.Visible;};
            pet.RestorePosition(Screen.FromHandle(Handle),dpi);RefreshPet();pet.Show();
            if(first)pet.notice.Welcome(()=>choose(true),()=>choose(false),startup.ElapsedMilliseconds);
            if(compact)Hide();
        }
        void UpdateTrayText(){
            tray.Text="PawPing"+(paused?" · 监控已暂停":"")+(pet!=null && pet.PassThrough?" · 穿透中，右键恢复":" · 双击打开");
        }
        ToolStripMenuItem LoginItem(ContextMenuStrip menu,LoginShortcut shortcut){
            var item=new ToolStripMenuItem("登录 Windows 时启动"){Name="Login"};
            Action refresh=delegate{
                try{
                    var state=shortcut.Inspect();
                    item.Checked=state==LoginShortcut.State.Current;
                    item.Enabled=state!=LoginShortcut.State.Conflict;
                    item.Text=!item.Enabled?"启动目录有同名快捷方式":state==LoginShortcut.State.Previous?
                        "登录时改为启动此版本":"登录 Windows 时启动";
                }catch(Exception){item.Enabled=false;item.Text="无法读取登录启动项";}
            };
            loginRefresh=refresh;menu.Opening+=delegate{refresh();};
            item.Click+=delegate{
                try{shortcut.Set(!item.Checked);}
                catch(Exception e){MessageBox.Show("无法更新登录启动项，请检查启动文件夹权限。\n"+e.GetType().Name,"PawPing");}
                refresh();
            };
            return item;
        }
        DesktopSettings desktopChoice;
        Action saveChoice;
        void TogglePause(){
            if(paused && !AnySource){ShowSettings(2);return;}
            manualPause=!paused;
            SetPause(manualPause);
        }
        void SetPause(bool value){
            paused=value;ConcealPairCode();
            if(!paused && desktopChoice!=null && (!desktopChoice.SetupDone || desktopChoice.CompanionOnly)){
                desktopChoice.SetupDone=true;desktopChoice.CompanionOnly=false;saveChoice();
                if(!desktopChoice.SetupDone || desktopChoice.CompanionOnly)paused=true;
                else pet.notice.Clear();
            }
            pauseItem.Text=pause.Text=paused?"继续监控":"暂停监控";
            UpdateTrayText();
            if(paused && pauseIcon==null)pauseIcon=CreatePauseIcon();
            tray.Icon=paused?pauseIcon:Icon;
            ResetSamples();Log(paused?MonitorState:"重新监控，不补发旧通知");
        }
        void ResetSource(int i){
            if(samplers[i]!=null)samplers[i].Restart(EnabledSource(i));
            rounds[i]=rounds[i].Restart();pending[i].Clear();completions.Forget(i);
            samples[i]=!preferencesUI.Enabled[i]?"已断开":suspended?"电脑休眠":paused?"已暂停":"重新采样中";
        }
        void SourceChanged(int i){
            bool stop=manualPause || !AnySource;
            if(stop!=paused){SetPause(stop);return;}
            ResetSource(i);UpdateDiagnosis();RefreshHome();RefreshPet();
        }
        void ResetSamples(){
            string state=paused?"已暂停":suspended?"电脑休眠":"重新采样中";
            mergeTimer.Stop();
            for(int i=0;i<rounds.Length;i++)ResetSource(i);
            presence.Text=state;UpdateDiagnosis();RefreshHome();RefreshPhone();RefreshPet();
        }
        void PowerChanged(bool sleep){
            suspended=sleep;ConcealPairCode();
            if(sleep){
                networkTimer.Stop();
                if(page==Page.Phone)Navigate(Page.Home);
            }else{
                ScheduleCheck(1200);
                EnsurePanelVisible();
            }
            if(lan!=null)lan.ResetConnection();
            ResetSamples();Log(sleep?"电脑休眠 · 清除待发送提醒":"电脑已唤醒 · 重新检测，不补发旧通知");
        }
        public Probe(bool restorePair=true,bool compact=false,string testFolder=null,bool onboarding=false) {
            isolated=testFolder!=null;
            string directory=testFolder??System.IO.Path.GetDirectoryName(DesktopSettings.DefaultFile);
            surfaceFile=System.IO.Path.Combine(directory,"surface311.ini");
            preferencesUI=SurfacePreferences.Load(surfaceFile);
            phoneRequests=new PhoneRequests(System.IO.Path.Combine(directory,"notices.v1.bin"));
            profile=new PairStore(System.IO.Path.Combine(directory,"pair.bin"));
            var legacyRules=System.IO.Path.Combine(directory,"reminders.ini");
            reminderFile=testFolder==null?System.IO.Path.Combine(directory,"reminders311.ini"):legacyRules;
            rules=ReminderSettings.Load(System.IO.File.Exists(reminderFile)?reminderFile:legacyRules);
            mergeTimer.Tick+=delegate{FlushCompletions(Sensor.LastActivity(),clock.ElapsedMilliseconds);};
            Setup();
            pause.Click += delegate {TogglePause();};
            test.Click += delegate {
                testNote.Text=Alert("测试", "本机通知测试，不是真实任务")
                    ?DateTime.Now.ToString("HH:mm:ss")+" 已请求 Windows 发送通知":"未能请求通知，请检查系统设置";
            };
            tray.Icon=Icon; tray.Text="PawPing · 双击打开"; tray.Visible=true;
            var menu = new ContextMenuStrip(); menu.Items.Add("打开",null,delegate {Restore();});
            menu.Items.Add("退出",null,delegate {Close();}); tray.ContextMenuStrip=menu;
            tray.DoubleClick+=delegate {Restore();};
            Resize+=delegate {if(WindowState==FormWindowState.Minimized) Hide();};
            FormClosed+=delegate {
                exiting=true;ReleaseKey();StopMonitoring();ClearCompletions();foreach(var round in rounds)round.CancelQueued();
                DismissFlyout();if(settingsView!=null)settingsView.Dispose();
                if(pet!=null)pet.Dispose();if(lan!=null)lan.Dispose();tray.Visible=false;tray.Dispose();if(pauseIcon!=null)pauseIcon.Dispose();menu.Dispose();
            };
            Shown+=delegate {
                StartPet(menu,compact,testFolder,onboarding);
                StartMonitoring(restorePair);
                Log("开始检测 · 最小化到托盘，关闭窗口退出");
            };
        }
        void EnsurePanelVisible(){
            if(!Visible || WindowState!=FormWindowState.Normal || !ready)return;
            // Don't reposition a deliberately straddled panel if its title bar is still reachable.
            var titleBar=new Rectangle(Left,Top,Width,Math.Max(1,Px(28)));
            foreach(var screen in Screen.AllScreens){
                Rectangle shownTitle=Rectangle.Intersect(titleBar,screen.WorkingArea);
                if(shownTitle.Width>=Px(96) && shownTitle.Height>=Px(12))return;
            }
            var area=Screen.FromRectangle(Bounds).WorkingArea;
            Fit(dpi,area,Bounds);
        }
        void Restore(){Show();WindowState=FormWindowState.Normal;EnsurePanelVisible();Activate();}
        void Log(string msg){events.Items.Insert(0,DateTime.Now.ToString("HH:mm:ss")+"    "+msg);if(events.Items.Count>100)events.Items.RemoveAt(100);}
        bool Alert(string app,string message){
            try{
                tray.ShowBalloonTip(4000,"PawPing · "+app,message,ToolTipIcon.Info);
                Log(app+" · 已请求本机提醒："+message);return true;
            }catch(System.ComponentModel.Win32Exception){Log(app+" · Windows 未接受本机提醒请求");return false;}
        }
        static readonly string[] Names={"未检测到","未知","空闲","工作中","等待确认","确认结束中","已回到空闲","重新检测中"};
        void UpdateDiagnosis(){diagnosis.Text=Apps[0]+"   ·   "+samples[0]+"\n"+Apps[1]+"   ·   "+samples[1];}
        void Apply(int i,Reading r,long at){
            ApplyReading(i,r,at,Sensor.LastActivity(),Sensor.GetForegroundWindow()==r.Window,clock.ElapsedMilliseconds);
        }
        void ApplyReading(int i,Reading r,long at,Activity input,bool active,long now){
            if(exiting || !EnabledSource(i))return;
            var t=rounds[i]; var before=t.State;long former=t.NoticeId;t.Update(r,at);
            // Only positive continuous evidence can retire a transmitted card.
            if(former!=0 && former!=t.NoticeId && !t.Discontinuous && !t.IdentityGap &&
                (t.State==Signal.Busy || t.State==Signal.Ended || t.State==Signal.Waiting))
                if(!phoneRequests.Retire(former))Log("撤销未能持久保存 · 手机可能保留旧提醒");
            if(t.Switched) Log(Apps[i]+" · 选中项变化，重置计时");
            string name=t.State==Signal.Waiting?(t.Request==Prompt.Question?"等待回答":"等待授权"):Names[(int)t.State]; string app=Apps[i];
            string duration=Duration(t.Elapsed);
            samples[i]=name+"  ·  "+r.Hint+"  ·  "+DateTime.Now.ToString("HH:mm:ss");
            UpdateDiagnosis();RefreshHome();
            if ((before!=t.State || t.WaitingNotice) && !(before==Signal.Ended && t.State==Signal.Idle)) Log(app+" · "+name+" · "+r.Hint+" · "+duration);
            bool awayNow=input.Away(rules);
            presence.Text=input.Input.HasValue?"键鼠空闲 "+input.Seconds+" 秒    ·    "+(awayNow?"可能已离开":"近期有操作"):"无法判断键鼠空闲";
            bool remote=always || awayNow;
            if(!remote)foreach(var round in rounds)round.CancelQueued();
            if(preferencesUI.Done)pending[i].Observe(t,active,input,rules,now);else pending[i].Clear();
            if(t.Discontinuous || (t.State!=Signal.Ended && t.State!=Signal.Idle))completions.Forget(i);
            bool announce=preferencesUI.Wait && t.WaitingNotice;
            bool present=pending[i].PresentNow && WaitingCount==0;
            bool first=present && completions.Add(i,now,rules.Merge);
            if(preferencesUI.Sound && (announce || first) && !awayNow)playSound();
            RefreshPet(first);
            if(present && !rules.Desktop && !always && pet!=null && !pet.IsDisposed)
                pet.notice.UpdateDone(completions.Mask,rounds,Apps,true,()=>OpenFlyout(8));
            // Prompt cards bypass the completion window, including when a finish is already buffered.
            bool again=t.NeedsRepeat(preferencesUI.Wait && remote,rules,now,lan==null?null:lan.NoticeScope);
            bool waiting=preferencesUI.Wait && t.NeedsPhone(remote);
            if(waiting || again || announce){
                string text=t.Request==Prompt.Question?"有问题等你回答":"可能正在等待授权，请查看";
                Delivery sent=null;
                if(waiting || again)sent=SendNotice(t,app,again?"再次提醒 · "+name:name,again?"再次提醒："+text:text,again,always?null:input.Input);
                if(announce && sent==null && (awayNow || !active))Alert(app,text);
            }
            FlushCompletions(input,now);
        }
        readonly CompletionGroup completions=new CompletionGroup();
        void ClearCompletions(){
            mergeTimer.Stop();completions.Clear();foreach(var slot in pending)slot.Clear();
        }
        void FlushCompletions(Activity input,long now){
            mergeTimer.Stop();
            if(exiting || suspended || paused || !preferencesUI.Done)return;
            int delay,mask;
            var foreground=rules.Desktop?Sensor.GetForegroundWindow():IntPtr.Zero;
            while((mask=Pending.Due(pending,rounds,input,rules,now,out delay,foreground))!=0){
                int i=mask==2?1:0;
                string app=mask==3?"PawPing":Apps[i];
                string text=mask==3?Pending.Summary(Duration(rounds[0].Elapsed),Duration(rounds[1].Elapsed)):
                    "已恢复空闲，请查看结果 · "+Duration(rounds[i].Elapsed);
                bool local=pending[i].Local;
                var item=local?null:SendNotice(null,app,mask==3?"两项恢复空闲":"恢复空闲",text,false,always?null:input.Input);
                for(int n=0;n<2;n++)if((mask&(1<<n))!=0)pending[n].Submitted(item,mask==3);
                if(local || item==null && input.Away(rules))Alert(app,text);
            }
            if(delay>0){mergeTimer.Interval=delay;mergeTimer.Start();}
        }
        Delivery SendNotice(Round owner,string app,string kind,string text,bool again=false,uint? requiredInput=null){
            var item=lan!=null && lan.Connected?new Delivery(app,kind,text){Again=again,RequiredInput=requiredInput,NoticeId=owner==null?0:owner.NoticeId}:null;
            Submission result=item==null?Submission.Offline:lan.Submit(item);
            string status;
            if(result==Submission.Accepted){
                if(owner!=null)owner.MarkQueued(item,again,lan.NoticeScope);
                status="已排队 · "+item.Tag;
            }else{
                string reason=result==Submission.Full?"队列已满":lan==null?"未开启连接":"手机离线";
                if(owner!=null && !owner.FirstSkip(reason))return null;
                status="未发送 · "+reason+" · "+app+" · "+kind;
                item=null;
            }
            Log(status);lastPhoneEvent=status;
            if(page==Page.Phone && stage==PhoneStage.Online)linkStatus.Text=status;
            return item;
        }
        internal static void UseEmbeddedQr(){
            AppDomain.CurrentDomain.AssemblyResolve+=delegate(object sender, ResolveEventArgs e){
                if(!e.Name.StartsWith("QRCoder,"))return null;
                using(var stream=typeof(Probe).Assembly.GetManifestResourceStream("QRCoder.dll"))using(var mem=new System.IO.MemoryStream()){stream.CopyTo(mem);return System.Reflection.Assembly.Load(mem.ToArray());}
            };
        }
        [STAThread] static int Main(string[] args){
            UseEmbeddedQr();
            if(args.Length==1 && args[0]=="--test") return Tests.Run();
            if(args.Length==1 && args[0]=="--probe") {
                for(int j=0;j<4;j++) {foreach(string app in Apps){var r=Sensor.Read(app); Console.WriteLine(app+" "+r.State+" "+r.Hint);}Thread.Sleep(1600);}return 0;
            }
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            return RunDesktop(args);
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
        static void MarkSubmitted(Round t){
            var item=new Delivery("App","test","test",0);t.MarkQueued(item);
            item.Start(1);item.Sent();item.Acknowledge(true,0);
        }
        static void DeliveryTests(){
            var h=(IntPtr)1;var t=new Round();var question=new Reading(Signal.Waiting,"",h,Prompt.Question);
            var idle=new Reading(Signal.Idle,"",h);var busy=new Reading(Signal.Busy,"",h);
            t.Update(question,0);
            Check(t.FirstSkip("offline") && !t.FirstSkip("offline") && t.FirstSkip("full"),"coalesce unchanged offline and full reasons");
            var d=new Delivery("ChatGPT","test","body",0);t.MarkQueued(d);
            Check(!t.NeedsPhone(true) && !d.Describe().Contains("body"),"in queue is not a receipt or a new send");
            d.Disconnect();Check(t.NeedsPhone(true) && !t.NeedsPhone(false),"only unsent current requests retry after disconnect");
            d=new Delivery("ChatGPT","test","",0);t.MarkQueued(d);t.Update(idle,1700);
            Check(d.State==Receipt.Cancelled && !d.Start(1800) && !t.NeedsPhone(true),"withdraw disappeared request before write");
            t.Update(question,3400);Check(t.NeedsPhone(true),"withdrawn question can return");
            d=new Delivery("ChatGPT","test","",0);t.MarkQueued(d);d.Start(1);d.Disconnect();
            Check(d.State==Receipt.Unknown && !t.NeedsPhone(true),"interrupted write never auto replays");
            t.Update(busy,5100);t.Update(question,6800);
            d=new Delivery("ChatGPT","test","",0);t.MarkQueued(d);d.Start(3);d.Sent();d.Disconnect();
            Check(d.State==Receipt.Unknown && !t.NeedsPhone(true) && d.Describe().Contains("未知"),"lost ACK is not success or a retry");
            d=new Delivery("Cherry Studio","test","",Int32.MaxValue-50);
            Check(!d.Start(unchecked(Int32.MaxValue+9950)) && d.State==Receipt.Expired,"expire after 10 s across clock wrap");
            d=new Delivery("Cherry Studio","test","",0);t.MarkQueued(d);t.Update(busy,8500);
            Check(d.State==Receipt.Cancelled,"resume invalidates unclaimed approval");
            t.Update(idle,10200);t.Update(idle,12200);t.Update(idle,14200);
            d=new Delivery("ChatGPT","test","",0);t.MarkQueued(d);t.Update(idle,15900);
            Check(d.State==Receipt.Queued,"continued idle retains current completion");
            t.Update(busy,17600);Check(!d.Start(100),"new work cancels stale completion");
            var matcher=new Signals(false);matcher.Add("Stop generating",false);
            Check(matcher.Result(h,false).State==Signal.Busy,"disabled ChatGPT stop generating remains busy");
            matcher=new Signals(true);matcher.Add("暂停",false);
            Check(matcher.Result(h,false).State==Signal.Unknown,"disabled generic pause not work");
            matcher.Add("先讨论",true);matcher.Add("提交",true);matcher.Add("仅允许一次",true);
            Check(matcher.Result(h,false).State==Signal.Unknown,"conflicting prompt cards do not guess a request");
            matcher=new Signals(true);for(int j=0;j<48;j++)matcher.Add("跳转到用户消息 "+j,true);matcher.Add("暂停",true);
            Check(matcher.Result(h,false).State==Signal.Busy,"Cherry navigation entries do not mask composer");
        }
        static void ReminderTests(){
            var slots=new[]{new Pending(),new Pending()};var a=new Round();var b=new Round();var rounds=new[]{a,b};
            var rules=new ReminderSettings();var here=new Activity(10,5);var gone=new Activity(10,90);
            var click=new Activity(20,0);var later=new Activity(20,120);
            int delay=0;Func<Activity,long,int> due=(input,now)=>Pending.Due(slots,rounds,input,rules,now,out delay);
            a.State=Signal.Ending;slots[0].Observe(a,true,here,rules,0);
            a.State=Signal.Ended;a.Notify=true;a.Elapsed=30000;slots[0].Observe(a,true,here,rules,4000);
            Check(due(here,4000)==0 && !new Activity().Away(rules) && !new Activity(10,89).Away(rules),"quiet until idle threshold, missing input never implies away");
            a.State=Signal.Idle;a.Notify=false;slots[0].Observe(a,true,gone,rules,89000);
            Check(due(gone,89000)==1,"leaving AI in foreground without new input still reminds");
            slots[0].Submitted(null,false);Check(due(gone,92000)==0,"late departure once");
            slots[0].Clear();a.State=Signal.Ending;slots[0].Observe(a,true,here,rules,0);
            a.State=Signal.Ended;a.Notify=true;slots[0].Observe(a,true,click,rules,5000);
            a.State=Signal.Idle;a.Notify=false;slots[0].Observe(a,true,later,rules,125000);
            Check(due(later,125000)==0,"foreground input during confirmation clears pending");
            slots[0].Clear();a.State=Signal.Ending;slots[0].Observe(a,true,here,rules,0);
            slots[0].Observe(a,true,click,rules,2000);
            a.State=Signal.Ended;a.Notify=true;slots[0].Observe(a,false,click,rules,4000);
            a.State=Signal.Idle;a.Notify=false;slots[0].Observe(a,false,later,rules,124000);
            Check(due(later,124000)==0,"foreground input is remembered even if focus leaves before confirmation");
            a.State=Signal.Ended;a.Notify=true;slots[0].Observe(a,false,here,rules,0);
            a.State=Signal.Idle;a.Notify=false;slots[0].Observe(a,false,later,rules,120000);
            Check(due(later,120000)==0,"new input after finish drops stale completion");
            a.State=Signal.Ended;a.Notify=true;slots[0].Observe(a,false,here,rules,0);
            a.State=Signal.Unknown;slots[0].Observe(a,false,gone,rules,1000);Check(due(gone,1000)==0,"unknown clears pending");
            b.State=Signal.Busy;a.State=Signal.Ended;a.Elapsed=29999;slots[0].Observe(a,false,gone,rules,0);
            Check(due(gone,0)==0 && delay==0,"short completion never opens merge window");
            a.Elapsed=30000;slots[0].Observe(a,false,gone,rules,0);
            Check(due(gone,0)==0 && delay==5000 && due(gone,4999)==0 && delay==1,"only hold a finish when another can join");
            Check(due(gone,5000)==1,"single finish bounded to five seconds");
            b.State=Signal.Ended;b.Notify=true;b.Elapsed=44000;slots[1].Observe(b,false,gone,rules,5000);
            Check(due(gone,5000)==3,"two eligible finishes share one notification at boundary");
            var d=new Delivery("PawPing","merged","test");foreach(var s in slots)s.Submitted(d,true);
            a.State=Signal.Busy;slots[0].Observe(a,false,gone,rules,6000);
            Check(d.State==Receipt.Cancelled && due(gone,6000)==2,"sibling resuming before write keeps valid result");
            slots[1].Submitted(null,false);a.State=Signal.Ended;slots[0].Observe(a,false,gone,rules,8000);
            Check(due(click,8200)==0 && due(later,9000)==0,"input during buffering cancels permanently");
            rules.Always=true;rules.Merge=false;b.State=Signal.Busy;slots[0].Observe(a,true,here,rules,10000);
            Check(due(here,10000)==1 && delay==0,"always send and unmerged mode bypass both waits");
            var prompt=new Reading(Signal.Waiting,"",(IntPtr)1,Prompt.Question);var t=new Round();t.Update(prompt,0);MarkSubmitted(t);
            Check(!t.NeedsRepeat(true,rules,0) && !t.NeedsRepeat(true,rules,600000),"repeat disabled by default");
            rules.Repeat=true;rules.RepeatMinutes=1;
            Check(!t.NeedsRepeat(true,rules,600000) && !t.NeedsRepeat(true,rules,659999) && t.NeedsRepeat(true,rules,660000),"repeat timer starts only after confirmed first send");
            Check(!t.NeedsRepeat(false,rules,660001) && !t.NeedsRepeat(true,rules,720001) && t.NeedsRepeat(true,rules,780001),"new departure requires full repeat interval");
            var repeat=new Delivery("ChatGPT","again","",0);t.MarkQueued(repeat,true);repeat.Disconnect();
            Check(t.NeedsRepeat(true,rules,780002),"retry confirmed unwritten follow-up");
            repeat=new Delivery("ChatGPT","again","",0);t.MarkQueued(repeat,true);repeat.Start(1);repeat.Sent();repeat.Acknowledge(true,0);
            Check(!t.NeedsRepeat(true,rules,1800000) && !t.NeedsPhone(true),"one follow-up only, never periodic");
            foreach(bool rejected in new[]{true,false}){
                t=new Round();t.Update(prompt,0);d=new Delivery("ChatGPT","test","",0);t.MarkQueued(d);d.Start(1);d.Sent();
                if(rejected)d.Acknowledge(true,9);else d.Disconnect();
                Check(!t.NeedsRepeat(true,rules,0) && !t.NeedsRepeat(true,rules,600000),"no repeat after "+d.State);
            }
        }
        static void DesktopTests(){
            var cfg=new ReminderSettings{Desktop=true};var here=new Activity(10,1);var typing=new Activity(20,0);
            var h=(IntPtr)17;var a=new Round();
            for(int n=0;n<=17;n++)a.Update(new Reading(n<15?Signal.Busy:Signal.Idle,"",h),n*2000);
            Check(a.Notify && a.Elapsed==30000 && !a.Discontinuous,"continuous 30 s desktop fixture");
            var b=new Round{State=Signal.Busy,Elapsed=50000};var rounds=new[]{a,b};
            var slots=new[]{new Pending(),new Pending()};int delay;
            slots[0].Observe(a,false,here,cfg,0);
            Check(slots[0].Local && Pending.Due(slots,rounds,typing,cfg,1000,out delay)==0 && delay==4000,"typing elsewhere keeps a pending local completion");
            Check(Pending.Due(slots,rounds,typing,cfg,5000,out delay,h)==0 && Pending.Due(slots,rounds,typing,cfg,6000,out delay)==0,"return to the AI window cancels a local finish before dispatch");
            slots[0].Observe(a,false,here,cfg,0);b.State=Signal.Ended;b.Notify=true;slots[1].Observe(b,false,typing,cfg,3100);
            Check(Pending.Due(slots,rounds,typing,cfg,3100,out delay)==3 && slots[0].Local && slots[1].Local,"two local finishes share one desktop notification");
            foreach(var s in slots)s.Submitted(null,true);
            Check(Pending.Due(slots,rounds,new Activity(20,120),cfg,123100,out delay)==0,"no later phone replay of desktop alert");
            slots[0].Clear();slots[1].Clear();slots[0].Observe(a,true,here,cfg,0);
            Check(!slots[0].Local && Pending.Due(slots,rounds,here,cfg,0,out delay)==0,"foreground completion stays quiet");
            slots[0].Clear();a.Elapsed=29999;slots[0].Observe(a,false,here,cfg,0);
            Check(!slots[0].Local && Pending.Due(slots,rounds,here,cfg,0,out delay)==0,"short jobs do not alert the desktop");
            a.Elapsed=30000;cfg.Always=true;slots[0].Observe(a,false,here,cfg,0);
            Check(!slots[0].Local && Pending.Due(slots,rounds,here,cfg,0,out delay)==1,"always-send phone override does not also notify locally");
        }
        static void PromptTests(){
            var h=(IntPtr)1;
            var approval=new Reading(Signal.Waiting,"仅允许一次",h);
            var question=new Reading(Signal.Waiting,"等待回答",h,Prompt.Question);
            var idle=new Reading(Signal.Idle,"发送",h);
            var busy=new Reading(Signal.Busy,"暂停",h);
            var t=new Round();t.Update(approval,0);
            Check(t.WaitingNotice && !t.NeedsPhone(false),"prompt respects away policy");
            t.Update(approval,1700);Check(t.NeedsPhone(true),"prompt eligible after departure");
            t.Update(approval,3400);Check(!t.WaitingNotice && t.NeedsPhone(true),"retry unqueued prompt");
            MarkSubmitted(t);t.Update(question,5100);
            Check(t.WaitingNotice && t.NeedsPhone(true),"approval directly to question");
            MarkSubmitted(t);t.Update(idle,6800);t.Update(question,8500);
            Check(!t.WaitingNotice && !t.NeedsPhone(true),"idle flicker does not repeat question");
            t.Update(new Reading(Signal.Unknown,"",h),9000);t.Update(question,9800);
            Check(!t.NeedsPhone(true),"recovery preserves queued prompt");
            t.Update(approval,11000);Check(t.WaitingNotice && t.NeedsPhone(true),"question directly to approval");
            MarkSubmitted(t);t.Update(busy,12000);t.Update(approval,13000);
            Check(t.WaitingNotice && t.NeedsPhone(true),"new approval after work resumed");
            MarkSubmitted(t);approval.Selection="other";t.Update(approval,14000);
            Check(t.Switched && t.WaitingNotice && t.NeedsPhone(true),"new selection resets waiting delivery");
            t=new Round();t.Update(busy,0);t.Update(idle,1000);t.Update(idle,8000);
            Check(!t.Notify && t.State==Signal.Ending,"long sample gap cannot confirm end");
            t.Update(idle,10000);t.Update(idle,12000);
            Check(t.Notify && t.Elapsed==1000,"resume confirmation without inflating task time");
            var c=new Signals(true);c.Add("拒绝",true);for(int j=0;j<8;j++)c.Add("复制",true);c.Add("执行",true);
            Check(c.Result(h,false).State==Signal.Unknown,"unrelated actions not paired");
            c=new Signals(true);c.Add("暂停",true);for(int j=0;j<32;j++)c.Add("复制",true);c.Add("允许一次",true);
            Check(c.Result(h,true).State==Signal.Busy,"distant historical approval ignored");
            c=new Signals(true);c.Add("Next",false);c.Add("Discuss first",true);
            Check(c.Result(h,false).Request==Prompt.Question,"English question with disabled Next");
        }
        public static int Run(){try {
            var t=new Round();var busy=new Reading(Signal.Busy,"",(IntPtr)1);var idle=new Reading(Signal.Idle,"",(IntPtr)1);
            t.Update(idle,0); Check(!t.Notify,"startup");
            t.Update(busy,1000);t.Update(idle,3000);t.Update(busy,5000);Check(!t.Notify && t.Elapsed==4000,"short pause");
            t.Update(idle,6000);t.Update(idle,8000);t.Update(idle,10000);Check(t.Notify && t.Elapsed==5000,"stable return");
            t.Update(idle,12000);Check(!t.Notify,"dedupe");
            foreach(var s in new[]{Signal.Unknown,Signal.Offline}){ t=new Round(); t.Update(busy,0);t.Update(new Reading(s,"",(IntPtr)1),1000);t.Update(idle,2000);t.Update(idle,8000);Check(!t.Notify,s.ToString()); }
            t.Update(busy,9000);t.Update(new Reading(Signal.Idle,"",(IntPtr)2),11000);Check(t.State==Signal.Idle,"window change");
            t.Update(busy,12000);t.Update(idle,40000);Check(t.State==Signal.Idle,"sleep gap");
            var wait=new Reading(Signal.Waiting,"",(IntPtr)1);t.Update(wait,41000);Check(t.WaitingNotice,"approval");t.Update(wait,42000);Check(!t.WaitingNotice,"approval dedupe");
            t.Update(idle,44000);t.Update(idle,46500);t.Update(idle,49000);Check(t.State==Signal.Ended && !t.Notify,"approval disappeared");
            Check(Sensor.Identify("暂停",true)==Signal.Busy && Sensor.Identify("暂停",false)==Signal.Unknown,"app labels");
            Check(Sensor.Identify("开启语音聊天",false)==Signal.Idle && Sensor.Identify("开启语音聊天",true)==Signal.Unknown,"voice chat idle");
            Check(Sensor.IsJump("跳转到用户消息 12") && Sensor.IsJump("Jump to user message 21") && !Sensor.IsJump("停止"),"navigation excluded");
            t=new Round();busy.Selection="a";idle.Selection="b";t.Update(busy,0);t.Update(idle,2000);
            Check(t.Switched && t.State==Signal.Idle && !t.Notify,"selection changed");
            var reused=new Round();reused.Update(new Reading(Signal.Busy,"",(IntPtr)12){ProcessId=123},0);
            reused.Update(new Reading(Signal.Idle,"",(IntPtr)12){ProcessId=456},2000);
            Check(reused.Discontinuous && reused.State==Signal.Idle && !reused.Notify,"restart with same window handle never reports completion");
            using(var s=new Sampler(null,null)){
                for(int i=0;i<5;i++)s.Delay(Signal.Idle);
                Check(s.Delay(Signal.Idle)==3400 && s.Delay(Signal.Busy)==1700,"idle backoff and immediate return to working cadence");
                Check(s.Delay(Signal.Unknown)==450 && s.Delay(Signal.Unknown)==450 && s.Delay(Signal.Unknown)==1700,"two fast retries before provider backoff");
                s.Delay(Signal.Offline);s.Delay(Signal.Offline);
                Check(s.Delay(Signal.Offline)==6000 && s.Delay(Signal.Waiting)==1700,"missing client backs off and waiting resumes normal cadence");
            }
            ReminderTests();
            DesktopTests();
            RecoveryTests();
            PromptTests();
            DeliveryTests();
            Check(Lan.Private(System.Net.IPAddress.Parse("192.168.1.1")) && !Lan.Private(System.Net.IPAddress.Parse("8.8.8.8")),"LAN only");
            Check(Probe.LayoutTests()==126,"126 panel and pairing layouts");
            Console.WriteLine(count+" passed");return 0;
        }catch(Exception e){Console.WriteLine("FAIL "+e.Message);return 1;}}
    }
}
