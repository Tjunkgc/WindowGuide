using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using System.Net;
using System.Threading.Tasks;

[assembly:AssemblyTitle("WindowGuide")]
[assembly:AssemblyDescription("Windows 桌面操作助手")]
[assembly:AssemblyVersion("1.0.0.0")]
[assembly:AssemblyFileVersion("1.0.0.0")]
[assembly:AssemblyCopyright("Copyright (c) 2026 WindowGuide contributors")]
namespace WindowGuide {
    static class Program {
        [STAThread]static int Main(string[] args){
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            if(args.Length==1&&args[0]=="--counter"){Application.Run(new Counter());return 0;}
            if(args.Length==1&&args[0]=="--test")return Test.Run();
            using(var main=new MainWindow()){
                int result=0;
                if(args.Length==1&&args[0]=="--ui-test"){
                    main.Shown+=async delegate{
                        try{
                            await main.VerifyUi();
                            using(Bitmap b=new Bitmap(main.Width,main.Height)){
                                main.DrawToBitmap(b,new Rectangle(0,0,b.Width,b.Height));
                                b.Save("ui-test.png",ImageFormat.Png);
                            }
                        }catch(Exception ex){File.WriteAllText("ui-error.txt",ex.ToString());result=1;}
                        main.Close();
                    };
                }
                Application.Run(main);return result;
            }
        }
    }
    static class Test {
        static int count;
        static void Assert(bool ok,string test){
            if(!ok)throw new Exception("FAIL "+test);
            Console.WriteLine("PASS "+test);count++;
        }
        public static int Run(){
            try{
                var dims=new Size(1001,501);
                Assert(Step.Parse(@"{""action"":""click"",""x"":500,""y"":500,""reason"":""a""}",dims).At==new Point(500,250),"normalized coordinates");
                Assert(Step.Parse(@"{""action"":""drag"",""x"":500,""y"":500,""x2"":600,""y2"":600,""reason"":""a""}",dims).End==new Point(600,300),"drag end");
                Assert(Step.Parse(@"{""action"":""scroll"",""x"":500,""y"":500,""wheel"":-2,""reason"":""a""}",dims).Wheel==-2,"scroll");
                Assert(Step.Parse(@"{""action"":""key"",""key"":""Tab"",""reason"":""a""}",dims).Key=="Tab","allowed key");
                foreach(var action in new[]{"stop","done","type"})
                    Assert(Step.Parse("{\"action\":\""+action+"\",\"reason\":\"ok\"}",dims).Action==action,action);
                string[] invalid={"","null","[]","{}","not json","{\"action\":\"execute\",\"reason\":\"X\"}",
                    "{\"action\":\"click\",\"x\":-1,\"y\":500,\"reason\":\"x\"}",
                    "{\"action\":\"click\",\"x\":1,\"y\":500,\"reason\":\"x\"}",
                    "{\"action\":\"click\",\"x\":500.5,\"y\":500,\"reason\":\"x\"}",
                    "{\"action\":\"click\",\"x\":true,\"y\":500,\"reason\":\"x\"}",
                    "{\"action\":\"key\",\"key\":\"Enter\",\"reason\":\"x\"}",
                    "{\"action\":\"type\",\"text\":\"bad\",\"reason\":\"x\"}",
                    "{\"action\":\"drag\",\"x\":400,\"y\":500,\"reason\":\"x\"}",
                    "{\"action\":\"scroll\",\"x\":400,\"y\":500,\"wheel\":8,\"reason\":\"x\"}"};
                var low=Step.Parse(@"{""action"":""click"",""x"":500,""y"":500,""reason"":""浏览"",""risk"":""low""}",dims);
                Assert(AutoPolicy.Allow(low,"练习","加一"),"allow low risk");
                Assert(!AutoPolicy.Allow(low,"练习","删除文件"),"stop words");
                Assert(!AutoPolicy.Allow(new Step{Action="type",LowRisk=true},"a","b"),"manual typing only");
                Assert(!AutoPolicy.Allow(new Step{Action="click"},"a","b"),"require explicit low risk");
                int n=0;
                foreach(string bad in invalid){
                    bool rejected=false;try{Step.Parse(bad,dims);}catch{rejected=true;}
                    Assert(rejected,"reject invalid "+(++n));
                }
                using(var demo=new Counter()){
                    using(Bitmap a=demo.Image()){
                        Assert(a.GetPixel(275,259).G>a.GetPixel(275,259).R+40,"button rendered");
                        demo.Advance();
                        using(Bitmap b=demo.Image()){
                            Assert(Desktop.Similar(a,a),"identical image");
                            Assert(!Desktop.Similar(a,b),"changed image");
                            string path=Path.GetTempFileName();
                            try{
                                Recorder.Save(new List<byte[]>{Model.Encode(a,ImageFormat.Png),Model.Encode(b,ImageFormat.Png)},path);
                                using(var check=Image.FromFile(path)){
                                    Assert(check.GetFrameCount(FrameDimension.Time)==2,"GIF animation");
                                    Assert(BitConverter.ToInt32(check.GetPropertyItem(0x5100).Value,0)==50,"GIF delay");
                                }
                                using(var fs=File.OpenRead(path))Assert(new System.Windows.Media.Imaging.GifBitmapDecoder(fs,System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames.Count==2,"GIF replay");
                            }finally{File.Delete(path);}
                        }
                    }
                }
                byte[] wave=Voice.Wave(new byte[32000]);
                Assert(wave.Length==32044 && BitConverter.ToInt32(wave,24)==16000,"voice format");
                Assert(BitConverter.ToInt32(wave,40)==32000 && BitConverter.ToUInt16(wave,34)==16,"voice length");
                Console.WriteLine("Passed "+count+" checks.");return 0;
            }catch(Exception e){Console.Error.WriteLine(e);return 1;}
        }
    }
}
