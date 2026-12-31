using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace PawPing {
    enum Mood { Rest, Work, Attention }

    // The pose survives a brief loss of UIA signal. A hop is an interruptible overlay,
    // not a fourth state, and its clock is independent of the sensor sample interval.
    sealed class PetMotion {
        public Mood Pose { get; private set; }
        public bool Fast { get; private set; }
        public bool Paused { get; private set; }
        long since, hopStart=-1;
        public const int HopStep=80, HopLength=7*HopStep;
        public bool Hopping(long now){return hopStart>=0 && now-hopStart<HopLength;}
        public int Interval(long now){return Hopping(now)?HopStep:Pose==Mood.Rest?800:Pose==Mood.Attention?100:Fast?85:140;}
        public int Frame(long now){
            if(Hopping(now))return (int)((now-hopStart)/HopStep);
            long elapsed=now-since;
            if(Pose==Mood.Rest)return (int)(elapsed/100%40);
            return (int)(elapsed/Interval(now)%240);
        }
        // Advance only when an actual pixel can change. Breathing has two images per cycle.
        public int Delay(long now){
            if(Hopping(now))return HopStep-(int)((now-hopStart)%HopStep);
            int phase=(int)((now-since)%4000);
            if(Pose==Mood.Rest)return (phase<1600?1600:phase<3200?3200:5600)-phase;
            if(Pose==Mood.Attention && phase>=1200)return 4000-phase;
            int period=Interval(now);
            return period-(int)((now-since)%period);
        }
        public static Mood Resolve(Round[] rounds,bool paused,out bool parallel){
            int workers=0;bool waiting=false;
            if(!paused)foreach(var round in rounds){
                bool transient=round.State==Signal.Recovering || round.State==Signal.Ending;
                if(round.State==Signal.Waiting || (transient && round.Request!=Prompt.None))waiting=true;
                else if(round.State==Signal.Busy || transient)workers++;
            }
            parallel=workers>1;
            return waiting?Mood.Attention:workers>0?Mood.Work:Mood.Rest;
        }
        public bool Update(Round[] rounds,bool paused,bool completed,long now){
            Mood old=Pose;bool fast=Fast,wasPaused=Paused,parallel;long oldHop=hopStart;
            Mood next=Resolve(rounds,paused,out parallel);
            if(next!=Pose || Fast!=parallel)since=now;
            Pose=next;Fast=parallel;Paused=paused;
            if(paused || Pose==Mood.Attention)hopStart=-1;
            else if(completed && !Hopping(now))hopStart=now;
            return old!=Pose || fast!=Fast || wasPaused!=paused || oldHop!=hopStart;
        }
    }

    sealed partial class Companion : Form {
        internal bool TapForList {get;set;}

        internal readonly PetBubble notice;
        readonly PawStrip paws=new PawStrip();
        internal int DisplayDpi{get{return scale;}}
        internal int Overlap{get;private set;}
        internal Posture Mode{get{return settings.Mode;}}
        internal byte LayerAlpha {get;private set;}
        internal bool Presented {get;private set;}

        readonly ToolTip tip=new ToolTip();
        readonly Action open;
        readonly PetMotion motion=new PetMotion();
        readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
        Point down,origin;
        bool pressed,dragging,hover,passThrough;
        readonly DesktopSettings settings;
        readonly Action save;

        readonly Performance actor=new Performance();
        readonly Frames frames=new Frames();
        readonly Timer playback=new Timer();
        Point contact;
        long pressedAt;
        internal Action QuickMenu;
        bool reduced;
        internal bool Animating {get{return !reduced && actor.Active!=Gesture.Still;}}
        internal void Presentation(bool top,bool reduce){
            wantTop=top;TopMost=top;paws.TopMost=top;notice.TopMost=top;
            if(reduced!=reduce){reduced=reduce;actor.Show(Visible && !reduce,clock.ElapsedMilliseconds);Advance();ScheduleFrame();}
            KeepAbove();
        }
        internal void PreviewGesture(){if(!reduced){actor.Stroke(clock.ElapsedMilliseconds);ScheduleFrame();}}
        internal bool Scheduled {get{return playback.Enabled;}}
        internal int DisplayedFrame {get;private set;}
        void ScheduleFrame(){
            playback.Stop();
            if(reduced || Disposing || IsDisposed || !Visible)return;
            if(DisplayedFrame!=actor.Key)Advance(false);
            if(actor.Due==long.MaxValue)return;
            playback.Interval=(int)Math.Max(15,Math.Min(30000,actor.Due-clock.ElapsedMilliseconds));
            playback.Start();
        }
        void PlaybackTick(object sender,EventArgs e){
            actor.Tick(clock.ElapsedMilliseconds);ScheduleFrame();
        }
        public static readonly string[] Titles={"休息","工作中","等你"};
        public Companion(Action showPanel,Action conceal,ContextMenuStrip menu,DesktopSettings preferences,Action saveSettings){
            settings=preferences;save=saveSettings;notice=new PetBubble(this);
            open=showPanel;Text="PawPing";FormBorderStyle=FormBorderStyle.None;
            ShowInTaskbar=false;TopMost=true;StartPosition=FormStartPosition.Manual;
            AutoScaleMode=AutoScaleMode.None;Cursor=Cursors.Hand;
            LayerAlpha=255;ContextMenuStrip=menu;
            FormClosing+=delegate(object sender,FormClosingEventArgs e){if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;conceal();}};

            playback.Tick+=PlaybackTick;
            VisibleChanged+=delegate{
                if(Disposing || IsDisposed)return;
                actor.Show(Visible && !reduced,clock.ElapsedMilliseconds);
                if(!Visible){notice.Clear();paws.Hide();frames.Dispose();}
                hover=false;UpdateOpacity();KeepAbove();Advance();ScheduleFrame();
            };
            SizeChanged+=delegate{Advance();};
            LocationChanged+=delegate{if(Visible && !Disposing){notice.Reposition();if(paws.Visible)paws.Location=new Point(Left,Bottom);}};
            tip.InitialDelay=300;tip.ShowAlways=true;
        }
        void Advance(bool layout=true){
            if(Disposing || IsDisposed)return;
            if(!Visible || !IsHandleCreated || ClientSize.Width<1 || ClientSize.Height<1)return;
            DisplayedFrame=reduced?0:actor.Key;
            using(var image=frames.Paint(Mode,DisplayedFrame,new Size(Width,Height+Overlap))) {
                if(Overlap>0){
                    using(var upper=image.Clone(ClientRectangle,PixelFormat.Format32bppPArgb))Presented=AlphaWindow.Show(this,upper,LayerAlpha);
                }else Presented=AlphaWindow.Show(this,image,LayerAlpha);
                paws.Present(this,image,Overlap,LayerAlpha);
            }
            if(layout)notice.Reposition();
        }
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override CreateParams CreateParams {get{
            var p=base.CreateParams;p.ExStyle|=0x08000000|0x80|0x80000;
            if(wantTop && TopMost)p.ExStyle|=8; // Preserve WS_EX_TOPMOST when UpdateStyles rebuilds ExStyle.
            if(passThrough)p.ExStyle|=0x20; // WS_EX_TRANSPARENT on a layered window
            return p;
        }}
        public bool PassThrough {
            get{return passThrough;}
            set{
                if(passThrough==value)return;
                passThrough=value;hover=false;UpdateOpacity();UpdateStyles();KeepAbove();Advance();
            }
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int index);
        [System.Runtime.InteropServices.DllImport("user32.dll",SetLastError=true)] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int width,int height,uint flags);
        internal int NativeFailures {get;private set;}
        internal int LastPositionError {get;private set;}
        bool positioning,wantTop=true;
        protected override void OnHandleCreated(EventArgs e){
            base.OnHandleCreated(e);
            KeepAbove();
        }
        protected override void OnShown(EventArgs e){base.OnShown(e);KeepAbove();}
        void KeepAbove(){
            if(!positioning && !RestoreAbove() && IsHandleCreated && !Disposing){
                // One deferred retry, never spin on a failing or retired handle.
                IntPtr target=Handle;
                BeginInvoke(new Action(delegate{
                    if(IsHandleCreated && !Disposing && Handle==target)RestoreAbove();
                }));
            }
        }
        bool RestoreAbove(){
            if(!wantTop || !TopMost || !Visible || !IsHandleCreated || Disposing || (GetWindowLong(Handle,-20)&8)!=0)return true;
            positioning=true;
            try{
                bool ok=SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x13);
                if(ok && (GetWindowLong(Handle,-20)&8)!=0)return true;
                LastPositionError=ok?0:System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                NativeFailures++;
                System.Diagnostics.Trace.WriteLine("Topmost not restored: "+LastPositionError);
                return false;
            }finally{positioning=false;}
        }
        public void UpdateOpacity(){
            double value=passThrough?0.35:settings.Fade && hover && !dragging?0.4:1.0;
            byte alpha=(byte)Math.Round(value*255);
            if(LayerAlpha!=alpha){LayerAlpha=alpha;Advance();KeepAbove();}
        }
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;UpdateOpacity();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;UpdateOpacity();}
        public static Rectangle Place(Point p,int dpi,Rectangle area,int percent=100){
            var size=Character.Measure(Posture.Peek,DesktopSettings.Preset(percent,Posture.Peek),dpi,area.Size);
            return Clamp(p,area,size);
        }
        static Rectangle Clamp(Point p,Rectangle area,Size size){
            return new Rectangle(Math.Max(area.Left,Math.Min(area.Right-size.Width,p.X)),Math.Max(area.Top,Math.Min(area.Bottom-size.Height,p.Y)),size.Width,size.Height);
        }
        void ArrangePet(Point p,Screen screen,bool dock){
            var area=screen.WorkingArea;var size=Character.Measure(Mode,settings.Logical,scale,area.Size);
            Overlap=0;
            if(dock && Mode==Posture.Peek){
                Overlap=Math.Min(Math.Max(0,screen.Bounds.Bottom-area.Bottom),(int)Math.Round(size.Width*.050));
                size.Height-=Overlap;
            }
            if(dock)p.Y=area.Bottom-size.Height;
            Bounds=Clamp(p,area,size);Advance();
        }
        int scale=96;
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point point,uint flags);
        [System.Runtime.InteropServices.DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor,int type,out uint x,out uint y);
        static int MonitorDpi(Screen screen,int fallback){
            uint x,y;
            return GetDpiForMonitor(MonitorFromPoint(screen.Bounds.Location,2),0,out x,out y)==0 && x>0?(int)x:fallback;
        }
        // WinForms can clamp a very small borderless form's height while creating
        // its first HWND on a secondary monitor. Reapply the logical size there
        // once the per-monitor window exists, without rewriting the saved position.
        Screen initialScreen;
        protected override void OnVisibleChanged(EventArgs e){
            if(Visible && IsHandleCreated && initialScreen!=null){
                var screen=initialScreen;initialScreen=null;
                RestorePosition(screen,scale);
            }
            base.OnVisibleChanged(e);
        }
        public void RestorePosition(Screen fallback,int dpi){
            var screen=Array.Find(Screen.AllScreens,s=>String.Equals(s.DeviceName,settings.Display,StringComparison.OrdinalIgnoreCase))??fallback;
            if(!IsHandleCreated)initialScreen=screen;
            scale=MonitorDpi(screen,dpi);
            var target=settings.Restore(screen.DeviceName,screen.WorkingArea,scale);
            ArrangePet(target.Location,screen,Mode!=Posture.Sit && target.Bottom>=screen.WorkingArea.Bottom-2);
        }
        void RememberPosition(){
            var screen=Screen.FromRectangle(Bounds);
            settings.Remember(screen.DeviceName,screen.WorkingArea,Bounds);save();
        }
        public void DockCorner(Screen screen){
            settings.Display="";
            RestorePosition(screen,scale);RememberPosition();
        }
        public void ResizePet(int percent){settings.Percent=percent;SetWidth(DesktopSettings.Preset(percent,Mode));}
        public void SetWidth(int logical){SetWidth(logical,true);}
        internal void CommitSize(){RememberPosition();}
        internal void SetWidth(int logical,bool persist){
            var screen=Screen.FromRectangle(Bounds);int bottom=Bottom;
            if(Mode==Posture.Peek)settings.PeekWidth=Math.Max(40,Math.Min(128,logical));
            else settings.BodyWidth=Math.Max(40,Math.Min(192,logical));
            var size=Character.Measure(Mode,settings.Logical,scale,screen.WorkingArea.Size);
            ArrangePet(new Point(Left+(Width-size.Width)/2,bottom-size.Height),screen,bottom>=screen.WorkingArea.Bottom-2);
            if(persist)RememberPosition();
        }
        public void SetMode(Posture next){
            if(next!=Mode)actor.Show(Visible && !reduced,clock.ElapsedMilliseconds);
            settings.Mode=next;
            var screen=Screen.FromRectangle(Bounds);var area=screen.WorkingArea;
            var size=Character.Measure(Mode,settings.Logical,scale,area.Size);
            var anchor=new Point(Left+(Width-size.Width)/2,area.Bottom-size.Height);
            if(next==Posture.Sit)anchor.X=area.Right-size.Width-24*scale/96;
            ArrangePet(anchor,screen,true);RememberPosition();ScheduleFrame();
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x007B && QuickMenu!=null){QuickMenu();m.Result=IntPtr.Zero;return;}
            if(m.Msg==0x02E0){
                scale=(int)(m.WParam.ToInt64()&65535);
                var p=new Point(System.Runtime.InteropServices.Marshal.ReadInt32(m.LParam),System.Runtime.InteropServices.Marshal.ReadInt32(m.LParam,4));
                ArrangePet(p,Screen.FromPoint(p),!dragging && Mode!=Posture.Sit);
                if(dragging){origin=Location;down=Cursor.Position;}
                Advance();m.Result=IntPtr.Zero;return;
            }
            base.WndProc(ref m);
            if(m.Msg==0x0047 && !positioning)KeepAbove(); // WM_WINDOWPOSCHANGED
            if((m.Msg==0x007E || (m.Msg==0x001A && m.WParam.ToInt64()==47)) && IsHandleCreated && !Disposing && !dragging)
                BeginInvoke(new Action(delegate{if(!IsDisposed && !dragging)RestorePosition(Screen.FromRectangle(Bounds),scale);}));
        }
        protected override void OnMouseDown(MouseEventArgs e){
            base.OnMouseDown(e);if(e.Button!=MouseButtons.Left)return;
            contact=e.Location;pressedAt=clock.ElapsedMilliseconds;down=Cursor.Position;origin=Location;dragging=false;Capture=true;pressed=Capture;
        }
        protected override void OnMouseCaptureChanged(EventArgs e){
            base.OnMouseCaptureChanged(e);
            if(!pressed || Capture)return;
            pressed=false;
            if(dragging && !IsDisposed && !Disposing){
                dragging=false;UpdateOpacity();
                RestorePosition(Screen.FromRectangle(Bounds),scale);
            }
        }
        protected override void OnMouseMove(MouseEventArgs e){
            base.OnMouseMove(e);if(!pressed || !Capture || e.Button!=MouseButtons.Left)return;
            var pos=Cursor.Position;int dx=pos.X-down.X,dy=pos.Y-down.Y;
            if(!dragging && Math.Max(Math.Abs(dx),Math.Abs(dy))>5*scale/96){dragging=true;UpdateOpacity();}
            if(dragging)Location=new Point(origin.X+dx,origin.Y+dy);
        }
        protected override void OnMouseUp(MouseEventArgs e){
            base.OnMouseUp(e);if(e.Button!=MouseButtons.Left || !pressed)return;pressed=false;Capture=false;
            if(!dragging){
                long now=clock.ElapsedMilliseconds;
                if(TapForList ? now-pressedAt>=500 : Performance.IsStroke(Mode,settings.Logical,Width,Height+Overlap,contact,now-pressedAt)){
                    actor.Stroke(now);ScheduleFrame();return;
                }
                notice.Collapse();open();return;
            }
            dragging=false;UpdateOpacity();
            var screen=Screen.FromRectangle(Bounds);
            ArrangePet(Location,screen,Mode!=Posture.Sit);
            RememberPosition();
        }
        public void UpdateView(Round[] rounds,bool paused,bool completed,bool online,string detail){
            long now=clock.ElapsedMilliseconds;
            motion.Update(rounds,paused,completed && Visible,now);
            bool recovering=false,current=false;
            foreach(var round in rounds){
                recovering|=round.State==Signal.Recovering;
                current|=round.State==Signal.Busy || round.State==Signal.Waiting || round.State==Signal.Ending;
            }
            actor.Observe(motion.Pose,paused,completed,recovering && !current && !completed,now);
            ScheduleFrame();
            notice.Validate(paused || !Visible,motion.Pose);
            string text=(paused?"监控已暂停":Titles[(int)motion.Pose])+(online?" · 手机在线":" · 手机未连接")+"\n"+detail+"\n"+(settings.Logical<64?"长按摸头 · 单击查看":"点头摸猫 · 点身体查看")+" · 拖动移动 · 右键菜单";
            if(tip.GetToolTip(this)!=text)tip.SetToolTip(this,text);
        }
        public void Notify(string app,Round source){
            if(!Visible || motion.Paused || (motion.Pose==Mood.Attention && source.State!=Signal.Waiting))return;
            notice.Notify(app,source,open);
        }
        protected override void Dispose(bool disposing){
            if(disposing){
                playback.Dispose();frames.Dispose();tip.Dispose();notice.Dispose();
                paws.Dispose();
            }
            base.Dispose(disposing);
        }
        public static void Draw(Graphics target,Rectangle dest,Mood pose,int tick,bool hop){
            var size=Character.Measure(Posture.Peek,dest.Width,96,dest.Size);
            using(var img=Character.Render(Posture.Peek,size))target.DrawImageUnscaled(img,dest.Left+(dest.Width-size.Width)/2,dest.Bottom-size.Height);
        }
    }
}
