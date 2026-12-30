using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace PawPing {
    sealed class SurfacePreferences {
        public int Theme,Opacity=83,Seconds=5;
        public bool Wait=true,Done=true,Sound,Top=true,Reduce,Hotkey;
        public readonly bool[] Enabled={true,true};
        public bool Dark {get{return Theme==0?PetBubble.DarkTheme():Theme==2;}}
        internal void CopyFrom(SurfacePreferences a){
            Theme=a.Theme;Opacity=a.Opacity;Seconds=a.Seconds;Wait=a.Wait;Done=a.Done;
            Sound=a.Sound;Top=a.Top;Reduce=a.Reduce;Hotkey=a.Hotkey;
            a.Enabled.CopyTo(Enabled,0);
        }
        public static SurfacePreferences Load(string file){
            try{
                if(File.Exists(file) && new FileInfo(file).Length<=1024){
                    var v=File.ReadAllLines(file);var a=new SurfacePreferences();
                    if((v.Length==11 || v.Length==12 && bool.TryParse(v[11],out a.Hotkey)) && v[0]=="PawPing surface:3" && int.TryParse(v[1],out a.Theme) && a.Theme>=0 && a.Theme<3 &&
                       int.TryParse(v[2],out a.Opacity) && a.Opacity>=50 && a.Opacity<=100 && int.TryParse(v[3],out a.Seconds) && a.Seconds>=1 && a.Seconds<=60 &&
                       bool.TryParse(v[4],out a.Enabled[0]) && bool.TryParse(v[5],out a.Enabled[1]) && bool.TryParse(v[6],out a.Wait) && bool.TryParse(v[7],out a.Done) &&
                       bool.TryParse(v[8],out a.Sound) && bool.TryParse(v[9],out a.Top) && bool.TryParse(v[10],out a.Reduce))return a;
                    // Never silently reconnect disabled sources after a damaged preference file.
                    return Disconnected();
                }
                if(File.Exists(file))return Disconnected();
            }catch(IOException){return Disconnected();}catch(UnauthorizedAccessException){return Disconnected();}
            return new SurfacePreferences();
        }
        static SurfacePreferences Disconnected(){var a=new SurfacePreferences();a.Enabled[0]=a.Enabled[1]=false;return a;}
        public void Save(string file){SettingsFile.Write(file,new[]{"PawPing surface:3",Theme.ToString(),Opacity.ToString(),Seconds.ToString(),
            Enabled[0].ToString(),Enabled[1].ToString(),Wait.ToString(),Done.ToString(),Sound.ToString(),Top.ToString(),Reduce.ToString(),Hotkey.ToString()});}
    }

    partial class Probe {
        readonly SurfacePreferences preferencesUI=new SurfacePreferences();
        readonly string surfaceFile;
        string saveIssue="";
        DeskSurface settingsView,flyout;
        void DismissFlyout(){if(flyout!=null && !flyout.IsDisposed)flyout.Close();}
        void ShowSettings(int tab){
            DismissFlyout();
            if(page==Page.Phone)Navigate(Page.Home);
            if(settingsView==null || settingsView.IsDisposed)settingsView=new DeskSurface(this,false);
            settingsView.Open(tab);
        }
        void OpenFlyout(int kind){
            if(pet==null || !pet.Visible || (pet.PassThrough && kind==7))return;
            DismissFlyout();pet.notice.Collapse();
            flyout=new DeskSurface(this,true);flyout.Open(kind);
        }
        void Details(Page next){
            DismissFlyout();if(settingsView!=null && !settingsView.IsDisposed)settingsView.Close();
            Restore();Navigate(next);
        }
        readonly SurfacePreferences storedSurface=new SurfacePreferences();
        DesktopSettings storedDesktop;
        void RememberDesktop(){storedDesktop=desktopChoice.Snapshot();storedSurface.CopyFrom(preferencesUI);}
        bool restoringDesktop;
        void SaveDesktop(string path){
            if(restoringDesktop)return;
            try{desktopChoice.Save(path);storedDesktop=desktopChoice.Snapshot();saveIssue="";}
            catch(Exception e){
                saveIssue="桌面设置保存失败，已还原，请检查目录权限。";
                Log(saveIssue+" · "+e.GetType().Name);
                restoringDesktop=true;
                try{
                    desktopChoice.RestoreFrom(storedDesktop);
                    if(pet!=null && !pet.IsDisposed){
                        pet.RestorePosition(Screen.FromRectangle(pet.Bounds),dpi);
                        var fade=pet.ContextMenuStrip.Items["Fade"] as ToolStripMenuItem;
                        if(fade!=null)fade.Checked=desktopChoice.Fade;
                        pet.UpdateOpacity();
                    }
                }finally{restoringDesktop=false;}
            }
            RefreshPreferences();
        }
        void RefreshPreferences(){
            if(settingsView!=null && !settingsView.IsDisposed)settingsView.Invalidate();
            if(flyout!=null && !flyout.IsDisposed)flyout.Invalidate();
        }
        bool StoreSurface(){
            try{preferencesUI.Save(surfaceFile);storedSurface.CopyFrom(preferencesUI);saveIssue="";return true;}
            catch(Exception e){
                preferencesUI.CopyFrom(storedSurface);
                saveIssue="设置保存失败，已还原，请检查目录权限。";
                Log(saveIssue+" · "+e.GetType().Name);return false;
            }
        }
        const int PetKey=0x5041;
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h,int id,uint modifiers,uint key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h,int id);
        bool shortcutActive,isolated;
        void RestoreKey(){
            if(!isolated && preferencesUI.Hotkey && !shortcutActive)shortcutActive=RegisterHotKey(Handle,PetKey,0x4003,(uint)Keys.P);
        }
        void ReleaseKey(){if(shortcutActive && IsHandleCreated)UnregisterHotKey(Handle,PetKey);shortcutActive=false;}
        void KeyPreference(){
            bool wanted=!preferencesUI.Hotkey;
            if(isolated)return;
            preferencesUI.Hotkey=wanted;
            if(!StoreSurface())return;
            if(wanted)RestoreKey();else ReleaseKey();
        }
        Action loginRefresh;
        bool AnySource {get{return preferencesUI.Enabled[0] || preferencesUI.Enabled[1];}}
        bool EnabledSource(int i){return preferencesUI.Enabled[i] && !paused && !suspended;}
        void SwitchSource(int i){
            var flags=preferencesUI.Enabled;flags[i]=!flags[i];
            if(!StoreSurface())return;
            SourceChanged(i);
        }
        void ApplySurface(){
            var a=preferencesUI;pet.Presentation(a.Top,a.Reduce);pet.notice.Configure(a);pet.notice.Filter(a.Wait,a.Done);
            if(!a.Wait)foreach(var t in rounds)t.CancelQueued();
            if(!a.Done)ClearCompletions();
            RefreshPet();
        }
        void SaveSurface(){if(StoreSurface())ApplySurface();else pet.notice.Configure(preferencesUI);RefreshPreferences();}
        void ShowPet(){if(!pet.Visible)pet.ContextMenuStrip.Items[1].PerformClick();}
        void UpdateSurface(){
            if(settingsView!=null && !settingsView.IsDisposed)settingsView.ValidateCode();
            if(settingsView!=null && !settingsView.IsDisposed && (settingsView.Tab==2 || settingsView.Tab==3 || settingsView.Tab==4))settingsView.Invalidate();
            if(flyout!=null && !flyout.IsDisposed)flyout.Invalidate();
        }
        sealed class DeskSurface:Form {
            sealed class Hit {
                internal RectangleF Box;
                internal string Name;
                internal Action Run;
            }
            readonly Probe host;
            readonly bool popup;
            readonly List<Hit> hits=new List<Hit>();
            readonly Dictionary<int,Font> fonts=new Dictionary<int,Font>();
            readonly Bitmap[] thumbs=new Bitmap[3];
            readonly string[] titles={"小猫与外观","消息提醒","应用连接","手机与回复","通用","关于"};
            SurfacePreferences Pref {get{return host.preferencesUI;}}
            Bitmap lake;bool wide;int expanded=0;
            bool dark;
            float ox,oy;
            ContextMenuStrip choices;
            readonly Timer preview=new Timer{Interval=2500};bool trying;
            Color panel,ink,sub,soft,accent,line,side,amber,teal,track;
            int tab,logicalWidth,logicalHeight,key=-1;
            internal int Tab {get{return tab;}}
            float zoom=1;
            PointF mouse=new PointF(-1,-1);
            bool sliding,dragging,placing;
            string pressed;
            Point start,origin;
            Graphics g;
            [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr h,int t,out uint x,out uint y);
            [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point p,uint flags);
            internal DeskSurface(Probe probe,bool small){
                host=probe;popup=small;FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
                Text=small?"PawPing · 小猫值班":"PawPing · 设置";Icon=host.Icon;
                AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;ShowInTaskbar=!small;TopMost=small;
                if(small)Opacity=.97;
                Resize+=delegate{if(WindowState==FormWindowState.Minimized)ConcealCode();};
                VisibleChanged+=delegate{if(!Visible)ConcealCode();};
                hideCode.Tick+=delegate{ConcealCode();};
                Deactivate+=delegate{if(popup && !Disposing && !IsDisposed)Close();};
                MouseCaptureChanged+=delegate{if(!Capture){dragging=false;FinishSlider();pressed=null;}};
                preview.Tick+=delegate{preview.Stop();trying=false;Invalidate();};
            }
            internal void Open(int pick){
                if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
                ConcealCode();FinishSlider();preview.Stop();trying=false;
                if(pick==4){host.loginRefresh();host.RestoreKey();}
                if(pick==2 && (expanded<0 || !Pref.Enabled[expanded]))expanded=Pref.Enabled[0]?0:Pref.Enabled[1]?1:-1;
                bool first=!Visible;tab=pick;detailSource=-1;key=-1;mouse=new PointF(-1,-1);
                var screen=first?Screen.FromRectangle(host.pet.Visible?host.pet.Bounds:host.Bounds):Screen.FromRectangle(Bounds);
                FitTo(screen,first);if(first)Show();Activate();Invalidate();Update();
            }
            internal void FitTo(Screen screen,bool center){
                if(placing || Disposing || IsDisposed)return;placing=true;
                try{
                    uint dx,dy;var area=screen.WorkingArea;float s=GetDpiForMonitor(MonitorFromPoint(screen.Bounds.Location,2),0,out dx,out dy)==0?dx/96f:host.dpi/96f;
                    logicalWidth=tab==7?216:tab==8?336:1054;logicalHeight=tab==7?283:tab==8?262:666;
                    float fit=Math.Min((area.Width-12f)/logicalWidth,(area.Height-12f)/logicalHeight);
                    zoom=Math.Max(.15f,wide?fit:Math.Min(s,fit));
                    int w=wide?area.Width:(int)Math.Round(logicalWidth*zoom),h=wide?area.Height:(int)Math.Round(logicalHeight*zoom);
                    ox=(w-logicalWidth*zoom)/2;oy=(h-logicalHeight*zoom)/2;
                    int x=center?area.Left+(area.Width-w)/2:Left,y=center?area.Top+(area.Height-h)/2:Top;
                    if(popup){var pet=host.pet;x=pet.Left+pet.Width/2-(int)(.78*w);int gap=(int)Math.Round(zoom*13);y=pet.Top-h-gap;if(y<area.Top+4)y=pet.Bottom+gap;}
                    x=Math.Max(area.Left+4,Math.Min(area.Right-w-4,x));y=Math.Max(area.Top+4,Math.Min(area.Bottom-h-4,y));
                    Bounds=wide?area:new Rectangle(x,y,w,h);
                    if(wide)Region=null;else using(var path=Rounded(new RectangleF(0,0,w,h),(popup?18:21)*zoom))Region=new Region(path);
                }finally{placing=false;}
                Invalidate();
            }
            protected override void WndProc(ref Message m){
                if(m.Msg==0x02e0 && !placing && IsHandleCreated && !IsDisposed){
                    var p=new Point(Marshal.ReadInt32(m.LParam),Marshal.ReadInt32(m.LParam,4));
                    FitTo(Screen.FromPoint(p),false);if(dragging){start=Cursor.Position;origin=Location;}m.Result=IntPtr.Zero;return;
                }
                base.WndProc(ref m);
                if(m.Msg==0x001a && !Disposing && !IsDisposed && Pref.Theme==0 && host.pet!=null && !host.pet.IsDisposed)host.pet.notice.Configure(Pref);
                if((m.Msg==0x007e || m.Msg==0x001a) && IsHandleCreated && !Disposing && !IsDisposed && Visible)
                    BeginInvoke(new Action(delegate{if(!IsDisposed && Visible)FitTo(Screen.FromRectangle(Bounds),false);}));
            }
            static GraphicsPath Rounded(RectangleF r,float radius){
                var p=new GraphicsPath();float d=Math.Min(radius*2,Math.Min(r.Width,r.Height));
                p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Y,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
            }
            static Color C(int rgb){return Color.FromArgb(255,(rgb>>16)&255,(rgb>>8)&255,rgb&255);}
            void Palette(){
                dark=Pref.Dark;
                panel=C(dark?0x19324e:0xe9f4fe);side=C(dark?0x28486a:0xd6eafc);
                ink=C(dark?0xf7fbff:0x142437);sub=C(dark?0xc2d6ec:0x4b6175);
                line=C(dark?0x466380:0xd0e1f0);track=C(dark?0x536f8b:0xbacfe1);
                soft=C(dark?0x35666e:0xc4f0ee);accent=C(dark?0x86efdc:0x086762);
                teal=C(dark?0x62cdbb:0x0bbfba);amber=C(dark?0xffca7c:0x9f4d05);
            }
            void Box(float x,float y,float w,float h,float r,Color fill,Color? stroke=null){
                using(var path=Rounded(new RectangleF(x,y,w,h),r)){
                    using(var b=new SolidBrush(fill))g.FillPath(b,path);
                    if(stroke.HasValue)using(var pen=new Pen(stroke.Value,1))g.DrawPath(pen,path);
                }
            }
            void Rule(int y,int left=237,int right=1017){using(var pen=new Pen(line))g.DrawLine(pen,left,y,right,y);}
            void Label(string text,float x,float cy,float width,int size,Color color,bool strong=false,int align=0){
                int id=strong?-size:size;Font font;
                if(!fonts.TryGetValue(id,out font))fonts[id]=font=new Font("Microsoft YaHei UI",size,strong?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
                using(var b=new SolidBrush(color))using(var f=new StringFormat{Alignment=(StringAlignment)align,LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter})
                    g.DrawString(text,font,b,new RectangleF(x,cy-size,size==0?1:width,size*2),f);
            }
            void Area(string name,RectangleF r,Action action){
                if(action==null)return;
                hits.Add(new Hit{Name=name,Box=r,Run=action});
            }
            void Button(string name,string text,int x,int y,int w,Action action,bool primary=false,bool plain=false,int h=38,int align=1){
                var box=new RectangleF(x,y,w,h);bool hot=box.Contains(mouse) && action!=null;
                if(!plain || hot)Box(x,y,w,h,10,primary?accent:hot?Color.FromArgb(70,103,161,153):soft);
                Label(text,x+(align==0?10:2),y+h/2,w-(align==0?14:4),14,primary?Color.White:action==null?sub:plain?ink:accent,false,align);
                Area(name,box,action);
            }
            void Gradient(int x,int y,int w,int h,Color a,Color b,Color c){
                using(var brush=new LinearGradientBrush(new Rectangle(x,y,w,h),a,c,90f)){
                    brush.InterpolationColors=new ColorBlend{Positions=new[]{0f,.48f,1f},Colors=new[]{a,b,c}};g.FillRectangle(brush,x,y,w,h);
                }
            }
            Bitmap Cat(Posture mode){int i=(int)mode;return thumbs[i]??(thumbs[i]=Character.CopyArt(mode));}
            void Dot(float x,float y,float radius,Color color){using(var brush=new SolidBrush(color))g.FillEllipse(brush,x-radius,y-radius,radius*2,radius*2);}
            void Symbol(int n,float x,float y,float scale){
                var old=g.Save();g.TranslateTransform(x,y);g.ScaleTransform(scale,scale);
                using(var p=new Pen(ink,1.45f){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round}){
                    if(n==0){using(var path=new GraphicsPath()){
                        path.AddBezier(-8,0,-12,-12,-7,-7,-4,-5);path.AddBezier(-4,-5,-2,-6,2,-6,4,-5);path.AddBezier(4,-5,8,-9,11,-10,8,0);
                        path.AddBezier(8,0,14,12,-14,12,-8,0);g.DrawPath(p,path);}}
                    if(n==1){g.DrawBezier(p,-9,5,-4,0,-10,-7,0,-8);g.DrawBezier(p,9,5,4,0,10,-7,0,-8);g.DrawLine(p,-9,5,9,5);g.DrawArc(p,-2,5,4,4,0,180);g.DrawLine(p,0,-8,0,-10);}
                    if(n==2){g.RotateTransform(-45);using(var a=Rounded(new RectangleF(-11,-4,10,8),4))using(var b=Rounded(new RectangleF(1,-4,10,8),4)){g.DrawPath(p,a);g.DrawPath(p,b);g.DrawLine(p,-4,0,4,0);}}
                    if(n==3){using(var path=Rounded(new RectangleF(-6.5f,-10,13,20),2.5f))g.DrawPath(p,path);g.DrawLine(p,-1,7,1,7);}
                    if(n==4){g.DrawEllipse(p,-3,-3,6,6);var pts=new PointF[32];for(int i=0;i<32;i++){double a=i*Math.PI/16-Math.PI/32,b=i%4<2?10:7.6;pts[i]=new PointF((float)(Math.Cos(a)*b),(float)(Math.Sin(a)*b));}g.DrawPolygon(p,pts);}
                    if(n==5){g.DrawEllipse(p,-9,-9,18,18);g.DrawLine(p,0,-1,0,5);Dot(0,-5,1,ink);}
                    if(n==6)g.DrawLine(p,-6,0,6,0);
                    if(n==7){if(wide)g.DrawRectangle(p,-3,-8,10,10);Box(-6,wide?-3:-6,wide?10:12,wide?10:12,1,wide?panel:Color.Transparent,ink);}
                    if(n==8){g.DrawLine(p,-6,-6,6,6);g.DrawLine(p,6,-6,-6,6);}
                    if(n==9 || n==10){if(n==10)g.RotateTransform(-90);g.DrawLines(p,new[]{new Point(-6,-3),new Point(0,3),new Point(6,-3)});}
                }
                g.Restore(old);
            }
            void Pill(string name,string text,int x,int cy,int w,Action action,bool mint=true){
                var r=new RectangleF(x,cy-17,w,34);bool hot=r.Contains(mouse) && action!=null;
                Box(x,cy-17,w,34,mint?17:8,hot?soft:mint?Color.FromArgb(115,soft):Color.FromArgb(24,Color.White),mint?teal:track);
                Label(text,x,cy,w,16,action==null?sub:ink,false,1);Area(name,r,action);
            }
            void Toggle(string name,string caption,int cy,bool enabled,Action action,string note=null){
                var r=name=="login"?new RectangleF(941,cy-21,75,42):new RectangleF(237,cy-23,780,46);Label(caption,237,cy-(note==null?0:10),600,17,action==null?sub:ink);
                if(note!=null)Label(note,237,cy+15,700,14,sub);
                if(action==null){Label("未接入",856,cy,153,15,sub,false,2);return;}
                Box(957,cy-13,56,26,13,enabled?teal:track,r.Contains(mouse)?accent:(Color?)null);
                Dot(enabled?1000:970,cy+1,11,Color.FromArgb(32,20,40,70));Dot(enabled?1000:970,cy,10.5f,Color.White);Area(name,r,action);
            }
            void Scene(bool message){
                if(lake==null)lake=Character.Load("Lake");var state=g.Save();
                using(var clip=Rounded(new RectangleF(237,104,780,212),12))g.SetClip(clip,CombineMode.Intersect);
                g.DrawImage(lake,new Rectangle(237,104,780,188));
                using(var b=new SolidBrush(C(0x103758)))g.FillRectangle(b,237,292,780,25);
                for(int i=0;i<4;i++)g.FillRectangle(Brushes.White,255+i%2*6,299+i/2*6,5,5);
                g.DrawRectangle(Pens.White,985,300,15,8);g.FillRectangle(Brushes.White,987,302,11,4);
                g.DrawArc(Pens.White,928,300,16,16,225,90);g.DrawArc(Pens.White,931,303,10,10,225,90);Dot(936,308,1,Color.White);
                g.DrawArc(Pens.White,960,298,10,12,-55,110);g.DrawPolygon(Pens.White,new[]{new Point(955,303),new Point(961,300),new Point(961,308),new Point(955,306)});
                var mode=host.pet.Mode;var img=Cat(mode);float w=host.desktopChoice.Logical*(mode==Posture.Sit?.59f:mode==Posture.Rest?1f:1.24f);
                float h=w*img.Height/img.Width,x=975-w,y=293-h;
                g.DrawImage(img,new RectangleF(x,y,w,h));float bw=message?173:104,bx=x-bw-18,by=Math.Max(133,y+h*.38f-17);
                Box(bx,by,bw,34,17,Color.FromArgb(Pref.Opacity*255/100,Pref.Dark?C(0x122d4b):C(0xeaf7ff)),Color.White);
                using(var triangle=new SolidBrush(Color.FromArgb(Pref.Opacity*255/100,dark?C(0x122d4b):C(0xeaf7ff)))){
                    var tip=new[]{new PointF(bx+bw-1,by+13),new PointF(bx+bw+9,by+18),new PointF(bx+bw-1,by+22)};g.FillPolygon(triangle,tip);g.DrawLines(Pens.White,tip);
                }
                Label(message?(trying?"恢复空闲提醒预览。":"有个问题等你回复。 "):"我在这儿。",bx,by+17,bw,15,ink,false,1);g.Restore(state);
            }
            void Slider(string name,string label,int y,float ratio,string value){
                Label(label,237,y,235,17,ink);float u=499+388*ratio;Box(496,y-3,394,6,3,track);Box(496,y-3,Math.Max(6,u-493),6,3,teal);
                for(int i=3;i>0;i--)Dot(u,y+1,9+i,Color.FromArgb(11,20,40,65));Dot(u,y,9,Color.White);
                Label(value,902,y,115,17,ink,false,2);Area(name,new RectangleF(482,y-20,423,40),delegate{});
            }
            void Appearance(){
                Scene(false);var mode=host.pet.Mode;
                foreach(var m in new[]{Posture.Peek,Posture.Rest,Posture.Sit}){
                    Posture pick=m;int idx=(int)m;int x=237+(idx==0?0:idx==2?265:532);bool on=mode==pick;
                    var box=new RectangleF(x,336,249,52);Box(x,336,249,52,13,on?Color.FromArgb(95,soft):box.Contains(mouse)?soft:Color.FromArgb(30,Color.White),on?teal:line);
                    Box(x+68,348,50,28,3,Color.Transparent,ink);using(var pen=new Pen(ink,1.25f)){
                        g.DrawLine(pen,x+93,376,x+93,380);g.DrawLine(pen,x+83,380,x+103,380);g.DrawLine(pen,x+69,373,x+117,373);}
                    var cat=Cat(pick);float w=idx==1?12:20,h=w*cat.Height/cat.Width;g.DrawImage(cat,new RectangleF(x+(idx==1?102:83),374-h,w,h));
                    Label(new[]{"贴边","桌角","任务栏"}[idx],x+135,362,104,17,ink);Area("pose"+idx,box,delegate{host.pet.SetMode(pick);host.ShowPet();});
                }
                Rule(414);int logical=host.desktopChoice.Logical;
                Slider("width","小猫大小",443,(logical-40f)/(mode==Posture.Peek?88:152),Math.Round(100.0*logical/(mode==Posture.Peek?72:112))+"%");Rule(469);
                Label("外观",237,496,200,17,ink);Box(491,479,527,35,17,Color.FromArgb(25,Color.White),line);
                for(int i=0;i<3;i++){
                    int n=i,x=493+175*i;var r=new RectangleF(x,481,172,31);
                    if(i==Pref.Theme || r.Contains(mouse))Box(x,481,172,31,16,i==Pref.Theme?(dark?soft:C(0xaee9e4)):side);
                    Label(new[]{"跟随系统","浅色","深色"}[i],x,496,172,16,ink,false,1);Area("theme"+i,r,delegate{Pref.Theme=n;host.SaveSurface();});
                }
                Rule(522);Slider("alpha","气泡不透明度",550,(Pref.Opacity-50)/50f,Pref.Opacity+"%");Rule(576);
                Label("背景模糊",237,601,280,17,sub);Label("暂不支持实时模糊",638,601,379,15,sub,false,2);Rule(627);
            }
            void Reminders(){
                Pill("try","试一下",919,66,106,delegate{trying=true;preview.Stop();preview.Start();if(Pref.Sound)System.Media.SystemSounds.Asterisk.Play();});
                Scene(true);
                Toggle("wait","等我回复时提醒",353,Pref.Wait,delegate{Pref.Wait=!Pref.Wait;host.SaveSurface();});Rule(378);
                Toggle("done","窗口恢复空闲时提醒（不代表任务成功）",403,Pref.Done,delegate{Pref.Done=!Pref.Done;host.SaveSurface();});Rule(428);
                Toggle("error","任务出错时提醒",452,false,null);Rule(477);
                Toggle("sound","提醒声音",501,Pref.Sound,delegate{Pref.Sound=!Pref.Sound;host.SaveSurface();});Rule(526);
                Label("空闲消息停留时间",237,555,450,17,ink);Pill("duration",Pref.Seconds+" 秒          ",851,555,166,delegate{
                    var menu=MenuForChoice();foreach(int sec in new[]{3,5,8,10,15,30}){int n=sec;menu.Items.Add(sec+" 秒",null,delegate{Pref.Seconds=n;host.SaveSurface();Invalidate();});}
                    PresentChoices(menu,851,573);
                },false);Symbol(9,992,554,.8f);Rule(585);
                Label("收起等待提醒会保留标记，不代表已经处理。",237,610,570,15,sub);
                Button("advanced","更多提醒设置  ›",855,592,162,delegate{host.Details(Page.Settings);},false,true);
            }
            ContextMenuStrip MenuForChoice(){if(choices!=null)choices.Dispose();choices=new ContextMenuStrip{ShowImageMargin=false};return choices;}
            void PresentChoices(ContextMenuStrip menu,int x,int y){menu.Show(this,new Point((int)(x*zoom+ox),(int)(y*zoom+oy)));}
            void Connections(){
                Label("选择让小猫帮你盯着的应用。",235,102,555,17,sub);Rule(133);
                if(host.AnySource)Pill("monitor",host.paused?"继续监控":"暂停监控",884,95,130,host.TogglePause);
                int y=133;
                for(int n=-1;n<2;n++){
                    int index=n,cy=y+36;bool active=n>=0 && Pref.Enabled[n];var row=new RectangleF(237,y,781,71);
                    if(n>=0 && row.Contains(mouse))Box(237,y+2,781,67,9,Color.FromArgb(75,soft));
                    Box(252,cy-19,38,38,9,C(n<0?0xd97d56:n==0?0xffffff:0xfbe4e5),line);
                    if(n<0){using(var pen=new Pen(Color.White,2))for(int k=0;k<8;k++){float a=(float)Math.Cos(k*Math.PI/8)*12,b=(float)Math.Sin(k*Math.PI/8)*12;g.DrawLine(pen,271-a,cy-b,271+a,cy+b);}}
                    else if(n==0){using(var pen=new Pen(C(0x102332),1.6f)){var st=g.Save();g.TranslateTransform(271,cy);for(int k=0;k<6;k++){using(var loop=Rounded(new RectangleF(-6,-12,13,10),4))g.DrawPath(pen,loop);g.RotateTransform(60);}g.Restore(st);}}
                    else{using(var pen=new Pen(C(0x307457),1.4f)){g.DrawLine(pen,264,cy+6,272,cy-9);g.DrawLine(pen,277,cy+6,272,cy-9);}Dot(264,cy+6,6,C(0xd14850));Dot(278,cy+6,6,C(0xb73244));Dot(275,cy-10,4,C(0x31805f));}
                    Label(n<0?"Claude Code":Apps[n],308,cy,360,19,ink);
                    if(n<0)Label("未接入",732,cy,226,16,sub,false,2);
                    else if(!active)Pill("source"+n,"连接",908,cy,98,delegate{host.SwitchSource(index);expanded=index;},false);
                    else{
                        var state=host.rounds[n].State;string status=SourceStatus(n);
                        Dot(775,cy,5,host.paused || state==Signal.Offline || state==Signal.Unknown?track:state==Signal.Waiting?amber:teal);
                        Label(status+"  ·  只读",788,cy,185,16,ink);Symbol(expanded==n?9:10,995,cy,1);
                        Area("app"+n,row,delegate{expanded=expanded==index?-1:index;});
                    }
                    y+=72;
                    if(active && expanded==n){
                        Box(257,y,752,106,11,Color.FromArgb(94,soft),line);
                        Label("允许快捷回复",278,y+26,415,16,sub);Label("未接入",755,y+26,230,15,sub,false,2);Rule(y+53,278,985);
                        Label("使用默认提醒",278,y+79,395,16,ink);Button("rules","查看提醒规则  ›",829,y+60,166,delegate{Open(1);},false,true);y+=126;
                    }
                    Rule(y);
                }
                for(int i=0;i<2;i++)if(Pref.Enabled[i] && expanded==i){int index=i;Pill("source"+index,"断开 "+Apps[i],795,516,223,delegate{host.SwitchSource(index);},false);}
                Button("support","找不到我的应用",500,570,250,delegate{MessageBox.Show(this,"当前只识别 ChatGPT 和 Cherry Studio 桌面窗口的控件状态。请打开对应窗口；如已最小化，请先还原。不会读取聊天正文。","应用连接");},false,true);
            }
            readonly Timer hideCode=new Timer{Interval=QrLifetime};
            Lan codeOwner;Bitmap code;bool keepPair;
            string pairingError="";
            internal bool HasCode {get{return code!=null;}}
            internal void ConcealCode(){
                if(code==null)return;
                hideCode.Stop();code.Dispose();code=null;codeOwner=null;Invalidate();
            }
            internal void ValidateCode(){
                if(codeOwner!=null && (!host.CanRevealQr(codeOwner,this) || tab!=3))ConcealCode();
            }
            internal void ShowCode(){
                var sender=host.lan;
                if(!host.CanRevealQr(sender,this) || tab!=3)return;
                try{host.ClearQr();ConcealCode();code=PairBitmap(sender.Pair);codeOwner=sender;pairingError="";hideCode.Start();}
                catch(Exception){pairingError="无法生成二维码，请检查配对。";}
                Invalidate();
            }
            void ChooseNetwork(){
                if(host.lan!=null || host.profile.Exists || host.suspended)return;
                host.OpenPhone();var menu=MenuForChoice();
                if(host.ips.Items.Count==0){pairingError="没有可用的私有 IPv4 网络，请检查后重试。";return;}
                foreach(NetworkChoice choice in host.ips.Items){
                    var selected=choice;
                    menu.Items.Add(selected.ToString(),null,delegate{
                        if(host.suspended || host.lan!=null || host.profile.Exists || tab!=3 || !Visible || !Lan.Private(selected.Address))return;
                        string detail="只在获准的可信局域网中开启配对。\n"+selected+"\n"+(keepPair?"配对成功后记住手机，下次自动重连。":"本次临时连接，退出后需重新扫码。")+"\n\n二维码是连接凭据，请勿截图或分享。";
                        if(MessageBox.Show(this,detail,"开启局域网配对",MessageBoxButtons.OKCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
                        if(host.suspended || host.lan!=null || host.profile.Exists || tab!=3 || !Visible || IsDisposed)return;
                        host.OpenPhone();bool exists=false;foreach(NetworkChoice now in host.ips.Items)if(now.Adapter==selected.Adapter && now.Address.Equals(selected.Address))exists=true;
                        if(!exists){pairingError="所选网络已变化，请重新选择。";return;}
                        try{host.StartLan(selected.Address,keepPair);ShowCode();}
                        catch(Exception){pairingError="开启失败，请检查网络或重试。";}
                        Invalidate();
                    });
                }
                PresentChoices(menu,292,446);
            }
            void Phone(){
                var lan=host.lan;bool online=lan!=null && lan.Connected;
                if(online){
                    Symbol(3,260,134,1.6f);Label("我的手机",290,134,121,19,ink,true);Dot(407,134,5,teal);Label("已连接",423,134,330,16,ink);
                    Pill("send","发送测试通知",865,134,153,delegate{if(host.lan==lan && lan.Connected)host.SendNotice(null,"PawPing","手机测试","连接成功，可以接收提醒了。");});Rule(177);
                    Label("手机通知",237,206,360,17,ink);Label(lan.Restrictions==0?"由手机系统管理":Restrictions(lan.Restrictions),632,206,383,16,sub,false,2);Rule(235);
                    Label("锁屏隐藏消息内容",237,261,335,17,ink);Label("只发状态，不含聊天正文",650,261,364,16,sub,false,2);Rule(286);
                    Label("快捷回复",237,333,310,21,ink,true);Label("尚未接入，请回原应用回复或确认。",237,374,742,16,sub);
                    Label(host.lastPhoneEvent,237,441,780,14,sub);Pill("pair","管理连接",852,515,166,delegate{host.Details(Page.Phone);},false);return;
                }
                bool paired=host.profile.Exists || lan!=null;
                Label("连接手机",237,125,448,20,ink,true);Rule(150);
                Box(289,176,228,224,12,Color.FromArgb(135,dark?side:Color.White),line);
                bool fresh=lan!=null && !lan.Paired;
                if(code!=null && codeOwner==lan && fresh && host.CanRevealQr(lan,this)){
                    var old=g.Save();g.InterpolationMode=InterpolationMode.NearestNeighbor;g.PixelOffsetMode=PixelOffsetMode.Half;
                    g.DrawImage(code,new Rectangle(296,181,214,214));g.Restore(old);
                }else{
                    Symbol(3,403,252,3.8f);Label(!paired?"尚未配对":lan==null?"配对未恢复":lan.Paired?"等待手机重连":"等待扫码",301,323,204,16,sub,false,1);
                }
                if(!paired)Pill("pair","选择网络并配对",292,427,223,ChooseNetwork);
                else if(fresh)Pill("code",code==null?"显示二维码":"隐藏二维码",292,427,223,delegate{if(code==null)ShowCode();else ConcealCode();});
                else Pill("manage","管理连接",292,427,223,delegate{host.Details(Page.Phone);});
                if(!paired){
                    var box=new RectangleF(586,391,402,42);Box(586,402,21,21,5,keepPair?teal:Color.Transparent,track);
                    if(keepPair)Label("✓",585,412,23,16,Color.White,true,1);
                    Label("记住配对并自动重连",620,412,375,16,ink);Area("keep",box,delegate{keepPair=!keepPair;});
                }else if(fresh){
                    Label("二维码 60 秒后隐藏，请勿分享。",585,388,421,15,sub);Pill("stop","管理或停止配对",590,429,190,delegate{host.Details(Page.Phone);},false);
                }
                if(pairingError!="")Label(pairingError,237,611,774,15,amber);
                string[] steps={"在电脑上选择可信的局域网","开启配对，显示专属二维码","在手机 PawPing 点「扫码添加电脑」"};
                for(int i=0;i<3;i++){int y=215+64*i;Box(584,y-15,34,30,15,soft);Label((i+1).ToString(),584,y,34,16,ink,false,1);Label(steps[i],632,y,384,18,ink);}
                Rule(468);Label("连接方式",237,498,325,17,ink);Pill("lan","局域网 · Android",836,498,181,null,false);Rule(528);
                Label("自建服务器",237,554,325,17,sub);Label("未接入",799,554,216,16,sub,false,2);Rule(579);
            }
            void Group(int y,string title){Box(231,y,795,36,10,Color.FromArgb(110,dark?track:C(0xbfdef8)));Label(title,243,y+18,570,19,ink,true);}
            void General(){
                var items=host.pet.ContextMenuStrip.Items;var login=(ToolStripMenuItem)items["Login"];
                Pill("try","试一下",919,66,106,delegate{host.ShowPet();host.pet.PreviewGesture();});
                Group(110,"启动与显示");
                if(login.Enabled)Toggle("login",login.Text.Contains("改为")?login.Text:"开机时启动",177,login.Checked,delegate{host.loginRefresh();if(login.Enabled)login.PerformClick();});else Label(login.Text,237,177,740,16,amber);Rule(203);
                Toggle("top","小猫始终在最前面",229,Pref.Top,delegate{Pref.Top=!Pref.Top;host.SaveSurface();});Rule(256);
                Label("显示在哪个屏幕",237,284,460,17,ink);Pill("screen",Screen.AllScreens.Length>1?"移到其他屏幕  ﹀":"跟随上次位置",809,284,208,Screen.AllScreens.Length<2?null:(Action)delegate{
                    var menu=MenuForChoice();int n=0;foreach(var s in Screen.AllScreens){var target=s;menu.Items.Add("屏幕 "+(++n)+(s.Primary?" · 主屏幕":""),null,delegate{host.pet.DockCorner(target);host.ShowPet();});}PresentChoices(menu,809,302);
                },false);Rule(311);Group(343,"操作");
                Toggle("through","点击穿透小猫",415,host.pet.PassThrough,delegate{host.ShowPet();items["PassThrough"].Enabled=true;items["PassThrough"].PerformClick();},"开启后，可从系统托盘恢复。");Rule(454);
                Label("显示或隐藏小猫",237,483,298,17,ink);
                Pill("key",Pref.Hotkey?(host.shortcutActive?"Ctrl + Alt + P   ✓":"快捷键占用 · 取消"):"启用 Ctrl + Alt + P",592,483,219,host.KeyPreference,false);
                Pill("visible",host.pet.Visible?"隐藏小猫":"显示小猫",841,483,174,delegate{items[1].PerformClick();},false);Rule(513);
                Toggle("reduce","减少动画",540,Pref.Reduce,delegate{Pref.Reduce=!Pref.Reduce;host.SaveSurface();});Rule(567);
            }
            void About(){
                var img=Cat(Posture.Rest);float h=228f*img.Height/img.Width;g.DrawImage(img,new RectangleF(361,203-h/2,228,h));
                Label("PawPing",639,166,356,35,ink,true);Label("一只监工小猫",639,209,355,21,ink);Label(VersionName,639,249,366,18,sub);Rule(329);
                string[] rows={"检查更新","反馈建议","开源许可"};
                for(int i=0;i<3;i++){
                    int cy=356+i*53;Label(rows[i],237,cy,484,17,i==2?ink:sub);Rule(cy+27);
                    if(i<2)Label("未接入",816,cy,195,15,sub,false,2);else{Symbol(10,1003,cy,1);Area("licenses",new RectangleF(237,cy-25,778,50),delegate{host.Details(Page.About);});}
                }
            }
            void Settings(){
                Gradient(0,0,1054,666,C(dark?0x284c75:0xdceefe),C(dark?0x19334f:0xeff5fc),C(dark?0x152e4a:0xe0effd));
                Gradient(0,0,202,666,C(dark?0x315881:0xd6eafc),C(dark?0x243f5d:0xe1eef9),C(dark?0x204467:0xcce6fc));
                var avatar=Cat(Posture.Peek);g.DrawImage(avatar,new RectangleF(29,38,49,40));Label("PawPing",84,61,116,21,ink,true);
                for(int i=0;i<6;i++){
                    int n=i,y=128+50*i;var r=new RectangleF(18,y,166,38);
                    if(i==tab || r.Contains(mouse))Box(18,y,166,38,10,i==tab?soft:Color.FromArgb(45,Color.White),Color.FromArgb(86,Color.White));
                    Symbol(i,46,y+19,1);Label(titles[i],74,y+19,111,16,ink);Area("tab"+n,r,delegate{Open(n);});
                }
                Label(titles[tab],232,65,562,27,ink,true);
                for(int i=0;i<3;i++){
                    int n=i,x=900+49*i;var rect=new RectangleF(x,0,49,39);if(rect.Contains(mouse))Box(x,0,49,39,6,n==2?Color.FromArgb(144,238,100,101):soft);
                    Symbol(6+i,x+24,19,1);Area(new[]{"min","max","close"}[n],rect,delegate{if(n==0){ConcealCode();WindowState=FormWindowState.Minimized;}else if(n==1){wide=!wide;FitTo(Screen.FromRectangle(Bounds),true);}else Close();});
                }
                switch(tab){case 0:Appearance();break;case 1:Reminders();break;case 2:Connections();break;case 3:Phone();break;case 4:General();break;case 5:About();break;}
                if(host.saveIssue.Length!=0)Label(host.saveIssue,237,645,778,14,amber);
            }
            void Quick(){
                Button("list","监工列表",9,7,198,delegate{Open(8);},false,true,36,0);
                Label(host.WaitingCount+" 待处理",104,25,89,13,host.WaitingCount>0?amber:sub,false,2);
                Rule(43,9,207);
                string[] labels={"贴边探头","桌角坐姿","任务栏趴姿"};
                for(int i=0;i<labels.Length;i++){
                    var pick=(Posture)i;int y=45+i*32;
                    Button("pose"+i,labels[i],9,y,198,delegate{
                        if(host.pet.Mode!=pick)host.pet.SetMode(pick);
                        if(host.saveIssue=="")Close();
                    },false,true,32,0);
                    if(host.pet.Mode==pick)Label("✓",164,y+16,30,14,accent,false,1);
                }
                int width=host.desktopChoice.Logical;
                Button("smaller","−",14,148,48,delegate{host.pet.SetWidth(width-8);},false,false,32);
                Button("bigger","+",154,148,48,delegate{host.pet.SetWidth(width+8);},false,false,32);
                Label(host.saveIssue==""?width+" px":"保存失败",62,164,92,13,host.saveIssue==""?ink:amber,false,1);
                Rule(188,9,207);
                Button("pause",!host.AnySource?"连接应用":host.paused?"继续监控":"暂停监控",9,191,198,delegate{Close();host.TogglePause();},false,true,38,0);
                Button("settings","设置",9,231,86,delegate{host.ShowSettings(0);},false,true,40,0);
                Button("phone","手机连接",100,231,107,delegate{host.ShowSettings(3);},false,true,40);
            }
            int detailSource=-1;
            int Rank(int i){
                if(!host.EnabledSource(i))return 5;var r=host.rounds[i];
                return r.HasRequest?0:r.State==Signal.Recovering?1:r.State==Signal.Ended?2:r.State==Signal.Busy || r.State==Signal.Ending?3:4;
            }
            string SourceStatus(int i){
                if(!Pref.Enabled[i])return "已断开";
                if(host.suspended)return "电脑休眠";
                if(host.paused)return "已暂停";
                var r=host.rounds[i];
                if(r.State==Signal.Recovering)return "信号中断";
                if(r.HasRequest)return r.State!=Signal.Waiting?"等待核实":r.Request==Prompt.Question?"待回答":"待确认";
                return r.State==Signal.Ending?"核实空闲中":Names[(int)r.State];
            }
            string SourceNote(int i){
                var r=host.rounds[i];
                if(!host.EnabledSource(i))return "未在采样";
                if(r.NeedsRestore)return "请还原窗口";
                if(r.State==Signal.Recovering)return r.HasRequest?"上次等待 · 状态未知":"状态暂时未知";
                if(r.State==Signal.Ended)return "请回原应用查看结果";
                if(r.HasRequest)return r.Request==Prompt.Question?"请回原应用回答":"请回原应用核实授权";
                return Rank(i)>=4 || r.Elapsed<=0?"应用窗口":"本轮用时  "+Duration(r.Elapsed);
            }
            void SourceDetail(int i){
                Button("back","‹  列表",12,12,76,delegate{Open(8);},false,true,36);
                Label(Apps[i],91,30,177,16,ink,true,1);Button("close","×",286,14,34,Close,false,true,32);
                Rule(54,16,320);
                Label(SourceStatus(i),17,82,300,18,Rank(i)<2?amber:accent,true);
                Label(SourceNote(i),17,112,300,14,ink);
                Label("仅观察应用窗口，不能定位具体会话。",17,148,303,13,sub);
                Label("请在原应用中核对结果、回复或授权。",17,170,303,13,sub);
                Rule(192,16,320);Button("connections","应用连接",195,205,124,delegate{host.ShowSettings(2);});
            }
            void Tasks(){
                if(detailSource>=0){SourceDetail(detailSource);return;}
                Label("监工列表",15,30,88,15,ink,true);
                int count=0;var order=new List<int>();
                for(int n=0;n<Apps.Length;n++){
                    order.Add(n);if(host.EnabledSource(n) && (host.rounds[n].State==Signal.Busy || host.rounds[n].State==Signal.Waiting))count++;
                }
                order.Sort((a,b)=>{
                    int rank=Rank(a).CompareTo(Rank(b));
                    if(rank!=0)return rank;
                    return Rank(a)==0?host.rounds[a].RequestId.CompareTo(host.rounds[b].RequestId):a.CompareTo(b);
                });
                Label(host.paused || host.suspended?host.MonitorState:host.WaitingCount>0?host.WaitingCount+" 待处理":count+" 个活动窗口",99,30,163,12,sub);
                Button("close","×",286,14,34,Close,false,true,32);
                for(int n=0;n<order.Count;n++){
                    int i=order[n],y=53+65*n;var box=new RectangleF(16,y,304,65);
                    Rule(y,16,320);if(box.Contains(mouse))Box(16,y+2,304,61,9,soft);
                    Box(18,y+19,27,27,8,C(i==0?0x283535:0xfde8ec));Label(i==0?"G":Apps[i].Substring(0,1),18,y+32,27,14,i==0?Color.White:C(0xab4058),true,1);
                    Label(Apps[i],53,y+22,170,14,ink);Label(SourceNote(i),53,y+43,170,12,sub);Label(SourceStatus(i),225,y+32,94,12,Rank(i)<2?amber:accent,false,2);
                    Area("detail"+i,box,delegate{detailSource=i;key=-1;});
                }
                Rule(183,16,320);Label("按应用窗口显示，不读取会话标题",15,216,215,12,sub);
                Button("dashboard","详情",249,199,70,delegate{host.Details(Page.Home);});
            }
            protected override void OnPaint(PaintEventArgs e){
                if(host.pet==null || host.pet.IsDisposed)return;
                // Preserve keyboard focus by identity when a new wait reorders the list.
                string focused=key>=0 && key<hits.Count?hits[key].Name:null;
                g=e.Graphics;var state=g.Save();Palette();hits.Clear();g.Clear(panel);g.TranslateTransform(ox,oy);g.ScaleTransform(zoom,zoom);
                g.SmoothingMode=SmoothingMode.AntiAlias;g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                if(tab==7)Quick();else if(tab==8)Tasks();else Settings();
                key=focused==null?-1:hits.FindIndex(h=>h.Name==focused);
                if(key>=0)using(var p=Rounded(hits[key].Box,9))using(var pen=new Pen(accent,1.5f))g.DrawPath(pen,p);
                if(!wide)using(var edge=Rounded(new RectangleF(.5f,.5f,logicalWidth-1,logicalHeight-1),popup?18:21))using(var p=new Pen(Color.FromArgb(100,255,255,255)))g.DrawPath(p,edge);
                g.Restore(state);g=null;
            }
            PointF Logical(Point p){return new PointF((p.X-ox)/zoom,(p.Y-oy)/zoom);}
            Hit At(PointF p){return hits.Find(h=>h.Box.Contains(p));}
            void Slide(float x){
                double t=Math.Max(0,Math.Min(1,(x-499)/388));
                if(pressed=="alpha"){
                    Pref.Opacity=(int)Math.Round(50+50*t);host.pet.notice.Configure(Pref);
                }else{
                    int max=host.pet.Mode==Posture.Peek?128:192;
                    int width=(int)Math.Round(40+t*(max-40));
                    if(width!=host.desktopChoice.Logical)host.pet.SetWidth(width,false);
                }
                Invalidate();
            }
            void FinishSlider(){
                if(!sliding)return;sliding=false;
                if(pressed=="alpha")host.SaveSurface();else host.pet.CommitSize();
            }
            protected override void OnMouseDown(MouseEventArgs e){
                base.OnMouseDown(e);if(e.Button!=MouseButtons.Left)return;
                mouse=Logical(e.Location);key=-1;var hit=At(mouse);pressed=hit==null?null:hit.Name;
                if(pressed=="width" || pressed=="alpha"){sliding=true;Capture=true;Slide(mouse.X);}
                else if(!popup && !wide && hit==null && mouse.Y<68){start=Cursor.Position;origin=Location;dragging=true;Capture=true;}
            }
            protected override void OnMouseMove(MouseEventArgs e){
                base.OnMouseMove(e);mouse=Logical(e.Location);
                if(sliding){Slide(mouse.X);return;}
                if(dragging){var p=Cursor.Position;Location=new Point(origin.X+p.X-start.X,origin.Y+p.Y-start.Y);return;}
                Cursor=At(mouse)==null?Cursors.Default:Cursors.Hand;Invalidate();
            }
            protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);mouse=new PointF(-1,-1);Invalidate();}
            protected override void OnMouseUp(MouseEventArgs e){
                base.OnMouseUp(e);if(e.Button!=MouseButtons.Left)return;
                var pos=Logical(e.Location);var hit=At(pos);string was=pressed;
                if(sliding){Slide(pos.X);FinishSlider();Capture=false;return;}
                pressed=null;
                if(dragging){dragging=false;Capture=false;FitTo(Screen.FromRectangle(Bounds),false);return;}
                if(hit!=null && was==hit.Name){hit.Run();if(!IsDisposed){Invalidate();Update();}}
            }
            protected override bool ProcessCmdKey(ref Message m,Keys k){
                if(k==Keys.Escape){if(tab==8 && detailSource>=0)Open(8);else Close();return true;}
                if(hits.Count!=0){
                    if(k==Keys.Tab || k==(Keys.Tab|Keys.Shift) || k==Keys.Down || k==Keys.Up){
                        int step=k==Keys.Up || (k&Keys.Shift)!=0?-1:1;key=key<0?(step>0?0:hits.Count-1):(key+step+hits.Count)%hits.Count;Invalidate();return true;
                    }
                    if(key>=0 && key<hits.Count){
                        if(hits[key].Name=="alpha" && (k==Keys.Left || k==Keys.Right)){Pref.Opacity=Math.Max(50,Math.Min(100,Pref.Opacity+(k==Keys.Left?-1:1)));host.SaveSurface();Invalidate();return true;}
                        if(hits[key].Name=="width" && (k==Keys.Left || k==Keys.Right)){host.pet.SetWidth(host.desktopChoice.Logical+(k==Keys.Left?-1:1));Invalidate();return true;}
                        if(k==Keys.Enter || k==Keys.Space){hits[key].Run();if(!IsDisposed){Invalidate();Update();}return true;}
                    }
                }
                return base.ProcessCmdKey(ref m,k);
            }
            protected override void Dispose(bool disposing){
                if(disposing){ConcealCode();hideCode.Dispose();FinishSlider();if(choices!=null)choices.Dispose();preview.Dispose();if(lake!=null)lake.Dispose();lake=null;
                    foreach(var f in fonts.Values)f.Dispose();fonts.Clear();foreach(var t in thumbs)if(t!=null)t.Dispose();}
                base.Dispose(disposing);
            }
        }
    }
}
