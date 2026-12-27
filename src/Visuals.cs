using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media.Imaging;

namespace WindowGuide {
    static class Art {
        public static readonly Color Dark=Color.FromArgb(21,40,48),Teal=Color.FromArgb(0,111,100),
            Pale=Color.FromArgb(227,244,239),Ink=Color.FromArgb(27,51,60),
            Sub=Color.FromArgb(76,100,109),Bg=Color.FromArgb(242,246,247),Orange=Color.FromArgb(231,91,27);
        public static Font F(float px,bool bold=false){
            return new Font("Microsoft YaHei UI",px,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
        }
        public static void Mark(Graphics g,Point p,int r){
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(Pen outer=new Pen(Color.White,6))
            using(Pen stroke=new Pen(Orange,3))
            using(Brush dot=new SolidBrush(Orange)){
                g.DrawEllipse(outer,p.X-r,p.Y-r,2*r,2*r);
                g.DrawEllipse(stroke,p.X-r,p.Y-r,2*r,2*r);
                g.FillEllipse(Brushes.White,p.X-5,p.Y-5,10,10);
                g.FillEllipse(dot,p.X-3,p.Y-3,6,6);
            }
        }
        public static void DrawStep(Graphics g,Step a,Rectangle dest,Size size){
            if(a==null||!a.Pointed)return;
            Func<Point,Point> map=p=>new Point(dest.X+(int)((p.X+.5)*dest.Width/size.Width),dest.Y+(int)((p.Y+.5)*dest.Height/size.Height));
            Point from=map(a.At);
            if(a.Action=="drag"){
                Point to=map(a.End);
                using(Pen line=new Pen(Orange,4)){line.EndCap=LineCap.ArrowAnchor;g.DrawLine(line,from,to);}
                Mark(g,to,12);
            }
            Mark(g,from,16);
        }
    }
    sealed class Preview:Control {
        public Bitmap Frame;public Step Proposal;
        public bool Inside(Point pt,Rectangle imageRect){
            if(Frame==null)return false;
            double k=Math.Min((Width-12.0)/Frame.Width,(Height-12.0)/Frame.Height);
            int w=(int)(Frame.Width*k),h=(int)(Frame.Height*k);
            return imageRect.Contains((int)((pt.X-(Width-w)/2)/k),(int)((pt.Y-(Height-h)/2)/k));
        }
        public Preview(){DoubleBuffered=true;ResizeRedraw=true;BackColor=Art.Dark;}
        protected override void OnPaint(PaintEventArgs e){
            Graphics g=e.Graphics;
            if(Frame==null){
                using(var f=Art.F(16))TextRenderer.DrawText(g,"选择窗口后，点击「获取截图」",f,ClientRectangle,Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
                return;
            }
            double k=Math.Min((Width-12.0)/Frame.Width,(Height-12.0)/Frame.Height);
            int w=(int)(Frame.Width*k),h=(int)(Frame.Height*k);
            Rectangle dest=new Rectangle((Width-w)/2,(Height-h)/2,w,h);
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.DrawImage(Frame,dest);Art.DrawStep(g,Proposal,dest,Frame.Size);
        }
    }
    sealed class Marker:Form {
        readonly Step step;
        public Marker(Target t,Step a){
            step=a;FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
            ShowInTaskbar=false;TopMost=true;BackColor=Color.Magenta;TransparencyKey=BackColor;
            Bounds=t.Box;DoubleBuffered=true;
        }
        protected override bool ShowWithoutActivation { get{return true;} }
        protected override CreateParams CreateParams{
            get {var p=base.CreateParams;p.ExStyle|=0x080800A0;return p;}
        }
        protected override void OnPaint(PaintEventArgs e){
            Art.DrawStep(e.Graphics,step,ClientRectangle,ClientSize);
            int y=step.At.Y<60?Height-46:8;
            using(var f=Art.F(15,true))using(var brush=new SolidBrush(Art.Dark)){
                int w=Math.Min(Width-8,300);
                e.Graphics.FillRectangle(brush,(Width-w)/2,y,w,38);
                TextRenderer.DrawText(e.Graphics,"WindowGuide    /    "+step.Caption+"    ·    Esc 关闭",f,new Rectangle((Width-w)/2,y,w,38),Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
            }
        }
    }
    sealed class Counter:Form {
        public int Count;
        public Button Plus=new Button();
        Label number;
        public Counter(){
            AutoScaleMode=AutoScaleMode.None;Text="练习计数器";StartPosition=FormStartPosition.CenterScreen;
            FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;MinimizeBox=false;
            ClientSize=new Size(740,430);BackColor=Color.FromArgb(247,251,250);
            var label=new Label{Text="WINDOWGUIDE    /    本地练习",ForeColor=Art.Teal,Font=Art.F(17,true),Bounds=new Rectangle(36,28,540,38)};
            Controls.Add(label);
            number=new Label{Text="0",Font=Art.F(106,true),Bounds=new Rectangle(8,68,724,146),TextAlign=ContentAlignment.MiddleCenter,ForeColor=Art.Dark};
            Controls.Add(number);
            Plus.Text="加一    +";Plus.FlatStyle=FlatStyle.Flat;Plus.FlatAppearance.BorderSize=0;
            Plus.Bounds=new Rectangle(241,240,258,78);Plus.BackColor=Art.Teal;Plus.ForeColor=Color.White;Plus.Font=Art.F(29,true);
            Plus.Click+=delegate{number.Text=(++Count).ToString();};Controls.Add(Plus);
            var tip=new Label{Text="每次只增加 1，目标为 3",Font=Art.F(18),ForeColor=Art.Sub,Bounds=new Rectangle(0,337,740,46),TextAlign=ContentAlignment.MiddleCenter};
            Controls.Add(tip);
        }
        public Bitmap Image(){
            var b=new Bitmap(740,430);
            using(var g=Graphics.FromImage(b))g.Clear(BackColor);
            foreach(Control c in Controls)c.DrawToBitmap(b,c.Bounds);
            return b;
        }
        public void Advance(){number.Text=(++Count).ToString();}
        public void ResetCount(){Count=0;number.Text="0";}
    }
    sealed class History:IDisposable {
        public Bitmap Before,After;
        public string Title;
        public override string ToString(){return Title;}
        public void Dispose(){Before.Dispose();if(After!=null)After.Dispose();}
    }
    static class Recorder {
        public static void Save(List<byte[]> frames,string path) {
            var gif=new GifBitmapEncoder();
            foreach(var bytes in frames)using(var ms=new MemoryStream(bytes)){
                var bmp=BitmapFrame.Create(ms,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                var tags=new BitmapMetadata("gif");
                tags.SetQuery("/grctlext/Delay",(ushort)50);
                gif.Frames.Add(BitmapFrame.Create(bmp,null,tags,null));
            }
            // Some WIC encoders discard the delay. Walk GIF blocks, never compressed data.
            byte[] data;
            using(var buffer=new MemoryStream()){gif.Save(buffer);data=buffer.ToArray();}
            int head=13+((data[10]&128)!=0?3*(2<<(data[10]&7)):0);
            int pos=head,n=0;
            while(pos<data.Length && data[pos]!=0x3b){
                if(data[pos]==0x21){
                    if(data[pos+1]==0xf9 && data[pos+2]==4){
                        data[pos+4]=50;data[pos+5]=0;n++;
                    }
                    pos+=2;
                }else if(data[pos]==0x2c){
                    byte flags=data[pos+9];pos+=10;
                    if((flags&128)!=0)pos+=3*(2<<(flags&7));
                    pos++;
                }else throw new InvalidDataException("GIF 数据无效。");
                while(data[pos]!=0)pos+=1+data[pos];
                pos++;
            }
            if(n!=frames.Count)throw new InvalidDataException("未能写入正确的帧间隔。");
            using(var stream=new FileStream(path,FileMode.Create,FileAccess.Write)){
                stream.Write(data,0,head);
                byte[] loop={0x21,0xff,11,78,69,84,83,67,65,80,69,50,46,48,3,1,0,0,0};
                stream.Write(loop,0,loop.Length);
                stream.Write(data,head,data.Length-head);
            }
        }
    }
}
