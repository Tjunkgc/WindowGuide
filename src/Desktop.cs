using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace WindowGuide {
    sealed class Target {
        public IntPtr H;
        public uint Pid;
        public string Name;
        public Rectangle Box;
        public override string ToString(){return Name;}
        public bool Same(Target other){return other!=null&&H==other.H&&Pid==other.Pid&&Name==other.Name&&Box==other.Box;}
    }

    static class Desktop {
        const string U="user32.dll";
        delegate bool Enumeration(IntPtr h, IntPtr data);
        [StructLayout(LayoutKind.Sequential)]struct Rect { public int Left,Top,Right,Bottom; }
        [DllImport(U)]static extern bool EnumWindows(Enumeration callback,IntPtr data);
        [DllImport(U)]static extern bool IsWindowVisible(IntPtr h);
        [DllImport(U)]static extern bool IsIconic(IntPtr h);
        [DllImport(U)]static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
        [DllImport(U,CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr h,StringBuilder s,int n);
        [DllImport(U)]static extern bool GetClientRect(IntPtr h,out Rect r);
        [DllImport(U)]static extern bool ClientToScreen(IntPtr h,ref Point p);
        [DllImport(U)]static extern IntPtr GetWindowDpiAwarenessContext(IntPtr h);
        [DllImport(U)]static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
        [DllImport(U)]static extern bool PrintWindow(IntPtr h,IntPtr dc,uint flags);
        [DllImport(U)]internal static extern bool SetForegroundWindow(IntPtr h);
        [DllImport(U)]internal static extern IntPtr GetForegroundWindow();
        [DllImport(U)]static extern IntPtr GetAncestor(IntPtr h,uint f);
        [DllImport(U)]static extern IntPtr WindowFromPoint(Point p);
        [DllImport(U)]static extern bool SetCursorPos(int x,int y);
        [DllImport(U)]static extern short GetAsyncKeyState(int k);
        [DllImport(U)]static extern uint SendInput(uint n,Input[] events,int size);
        // The build is x64. INPUT is 40 bytes, with its union starting at byte 8.
        [StructLayout(LayoutKind.Explicit,Size=40)]struct Input {
            [FieldOffset(0)]public uint type;
            [FieldOffset(8)]public ushort vk;
            [FieldOffset(10)]public ushort scan;
            [FieldOffset(12)]public uint keyFlags;
            [FieldOffset(16)]public int data;
            [FieldOffset(20)]public uint mouseFlags;
        }
        public static bool Esc {get{return GetAsyncKeyState(27)<0;}}
        public static Target Read(IntPtr h) {
            var sb=new StringBuilder(512);Rect r;Point pt=Point.Empty;uint pid;
            if(!IsWindowVisible(h)||IsIconic(h)||GetWindowThreadProcessId(h,out pid)==0||
               GetWindowText(h,sb,512)==0||!GetClientRect(h,out r)||r.Right<90||r.Bottom<80||!ClientToScreen(h,ref pt))return null;
            return new Target{H=h,Pid=pid,Name=sb.ToString(),Box=new Rectangle(pt,new Size(r.Right,r.Bottom))};
        }
        public static List<Target> Windows(){
            var result=new List<Target>();int own=Process.GetCurrentProcess().Id;
            EnumWindows(delegate(IntPtr h,IntPtr arg){
                var t=Read(h);
                if(t!=null&&t.Pid!=own&&t.Name!="Program Manager") result.Add(t);
                return true;
            },IntPtr.Zero);
            return result;
        }
        public static void Validate(Target t){
            if(!t.Same(Read(t.H)))throw new Exception("目标窗口已变化或最小化，请重新选择并截图。");
            IntPtr old=SetThreadDpiAwarenessContext(GetWindowDpiAwarenessContext(t.H));
            if(old==IntPtr.Zero)throw new Exception("无法确认窗口缩放。");
            try {
                Rect r;
                if(!GetClientRect(t.H,out r)||r.Right!=t.Box.Width||r.Bottom!=t.Box.Height)
                    throw new Exception("此程序的逻辑尺寸与屏幕像素不一致，请改用支持高 DPI 的窗口。");
            }finally{SetThreadDpiAwarenessContext(old);}
        }
        public static Bitmap Capture(Target t) {
            Validate(t);
            if((long)t.Box.Width*t.Box.Height>11000000||Math.Max(t.Box.Height,t.Box.Width)>7200)
                throw new Exception("窗口过大，请缩小后重新截图。");
            var b=new Bitmap(t.Box.Width,t.Box.Height,System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            try {
                using(Graphics g=Graphics.FromImage(b)){
                    IntPtr dc=g.GetHdc();
                    try{if(!PrintWindow(t.H,dc,3))throw new Exception("目标不支持截图。");}
                    finally{g.ReleaseHdc(dc);}
                }
                Validate(t);
                Color first=b.GetPixel(0,0);
                for(int i=0;i<b.Width;i+=13)for(int j=0;j<b.Height;j+=13)if(b.GetPixel(i,j)!=first)return b;
                throw new Exception("截图为空白，请尝试其他窗口。");
            }catch{b.Dispose();throw;}
        }
        public static bool Similar(Bitmap a,Bitmap b){
            if(a.Size!=b.Size)return false;
            int diff=0;
            for(int i=0;i<60;i++)for(int j=0;j<40;j++){
                int x=i*a.Width/60,y=j*a.Height/40;
                if(Different(a.GetPixel(x,y),b.GetPixel(x,y))&&++diff>14)return false;
            }
            return true;
        }
        static bool Different(Color a,Color b){
            return Math.Abs(a.R-b.R)+Math.Abs(a.G-b.G)+Math.Abs(a.B-b.B)>54;
        }
        static void Patch(Bitmap old,Point client,Point screen){
            using(var b=new Bitmap(23,23)){
                using(Graphics g=Graphics.FromImage(b))g.CopyFromScreen(screen.X-11,screen.Y-11,0,0,b.Size);
                int diff=0;
                for(int x=0;x<23;x++)for(int y=0;y<23;y++)
                    if(Different(old.GetPixel(client.X+x-11,client.Y+y-11),b.GetPixel(x,y))&&++diff>20)
                        throw new Exception("落点附近画面发生变化，已取消。");
            }
        }
        static void Send(params Input[] batch){
            uint n=SendInput((uint)batch.Length,batch,Marshal.SizeOf(typeof(Input)));
            if(n!=batch.Length){
                if(n==1&&batch.Length==2)SendInput(1,new[]{batch[1]},40);
                throw new Exception("系统未完整执行输入，请检查窗口。");
            }
        }
        static void Guard(Target t,CancellationToken stop,bool dragging){
            stop.ThrowIfCancellationRequested();
            if(Esc)throw new OperationCanceledException();
            if(GetForegroundWindow()!=t.H||!t.Same(Read(t.H)))throw new Exception("窗口已失焦或移动，已停止。");
            foreach(int k in new[]{1,2,4,16,17,18,91,92})if((k!=1||!dragging)&&GetAsyncKeyState(k)<0)throw new Exception("检测到按键，请松开后重试。");
        }
        static void Hit(Target t,Point p){
            if(!t.Box.Contains(p)||GetAncestor(WindowFromPoint(p),2)!=t.H) throw new Exception("落点被遮挡，已取消。");
        }
        static Point ScreenPoint(Target t,Point p){return new Point(t.Box.X+p.X,t.Box.Y+p.Y);}
        static void CheckFocus(IntPtr focus) {
            if(focus==IntPtr.Zero||Focused()!=focus)throw new Exception("输入焦点已变化，请重新确认。");
        }
        [StructLayout(LayoutKind.Sequential)]struct GuiInfo {
            public int size,flags;
            public IntPtr active,focus,capture,menu,move,caret;
            public Rect r;
        }
        [DllImport(U)]static extern bool GetGUIThreadInfo(uint id,ref GuiInfo info);
        public static IntPtr Focused(){
            var info=new GuiInfo{size=Marshal.SizeOf(typeof(GuiInfo))};
            return GetGUIThreadInfo(0,ref info)?info.focus:IntPtr.Zero;
        }
        public static void Execute(Target t,Step s,Bitmap before,string input,CancellationToken stop){
            Guard(t,stop,false);IntPtr focus=Focused();
            using(Bitmap current=Capture(t))if(!Similar(before,current))throw new Exception("界面已变化，请重新分析。");
            Guard(t,stop,false);
            if(s.Pointed){
                Point p=ScreenPoint(t,s.At),q=ScreenPoint(t,s.End);
                Hit(t,p);Patch(before,s.At,p);
                if(s.Action=="drag"){Hit(t,q);Patch(before,s.End,q);}
                if(!SetCursorPos(p.X,p.Y))throw new Exception("无法移动指针。");
                Thread.Sleep(75);Guard(t,stop,false);Hit(t,p);
                if(Cursor.Position!=p)throw new OperationCanceledException();
                var down=new Input{mouseFlags=2};var up=new Input{mouseFlags=4};
                if(s.Action=="click")Send(down,up);
                else if(s.Action=="scroll")Send(new Input{mouseFlags=0x800,data=s.Wheel*120});
                else if(s.Action=="drag"){
                    Send(down);
                    try{
                        Point prev=p;
                        for(int i=1;i<=24;i++){
                            Thread.Sleep(16);Guard(t,stop,true);
                            if(Cursor.Position!=prev)throw new OperationCanceledException();
                            Point next=new Point(p.X+(q.X-p.X)*i/24,p.Y+(q.Y-p.Y)*i/24);
                            Hit(t,next);
                            if(!SetCursorPos(next.X,next.Y))throw new OperationCanceledException();
                            prev=next;
                        }
                    }finally{Send(up);}
                }
            }else if(s.Action=="key"){
                CheckFocus(focus);ushort v=(ushort)(Keys)Enum.Parse(typeof(Keys),s.Key);
                uint ext=v==9?0u:1u;
                Send(new Input{type=1,vk=v,keyFlags=ext},new Input{type=1,vk=v,keyFlags=ext|2});
            }else if(s.Action=="type"){
                if(String.IsNullOrWhiteSpace(input)||input.Length>120||Array.Exists(input.ToCharArray(),Char.IsControl))
                    throw new Exception("请输入 1 到 120 个普通字符。");
                foreach(char c in input){
                    Guard(t,stop,false);CheckFocus(focus);
                    Send(new Input{type=1,scan=c,keyFlags=4},new Input{type=1,scan=c,keyFlags=6});
                    Thread.Sleep(12);
                }
            }else throw new Exception("没有可执行的动作。");
        }
    }
}
