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

    sealed class Companion : Form {
        readonly Timer timer=new Timer();
        readonly ToolTip tip=new ToolTip();
        readonly Action open;
        readonly PetMotion motion=new PetMotion();
        readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
        Point down,origin;
        bool dragging,hover,passThrough;
        readonly DesktopSettings settings;
        readonly Action save;
        readonly System.Collections.Generic.Dictionary<int,Bitmap> sprites=new System.Collections.Generic.Dictionary<int,Bitmap>();
        internal bool Animating {get{return timer.Enabled;}}
        public static readonly string[] Titles={"休息","工作中","等你"};
        public Companion(Action showPanel,Action conceal,ContextMenuStrip menu,DesktopSettings preferences,Action saveSettings){
            settings=preferences;save=saveSettings;
            open=showPanel;Text="PawPing";FormBorderStyle=FormBorderStyle.None;
            ShowInTaskbar=false;TopMost=true;StartPosition=FormStartPosition.Manual;
            AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;Cursor=Cursors.Hand;
            BackColor=TransparencyKey=Color.Magenta;ContextMenuStrip=menu;
            FormClosing+=delegate(object sender,FormClosingEventArgs e){if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;conceal();}};
            timer.Tick+=delegate{Advance();};
            VisibleChanged+=delegate{hover=false;UpdateOpacity();KeepAbove();Advance();};
            tip.InitialDelay=300;tip.ShowAlways=true;
        }
        void Advance(){
            if(Disposing || IsDisposed)return;
            if(Visible && !motion.Paused){
                timer.Interval=Math.Max(15,motion.Delay(clock.ElapsedMilliseconds));
                timer.Start();
            }else timer.Stop();
            if(Visible)Invalidate();
        }
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override CreateParams CreateParams {get{
            var p=base.CreateParams;p.ExStyle|=0x08000000|0x80;
            if(passThrough)p.ExStyle|=0x20; // WS_EX_TRANSPARENT on a layered window
            return p;
        }}
        public bool PassThrough {
            get{return passThrough;}
            set{
                if(passThrough==value)return;
                passThrough=value;hover=false;UpdateOpacity();UpdateStyles();KeepAbove();
            }
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int index);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int width,int height,uint flags);
        void KeepAbove(){
            // Reapplying layered styles can drop WS_EX_TOPMOST even with Form.TopMost still true.
            // Restore only when missing, without activating or moving the window.
            if(Visible && IsHandleCreated && !Disposing && (GetWindowLong(Handle,-20)&8)==0)
                SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x13);
        }
        public void UpdateOpacity(){
            double value=passThrough?0.35:settings.Fade && hover && !dragging?0.4:1.0;
            if(Opacity!=value){Opacity=value;KeepAbove();}
        }
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;UpdateOpacity();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;UpdateOpacity();}
        public static Rectangle Place(Point p,int dpi,Rectangle area,int percent=100){
            int w=Math.Min(area.Width,(int)Math.Round(112*dpi*percent/9600.0));
            int h=Math.Min(area.Height,(int)Math.Round(96*dpi*percent/9600.0));
            return new Rectangle(Math.Max(area.Left,Math.Min(area.Right-w,p.X)),Math.Max(area.Top,Math.Min(area.Bottom-h,p.Y)),w,h);
        }
        int scale=96;
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point point,uint flags);
        [System.Runtime.InteropServices.DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor,int type,out uint x,out uint y);
        static int MonitorDpi(Screen screen,int fallback){
            uint x,y;
            return GetDpiForMonitor(MonitorFromPoint(screen.Bounds.Location,2),0,out x,out y)==0 && x>0?(int)x:fallback;
        }
        public void RestorePosition(Screen fallback,int dpi){
            var screen=Array.Find(Screen.AllScreens,s=>String.Equals(s.DeviceName,settings.Display,StringComparison.OrdinalIgnoreCase))??fallback;
            scale=MonitorDpi(screen,dpi);
            Bounds=settings.Restore(screen.DeviceName,screen.WorkingArea,scale);
        }
        void RememberPosition(){
            var screen=Screen.FromRectangle(Bounds);
            settings.Remember(screen.DeviceName,screen.WorkingArea,Bounds);save();
        }
        public void DockCorner(Screen screen){
            settings.Display="";
            RestorePosition(screen,scale);RememberPosition();
        }
        public void ResizePet(int percent){
            var area=Screen.FromRectangle(Bounds).WorkingArea;
            var size=Place(Location,scale,area,percent).Size;
            var anchor=new Point(Left+(Width-size.Width)/2,Bottom-size.Height);
            settings.Percent=percent;Bounds=Place(anchor,scale,area,percent);
            RememberPosition();Invalidate();
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x02E0){
                scale=(int)(m.WParam.ToInt64()&65535);
                var p=new Point(System.Runtime.InteropServices.Marshal.ReadInt32(m.LParam),System.Runtime.InteropServices.Marshal.ReadInt32(m.LParam,4));
                Bounds=Place(p,scale,Screen.FromPoint(p).WorkingArea,settings.Percent);
                if(dragging){origin=Location;down=Cursor.Position;}
                Invalidate();m.Result=IntPtr.Zero;return;
            }
            base.WndProc(ref m);
            if((m.Msg==0x007E || (m.Msg==0x001A && m.WParam.ToInt64()==47)) && IsHandleCreated && !Disposing && !dragging)
                BeginInvoke(new Action(delegate{if(!IsDisposed && !dragging)RestorePosition(Screen.FromRectangle(Bounds),scale);}));
        }
        protected override void OnMouseDown(MouseEventArgs e){
            base.OnMouseDown(e);if(e.Button!=MouseButtons.Left)return;
            down=Cursor.Position;origin=Location;dragging=false;Capture=true;
        }
        protected override void OnMouseMove(MouseEventArgs e){
            base.OnMouseMove(e);if(!Capture || e.Button!=MouseButtons.Left)return;
            var pos=Cursor.Position;int dx=pos.X-down.X,dy=pos.Y-down.Y;
            if(!dragging && Math.Abs(dx)+Math.Abs(dy)>5){dragging=true;UpdateOpacity();}
            if(dragging)Location=new Point(origin.X+dx,origin.Y+dy);
        }
        protected override void OnMouseUp(MouseEventArgs e){
            base.OnMouseUp(e);if(e.Button!=MouseButtons.Left)return;Capture=false;
            if(!dragging){open();return;}
            dragging=false;UpdateOpacity();
            Bounds=Place(Location,scale,Screen.FromRectangle(Bounds).WorkingArea,settings.Percent);
            RememberPosition();
        }
        public void UpdateView(Round[] rounds,bool paused,bool completed,bool online,string detail){
            long now=clock.ElapsedMilliseconds;
            if(motion.Update(rounds,paused,completed && Visible,now))Advance();
            string text=(paused?"监控已暂停":Titles[(int)motion.Pose])+(online?" · 手机在线":" · 手机未连接")+"\n"+detail+"\n单击查看 · 拖动移动 · 右键菜单";
            if(tip.GetToolTip(this)!=text)tip.SetToolTip(this,text);
        }
        protected override void OnPaint(PaintEventArgs e){
            long now=clock.ElapsedMilliseconds;
            int tick=motion.Frame(now);bool hop=motion.Hopping(now);
            // Bounded by the artwork: 7 hop, 2 rest, 8 typing and 13 waving frames.
            int key=hop?tick:motion.Pose==Mood.Rest?10+(tick>=16 && tick<32?1:0):
                motion.Pose==Mood.Work?20+tick%8:30+Math.Min(12,tick%40);
            Bitmap sprite;
            if(!sprites.TryGetValue(key,out sprite))sprites[key]=sprite=Render(motion.Pose,tick,hop);
            Blit(e.Graphics,ClientRectangle,sprite);
        }
        protected override void Dispose(bool disposing){
            if(disposing){
                timer.Dispose();tip.Dispose();
                foreach(var image in sprites.Values)image.Dispose();
                sprites.Clear();
            }
            base.Dispose(disposing);
        }
        static Bitmap Render(Mood pose,int tick,bool hop){
            var img=new Bitmap(56,48,PixelFormat.Format32bppArgb);
            using(var g=Graphics.FromImage(img)){
                var cat=new CatSprite(g);
                if(hop || pose==Mood.Work)cat.Type(tick,hop);
                else if(pose==Mood.Attention)cat.Attention(tick%40);
                else cat.Rest(tick%40);
            }
            return img;
        }
        static void Blit(Graphics target,Rectangle dest,Bitmap img){
            var saved=target.Save();
            target.InterpolationMode=InterpolationMode.NearestNeighbor;
            target.PixelOffsetMode=PixelOffsetMode.Half;
            target.DrawImage(img,dest,0,0,56,48,GraphicsUnit.Pixel);
            target.Restore(saved);
        }
        public static void Draw(Graphics target,Rectangle dest,Mood pose,int tick,bool hop){
            using(var img=Render(pose,tick,hop))Blit(target,dest,img);
        }
    }

    sealed class CatSprite {
        readonly Graphics g;
        public CatSprite(Graphics graphics){g=graphics;}
        static readonly Color ink=Color.FromArgb(51,39,58), orange=Color.FromArgb(255,173,83), rust=Color.FromArgb(211,101,53),
            cream=Color.FromArgb(255,244,210), rose=Color.FromArgb(255,137,131), mint=Color.FromArgb(82,215,186),
            teal=Color.FromArgb(33,115,122),red=Color.FromArgb(244,81,69);
        void B(Color c,int x,int y,int w,int h){using(var b=new SolidBrush(c))g.FillRectangle(b,x,y,w,h);}
        void R(Color c,int x,int y,int w,int h,int corner=1){
            B(c,x+corner,y,w-corner*2,h);B(c,x,y+corner,w,h-corner*2);
            if(corner>1)B(c,x+1,y+1,w-2,h-2);
        }
        void Head(int x,int y,bool eyes){
            var state=g.Save();g.TranslateTransform(x,y);
            R(ink,1,-4,26,12,2);R(teal,2,-3,24,11);B(mint,5,-3,18,1);
            for(int i=0;i<7;i++){
                int l=i+3;B(ink,0,i-6,l,1);B(ink,28-l,i-6,l,1);
                if(i>=2){B(orange,1,i-6,l-2,1);B(orange,29-l,i-6,l-2,1);}
                if(i>=4){B(rose,2,i-6,i-2,1);B(rose,28-i,i-6,i-2,1);}
            }
            R(ink,-1,0,30,21,2);R(orange,0,1,28,19,2);
            R(cream,2,13,24,7,2);R(cream,9,11,10,8);
            for(int k=0;k<2;k++){
                int u=k==0?-4:25;R(ink,u,6,7,11);R(teal,u+1,7,5,9);R(mint,u+1,8,4,6);
                int e=k==0?5:18;
                if(eyes){R(ink,e,6,5,7);B(Color.White,e+1,7,2,2);B(Color.White,e+3,11,1,1);}
                else {B(ink,e,11,5,1);B(ink,e-1,10,1,1);B(ink,e+5,10,1,1);}
                B(rose,k==0?3:22,13,3,1);
            }
            B(rust,9,1,2,3);B(rust,13,1,2,4);B(rust,17,1,2,3);
            B(ink,13,12,2,2);
            if(eyes){R(ink,12,14,4,4);B(rose,13,15,2,2);}
            else{B(ink,11,14,2,1);B(ink,15,14,2,1);}
            g.Restore(state);
        }
        public void Rest(int t){
            int breath=(t<16 || t>=32)?1:0;
            R(ink,3,27+breath,30,17-breath,3);R(orange,4,28+breath,28,15-breath,3);
            R(ink,8,23+breath,19,9,3);R(orange,9,24+breath,17,9,2);
            B(rust,11,24+breath,2,4);B(rust,15,24+breath,2,3);
            Head(21,20+breath,false);
            R(ink,4,35,28,10,3);R(orange,5,36,26,8,2);
            B(rust,11,36,2,7);B(rust,16,36,2,7);R(cream,22,36,9,8,2);
            R(ink,31,39,10,6,2);R(cream,32,40,8,4);B(rose,36,42,1,2);
            R(ink,40,39,9,6,2);R(cream,41,40,7,4);B(rose,44,42,1,2);
        }
        public void Attention(int t){
            int lift=t<2 || t==6 || t==7?2:0;
            int swing=t<12?(t/3)%2:0;
            R(ink,3,29,7,14,2);R(orange,4,30,5,12);B(rust,4,34,5,2);
            R(ink,6,37,18,7);B(orange,7,38,13,5);
            R(ink,12,24,23,20,3);R(orange,13,25,21,18,3);R(cream,17,29,13,13,2);
            R(ink,11,40,11,5);R(cream,12,41,9,3);R(ink,25,40,11,5);R(cream,26,41,9,3);
            Head(9,11-lift,true);
            R(ink,11,29,8,8,2);R(cream,12,30,6,6);
            int x=37+swing*2,y=22-swing*3;
            R(ink,31,29,12,6,2);R(orange,32,30,10,4);R(ink,x-2,y+4,8,9);R(orange,x-1,y+5,6,7);
            R(ink,x-3,y-1,13,12,2);R(cream,x-2,y,11,10,2);R(rose,x+1,y+5,5,4);
            B(rose,x, y+2,2,2);B(rose,x+3,y+1,2,2);B(rose,x+6,y+2,2,2);
            int b=t<5?0:1;
            R(ink,38,1+b,17,16,2);R(red,39,2+b,15,14,2);B(ink,40,17+b,3,2);B(red,41,16+b,2,1);
            B(Color.White,45,4+b,3,6);B(Color.White,45,12+b,3,2);
        }
        static readonly int[] Heights={0,3,5,6,5,3,0};
        public void Type(int tick,bool hop){
            int lift=hop?Heights[tick]:0;
            int headTop=13+(hop?0:tick%2)-lift;
            // Tail, back and the padded headphone band.
            int tail=25-lift+(tick/2%4==0?2:0);
            R(ink,3,tail,7,13);R(orange,4,tail+1,5,11);B(rust,4,tail+6,5,2);
            R(ink,6,35-lift,17,7);B(orange,7,36-lift,13,5);B(cream,5,tail+1,3,3);
            R(ink,13,26-lift,28,16);R(orange,15,27-lift,24,14);R(cream,20,29-lift,14,12);
            R(ink,14,headTop-4,26,17);R(teal,15,headTop-3,24,17);B(mint,18,headTop-3,18,1);
            for(int side=0;side<2;side++){
                int x=side==0?13:33;
                for(int i=0;i<9;i++){
                    int l=side==0?x:x+7-i;
                    B(ink,l,headTop-6+i,i+3,1);
                    if(i>=2)B(orange,l+1,headTop-6+i,i+1,1);
                    if(i>=4)B(rose,l+2,headTop-6+i,i-2,1);
                }
            }
            R(ink,12,headTop+1,30,19);R(ink,14,headTop,26,21);R(orange,13,headTop+2,28,17);R(orange,15,headTop+1,24,19);
            B(rust,22,headTop+1,2,3);B(rust,26,headTop+1,2,4);B(rust,30,headTop+1,2,3);
            R(cream,16,headTop+13,22,6);R(cream,22,headTop+11,10,8);
            for(int side=0;side<2;side++){
                int ear=side==0?9:39,eye=side==0?19:32;
                R(ink,ear,headTop+6,6,11);R(teal,ear+1,headTop+7,4,9);B(mint,ear+1,headTop+8,3,5);
                B(rose,side==0?16:35,headTop+12,3,1);
                int ey=headTop+8;
                if(hop){B(ink,eye-1,ey+1,5,1);B(ink,eye,ey,3,1);}
                else {R(ink,eye,ey,3,5);B(Color.White,eye+1,ey+1,1,1);}
            }
            B(ink,26,headTop+12,2,2);B(ink,24,headTop+14,2,1);B(ink,28,headTop+14,2,1);
            if(hop)B(rose,26,headTop+15,2,2);
            // Keyboard and independently moving paws.
            R(ink,12,38,32,7);B(teal,14,40,28,4);B(mint,14,39,28,2);
            for(int k=0;k<7;k++)B(cream,15+k*4,40,3,1);
            B(cream,23,42,9,1);
            for(int k=0;k<2;k++){
                int x=16+15*k,py=35-(!hop && tick%2==k?3:0)-lift;
                R(ink,x,py,8,6);R(cream,x+1,py+1,6,4);B(rose,x+3,py+3,2,1);
            }
            if(!hop){B(mint,5,18+tick%2,3,2);B(mint,46,21-tick%2,4,2);}
            else if(lift>=3){
                B(rust,4,10,7,3);B(rust,6,8,3,7);B(cream,6,10,3,3);
                B(mint,45,16,5,1);B(mint,47,14,1,5);
            }
        }
    }
}
