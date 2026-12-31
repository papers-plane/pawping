using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PawPing {
    // Drawing stays inside real Windows controls: buttons keep focus, keyboard and UIA behavior.
    static class Paper {
        public static readonly Color Cream=Color.FromArgb(255,249,237), Ink=Color.FromArgb(53,40,56),
            Muted=Color.FromArgb(109,99,105), Line=Color.FromArgb(231,219,203),
            Mint=Color.FromArgb(224,246,237), Teal=Color.FromArgb(15,104,91),
            Peach=Color.FromArgb(255,237,214), Amber=Color.FromArgb(159,71,27);
        public static void Box(Graphics g,Rectangle bounds,int radius,Color fill,Color edge){
            var r=bounds;r.Width--;r.Height--;
            int d=Math.Min(radius*2,Math.Min(r.Width,r.Height));if(d<1)return;
            using(var shape=new GraphicsPath()){
                shape.AddArc(r.Left,r.Top,d,d,180,90);shape.AddArc(r.Right-d,r.Top,d,d,270,90);
                shape.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);shape.AddArc(r.Left,r.Bottom-d,d,d,90,90);shape.CloseFigure();
                var old=g.SmoothingMode;g.SmoothingMode=SmoothingMode.AntiAlias;
                using(var b=new SolidBrush(fill))g.FillPath(b,shape);
                if(edge!=Color.Transparent)using(var p=new Pen(edge))g.DrawPath(p,shape);
                g.SmoothingMode=old;
            }
        }
        public static void Text(Graphics g,string text,Rectangle r,float size,Color c,bool bold,bool right,bool mono){
            if(r.Width<=0 || String.IsNullOrEmpty(text))return;
            using(var font=new Font(mono?"Consolas":"Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
                TextRenderer.DrawText(g,text,font,r,c,TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|
                    TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|(right?TextFormatFlags.Right:TextFormatFlags.Left));
        }
        // Original 16 x 16 glyphs: a speech bubble, a pair of cherries, and a handset.
        static readonly string[][] Icons={
            new[]{"................","................","...##########...","..#++++++++++#..",".#++++++++++++#.",".#++++++++++++#.",".#+##++##++##+#.",".#+##++##++##+#.",".#++++++++++++#.",".#++++++++++++#.","..####+++#####..",".....#++#.......",".....#+#........",".....##.........","................","................"},
            new[]{"................",".......####.....","...###..#++#....","..#+++#.####....","...###.#..#.....","......#....#....",".....#.....#....","...####...###...","..#*---#.#*--#..",".#*----##*----#.",".#-----##-----#.",".#-----##-----#.","..#---#..#---#..","...###....###...","................","................"},
            new[]{".....######.....","....#++++++#....","....#++++++#....","....#******#....","....#******#....","....#******#....","..#.#******#.#..",".#..#******#..#.",".#..#******#..#.","..#.#******#.#..","....#******#....","....#******#....","....#++++++#....","....#++##++#....","....#++++++#....",".....######....."}
        };
        public static void Pixel(Graphics g,int index,int x,int y,int side){
            var lines=Icons[index];
            using(var ink=new SolidBrush(Ink))using(var green=new SolidBrush(Color.FromArgb(86,210,170)))
            using(var red=new SolidBrush(Color.FromArgb(255,113,114))){
                for(int j=0;j<lines.Length;j++)for(int i=0;i<lines[j].Length;i++){
                    char c=lines[j][i];if(c=='.')continue;
                    int left=i*side/16,top=j*side/16;
                    g.FillRectangle(c=='#'?ink:c=='+'?green:c=='-'?red:Brushes.White,x+left,y+top,(i+1)*side/16-left,(j+1)*side/16-top);
                }
            }
        }
    }

    enum Mark { None, Pause, Resume, Back, Settings, History, Next }
    sealed class PanelButton : Button {
        public Mark Symbol;
        readonly bool primary,quiet;
        bool over,pressed;
        public PanelButton(string label,Mark symbol=Mark.None,bool filled=false,bool plain=false){
            Text=label;Symbol=symbol;primary=filled;quiet=plain;
            FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;UseVisualStyleBackColor=false;
            BackColor=Paper.Cream;Cursor=Cursors.Hand;DoubleBuffered=true;
        }
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);over=true;Invalidate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);over=pressed=false;Invalidate();}
        protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);pressed=true;Invalidate();}
        protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);pressed=false;Invalidate();}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;float s=Font.Size/14f;
            Color ink=!Enabled?Paper.Muted:primary?Color.White:Paper.Ink;
            Color bg=!Enabled?Color.FromArgb(239,235,227):primary?(over?Color.FromArgb(10,86,77):Paper.Teal):over?Color.FromArgb(247,235,213):quiet?BackColor:Color.White;
            if(pressed && Enabled)bg=ControlPaint.Dark(bg,0.06f);
            g.Clear(BackColor);Paper.Box(g,ClientRectangle,(int)(11*s),bg,Focused && ShowFocusCues?Paper.Teal:quiet || primary?Color.Transparent:Paper.Line);
            int gap=Symbol==Mark.None?0:(int)(22*s);
            var flags=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix;
            int tw=TextRenderer.MeasureText(g,Text,Font,Size.Empty,flags).Width;
            int x=Math.Max(0,(Width-tw-gap)/2),y=Height/2;
            if(Symbol!=Mark.None){
                var old=g.Save();g.TranslateTransform(x+(Symbol==Mark.Next?tw+5*s:0),y-8*s);g.ScaleTransform(s,s);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                using(var p=new Pen(ink,1.6f))using(var b=new SolidBrush(ink)){
                    p.StartCap=p.EndCap=LineCap.Round;p.LineJoin=LineJoin.Round;
                    switch(Symbol){
                        case Mark.Pause:g.FillRectangle(b,3,2,3,12);g.FillRectangle(b,10,2,3,12);break;
                        case Mark.Resume:g.FillPolygon(b,new[]{new Point(3,1),new Point(14,8),new Point(3,15)});break;
                        case Mark.Back:g.DrawLine(p,2,8,14,8);g.DrawLines(p,new[]{new Point(7,3),new Point(2,8),new Point(7,13)});break;
                        case Mark.Next:g.DrawLines(p,new[]{new Point(6,3),new Point(11,8),new Point(6,13)});break;
                        case Mark.History:g.DrawEllipse(p,1,1,14,14);g.DrawLines(p,new[]{new Point(8,4),new Point(8,8),new Point(11,10)});break;
                        case Mark.Settings:g.DrawLine(p,1,5,15,5);g.DrawLine(p,1,11,15,11);g.FillEllipse(b,3,2,5,6);g.FillEllipse(b,9,8,5,6);break;
                    }
                }
                g.Restore(old);if(Symbol!=Mark.Next)x+=gap;
            }
            TextRenderer.DrawText(g,Text,Font,new Rectangle(x,0,Width-x,Height),ink,flags);
            if(Focused && ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-5,-5),ink,bg);
        }
    }

    sealed class StatusTile : Panel {
        public enum Kind { Brand, Chat, Cherry, Phone }
        readonly Kind kind;
        string title="",detail="",duration="",caption="";
        Color detailColor=Paper.Muted;
        Mood mood;
        public StatusTile(Kind type){
            kind=type;DoubleBuffered=true;TabStop=false;BackColor=Paper.Cream;
            AccessibleRole=AccessibleRole.StaticText;
        }
        public void Present(string name,string state,Color accent,string time="",string label="",Mood pose=Mood.Rest){
            if(name==title && detail==state && detailColor==accent && time==duration && label==caption && pose==mood)return;
            title=name;detail=state;duration=time;caption=label;mood=pose;detailColor=accent;
            Text=AccessibleName=(name+"  "+state+"  "+label+" "+time).Trim();Invalidate();
        }
        int U(int n){return (int)Math.Round(n*Font.Size/14f);}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;int mid=Height/2;float s=Font.Size/14f;
            bool brand=kind==Kind.Brand,handset=kind==Kind.Phone;
            bool small=Width<U(brand?305:408);
            int pad=U(small?14:20),side=U(small?40:50);
            int left=pad+side+U(small?10:16),right=Width-pad;
            if(brand){
                int w=U(small?62:84),h=w*6/7;
                Companion.Draw(g,new Rectangle(0,mid-h/2,w,h),mood,0,false);
                left=w+U(small?6:12);
                Paper.Text(g,title,new Rectangle(left,mid-U(33),Width-left,U(38)),(small?23:27)*s,Paper.Ink,true,false,false);
                Paper.Text(g,detail,new Rectangle(left,mid+U(6),Width-left,U(24)),(small?13:14)*s,detailColor,false,false,false);
                return;
            }
            Paper.Box(g,ClientRectangle,U(16),handset?Paper.Mint:Color.White,handset?Color.FromArgb(193,228,213):Paper.Line);
            if(!handset)Paper.Box(g,new Rectangle(pad,mid-side/2,side,side),U(12),kind==Kind.Chat?Paper.Mint:Color.FromArgb(255,234,228),Color.Transparent);
            int glyph=handset?side:side*3/4;
            Paper.Pixel(g,(int)kind-1,pad+(side-glyph)/2,mid-glyph/2,glyph);
            int space=handset?U(small?94:124):U(small?102:145);
            int tw=right-space-left;
            Paper.Text(g,title,new Rectangle(left,mid-U(26),tw,U(27)),(small?15:17)*s,Paper.Ink,true,false,false);
            int offset=handset?0:U(13);
            if(!handset)using(var brush=new SolidBrush(detailColor)){
                g.SmoothingMode=SmoothingMode.AntiAlias;g.FillEllipse(brush,left,mid+U(11),U(7),U(7));
            }
            Paper.Text(g,detail,new Rectangle(left+offset,mid+U(3),tw-offset,U(23)),(small?12.5f:13.5f)*s,detailColor,false,false,false);
            if(!handset){
                int begin=right-space;
                Paper.Text(g,duration,new Rectangle(begin,mid-U(26),space,U(28)),(small?19:23)*s,caption==""?Paper.Muted:Paper.Ink,true,true,true);
                Paper.Text(g,caption,new Rectangle(begin,mid+U(3),space,U(23)),12.5f*s,Paper.Muted,false,true,false);
            }
        }
    }
}
