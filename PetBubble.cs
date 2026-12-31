using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace PawPing {
    enum BubbleType { Welcome, Done, Waiting, Badge }
    sealed class PetBubble : Form {
        readonly Companion cat;
        readonly Timer timer=new Timer();
        BubbleType kind;
        Round source;
        Prompt prompt;
        long requestId;
        int count;
        string app;
        Action primary,secondary;
        int dpi;bool dark,below;
        float tip;
        internal bool ShownLayer {get;private set;}
        public PetBubble(Companion pet){
            cat=pet;FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;
            StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;
            timer.Tick+=delegate{
                timer.Stop();
                if(!cat.Visible || !Current()){Clear();return;}
                if(Visible){Collapse();return;}
                Present();
            };
        }
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x8080080;return p;}}
        SurfacePreferences style=new SurfacePreferences();
        internal void Configure(SurfacePreferences value){style=value;dark=style.Dark;if(Visible)Render();}
#if R48
        internal void Summary(int total,int waiting,string identity,Action view){
            if(waiting==0 || !cat.Visible){Clear();return;}
            string label="已观察到 "+total+" 个任务";
            if(primary!=null && app==label && count==waiting && currentSet==identity)return;
            Clear();currentSet=identity;kind=BubbleType.Waiting;count=waiting;app=label;
            source=new Round{State=Signal.Waiting};primary=view;dark=style.Dark;Schedule();
        }
        string currentSet;
