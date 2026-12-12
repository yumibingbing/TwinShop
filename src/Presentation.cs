using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace TwinShop
{
    // Painting stays on the controls themselves. Keyboard, accessibility and
    // native WebView2 children still use their normal WinForms behaviour.
    internal static class BoardStyle
    {
        internal static readonly Color Paper=Color.FromArgb(244,246,249);
        internal static readonly Color Line=Color.FromArgb(226,231,237);
        internal static readonly Color Text=Color.FromArgb(28,39,55);
        internal static readonly Color Sub=Color.FromArgb(86,102,121);
        internal static readonly Color Coral=Color.FromArgb(204,64,29);
        internal static readonly Color CoralWash=Color.FromArgb(255,242,234);
        internal static readonly Color Mint=Color.FromArgb(231,247,242);
        internal static readonly Color Green=Color.FromArgb(8,108,92);
        internal static readonly Color Blue=Color.FromArgb(45,85,150);
        internal static readonly Font Normal=new Font("Microsoft YaHei UI",9.5F);
        internal static readonly Font Heavy=new Font(Normal,FontStyle.Bold);
        internal static readonly Font Bold=new Font(Ui.Body,FontStyle.Bold);
        internal static readonly Font Title=new Font(Normal.FontFamily,14,FontStyle.Bold);
        internal static readonly Font LargeTitle=new Font(Normal.FontFamily,15,FontStyle.Bold);
        internal static readonly Font Section=new Font(Normal.FontFamily,11.5F,FontStyle.Bold);
        internal static readonly Font Amount=new Font(Normal.FontFamily,16,FontStyle.Bold);
        // Design sizes used after initial layout must use the same units as the
        // DPI-scaled WinForms layout. Absolute cells are scaled by the parent.
        private static readonly float scale=DisplayScale();
        private static float DisplayScale(){using(var g=Graphics.FromHwnd(IntPtr.Zero))return g.DpiX/96F;}
        internal static int Px(int n){return (int)Math.Round(n*scale);}
        internal static void DrawPhotoStart(object sender,PaintEventArgs e){
            var area=(Control)sender;var g=e.Graphics;
            int width=area.ClientSize.Width,height=area.ClientSize.Height,x=width/2;
            if(width<Px(120)||height<Px(130))return;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            var frame=Rectangle.Inflate(area.ClientRectangle,-Px(13),-Px(13));
            using(var line=new Pen(Color.FromArgb(162,205,194),Px(1)))
            using(var outline=Round(frame,Px(12))){
                line.DashStyle=DashStyle.Dash;g.DrawPath(line,outline);
            }
            var center=new Point(x,height/2-Px(47));
            var saved=g.Save();g.TranslateTransform(center.X,center.Y);g.ScaleTransform(scale,scale);
            using(var bg=new SolidBrush(Mint))
            using(var ink=new Pen(Green,2.2f))
            using(var icon=Round(new Rectangle(-17,-13,34,26),5)){
                ink.LineJoin=LineJoin.Round;g.FillEllipse(bg,-30,-30,60,60);g.DrawPath(ink,icon);
                g.DrawEllipse(ink,5,-8,5,5);
                g.DrawLines(ink,new[]{new Point(-16,7),new Point(-7,-3),new Point(2,6),new Point(8,1),new Point(16,9)});
            }
            g.Restore(saved);
            Action<string,int,Font,Color> lineText=(t,y,f,c)=>TextRenderer.DrawText(g,t,f,
                new Rectangle(0,height/2+Px(y)-f.Height/2,width,f.Height+Px(2)),c,
                TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
            lineText("用商品图找 1688 供应商",5,Title,Text);
            lineText("点击选图或拖入图片，也可以在搜索框按 Ctrl + V 粘贴",36,Normal,Sub);
            lineText("图片先在本机预览，确认后再发送",64,Bold,Green);
        }
        internal static Label Label(string text,Color color,Font font=null){
            var label=Ui.Label(text,color);label.Font=font??Normal;label.UseMnemonic=false;
            return label;
        }
        internal static TableLayoutPanel Row(){
            var row=Ui.Row();
            row.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            return row;
        }
        internal static GraphicsPath Round(Rectangle rect,int radius){
            var shape=new GraphicsPath();
            int d=Math.Min(Math.Min(rect.Width,rect.Height),2*radius);
            if(d<2){shape.AddRectangle(rect);return shape;}
            shape.AddArc(rect.Left,rect.Top,d,d,180,90);shape.AddArc(rect.Right-d,rect.Top,d,d,270,90);
            shape.AddArc(rect.Right-d,rect.Bottom-d,d,d,0,90);shape.AddArc(rect.Left,rect.Bottom-d,d,d,90,90);
            shape.CloseFigure();return shape;
        }
        internal static void Surface(Control c,Color background,Color? stroke=null,int radius=10){
            c.BackColor=background;
            c.SizeChanged+=delegate{c.Invalidate();};
            c.Paint+=delegate(object sender,PaintEventArgs e){
                if(c.Width<3||c.Height<3)return;
                var g=e.Graphics;var old=g.Save();
                g.SmoothingMode=SmoothingMode.AntiAlias;
                using(var path=Round(new Rectangle(0,0,c.Width-1,c.Height-1),Px(radius)))
                using(var outside=new Region(c.ClientRectangle))
                using(var fill=new SolidBrush(c.Parent==null?Paper:c.Parent.BackColor))
                using(var pen=new Pen(stroke??Line)){
                    outside.Exclude(path);g.FillRegion(fill,outside);g.DrawPath(pen,path);
                }
                g.Restore(old);
            };
        }
        internal static void TopLine(Control c){
            c.Paint+=delegate(object s,PaintEventArgs e){
                using(var pen=new Pen(Line))e.Graphics.DrawLine(pen,0,0,c.Width,0);
            };
        }
        internal static Color GradeInk(string grade){
            switch(grade){
                case "A级":case "B级":return Green;
                case "C级":return Color.FromArgb(143,81,7);
                case "D级":return Color.FromArgb(174,39,48);
                default:return Sub;
            }
        }
        internal static Color GradeWash(string grade){
            switch(grade){
                case "A级":case "B级":return Mint;
                case "C级":return Color.FromArgb(255,244,219);
                case "D级":return Color.FromArgb(255,235,237);
                default:return Paper;
            }
        }
        internal static Button Button(string text,int width,EventHandler click){
            var b=new DeskButton{Width=width,Height=32,Text=text,Anchor=AnchorStyles.Left,
                Margin=Padding.Empty,BackColor=Color.White,ForeColor=Text,Font=Ui.Body};
            b.Click+=click;return b;
        }
        internal static Button Primary(string text,int width,EventHandler click,bool warm=false){
            var b=Button(text,width,click);
            b.BackColor=warm?Coral:Green;b.ForeColor=Color.White;b.Font=Heavy;
            return b;
        }
        // Reuse the multi-size icon in this assembly, including in portable
        // builds. ExtractAssociatedIcon alone returns the small window icon.
        private static readonly string AppFile=typeof(BoardStyle).Assembly.Location;
        internal static readonly Icon AppIcon=WindowIcon();
        private static Icon WindowIcon(){
            try{return Icon.ExtractAssociatedIcon(AppFile);}
            catch(ArgumentException){return null;}
            catch(System.ComponentModel.Win32Exception){return null;}
        }
        [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,ExactSpelling=true)]
        private static extern uint PrivateExtractIconsW(string file,int index,int width,int height,
            out IntPtr handle,out uint id,uint count,uint flags);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr handle);
        internal static PictureBox ShoppingMark(){
            var mark=new PictureBox{Name="ShoppingMark",AccessibleName="玉米饼饼买东西",AccessibleRole=AccessibleRole.Graphic,
                Size=new Size(48,48),Margin=Padding.Empty,Anchor=AnchorStyles.Left,SizeMode=PictureBoxSizeMode.Zoom};
            int size=Px(48);
            IntPtr handle;uint id;
            if(PrivateExtractIconsW(AppFile,0,size,size,out handle,out id,1,0)==1&&handle!=IntPtr.Zero){
                try{using(var icon=Icon.FromHandle(handle))mark.Image=icon.ToBitmap();}
                finally{DestroyIcon(handle);}
            }else if(AppIcon!=null)mark.Image=AppIcon.ToBitmap();
            Surface(mark,Color.White,Color.White,15);
            mark.Disposed+=delegate{if(mark.Image!=null)mark.Image.Dispose();};
            return mark;
        }
    }

    internal sealed class DeskButton : Button
    {
        private bool over,pressed;
        internal DeskButton(){
            FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;Cursor=Cursors.Hand;
            UseVisualStyleBackColor=false;UseMnemonic=false;DoubleBuffered=true;
        }
        protected override void OnMouseEnter(EventArgs e){over=true;Invalidate();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e){over=pressed=false;Invalidate();base.OnMouseLeave(e);}
        protected override void OnMouseDown(MouseEventArgs e){pressed=true;Invalidate();base.OnMouseDown(e);}
        protected override void OnMouseUp(MouseEventArgs e){pressed=false;Invalidate();base.OnMouseUp(e);}
        protected override void OnPaint(PaintEventArgs e){
            if(Width<3||Height<3)return;
            var g=e.Graphics;g.Clear(Parent==null?BoardStyle.Paper:Parent.BackColor);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            var rect=new Rectangle(0,0,Width-1,Height-1);
            bool outline=BackColor.ToArgb()==Color.White.ToArgb();
            using(var shape=BoardStyle.Round(rect,BoardStyle.Px(7)))
            using(var fill=new SolidBrush(Enabled?BackColor:BoardStyle.Paper))
            using(var border=new Pen(!Enabled?BoardStyle.Line:over?ForeColor:outline?Color.FromArgb(209,219,228):BackColor)){
                g.FillPath(fill,shape);
                if(Enabled&&(over||pressed))using(var hover=new SolidBrush(Color.FromArgb(pressed?38:17,ForeColor)))g.FillPath(hover,shape);
                g.DrawPath(border,shape);
            }
            TextRenderer.DrawText(g,Text,Font,rect,Enabled?ForeColor:BoardStyle.Sub,TextFormatFlags.HorizontalCenter|
                TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis);
            if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(rect,-4,-4),ForeColor,BackColor);
        }
    }

    internal sealed class PricePairLabel : Label
    {
        internal PricePairLabel(){
            Dock=DockStyle.Fill;Margin=Padding.Empty;Font=BoardStyle.Amount;
            TextAlign=ContentAlignment.MiddleLeft;UseMnemonic=false;DoubleBuffered=true;
        }
        protected override void OnPaint(PaintEventArgs e){
            if(Width<=0||Height<=0)return;
            string[] parts=Text.Split(new[]{" / "},StringSplitOptions.None);
            if(parts.Length!=2){base.OnPaint(e);return;}
            var flags=TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter;
            var size=new Size(Int32.MaxValue,Int32.MaxValue);
            var font=Font;
            foreach(var choice in new[]{Font,BoardStyle.Title,BoardStyle.Section,BoardStyle.Heavy,BoardStyle.Bold}){
                font=choice;
                if(TextRenderer.MeasureText(e.Graphics,Text,choice,size,flags).Width<=Width)break;
            }
            int x=0;
            foreach(string p in new[]{parts[0]," / ",parts[1]}){
                int width=TextRenderer.MeasureText(e.Graphics,p,font,size,flags).Width;
                var color=p==" / "?Color.FromArgb(161,171,182):p=="—"?BoardStyle.Sub:ForeColor;
                TextRenderer.DrawText(e.Graphics,p,font,new Rectangle(x,0,width+1,Height),color,flags);
                x+=width;
            }
        }
    }
}
