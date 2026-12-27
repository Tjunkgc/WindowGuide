using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.IO;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using System.Diagnostics;
using System.Linq;

namespace WindowGuide {
    sealed class MainWindow:Form {
        readonly Preview view=new Preview();
        readonly Counter demo=new Counter();
        Bar bar;
        bool AutoMode { get { return !Local&&mode.SelectedIndex==2; } }
        void OpenBar(bool collapse){
            if(bar==null||bar.IsDisposed){
                bar=new Bar();
                bar.Interrupt=delegate{if(busy&&pending!=null&&bar.Visible&&bar.ContainsFocus)pending.Cancel();};
                bar.Pause.Click+=delegate{Cancel();};
                bar.Speak.Click+=delegate{
                    if(busy){Cancel();bar.Status.Text="操作已中断，请再点一次听写。";return;}
                    try{Dictate();}catch(Exception e){Tell("听写不可用",e.Message);}
                };
                bar.Apply.Click+=delegate{
                    if(busy||dictating){Cancel();bar.Status.Text="已中断。核对指令后再次点击更改指令。";return;}
                    if(Local||String.IsNullOrWhiteSpace(bar.Command.Text))return;
                    task.Text=bar.Command.Text.Trim();
                    try{CaptureNow();Tell("指令已更新","请核对新截图，再点击发送截图并分析。");}
                    catch(Exception e){Tell("请重新选择窗口",e.Message);}
                    Expand();
                };
                bar.Back.Click+=delegate{if(busy||dictating)Cancel();Expand();};
                bar.FormClosing+=delegate{if(!closing&&!IsDisposed){Cancel();if(!Visible)Show();}};
            }
            bar.ActiveControl=bar.Back;
            bar.Command.Text=Local?"本地演练":task.Text;
            bar.Command.ReadOnly=Local;bar.Apply.Enabled=bar.Speak.Enabled=!Local;
            bar.Status.Text="WindowGuide   /   "+state.Text+"    "+reason.Text;
            bar.PositionFor(target==null?Bounds:target.Box);
            if(!bar.Visible)bar.Show();
            if(collapse)Hide();
        }
        void Expand(){
            if(bar!=null&&!bar.IsDisposed)bar.Hide();
            Show();WindowState=FormWindowState.Normal;Activate();
        }
        readonly ComboBox targets=new ComboBox(),mode=new ComboBox();
        readonly TextBox task=new TextBox(),secret=new TextBox(),input=new TextBox();
        readonly ListBox log=new ListBox();
        readonly List<byte[]> frames=new List<byte[]>();
        readonly List<Control> mutable=new List<Control>();
        readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=65};
        Button refreshButton,capture,ask,run,mark,record,voice,pin,replay,clear;
        Label state,reason,privacy,count,progress;
        CheckBox follow;
        Target target,recordTarget;
        Marker overlay;
        CancellationTokenSource pending;
        Voice listener;
        long voiceUntil;
        string trace="";
        int steps;
        bool busy,recording,silent,closing,dictating;
        long issued,overlayUntil,nextFrame;
        float zoom=1;
        static long Now {get{return Stopwatch.GetTimestamp()*1000/Stopwatch.Frequency;}}
        bool Local {get{return targets.SelectedIndex==0;}}
        bool Executable {get{return view.Proposal!=null && view.Proposal.Action!="stop"&&view.Proposal.Action!="done";}}
        T Place<T>(T c,int x,int y,int w,int h,bool lockable=false) where T:Control{
            c.SetBounds(x,y,w,h);c.TabStop=!(c is Label);Controls.Add(c);
            if(lockable)mutable.Add(c);return c;
        }
        Label L(string text,int x,int y,int w,int h,int size=14,bool bold=false,Color? fg=null,Color? bg=null){
            return Place(new Label{Text=text,ForeColor=fg??Art.Ink,BackColor=bg??Color.White,
                Font=Art.F(size,bold),TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,UseMnemonic=false},x,y,w,h);
        }
        Button B(string text,int x,int y,int w,int h,Action fn,bool main=false,bool lockable=true){
            var b=Place(new Button{Text=text,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,Font=Art.F(14,true),
                ForeColor=main?Color.White:Art.Teal,BackColor=main?Art.Teal:Art.Pale,UseVisualStyleBackColor=false},x,y,w,h,lockable);
            b.FlatAppearance.BorderSize=0;b.Click+=delegate{try{fn();}catch(Exception ex){Tell("未完成",ex.Message);}};return b;
        }
        void PanelAt(int x,int y,int w,int h,Color color){
            var p=Place(new Panel{BackColor=color},x,y,w,h);p.SendToBack();
        }
        void Combo(ComboBox c,int x,int y,int w){
            var box=B("选择",x,y,w,30,delegate{});
            box.TextAlign=ContentAlignment.MiddleLeft;
            box.UseMnemonic=false;box.AutoEllipsis=true;
            mutable.Add(c);
            c.SelectedIndexChanged+=delegate{box.Text=c.SelectedItem==null?"选择":"▾   "+c.SelectedItem.ToString();};
            c.EnabledChanged+=delegate{box.Enabled=c.Enabled;};
            box.Click+=delegate{
                if(!c.Enabled)return;
                var menu=new ContextMenuStrip{Font=Art.F(14*zoom),ShowCheckMargin=true,ShowImageMargin=false};
                for(int i=0;i<c.Items.Count;i++){
                    int index=i;
                    string name=c.Items[i].ToString().Replace("&","&&");
                    var option=new ToolStripMenuItem(name.Length>62?name.Substring(0,61)+"…":name);
                    option.Checked=index==c.SelectedIndex;
                    option.Click+=delegate{if(c.Enabled)c.SelectedIndex=index;};
                    menu.Items.Add(option);
                }
                menu.Closed+=delegate{if(IsHandleCreated)BeginInvoke((Action)delegate{menu.Dispose();});};
                menu.Show(box,0,box.Height);
            };
        }
        void Edit(TextBox c,int x,int y,int w,int h,bool multi=false){
            c.Multiline=multi;c.Font=Art.F(15);c.BorderStyle=BorderStyle.FixedSingle;c.BackColor=Color.FromArgb(250,252,252);
            Place(c,x,y,w,h,true);
        }
        public MainWindow(){
            Text="WindowGuide  ·  Windows 操作助手";Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;
            AutoScaleMode=AutoScaleMode.None;Font=Art.F(14);ClientSize=new Size(1104,704);BackColor=Art.Bg;
            KeyPreview=true;DoubleBuffered=true;
            PanelAt(0,0,1104,66,Art.Dark);PanelAt(20,84,662,459,Color.White);
            PanelAt(20,558,662,128,Color.White);PanelAt(698,84,386,602,Color.White);
            L("WindowGuide",25,9,220,46,24,true,Color.White,Art.Dark);
            L("1.0   /   桌面操作助手",252,14,250,38,14,false,Color.FromArgb(168,205,203),Art.Dark);
            progress=L("本地模式",466,13,231,40,14,true,Color.White,Art.Dark);
            B("悬浮条",704,14,95,38,delegate{OpenBar(true);});
            pin=B("窗口置顶",808,14,108,38,delegate{TopMost=!TopMost;pin.Text=TopMost?"取消置顶":"窗口置顶";},false,false);
            var stop=B("停止   Esc",930,14,151,38,Cancel,false,false);stop.BackColor=Color.FromArgb(255,232,219);stop.ForeColor=Color.FromArgb(155,59,18);
            L("窗口预览",38,94,116,32,17,true);
            state=L("",155,95,320,30,13,true,Art.Teal);
            record=B("录制 GIF",486,93,105,31,ToggleRecord,false,false);
            B("放大",599,93,65,31,delegate{OpenImage(view.Frame,view.Proposal);});
            Place(view,38,134,626,305);view.Cursor=Cursors.Hand;
            view.MouseClick+=delegate(object sender,MouseEventArgs e){
                if(busy||dictating)return;
                if(Local&&view.Inside(e.Location,demo.Plus.Bounds)){
                    if(demo.Count>=3)return;
                    demo.Advance();var after=demo.Image();
                    AddStep(view.Frame,after,"手动练习    /    加一    →    "+demo.Count);
                    SetFrame(after);Present(PracticePlan());Sync();
                }else OpenImage(view.Frame,view.Proposal);
            };
            reason=L("",38,448,626,83,15);reason.TextAlign=ContentAlignment.TopLeft;
            L("操作复盘",38,567,115,30,17,true);
            count=L("",157,567,245,30,13,false,Art.Sub);
            replay=B("查看前后",473,566,106,31,Review);
            clear=B("清空",590,566,74,31,ClearLog);
            log.BorderStyle=BorderStyle.None;log.Font=Art.F(14);log.ItemHeight=22;log.IntegralHeight=false;log.ForeColor=Art.Sub;
            Place(log,38,607,626,66,true);log.DoubleClick+=delegate{if(!busy)Review();};
            L("01    目标窗口",718,97,152,30,16,true);
            B("开练习窗",881,96,93,30,delegate{
                Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--counter"){UseShellExecute=false});
                Tell("已打开练习窗口","点击刷新，选择「练习计数器」，即可用真实截图测试。");
            });
            refreshButton=B("刷新",983,96,81,30,RefreshList);
            Combo(targets,718,136,346);
            capture=B("获取截图",718,174,166,37,CaptureNow);
            mark=B("在屏幕上标注",894,174,170,37,ShowMarker);
            L("02    任务",718,226,210,28,16,true);
            voice=B("语音输入",956,224,108,30,Dictate,false,false);
            Edit(task,718,264,346,60,true);task.MaxLength=1000;task.ScrollBars=ScrollBars.Vertical;
            L("操作权限",718,334,85,30,14,true);Combo(mode,807,334,257);
            mode.Items.AddRange(new object[]{"只指路，由我操作","逐步确认后执行","连续操作 · 最多 5 步"});mode.SelectedIndex=0;
            L("输入内容",718,373,87,28,14,true);Edit(input,807,374,257,27);input.MaxLength=120;
            L("仅在建议输入时使用，不填密码或密钥",719,402,345,23,12,false,Art.Sub);
            L("API Key",718,432,81,28,14,true);Edit(secret,807,433,196,27);secret.UseSystemPasswordChar=true;secret.MaxLength=512;
            B("清除",1011,431,53,29,delegate{secret.Clear();});
            follow=Place(new CheckBox{Text="执行后再分析截图，最多 5 步",BackColor=Color.White,Font=Art.F(14),ForeColor=Art.Ink},718,465,346,31,true);
            privacy=L("",718,499,346,70,13,false,Art.Sub);privacy.TextAlign=ContentAlignment.TopLeft;
            ask=B("分析下一步",718,576,346,41,Analyze,true);
            run=B("确认执行这一步",718,627,346,41,Execute);
            targets.SelectedIndexChanged+=delegate{ChangeTarget();};
            mode.SelectedIndexChanged+=delegate{follow.Checked=mode.SelectedIndex==2;ResetPlan();Sync();};
            task.TextChanged+=delegate{if(!silent){ResetPlan();trace="";steps=0;Sync();}};
            input.TextChanged+=delegate{if(!silent&&view.Proposal!=null&&view.Proposal.Action=="type")Sync();};
            follow.CheckedChanged+=delegate{Sync();};
            KeyDown+=delegate(object sender,KeyEventArgs e){if(e.KeyCode==Keys.Escape){e.SuppressKeyPress=true;Cancel();}};
            FormClosing+=delegate(object sender,FormClosingEventArgs e){
                if(busy){Cancel();e.Cancel=true;closing=true;return;}
                closing=true;timer.Stop();CloseMarker();if(bar!=null)bar.Dispose();if(listener!=null){listener.Dispose();listener=null;}
                ClearLog();if(view.Frame!=null)view.Frame.Dispose();demo.Dispose();secret.Clear();
            };
            Rectangle area=Screen.FromPoint(Cursor.Position).WorkingArea;
            using(Graphics g=CreateGraphics())zoom=Math.Min(g.DpiX/96f,Math.Min((area.Width-35)/1104f,(area.Height-75)/704f));
            zoom=Math.Max(.65f,zoom);
            if(Math.Abs(zoom-1)>.01){
                foreach(Control c in Controls){
                    Rectangle r=c.Bounds;
                    c.Font=Art.F(c.Font.Size*zoom,c.Font.Bold);
                    c.SetBounds((int)(r.X*zoom),(int)(r.Y*zoom),(int)(r.Width*zoom),(int)(r.Height*zoom));
                }

                ClientSize=new Size((int)(1104*zoom),(int)(704*zoom));
            }
            timer.Tick+=Tick;timer.Start();RefreshList();
        }
        void RefreshList(){
            targets.Items.Clear();targets.Items.Add("本地练习   /   按钮计数");
            foreach(var t in Desktop.Windows())targets.Items.Add(t);
            targets.SelectedIndex=0;
        }
        void ChangeTarget(){
            if(targets.SelectedIndex<0)return;
            CloseMarker();silent=true;mode.SelectedIndex=0;input.Clear();follow.Checked=false;
            task.Text=Local?"把计数器从 0 增加到 3。":"";silent=false;steps=0;trace="";target=null;
            demo.ResetCount();SetFrame(Local?demo.Image():null);
            Tell(Local?"离线练习":"等待截图",Local?"先点「显示下一步」。橙圈会标出加一按钮。选择「逐步确认后执行」即可体验操作复盘。":"只截取选中窗口的客户区。先在本地检查截图，再决定是否发送。");
            Sync();
        }
        void SetFrame(Bitmap b){
            ResetPlan();var old=view.Frame;view.Frame=b;if(old!=null)old.Dispose();view.Invalidate();
        }
        void ResetPlan(){view.Proposal=null;issued=0;view.Invalidate();CloseMarker();}
        void Tell(string title,string detail){state.Text=title;reason.Text=detail;
            if(bar!=null&&!bar.IsDisposed)bar.Status.Text="WindowGuide    /    "+title+"    "+detail.Replace("\n"," ");}
        void Sync(){
            bool locked=busy||dictating;
            foreach(var c in mutable)c.Enabled=!locked;
            targets.Enabled=!locked&&!recording;refreshButton.Enabled=!locked&&!recording;
            task.ReadOnly=Local;secret.Enabled=!locked&&!Local;input.Enabled=!locked&&!Local&&mode.SelectedIndex==1;
            follow.Enabled=!locked&&mode.SelectedIndex==1;
            follow.Text=Local?"连续完成本地练习，共 3 次加一":"执行后再分析截图，最多 5 步";
            capture.Text=Local?"重置计数器":"获取截图";
            mark.Enabled=!locked&&!Local&&view.Proposal!=null&&view.Proposal.Pointed;
            ask.Text=Local?"显示下一步":"发送截图并分析";ask.Enabled=!locked&&view.Frame!=null;
            run.Enabled=!locked&&Executable&&mode.SelectedIndex>=1;
            run.Text=AutoMode?"核对并启动连续操作":mode.SelectedIndex==0?"只指路模式，不会代替你操作":Local&&follow.Checked?"开始本地连续练习":"确认执行这一步";
            record.Enabled=recording||(!locked&&view.Frame!=null);
            voice.Enabled=!busy&&!Local;voice.Text=dictating?"结束听写":"语音输入";
            clear.Enabled=replay.Enabled=log.Enabled=!locked&&log.Items.Count>0;
            count.Text=log.Items.Count+" / 12 步    ·    双击记录查看";
            if(!recording)progress.Text=dictating?"正在听写…":busy?"正在处理   /   Esc 可停止":Local?"本地练习    ·    无需密钥":"DeepSeek   /   Flash";
            privacy.Text=Local?"本地预设任务，不联网、不控制鼠标。切换目标窗口即可使用 DeepSeek。":"截图和任务将发送给 DeepSeek，按 API 用量计费。"+(follow.Checked?"确认执行后会自动发送新截图。":"请先检查隐私。")+"勿操作账户、支付或设备。";
        }
        void CaptureNow(){
            if(Local){ChangeTarget();return;}
            SetFrame(null);target=null;Sync();
            Target selected=(Target)targets.SelectedItem;
            var t=Desktop.Read(selected.H);
            if(t==null||t.Pid!=selected.Pid||t.Name!=selected.Name)throw new Exception("窗口已更改，请刷新并重新选择。");
            var screen=Desktop.Capture(t);target=t;SetFrame(screen);
            Tell("仅本地   /   "+screen.Width+" × "+screen.Height,"检查截图是否完整，输入任务，例如「指出添加元件的按钮」。密钥只在本次运行中使用。");Sync();
        }
        void AddStep(Bitmap before,Bitmap after,string name){
            var item=new History{Before=Model.Fit(before,1280),After=after==null?null:Model.Fit(after,1280),
                Title=DateTime.Now.ToString("HH:mm:ss")+"    "+name};
            log.Items.Insert(0,item);log.SelectedIndex=0;
            if(log.Items.Count>12){((History)log.Items[12]).Dispose();log.Items.RemoveAt(12);}
        }
        void ClearLog(){foreach(History h in log.Items)h.Dispose();log.Items.Clear();Sync();}
        void OpenImage(Bitmap img,Step a){
            if(img==null)return;
            using(var f=new Form{Text="窗口预览    ·    Esc 返回",StartPosition=FormStartPosition.CenterParent,Size=new Size(1080,720),KeyPreview=true}){
                f.Controls.Add(new Preview{Dock=DockStyle.Fill,Frame=img,Proposal=a});
                f.KeyDown+=delegate(object s,KeyEventArgs e){if(e.KeyCode==Keys.Escape)f.Close();};f.ShowDialog(this);
            }
        }
        void Review(){
            var h=log.SelectedItem as History;if(h==null)return;
            using(var f=new Form{Text=h.Title,StartPosition=FormStartPosition.CenterParent,Size=new Size(1150,590)}){
                var grid=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=2};
                grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
                grid.RowStyles.Add(new RowStyle(SizeType.Absolute,46));grid.RowStyles.Add(new RowStyle(SizeType.Percent,100));f.Controls.Add(grid);
                for(int i=0;i<2;i++){
                    var image=i==0?h.Before:h.After;
                    grid.Controls.Add(new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,Text=i==0?"操作前":image==null?"未能取得操作后画面":"操作后",Font=Art.F(17,true)},i,0);
                    var preview=new Preview{Dock=DockStyle.Fill,Frame=image};preview.Click+=delegate{OpenImage(image,null);};grid.Controls.Add(preview,i,1);
                }
                f.ShowDialog(this);
            }
        }
        void CloseMarker(){if(overlay!=null){overlay.Close();overlay.Dispose();overlay=null;}}
        void ShowMarker(){
            if(target==null||!Executable||!view.Proposal.Pointed)return;
            Desktop.Validate(target);CloseMarker();TopMost=false;pin.Text="窗口置顶";
            if(!Desktop.SetForegroundWindow(target.H))throw new Exception("切换目标窗口失败，请手动查看预览。");
            overlay=new Marker(target,view.Proposal);overlay.Show();overlayUntil=Now+7500;
            Tell("已标注   /   Esc 关闭",view.Proposal.Reason+"   操作后请重新截图。");
        }
        void Tick(object sender,EventArgs args){
            if(dictating&&Now>=voiceUntil){try{Dictate();}catch(Exception err){Tell("听写已停止",err.Message);}return;}
            if(Desktop.Esc&&(busy||dictating||overlay!=null||recording)){Cancel();return;}
            if(overlay!=null&&(Now>=overlayUntil||target==null||!target.Same(Desktop.Read(target.H))||Desktop.GetForegroundWindow()!=target.H))CloseMarker();
            if(!busy&&Executable&&Now-issued>90000){ResetPlan();Tell("建议已过期","请重新获取画面并分析。");Sync();}
            if(recording&&Now>=nextFrame){
                if(frames.Count>=60||frames.Sum(a=>a.Length)>40000000){if(!busy)ToggleRecord();return;}
                nextFrame=Now+500;
                try{
                    using(var raw=recordTarget==null?demo.Image():Desktop.Capture(recordTarget))
                    using(var scaled=Model.Fit(raw,800))frames.Add(Model.Encode(scaled,ImageFormat.Png));
                    progress.Text="●  录制中     "+frames.Count+" / 60 帧";
                    if(frames.Count>=60||frames.Sum(a=>a.Length)>40000000){if(!busy)FinishRecord();else nextFrame=Now+200;}
                }catch(Exception ex){recording=false;record.Text="录制 GIF";frames.Clear();Tell("录制已停止",ex.Message);Sync();}
            }
        }
        void ToggleRecord(){
            if(recording){try{FinishRecord();}catch(Exception e){Tell("录制未能保存",e.Message);}return;}
            if(!Local&&MessageBox.Show(this,"每半秒记录一次选中窗口的画面，最多 60 帧。请不要展示私密信息。停止后可保存到本地。","开始录制？",MessageBoxButtons.OKCancel,MessageBoxIcon.Information)!=DialogResult.OK)return;
            recordTarget=Local?null:target;
            if(!Local){if(recordTarget==null)throw new Exception("请先截图。");Desktop.Validate(recordTarget);}
            frames.Clear();recording=true;nextFrame=0;record.Text="停止录制";Sync();
        }
        void FinishRecord(){
            recording=false;record.Text="录制 GIF";Sync();
            try{
                if(frames.Count==0)return;
                using(var dlg=new SaveFileDialog{Filter="GIF 动画|*.gif",FileName="WindowGuide-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".gif"}){
                    if(dlg.ShowDialog(this)==DialogResult.OK){
                        Recorder.Save(frames,dlg.FileName);Tell("已保存 GIF","已将 "+frames.Count+" 帧画面保存在本机。");
                    }
                }
            }finally{frames.Clear();}
        }
        void Dictate(){
            if(busy||Local)return;
            var owner=bar!=null&&bar.Visible?(Form)bar:this;
            string token=secret.Text.Trim();
            if(!dictating){
                if(token.Length<8||token.Any(c=>c<33||c>126))throw new Exception("请先在主界面填写有效的 DeepSeek API Key。");
                if(MessageBox.Show(owner,"将使用默认麦克风录制最多 30 秒，录音仅暂存在内存。再次点击听写结束，按 Esc 可丢弃。上传前会再次询问。","开始录音？",MessageBoxButtons.OKCancel,MessageBoxIcon.Question)!=DialogResult.OK)return;
                listener=new Voice();dictating=true;voiceUntil=Now+30000;
                if(bar!=null&&!bar.IsDisposed)bar.Speak.Text="结束";
                Tell("正在录音","再次点击结束，或按住 Esc 丢弃录音。");Sync();return;
            }
            byte[] wav;
            try{wav=listener.Stop();}
            finally{
                listener.Dispose();listener=null;dictating=false;
                if(bar!=null&&!bar.IsDisposed)bar.Speak.Text="听写";
                Sync();
            }
            if(MessageBox.Show(owner,"将这段约 "+Math.Ceiling((wav.Length-44)/32000.0)+" 秒的录音发送给 DeepSeek 转成文字？按语音用量计费，取消将丢弃录音。","上传语音？",MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK){
                Tell("已取消","录音未上传。");return;
            }
            Work(async cancel=>{
                Tell("识别中","正在转写语音。");
                string text=await Task.Run(()=>Voice.Recognize(token,wav,cancel),cancel);
                cancel.ThrowIfCancellationRequested();
                task.Text=text.Length>1000?text.Substring(0,1000):text;
                if(bar!=null&&!bar.IsDisposed)bar.Command.Text=task.Text;
                Tell("请核对任务","已转成文字，请核对后再发送。");
            });
        }
        void Cancel(){
            CloseMarker();
            if(pending!=null)pending.Cancel();
            if(dictating){dictating=false;listener.Dispose();listener=null;if(bar!=null&&!bar.IsDisposed)bar.Speak.Text="听写";}
            if(recording){recording=false;record.Text="录制 GIF";frames.Clear();}
            ResetPlan();Tell("已停止","请确认目标状态。已发出的输入无法撤回，未保存的录制已丢弃。");Sync();
        }
        Step PracticePlan(){
            return demo.Count>=3?new Step{Action="done",Reason="计数已达到 3。下方可双击任意一步对比前后画面。"}:
                new Step{Action="click",At=new Point(370,279),Reason="点击绿色的「加一」按钮，计数将从 "+demo.Count+" 增加到 "+(demo.Count+1)+"。"};
        }
        void Present(Step a){
            view.Proposal=a;view.Invalidate();issued=Now;
            Tell(a.Caption+"    /    "+(Executable?(mode.SelectedIndex==0?"请自行操作":"待确认"):"已停止"),a.Reason+
                (Executable&&mode.SelectedIndex==0&&Local?"\n可以直接点击预览中的绿色按钮，也可切换权限来试用自动操作。":""));
        }
        async Task Plan(CancellationToken cancel){
            ResetPlan();
            if(Local){Present(PracticePlan());return;}
            if(String.IsNullOrWhiteSpace(task.Text))throw new Exception("请先填写任务。");
            string key=secret.Text.Trim(),goal=task.Text.Trim(),history=trace;
            Tell("正在分析","正在发送当前预览和任务。按 Esc 可中止等待。");
            using(var snapshot=new Bitmap(view.Frame)){
                var a=await Task.Run(()=>Model.Ask(key,goal,history,snapshot,cancel),cancel);
                cancel.ThrowIfCancellationRequested();Present(a);
            }
        }
        async void Work(Func<CancellationToken,Task> job){
            if(busy||dictating)return;
            busy=true;pending=new CancellationTokenSource();Sync();
            try{await job(pending.Token);}
            catch(OperationCanceledException){ResetPlan();Tell("已停止","请核对当前画面。已经发出的操作不会自动撤销。");}
            catch(Exception e){ResetPlan();Tell("已暂停",e.Message);}
            finally{pending.Dispose();pending=null;busy=false;Sync();
                if(closing)Close();
                else if(bar!=null&&!bar.IsDisposed&&bar.Visible&&Visible&&!bar.ContainsFocus)Expand();
            }
        }
        void Analyze(){if(view.Frame!=null)Work(Plan);}
        void Execute(){
            if(!Executable||mode.SelectedIndex<1||busy)return;
            var a=view.Proposal;
            string localText=input.Text;
            if(!Local){
                if(AutoMode&&!AutoPolicy.Allow(a,target.Name,task.Text))
                    throw new Exception("当前建议需要单步确认。请选择「逐步确认后执行」，重新分析。");
                if(a.Action=="type"&&String.IsNullOrWhiteSpace(localText))throw new Exception("请先在输入内容栏填写要输入的文字。");
                string detail=a.Caption+(a.Action=="type"?"「"+localText+"」":"");
                if(a.Pointed)detail+="  ("+a.At.X+", "+a.At.Y+")";
                if(a.Action=="drag")detail+=" 到 ("+a.End.X+", "+a.End.Y+")";
                if(a.Action=="scroll")detail+="  "+Math.Abs(a.Wheel)+" 格";
                if(MessageBox.Show(this,"窗口："+target.Name+"\n动作："+detail+"\n\n确认后将切回目标窗口。3 秒内按住 Esc 可取消。"+
                     (AutoMode?"\n本轮限同一窗口，最多 5 个动作。后续低风险点击、滚动或导航键将自动执行，并发送新截图给 DeepSeek 计费。按 Esc 停止。":follow.Checked&&steps<4?"\n执行后会把新截图发送给 DeepSeek，再次计费。":"")+
                     "\n请勿在敏感界面执行。",AutoMode?"允许这一轮连续操作？":"仅执行一次？",MessageBoxButtons.OKCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
            }
            if(issued==0||Now-issued>90000||view.Proposal!=a)throw new Exception("操作已过期，请重新分析。");
            ResetPlan();
            Work(async cancel=>{
                if(Local){
                    do {
                        Present(PracticePlan());await Task.Delay(740,cancel);cancel.ThrowIfCancellationRequested();
                        if(demo.Count>=3)break;
                        demo.Advance();var after=demo.Image();AddStep(view.Frame,after,"本地练习    /    加一    →    "+demo.Count);
                        SetFrame(after);Sync();
                    }while(follow.Checked&&demo.Count<3);
                    Present(PracticePlan());return;
                }
                TopMost=false;pin.Text="窗口置顶";
                var original=target;Desktop.Validate(original);
                bool auto=AutoMode;
                if(auto){steps=0;OpenBar(false);}
                if(!Desktop.SetForegroundWindow(original.H))throw new Exception("无法切换前台窗口。");
                for(int pass=0;pass<5;pass++){
                if(pass>0){
                    if(!AutoPolicy.Allow(a,original.Name,task.Text)){
                        Tell("连续操作已暂停",a.Reason+"   如需继续请改成逐步确认。");break;
                    }
                    Desktop.Validate(original);
                }
                if(auto&&a.Pointed){
                    overlay=new Marker(original,a);overlay.Show();overlayUntil=Now+(pass==0?2300:1350);
                }
                for(int i=pass==0?3:2;i>0;i--){
                    Tell("第 "+(pass+1)+" 步   /   "+i+" 秒",a.Caption+" · "+a.Reason+"   Esc 可停止。");
                    await Task.Delay(1000,cancel);
                    if(Desktop.GetForegroundWindow()!=original.H)throw new Exception("目标已失焦，未执行。");
                }
                if(overlay!=null){CloseMarker();await Task.Delay(120,cancel);}
                using(var before=new Bitmap(view.Frame)){
                    await Task.Run(()=>Desktop.Execute(original,a,before,localText,cancel),cancel);
                    steps++;
                    trace+=steps+"."+a.Caption+"；";
                    if(trace.Length>360)trace=trace.Substring(trace.Length-360);
                    await Task.Delay(580);
                    Bitmap next=null;
                    if(!cancel.IsCancellationRequested && original.Same(Desktop.Read(original.H))){
                        try{next=Desktop.Capture(original);}catch{ }
                    }
                    AddStep(before,next,a.Caption+"    /    "+a.Reason);
                    bool changed=next!=null&&!Desktop.Similar(before,next);
                    SetFrame(next);cancel.ThrowIfCancellationRequested();
                    if(next==null){Tell("操作已发出","窗口已变化，无法继续获取原画面，请重新选择。");return;}
                    Tell("已执行 "+steps+" 步",changed?"请检查画面并决定是否继续分析。":"未检测到明显变化，已暂停后续分析，请检查结果。");
                    if(follow.Checked && changed && Desktop.GetForegroundWindow()==original.H && (steps<5||auto)){
                        bool allowed=original.Same(Desktop.Read(original.H));
                        if(!allowed)break;
                        await Plan(cancel);
                        if(auto && steps<5 && Executable){
                            if(Desktop.GetForegroundWindow()!=original.H)throw new Exception("窗口已失焦，已暂停。");
                            a=view.Proposal;ResetPlan();continue;
                        }
                    }
                    if(steps>=5&&Executable){ResetPlan();Tell("达到连续操作上限","请核对结果后重新分析。");}
                    break;
                }
                }
                if(!closing){if(auto)Expand();else Activate();
                }
            });
        }
        internal async Task VerifyUi(){
            if(!Local||view.Frame==null||run.Enabled)throw new Exception("Initial mode");
            using(var counter=new Counter()){
                counter.Show();counter.Update();await Task.Delay(230);
                var t=Desktop.Read(counter.Handle);
                if(t==null)throw new Exception("Counter not visible");
                using(var first=Desktop.Capture(t)){
                    var pixel=first.GetPixel(275,259);
                    if(pixel.G-pixel.R<40)throw new Exception("Button position");
                    counter.Plus.PerformClick();counter.Refresh();
                    using(var second=Desktop.Capture(t)){
                        if(counter.Count!=1||Desktop.Similar(first,second))throw new Exception("Capture counter");
                    }
                }
                counter.Close();
            }
            mode.SelectedIndex=1;follow.Checked=true;Analyze();
            if(!run.Enabled)throw new Exception("No action");
            Execute();
            while(busy)await Task.Delay(100);
            if(demo.Count!=3||log.Items.Count!=3||run.Enabled)throw new Exception("Practice loop");
            ClearLog();ChangeTarget();mode.SelectedIndex=1;Analyze();Execute();Cancel();
            while(busy)await Task.Delay(100);
            if(demo.Count!=0||log.Items.Count!=0)throw new Exception("Cancel");
            ChangeTarget();Analyze();
            OpenBar(false);
            if(!bar.Visible)throw new Exception("Floating controls");
            bar.Pause.PerformClick();
            if(view.Proposal!=null)throw new Exception("Floating stop");
            Expand();Analyze();
            if(mode.SelectedIndex!=0||!Executable)throw new Exception("Guidance state");
            if(bar.Visible)throw new Exception("Expand");
        }
    }
}