#endif
        internal void Forget(Round owner){if(source==owner)Clear();}
        // Rebuild the projection from live requests, independent of one-shot alert events.
        // Promotion and re-enabling reminders must never invoke phone or sound dispatch.
        internal void Sync(Round[] rounds,string[] names,bool enabled,Action view){
            if(primary!=null && kind==BubbleType.Welcome)return;
            int first=-1,total=0;
            if(enabled && cat.Visible)for(int i=0;i<rounds.Length;i++){
                if(!rounds[i].HasRequest)continue;
                total++;
                if(first<0 || rounds[i].RequestId<rounds[first].RequestId)first=i;
            }
            if(first<0){
                if(kind==BubbleType.Waiting || kind==BubbleType.Badge)Clear();
                return;
            }
            var owner=rounds[first];
            if(source==owner && requestId==owner.RequestId){
                if(count!=total){count=total;if(Visible)Render();}
                return;
            }
            // A previously counted sibling inherits collapse. A new request replacing
            // the sole card (e.g. a selection change) gets its own expanded bubble.
            bool collapsed=kind==BubbleType.Badge && primary!=null && count>1;
            Clear();kind=collapsed?BubbleType.Badge:BubbleType.Waiting;
            source=owner;requestId=owner.RequestId;prompt=owner.Request;app=names[first];count=total;
            primary=view;dark=style.Dark;Schedule();
        }
        internal void Filter(bool waiting,bool done){
            if((!waiting && (kind==BubbleType.Waiting || kind==BubbleType.Badge)) || (!done && kind==BubbleType.Done))Clear();
        }
        internal static bool DarkTheme(){
            try{return Convert.ToInt32(Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1))==0;}
            catch(Exception){return false;}
        }
        public void Welcome(Action connect,Action skip,long startupMs=0){
            Clear();kind=BubbleType.Welcome;primary=connect;secondary=skip;dark=style.Dark;
            // Count first paint in the welcome delay. Real task notices retain their own 300 ms.
            timer.Interval=(int)Math.Max(1L,300L-startupMs);timer.Start();
        }
        public void Notify(string name,Round round,Action view){
            bool wait=round.State==Signal.Waiting;
            if(primary!=null && (kind==BubbleType.Welcome || ((kind==BubbleType.Waiting || kind==BubbleType.Badge) && Current())))return;
            Clear();kind=wait?BubbleType.Waiting:BubbleType.Done;source=round;prompt=round.Request;requestId=round.RequestId;count=1;app=name;primary=view;dark=style.Dark;Schedule();
        }
        internal void UpdateDone(int mask,Round[] rounds,string[] names,bool show,Action view){
            bool existing=primary!=null && kind==BubbleType.Done;
            if(mask==0){if(existing)Clear();return;}
            if(!existing && (!show || !cat.Visible || primary!=null))return;
            int first=mask==2?1:0;
            string title=mask==3?names[0]+"、"+names[1]:names[first];
            if(existing && app==title && source==rounds[first] && !show)return;
            if(!existing)Notify(title,rounds[first],view);
            source=rounds[first];app=title;count=mask==3?2:1;
            if(Visible){
                Render();
                if(show){timer.Stop();timer.Interval=style.Seconds*1000;timer.Start();}
            }
        }
        void Schedule(){timer.Interval=300;timer.Start();}
        bool Current(){
            if(kind==BubbleType.Welcome)return true;
#if R48
            if(currentSet!=null)return primary!=null;
#endif
            if(source==null)return false;
            if(kind==BubbleType.Done)return !source.Discontinuous && (source.State==Signal.Ended || source.State==Signal.Idle);
            return source.HasRequest && source.RequestId==requestId;
        }
        public void Validate(bool paused,Mood pose){
            if(primary==null || kind==BubbleType.Welcome)return;
            if(paused || !Current() || (pose==Mood.Attention && kind==BubbleType.Done))Clear();
        }
        public void Clear(){if(IsDisposed)return;timer.Stop();if(Visible)Hide();primary=secondary=null;source=null;}
        public void Collapse(){
            if(primary==null || kind==BubbleType.Welcome)return;
            if(kind==BubbleType.Done){Clear();return;}
            timer.Stop();kind=BubbleType.Badge;Present();
        }
        void Present(){
            Position();if(!Visible)Show(cat);Render();
            if(kind==BubbleType.Done || kind==BubbleType.Waiting){timer.Interval=kind==BubbleType.Done?style.Seconds*1000:5000;timer.Start();}
        }
        internal static Rectangle Place(Rectangle cat,Rectangle area,BubbleType kind,int dpi,out bool below,out float tip){
            float s=dpi/96f;bool welcome=kind==BubbleType.Welcome,badge=kind==BubbleType.Badge;
            int width=(int)Math.Round((welcome?286:badge?30:kind==BubbleType.Done?222:256)*s);
            int height=(int)Math.Round((welcome?105:badge?30:118)*s);
            int mid=cat.Left+cat.Width/2,pad=(int)Math.Round(8*s),gap=(int)Math.Round(13*s);
            int x=badge?cat.Right-width/2:mid-(int)Math.Round(width*(welcome?.5:.78));
            x=Math.Max(area.Left+pad,Math.Min(x,area.Right-pad-width));
            below=cat.Top-gap-height<area.Top+pad;
            int y=below?cat.Bottom+gap:cat.Top-gap-height;
            if(badge)y=cat.Top-height/2;
            y=Math.Max(area.Top+pad,Math.Min(y,area.Bottom-height-pad));
            tip=Math.Max(19,Math.Min(width/s-19,(mid-x)/s));
            return Rectangle.Inflate(new Rectangle(x,y,width,height),pad,pad);
        }
        void Position(){dpi=cat.DisplayDpi;Bounds=Place(cat.Bounds,Screen.FromRectangle(cat.Bounds).WorkingArea,kind,dpi,out below,out tip);}
        public void Reposition(){if(Visible && !IsDisposed){Position();Render();}}
        static GraphicsPath Box(float x,float y,float w,float h,float r){
            var path=new GraphicsPath();float a=r*2;
            path.AddArc(x,y,a,a,180,90);path.AddArc(x+w-a,y,a,a,270,90);path.AddArc(x+w-a,y+h-a,a,a,0,90);path.AddArc(x,y+h-a,a,a,90,90);path.CloseFigure();return path;
        }
        static void Label(Graphics g,string text,float x,float y,float width,int size,Color color,bool bold,bool centered){
            using(var ft=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
            using(var brush=new SolidBrush(color))using(var sf=new StringFormat{Alignment=centered?StringAlignment.Center:StringAlignment.Near,LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap})
                g.DrawString(text,ft,brush,new RectangleF(x,y-14,width,28),sf);
        }
        void Render(){
            using(var bitmap=new Bitmap(Width,Height,PixelFormat.Format32bppPArgb))using(var g=Graphics.FromImage(bitmap)){
                float s=dpi/96f,w=Width/s-16,h=Height/s-16;
                g.ScaleTransform(s,s);g.TranslateTransform(8,8);g.SmoothingMode=SmoothingMode.AntiAlias;
                g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                var ink=dark?Color.FromArgb(239,249,248):Color.FromArgb(32,56,58);
                var muted=dark?Color.FromArgb(173,197,199):Color.FromArgb(65,92,90);
                var accent=dark?Color.FromArgb(149,222,211):Color.FromArgb(17,108,101);
                if(kind==BubbleType.Badge){
                    using(var brush=new SolidBrush(Color.FromArgb(168,80,24)))g.FillEllipse(brush,0,0,w,h);
                    Label(g,count.ToString(),0,h/2,w,16,Color.White,true,true);
                }else{
                    using(var path=Box(.5f,.5f,w-1,h-1,18)){
                        for(int i=1;i<=7;i++)using(var p=new Pen(Color.FromArgb(6,12,39,49),i*1.8f))g.DrawPath(p,path);
                        using(var border=new Pen(Color.FromArgb(dark?55:188,255,255,255),1))g.DrawPath(border,path);
                        float y=below?1:h-1;path.AddPolygon(new[]{new PointF(tip-8,y),new PointF(tip,below?-7:h+7),new PointF(tip+8,y)});
                        int alpha=(style.Opacity*255+50)/100;
                        using(var glass=new SolidBrush(dark?Color.FromArgb(alpha,19,43,70):Color.FromArgb(alpha,241,249,255)))g.FillPath(glass,path);
                    }
                    if(kind==BubbleType.Welcome){
                        Label(g,"要帮你盯着哪个应用？",14,28,w-28,16,ink,true,false);
                        using(var a=Box(15,51,119,38,10))using(var b=Box(144,51,105,38,10))
                        using(var main=new SolidBrush(Color.FromArgb(20,124,114)))using(var soft=new SolidBrush(dark?Color.FromArgb(41,80,77):Color.FromArgb(220,239,233))){g.FillPath(main,a);g.FillPath(soft,b);}
                        Label(g,"连接 AI 应用",15,70,119,14,Color.White,false,true);Label(g,"先陪着我",144,70,105,14,ink,false,true);
                    }else{
                        Label(g,app,14,25,w-51,12,muted,false,false);Label(g,"×",w-42,25,32,17,muted,false,true);
#if R48
                        Label(g,count+" 个等你 · 仅限可见范围",14,56,w-28,14,ink,true,false);
#else
                        Label(g,kind==BubbleType.Done?"已恢复空闲，请查看结果。":prompt==Prompt.Question?"有问题等你回答。":"可能需要你确认。",14,56,w-28,14,ink,true,false);
#endif
                        string status=kind==BubbleType.Done?"恢复空闲":"待处理";
                        Label(g,count>1?count+" 项"+status:status,14,90,96,12,muted,false,false);Label(g,"查看详情  ↗",w-109,90,98,13,accent,true,true);
                    }
                }
                ShownLayer=AlphaWindow.Show(this,bitmap,255);
            }
        }
        protected override void OnMouseUp(MouseEventArgs e){
            base.OnMouseUp(e);if(e.Button!=MouseButtons.Left || primary==null)return;
            float x=e.X*96f/dpi-8,y=e.Y*96f/dpi-8,w=Width*96f/dpi-16;
            if(kind==BubbleType.Welcome){
                if(y<51 || y>89)return;
                Action choice=x>=15 && x<=134?primary:x>=144 && x<=249?secondary:null;
                if(choice!=null){Clear();choice();}return;
            }
            if(kind==BubbleType.Badge){kind=BubbleType.Waiting;Present();return;}
            if(x>w-42 && y<43){Collapse();return;}
            if(x>w-109 && y>70){var action=primary;Collapse();action();}
        }
        protected override void Dispose(bool disposing){if(disposing)timer.Dispose();base.Dispose(disposing);}
    }
}
