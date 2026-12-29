using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
namespace PawPing {
    partial class Probe {
        int dpi=96;
        bool ready;
        int Px(int n){return (int)Math.Round(n*dpi/96.0);}
        readonly Label header=new Label{Text="AI 工作状态    /    只读检测"};
        readonly Label note=new Label{Text="局域网未开启 · 恢复空闲不代表任务成功。",ForeColor=Color.DimGray};
        readonly Label[] labels=new Label[2];
        readonly Button pause=new Button{Text="暂停监控"}, test=new Button{Text="测试本机提醒"};
        public static int LayoutTests(){
            int cases=0;
            using(var f=new Probe()){
                f.tray.Visible=false;
                foreach(int d in new[]{96,120,144,168,192,216,240}){
                    foreach(int width in new[]{375,660}){
                        f.Fit(d,new Rectangle(0,0,3840,2160),Rectangle.Empty);
                        f.ClientSize=new Size(f.Px(width),f.Px(400));f.Arrange();
                        foreach(Control a in f.Controls){
                            if(!f.ClientRectangle.Contains(a.Bounds))throw new Exception("clipping "+a.Text+" "+d);
                            foreach(Control b in f.Controls)if(a!=b && a.Bounds.IntersectsWith(b.Bounds))throw new Exception("overlap "+a.Text+" and "+b.Text+" "+d);
                        }
                        cases++;
                    }
                }
                f.tray.Dispose();
            }
            return cases;
        }
        void Setup(){
            Text="PawPing  ·  功能验证版 0.4.1";AutoScaleMode=AutoScaleMode.None;
            StartPosition=FormStartPosition.Manual;Location=Screen.FromPoint(Cursor.Position).WorkingArea.Location;
            Controls.Add(header);Controls.Add(phone);phone.Click+=delegate{Options();};
            for(int i=0;i<2;i++){
                labels[i]=new Label{Text=Apps[i]};rows[i]=new Label{Text="等待首次采样…",AutoEllipsis=true};
                Controls.Add(labels[i]);Controls.Add(rows[i]);
            }
            Controls.AddRange(new Control[]{presence,pause,test,muteShort,events,footer,note});
            events.IntegralHeight=false;events.HorizontalScrollbar=true;
            muteShort.Text="忽略不足 30 秒的结束提醒";muteShort.Checked=true;
            ClientSizeChanged+=delegate {Arrange();};
        }
        void Arrange(){
            if(!ready || WindowState==FormWindowState.Minimized)return;
            SuspendLayout();
            int h=ClientSize.Height, pad=Px(16), width=ClientSize.Width-2*pad;
            bool narrow=width<Px(505);
            header.SetBounds(pad,Px(12),width-Px(115),Px(27));
            phone.SetBounds(ClientSize.Width-pad-Px(108),Px(6),Px(108),Px(33));
            for(int i=0;i<2;i++){
                int y=Px(46+i*(narrow?51:33));
                labels[i].SetBounds(pad,y,Px(118),Px(23));
                rows[i].SetBounds(pad+(narrow?0:Px(118)),y+(narrow?Px(23):0),width-(narrow?0:Px(118)),Px(26));
            }
            int top=narrow?150:114;
            presence.SetBounds(pad,Px(top),width,Px(26));
            pause.SetBounds(pad,Px(top+31),Px(108),Px(36));
            test.SetBounds(pad+Px(118),Px(top+31),Px(130),Px(36));
            muteShort.SetBounds(pad+(narrow?0:Px(260)),Px(top+(narrow?70:33)),width-(narrow?0:Px(260)),Px(30));
            int start=Px(top+(narrow?106:80));
            int bottom=h-Px(narrow?82:69);
            events.SetBounds(pad,start,width,Math.Max(Px(32),bottom-start));
            footer.SetBounds(pad,bottom+Px(6),width,Px(24));
            note.SetBounds(pad,bottom+Px(32),width,h-bottom-Px(32));
            ResumeLayout(false);
        }
        void Fit(int d, Rectangle area, Rectangle proposed){
            ready=false; dpi=d;
            Font old=Font, title=header.Font;
            Font=new Font("Microsoft YaHei UI",15f*dpi/96,GraphicsUnit.Pixel);
            header.Font=new Font(Font,FontStyle.Bold);
            if(title!=old)title.Dispose();
            if(old!=Control.DefaultFont)old.Dispose();
            MinimumSize=Size.Empty;
            Size min=SizeFromClientSize(new Size(Px(375),Px(400)));
            MinimumSize=new Size(Math.Min(area.Width,min.Width),Math.Min(area.Height,min.Height));
            Size desired=proposed.IsEmpty?SizeFromClientSize(new Size(Px(660),Px(455))):proposed.Size;
            int w=Math.Min(area.Width,Math.Max(MinimumSize.Width,desired.Width)),h=Math.Min(area.Height,Math.Max(MinimumSize.Height,desired.Height));
            int x=proposed.IsEmpty?area.Left+(area.Width-w)/2:proposed.Left;
            int y=proposed.IsEmpty?area.Top+(area.Height-h)/2:proposed.Top;
            if(WindowState==FormWindowState.Normal) Bounds=new Rectangle(Math.Max(area.Left,Math.Min(x,area.Right-w)),Math.Max(area.Top,Math.Min(y,area.Bottom-h)),w,h);
            ready=true; Arrange();
        }
        [StructLayout(LayoutKind.Sequential)] struct NativeRect {public int L,T,R,B;}
        [DllImport("user32.dll")]static extern int GetDpiForWindow(IntPtr h);
        protected override void OnLoad(EventArgs e){
            base.OnLoad(e);
            int d;try{d=GetDpiForWindow(Handle);}catch(EntryPointNotFoundException){using(var g=CreateGraphics())d=(int)g.DpiX;}
            Fit(d,Screen.FromHandle(Handle).WorkingArea,Rectangle.Empty);
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x02E0 && ready){
                var r=(NativeRect)Marshal.PtrToStructure(m.LParam,typeof(NativeRect));
                var next=Rectangle.FromLTRB(r.L,r.T,r.R,r.B);
                Fit((int)(m.WParam.ToInt64()&65535),Screen.FromRectangle(next).WorkingArea,next);
                m.Result=IntPtr.Zero;return;
            }
            base.WndProc(ref m);
            if(m.Msg==0x007E && ready && WindowState==FormWindowState.Normal) Fit(dpi,Screen.FromHandle(Handle).WorkingArea,Bounds);
        }
    }
}
