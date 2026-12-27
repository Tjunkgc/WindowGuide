using System;
using System.Drawing;
using System.Windows.Forms;
using System.Text.RegularExpressions;

namespace WindowGuide {
    internal static class AutoPolicy {
        static readonly Regex StopWords=new Regex(
            @"密码|验证码|密钥|登录|注册|账户|账号|支付|付款|购买|交易|汇款|转账|下单|充值|同意|授权|允许|隐私|安全|权限|删除|清空|卸载|格式化|保存|替换|覆盖|关闭|退出|写入|下载|运行|安装|执行命令|启动设备|急停|电机|发送|提交|发布|上传|分享|终端|命令行|管理员|设备管理|powershell|cmd\.exe|terminal|password|sign.in|log.in|account|access|allow|install|run\b|save|delete|remove|purchase|checkout|pay\b|send|upload|publish|submit|confirm|approve|grant|wipe|transfer|key\b",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        public static bool Allow(Step a,string title,string goal){
            return a!=null && a.LowRisk && (a.Action=="click"||a.Action=="scroll"||a.Action=="key")
                && !StopWords.IsMatch(title+"\n"+goal+"\n"+a.Reason);
        }
    }
    internal sealed class Bar:Form {
        public readonly Label Status;
        public readonly TextBox Command;
        public readonly Button Apply,Pause,Back,Speak;
        public Action Interrupt;
        Point start;bool dragging;
        protected override bool ShowWithoutActivation {get{return true;}}
        Button AddButton(string name,int x,int w,Color bg,Color fg){
            var b=new Button{Text=name,Bounds=new Rectangle(x,46,w,34),FlatStyle=FlatStyle.Flat,BackColor=bg,
                ForeColor=fg,Cursor=Cursors.Hand,Font=Art.F(14,true)};
            b.FlatAppearance.BorderSize=0;Controls.Add(b);return b;
        }
        public Bar(){
            Text="WindowGuide · 浮动控制条";FormBorderStyle=FormBorderStyle.None;AutoScaleMode=AutoScaleMode.None;
            TopMost=true;StartPosition=FormStartPosition.Manual;ShowInTaskbar=false;
            ClientSize=new Size(710,92);BackColor=Art.Dark;
            Status=new Label{ForeColor=Color.White,Font=Art.F(15,true),Bounds=new Rectangle(14,5,680,33),
                TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,Cursor=Cursors.SizeAll,UseMnemonic=false};
            Status.MouseDown+=delegate{start=PointToClient(Cursor.Position);dragging=true;Status.Capture=true;};
            Status.MouseUp+=delegate{dragging=false;Status.Capture=false;};
            Status.MouseMove+=delegate{if(dragging)Location=new Point(Cursor.Position.X-start.X,Cursor.Position.Y-start.Y);};
            Controls.Add(Status);
            Command=new TextBox{Font=Art.F(16),Bounds=new Rectangle(15,49,292,28),MaxLength=1000};
            Command.Enter+=delegate{if(Interrupt!=null)Interrupt();};Controls.Add(Command);
            Speak=AddButton("听写",316,68,Art.Pale,Art.Teal);
            Apply=AddButton("更改指令",393,97,Art.Teal,Color.White);
            Pause=AddButton("停止  Esc",499,99,Color.MistyRose,Color.Maroon);
            Back=AddButton("展开",607,88,Art.Pale,Art.Teal);
            Command.KeyDown+=delegate(object s,KeyEventArgs e){if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;Apply.PerformClick();}};
            Shown+=delegate{Command.SelectAll();};
            KeyPreview=true;
            KeyDown+=delegate(object s,KeyEventArgs e){if(e.KeyCode==Keys.Escape)Pause.PerformClick();};
        }
        public void PositionFor(Rectangle rect){
            var work=Screen.FromRectangle(rect).WorkingArea;
            int top=rect.Top-Height-6;
            if(top<work.Top)top=rect.Bottom+Height<work.Bottom?rect.Bottom+4:work.Top+4;
            Location=new Point(work.Left+(work.Width-Width)/2,top);
        }
    }
}
