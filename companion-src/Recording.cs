using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace CheckpointDesktop {
    public class HudData {
        public string game="", state="Ready", code="", title="", hint="", zone="";
        public long elapsed;
        public bool running;
    }

    public sealed class RecorderFeed : IDisposable {
        const int DefaultPort=43161;
        const int MaxClients=12;
        readonly string portFile=Path.Combine(Disk.Root,"recording-port.txt");
        TcpListener listener;
        volatile bool alive;
        volatile string snapshot="{\"game\":\"Checkpoint\",\"state\":\"Ready\",\"elapsed\":0,\"running\":false}";
        int clients;
        public string Url {get;private set;}

        public void Start() {
            if(alive)return;
            int preferred=DefaultPort;
            try {
                int stored;
                if(File.Exists(portFile) && Int32.TryParse(File.ReadAllText(portFile),out stored) &&
                   stored>=DefaultPort && stored<DefaultPort+16) preferred=stored;
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
            var ports=new List<int>{preferred};
            for(int port=DefaultPort;port<DefaultPort+16;port++)if(port!=preferred)ports.Add(port);
            foreach(int port in ports){
                var candidate=new TcpListener(IPAddress.Loopback,port);
                try {
                    candidate.ExclusiveAddressUse=true;
                    candidate.Start(MaxClients);
                    listener=candidate;
                    Url="http://127.0.0.1:"+port.ToString(CultureInfo.InvariantCulture)+"/";
                    try {if(port!=preferred)File.WriteAllText(portFile,port.ToString(CultureInfo.InvariantCulture));}
                    catch(IOException) {} catch(UnauthorizedAccessException) {}
                    break;
                }catch(SocketException){candidate.Stop();}
            }
            if(listener==null)throw new IOException("Local recording ports 43161–43176 are already in use.");
            alive=true;
            new Thread(Serve){IsBackground=true,Name="Checkpoint overlay listener"}.Start();
        }
        public void Update(HudData data){
            // Publish an immutable snapshot. The OBS page animates between samples itself.
            snapshot=Disk.Json.Serialize(data);
        }
        public void Dispose(){
            alive=false;
            var current=listener;listener=null;
            if(current!=null)current.Stop();
        }
        void Serve(){
            var server=listener;
            while(alive && server!=null && Object.ReferenceEquals(listener,server)){
                try {
                    var client=server.AcceptTcpClient();
                    // Browsers pre-open connections for dashboard assets. An idle socket cannot hold up OBS polling.
                    if(Interlocked.Increment(ref clients)>MaxClients){Interlocked.Decrement(ref clients);client.Close();continue;}
                    ThreadPool.QueueUserWorkItem(_=>{
                        try {using(client)Handle(client);}
                        catch(Exception e) when(e is IOException||e is SocketException||e is ObjectDisposedException||e is InvalidOperationException){}
                        finally{Interlocked.Decrement(ref clients);}
                    });
                }catch(Exception e) when(e is SocketException||e is ObjectDisposedException||e is InvalidOperationException){if(!alive)return;}
            }
        }
        void Handle(TcpClient client){
            client.ReceiveTimeout=1200;client.SendTimeout=1500;
            using(var stream=client.GetStream()){
                string first=Line(stream,2048),host="";int total=0;bool localHeader=false;
                if(first.Length==0)return;
                while(total<8192){
                    string line=Line(stream,2048);total+=line.Length+2;
                    if(line.Length==0)break;
                    if(line.Equals("X-Checkpoint-Local: 1",StringComparison.OrdinalIgnoreCase))localHeader=true;
                    if(line.StartsWith("Host:",StringComparison.OrdinalIgnoreCase))host=line.Substring(5).Trim();
                }
                byte[] body=null;string type="text/plain",status="404 Not Found";
                string[] words=first.Split(' ');
                if(total>=8192||!String.Equals(host,new Uri(Url).Authority,StringComparison.OrdinalIgnoreCase))status="400 Bad Request";
                else if(words.Length==3 && words[0]=="GET"){
                    if(words[1]=="/"){body=Encoding.UTF8.GetBytes(Html);type="text/html";status="200 OK";}
                    else if(words[1]=="/state"){body=Encoding.UTF8.GetBytes(snapshot);type="application/json";status="200 OK";}
                    else if(LocalTracker.Read(words[1],localHeader,out body,out type))status="200 OK";
                }
                if(body==null){body=Encoding.UTF8.GetBytes(status);type="text/plain";}
                string charset=type.StartsWith("text/")||type=="application/json"||type=="application/javascript"?"; charset=utf-8":"";
                var header=Encoding.ASCII.GetBytes("HTTP/1.1 "+status+"\r\nContent-Type: "+type+charset+"\r\nContent-Length: "+body.Length+
                    "\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nCross-Origin-Resource-Policy: same-origin\r\nConnection: close\r\n\r\n");
                stream.Write(header,0,header.Length);stream.Write(body,0,body.Length);
            }
        }
        static string Line(Stream stream,int limit){
            var b=new StringBuilder();
            for(int i=0;i<limit;i++){int c=stream.ReadByte();if(c<0||c==10)return b.ToString().TrimEnd('\r');b.Append((char)c);}
            throw new IOException("Header too long.");
        }

        const string Html=@"<!doctype html><html lang='en'><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'>
<title>Checkpoint · Recording overlay</title><style>
@font-face{font-family:Barlow;src:url('/tracker/assets/barlow-500.ttf')}@font-face{font-family:BarlowC;src:url('/tracker/assets/barlow-condensed-700.ttf');font-weight:700}
*{box-sizing:border-box}html,body{margin:0;background:transparent;color:#f5f4f2;font:15px Barlow,'Segoe UI',sans-serif;overflow:hidden}
main{width:min(100vw,480px);height:min(100vh,180px);padding:12px 16px;background:rgba(20,21,24,.94);border:1px solid #39393f;border-left:4px solid #ff654d;border-radius:7px;display:flex;flex-direction:column;gap:4px;overflow:hidden}
header,section,.time{display:flex;align-items:center;gap:8px;min-width:0}header{color:#b8b8c0;font-size:13px}
#game,#zone,#title{white-space:nowrap;overflow:hidden;text-overflow:ellipsis}#game{color:#f1efee;font-weight:600}#zone{flex:1}#zone:not(:empty):before{content:'·  '}
#state{margin-left:auto;font-size:12px;font-weight:700;text-transform:uppercase;color:#bbbcc3;display:flex;align-items:center;gap:5px}
#state:before{content:'';width:6px;height:6px;background:currentColor;border-radius:50%}#state[data-mode=running]{color:#8ed5aa}#state[data-mode=paused]{color:#edcb87}
.time{font:700 38px/1 BarlowC,Consolas,monospace;letter-spacing:.02em;font-variant-numeric:tabular-nums;margin:1px 0 4px;gap:0}.time small{font-size:.60em;color:#ff806a;align-self:end;margin-bottom:2px}
section{border-top:1px solid #3c3d42;padding-top:7px}#code{font:700 13px Consolas,monospace;color:#ff9c86;background:#462b25;border:1px solid #694037;border-radius:3px;padding:2px 5px;flex:none}#code:empty{display:none}
#title{font-weight:600}#hint{color:#c6c6cc;line-height:1.25;overflow:hidden;display:-webkit-box;-webkit-line-clamp:2;-webkit-box-orient:vertical}
@media(max-height:125px){main{padding:5px 10px;gap:2px}.time{font-size:26px;margin:0}section{padding-top:2px}#hint{-webkit-line-clamp:1}}
</style></head><body><main><header><strong id='game'>Checkpoint</strong><span id='zone'></span><span id='state'>Connecting</span></header>
<div class='time'><span id='clock'>00:00:00</span><small id='fraction'>.00</small></div><section><span id='code'></span><span id='title'></span></section><div id='hint'></div>
</main><script>
'use strict';
const get=id=>document.getElementById(id),two=n=>String(n).padStart(2,'0');
let d={elapsed:0,running:false},anchor=performance.now(),drawn='',lost=false;
function time(){return Math.max(0,Number(d.elapsed)||0)+(d.running?Math.max(0,performance.now()-anchor):0);}
async function sync(){
 try{
  const r=await fetch('/state',{cache:'no-store'});if(!r.ok)throw Error();
  const sample=await r.json();const now=performance.now();
  const running=!!sample.running,stable=running&&d.running&&sample.game===d.game;
  const projected=time(),raw=Math.max(0,Number(sample.elapsed)||0);
  // Smooth ordinary sample jitter while accepting restarts and pauses immediately.
  sample.elapsed=stable&&Math.abs(projected-raw)<250?Math.max(projected,raw):raw;
  d=sample;anchor=now;lost=false;
  for(const key of ['game','zone','code','title','hint'])get(key).textContent=d[key]||'';
  get('state').textContent=d.state||'Ready';get('state').dataset.mode=(d.state||'').toLowerCase();
 }catch{
  if(!lost){d.elapsed=time();d.running=false;lost=true;get('state').textContent='Disconnected';get('state').dataset.mode='';
    for(const key of ['code','title','hint'])get(key).textContent='';}
 }
 setTimeout(sync,250);
}
function paint(){const t=Math.floor(time()/10),s=Math.floor(t/100),out=two(Math.floor(s/3600))+':'+two(Math.floor(s/60)%60)+':'+two(s%60);
 if(out!==drawn){get('clock').textContent=out;drawn=out;}const frac='.'+two(t%100);if(get('fraction').textContent!==frac)get('fraction').textContent=frac;
 requestAnimationFrame(paint);}
sync();paint();
</script></body></html>";
    }

    public sealed class MiniOverlay : Form {
        const int LogicalWidth=380,LogicalHeight=150;
        static readonly Color Accent=Color.FromArgb(255,101,77),Muted=Color.FromArgb(190,190,199);
        HudData current=new HudData();
        readonly Font detail=new Font("Segoe UI",13,FontStyle.Regular,GraphicsUnit.Pixel);
        readonly Font clock=new Font("Consolas",30,FontStyle.Bold,GraphicsUnit.Pixel);
        readonly Font fraction=new Font("Consolas",18,FontStyle.Bold,GraphicsUnit.Pixel);
        readonly Font title=new Font("Segoe UI",14,FontStyle.Bold,GraphicsUnit.Pixel);
        readonly Font code=new Font("Consolas",13,FontStyle.Bold,GraphicsUnit.Pixel);
        readonly StringFormat single=new StringFormat {Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap};
        readonly StringFormat wrapped=new StringFormat {Trimming=StringTrimming.EllipsisWord,FormatFlags=StringFormatFlags.LineLimit};
        readonly Stopwatch tick=new Stopwatch();
        public MiniOverlay(){
            FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;
            BackColor=Color.FromArgb(22,23,26);Opacity=.95;StartPosition=FormStartPosition.Manual;
            DoubleBuffered=true;Size=new Size(LogicalWidth,LogicalHeight);AutoScaleMode=AutoScaleMode.None;
            SetStyle(ControlStyles.Selectable,false);
        }
        protected override bool ShowWithoutActivation{get{return true;}}
        protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x00000020|0x00000080|0x00080000;return p;}}
        protected override void WndProc(ref Message m){
            if(m.Msg==0x84){m.Result=new IntPtr(-1);return;}  // Hit-test through the HUD.
            if(m.Msg==0x21){m.Result=new IntPtr(3);return;}   // MA_NOACTIVATE.
            base.WndProc(ref m);
        }
        [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr hWnd);
        [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr hWnd,IntPtr order,int x,int y,int width,int height,uint flags);
        public void Set(HudData data,string corner,int monitor,bool show){
            current=data;
            if(!show){if(Visible)Hide();return;}
            var displays=Screen.AllScreens;
            if(displays.Length==0)return;
            var screen=monitor>=0 && monitor<displays.Length?displays[monitor]:(Screen.PrimaryScreen??displays[0]);
            var area=screen.WorkingArea;
            float dpi=1;
            if(Environment.OSVersion.Platform==PlatformID.Win32NT){
                try{uint value=GetDpiForWindow(Handle);if(value>=72 && value<=576)dpi=value/96f;}catch(EntryPointNotFoundException){}
            }
            if(area.Width<=0||area.Height<=0)return;
            float scale=Math.Min(dpi,Math.Min(area.Width/(float)(LogicalWidth+24),area.Height/(float)(LogicalHeight+24)));
            int gap=(int)Math.Round(12*scale),width=Math.Max(1,(int)Math.Round(LogicalWidth*scale)),height=Math.Max(1,(int)Math.Round(LogicalHeight*scale));
            string where=corner??"Top right";
            var bounds=new Rectangle(where.EndsWith("left",StringComparison.OrdinalIgnoreCase)?area.Left+gap:area.Right-width-gap,
                where.StartsWith("Bottom",StringComparison.OrdinalIgnoreCase)?area.Bottom-height-gap:area.Top+gap,width,height);
            if(Bounds!=bounds)Bounds=bounds;
            if(!Visible){Show();tick.Restart();RaiseWithoutFocus();}
            else if(tick.ElapsedMilliseconds>=1500){tick.Restart();RaiseWithoutFocus();}
            Invalidate();
        }
        void RaiseWithoutFocus(){
            if(Environment.OSVersion.Platform==PlatformID.Win32NT){
                // Games can recreate their main window between loading screens.
                SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x0001|0x0002|0x0010|0x0200);
            }
        }
        static void TextAt(Graphics g,string text,Font font,Color color,RectangleF box,StringFormat format){
            using(var brush=new SolidBrush(color))g.DrawString(text??"",font,brush,box,format);
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;
            g.ScaleTransform(ClientSize.Width/(float)LogicalWidth,ClientSize.Height/(float)LogicalHeight);
            g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using(var red=new SolidBrush(Accent))g.FillRectangle(red,0,0,4,LogicalHeight);
            using(var border=new Pen(Color.FromArgb(61,62,67)))g.DrawLine(border,14,71,LogicalWidth-14,71);
            TextAt(g,current.game+(String.IsNullOrWhiteSpace(current.zone)?"":" · "+current.zone),detail,Muted,new RectangleF(12,7,LogicalWidth-105,19),single);
            string status=(current.state??"Ready").ToUpperInvariant();
            var statusColor=current.running?Color.FromArgb(150,218,173):status=="PAUSED"?Color.FromArgb(239,201,138):Accent;
            var right=new RectangleF(LogicalWidth-89,7,77,19);
            using(var aligned=new StringFormat(single){Alignment=StringAlignment.Far})TextAt(g,status,code,statusColor,right,aligned);
            string value=Disk.Time(current.elapsed);int dot=value.LastIndexOf('.');
            string main=dot>=0?value.Substring(0,dot):value;
            float timeWidth=g.MeasureString(main,clock,400,StringFormat.GenericTypographic).Width;
            TextAt(g,main,clock,Color.White,new RectangleF(11,27,LogicalWidth-26,41),single);
            TextAt(g,dot>=0?value.Substring(dot):"",fraction,Accent,new RectangleF(14+timeWidth,40,62,25),single);
            float titleX=12;
            if(!String.IsNullOrEmpty(current.code)){
                float w=Math.Min(130,Math.Max(38,g.MeasureString(current.code,code,200,StringFormat.GenericTypographic).Width+14));
                using(var chip=new SolidBrush(Color.FromArgb(66,43,38)))g.FillRectangle(chip,titleX,80,w,22);
                TextAt(g,current.code,code,Color.FromArgb(255,162,139),new RectangleF(titleX+5,83,w-8,18),single);titleX+=w+7;
            }
            TextAt(g,current.title,title,Color.White,new RectangleF(titleX,80,LogicalWidth-titleX-10,24),single);
            TextAt(g,current.hint,detail,Muted,new RectangleF(12,107,LogicalWidth-24,35),wrapped);
        }
        protected override void Dispose(bool disposing){
            if(disposing){detail.Dispose();clock.Dispose();fraction.Dispose();title.Dispose();code.Dispose();single.Dispose();wrapped.Dispose();}
            base.Dispose(disposing);
        }
    }
}
