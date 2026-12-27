using System;
using System.Runtime.InteropServices;
using System.IO;
using System.Net;
using System.Threading;
using System.Text;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace WindowGuide {
    // One bounded waveIn buffer. No microphone is opened until explicitly requested.
    sealed class Voice:IDisposable {
        const int Limit=30*32000;
        const string Lib="winmm.dll";
        [StructLayout(LayoutKind.Sequential,Pack=2)]struct Format{
            public ushort tag,channels;
            public uint rate,bytes;
            public ushort align,bits,extra;
        }
        [StructLayout(LayoutKind.Sequential)]struct Header{
            public IntPtr samples;
            public uint length,recorded;
            public IntPtr user;
            public uint flags,loops;
            public IntPtr next,reserved;
        }
        [DllImport(Lib)]static extern int waveInOpen(out IntPtr h,uint id,ref Format fmt,IntPtr callback,IntPtr user,uint flags);
        [DllImport(Lib)]static extern int waveInPrepareHeader(IntPtr h,IntPtr data,int size);
        [DllImport(Lib)]static extern int waveInAddBuffer(IntPtr h,IntPtr data,int size);
        [DllImport(Lib)]static extern int waveInStart(IntPtr h);
        [DllImport(Lib)]static extern int waveInReset(IntPtr h);
        [DllImport(Lib)]static extern int waveInUnprepareHeader(IntPtr h,IntPtr data,int size);
        [DllImport(Lib)]static extern int waveInClose(IntPtr h);
        IntPtr h,head,pcm;bool prepared;
        readonly int size=Marshal.SizeOf(typeof(Header));
        static void Check(int code){if(code!=0)throw new Exception("录音设备不可用，请检查麦克风及其权限。");}
        public Voice(){
            Format fmt=new Format{tag=1,channels=1,rate=16000,bytes=32000,align=2,bits=16};
            try{
                Check(waveInOpen(out h,0xffffffff,ref fmt,IntPtr.Zero,IntPtr.Zero,0));
                pcm=Marshal.AllocHGlobal(Limit);head=Marshal.AllocHGlobal(size);
                Marshal.StructureToPtr(new Header{samples=pcm,length=Limit},head,false);
                Check(waveInPrepareHeader(h,head,size));prepared=true;
                Check(waveInAddBuffer(h,head,size));Check(waveInStart(h));
            }catch{Dispose();throw;}
        }
        public byte[] Stop(){
            Check(waveInReset(h));
            int n=(int)((Header)Marshal.PtrToStructure(head,typeof(Header))).recorded;
            if(n<6400||n>Limit)throw new Exception("录音太短，请重新录制。");
            var data=new byte[n];Marshal.Copy(pcm,data,0,n);
            return Wave(data);
        }
        public void Dispose(){
            if(h!=IntPtr.Zero){
                waveInReset(h);
                if(prepared&&waveInUnprepareHeader(h,head,size)!=0)return;
                waveInClose(h);h=IntPtr.Zero;
            }
            if(head!=IntPtr.Zero){Marshal.FreeHGlobal(head);head=IntPtr.Zero;}
            if(pcm!=IntPtr.Zero){Marshal.FreeHGlobal(pcm);pcm=IntPtr.Zero;}
        }
        internal static byte[] Wave(byte[] data){
            using(var ms=new MemoryStream())using(var w=new BinaryWriter(ms)){
                w.Write(Encoding.ASCII.GetBytes("RIFF"));w.Write(data.Length+36);
                w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));w.Write(16);w.Write((short)1);w.Write((short)1);
                w.Write(16000);w.Write(32000);w.Write((short)2);w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data"));w.Write(data.Length);w.Write(data);w.Flush();
                return ms.ToArray();
            }
        }
        public static string Recognize(string token,byte[] wav,CancellationToken cancel){
            string boundary="wg"+Guid.NewGuid().ToString("N");
            var prefix=Encoding.ASCII.GetBytes("--"+boundary+"\r\nContent-Disposition: form-data; name=\"file\"; filename=\"speech.wav\"\r\nContent-Type: audio/wav\r\n\r\n");
            var suffix=Encoding.ASCII.GetBytes("\r\n--"+boundary+"--\r\n");
            var req=(HttpWebRequest)WebRequest.Create("https://api.deepseek.com/v1/tools/asr");
            req.Method="POST";req.AllowAutoRedirect=false;req.Timeout=45000;req.ReadWriteTimeout=45000;
            req.ContentType="multipart/form-data; boundary="+boundary;
            req.Headers["Authorization"]="Bearer "+token;
            req.ContentLength=prefix.Length+wav.Length+suffix.Length;
            using(cancel.Register(req.Abort))try{
                cancel.ThrowIfCancellationRequested();
                using(var s=req.GetRequestStream()){
                    s.Write(prefix,0,prefix.Length);s.Write(wav,0,wav.Length);s.Write(suffix,0,suffix.Length);
                }
                using(var result=(HttpWebResponse)req.GetResponse())
                using(var reader=new StreamReader(result.GetResponseStream(),Encoding.UTF8)){
                    if(result.StatusCode!=HttpStatusCode.OK)throw new Exception("语音服务暂不可用。");
                    var data=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(reader.ReadToEnd());
                    object v;
                    if(!data.TryGetValue("text",out v)||!(v is string)||String.IsNullOrWhiteSpace((string)v))
                        throw new Exception("未识别到语音，请重新录制。");
                    return ((string)v).Trim();
                }
            }catch(WebException ex){
                cancel.ThrowIfCancellationRequested();
                using(var r=ex.Response as HttpWebResponse){
                    throw new Exception(r==null?"无法连接语音识别服务。":"语音识别失败，HTTP "+(int)r.StatusCode+"。");
                }
            }
        }
    }
}
