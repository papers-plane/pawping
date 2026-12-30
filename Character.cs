using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace PawPing {
    enum Posture { Peek, Sit, Rest }
    static class Character {
        internal static Bitmap Load(string name){
            using(var stream=typeof(Character).Assembly.GetManifestResourceStream(name+".png"))
            using(var img=new Bitmap(stream))return new Bitmap(img);
        }
        static readonly Bitmap[] Art={Load("Peek311"),Load("Sit320"),Load("Rest320")};
        public static Size Measure(Posture mode,int logical,int dpi,Size area){
            var img=Art[(int)mode];double w=Math.Min(area.Width,logical*dpi/96.0);
            w=Math.Min(w,(double)area.Height*img.Width/img.Height);
            return new Size(Math.Max(1,(int)Math.Round(w)),Math.Max(1,(int)Math.Round(w*img.Height/img.Width)));
        }
        public static Bitmap Render(Posture mode,Size size){
            return Scale(Art[(int)mode],size);
        }
        internal static Bitmap CopyArt(Posture mode){return (Bitmap)Art[(int)mode].Clone();}
        internal static Bitmap Scale(Bitmap img,Size size){
            var result=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(result))using(var a=new ImageAttributes()){
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.PixelOffsetMode=PixelOffsetMode.Half;
                a.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(img,new Rectangle(Point.Empty,size),0,0,img.Width,img.Height,GraphicsUnit.Pixel,a);
            }
            return result;
        }
    }
    // A separate input-transparent strip lets the paws overlap the taskbar without capturing clicks.
    sealed class PawStrip : Form {
        public PawStrip(){FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;}
        protected override bool ShowWithoutActivation{get{return true;}}
        protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x80800A0;return p;}}
        public void Present(Companion owner,Bitmap sprite,int overlap,byte alpha){
            if(overlap<=0){Hide();return;}
            Bounds=new Rectangle(owner.Left,owner.Bottom,owner.Width,overlap);
            if(!Visible)Show(owner);
            using(var band=sprite.Clone(new Rectangle(0,sprite.Height-overlap,sprite.Width,overlap),PixelFormat.Format32bppPArgb))AlphaWindow.Show(this,band,alpha);
        }
    }
    static partial class AlphaWindow {
        // Implemented only by the standalone visual fixture. Omits the call entirely in production.
        static partial void LayerPresented(Form window,Bitmap image);
        [StructLayout(LayoutKind.Sequential,Pack=1)] struct Blend { public byte Op,Flags,Alpha,Format; }
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr bmp);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("user32.dll",SetLastError=true)] static extern bool UpdateLayeredWindow(IntPtr hwnd,IntPtr dest,ref Point pos,ref Size size,IntPtr src,ref Point zero,uint key,ref Blend blend,uint flags);
        public static bool Show(Form window,Bitmap image,byte alpha){
            var dc=CreateCompatibleDC(IntPtr.Zero);if(dc==IntPtr.Zero)return false;
            IntPtr bmp=IntPtr.Zero,old=IntPtr.Zero;
            try{
                bmp=image.GetHbitmap(Color.FromArgb(0));old=SelectObject(dc,bmp);
                var blend=new Blend{Alpha=alpha,Format=1};var pos=window.Location;var size=image.Size;var zero=Point.Empty;
                bool ok=UpdateLayeredWindow(window.Handle,IntPtr.Zero,ref pos,ref size,dc,ref zero,0,ref blend,2);
                if(!ok)Console.WriteLine("Layer error: "+Marshal.GetLastWin32Error());
                else LayerPresented(window,image);
                return ok;
            }finally{
                if(old!=IntPtr.Zero)SelectObject(dc,old);
                if(bmp!=IntPtr.Zero)DeleteObject(bmp);DeleteDC(dc);
            }
        }
    }
}
