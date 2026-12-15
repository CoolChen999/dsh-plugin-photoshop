using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

// Separate entry point. Pencil.exe still uses the original two-document workflow.
class Paint {
 [STAThread] static int Main(string[] args) { return Pencil.PaintStage(args); }
}
partial class Pencil {
 public class Batch {
  public string brush, color, preset;
  public int size, opacity=100, flow=100, wet=70, mix=22, load=95;
  public double pace=1;
  public bool pressure=false;
  public double[][][] strokes;
 }
 public class Plan {
  public string title, layer, previous;
  public int width, height;
  public bool sameLayer=false;
  public int fade=-1;
  public double zoom=0.5, speed=1;
  public double[] pan;
  public double zoomOutTo=0;
  public Batch[] batches;
 }
 static readonly Dictionary<string,string> tips = new Dictionary<string,string>{
  {"hard","硬边圆"},{"soft","柔边圆"},{"hb","Kyle 的绘画盒 - 快乐 HB"},
  {"graphite","KYLE 终极硬心铅笔"},{"charcoal","KYLE 终极炭笔 25 px 中等 2"},
  {"pastel","Kyle 的终极粉彩派对"},{"ink","KYLE 终极上墨（粗和细）"},
  {"oil","Kyle 的真实油画 - 01"},{"filbert","Kyle 的实际油画圆形 Flex 潮湿"},
  {"erase","Kyle 的橡皮擦 - 自然边缘"},{"pencil",""}
 };
 static readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=16000000};
 static string jsx;
 static string CallPaint(string cmd, params object[] data){
  string result=JS(jsx+"("+Q(cmd)+","+json.Serialize(data)+")");
  if(result==null||!result.StartsWith("OK|"))throw new Exception(result??"Photoshop did not reply");
  return result.Substring(3);
 }
 static void Require(bool ok,string msg){if(!ok)throw new Exception(msg);}
 static bool InRange(double x,double a,double b0){return x>=a&&x<=b0;}
 static int Validate(Plan p){
  Require(p!=null&&InRange(p.width,16,30000)&&InRange(p.height,16,30000),"Canvas must be 16..30000 px");
  foreach(string n in new[]{p.title,p.layer})
   Require(!String.IsNullOrWhiteSpace(n)&&n.Length<=80&&n.IndexOfAny(Path.GetInvalidFileNameChars())<0,"Invalid title or layer");
  Require(p.previous==null||Regex.IsMatch(p.previous,@"^\d+-\d+:\d+:\d+$"),"Invalid previous stage ID");
  Require((p.previous!=null||(!p.sameLayer&&p.fade==-1))&&InRange(p.fade,-1,100)&&!(p.sameLayer&&p.fade!=-1),"Check fade/sameLayer");
  Require(InRange(p.zoom,.05,8)&&InRange(p.speed,.35,2),"Bad zoom or speed");
  Require(p.pan==null||(p.pan.Length==2&&Math.Abs(p.pan[0])<=1500&&Math.Abs(p.pan[1])<=1500),"Bad pan");
  Require(InRange(p.zoomOutTo,0,8),"Bad zoomOutTo");
  Require(p.batches!=null&&p.batches.Length>0,"No brush batches");
  int count=0;
  foreach(Batch g in p.batches){
   Require(g!=null&&g.brush!=null&&tips.ContainsKey(g.brush),"Unknown brush");
   if(g.preset==null)g.preset=tips[g.brush];
   Require(g.brush=="pencil"?g.preset=="":!String.IsNullOrWhiteSpace(g.preset),"Invalid preset");
   Require(Regex.IsMatch(g.color??"","^[A-Fa-f0-9]{6}$"),"Expected six hex digits");
   Require(InRange(g.size,1,5000)&&InRange(g.opacity,1,100)&&InRange(g.flow,1,100)&&InRange(g.mix,0,100)&&InRange(g.wet,0,100)&&InRange(g.load,1,100),"Invalid brush parameters");
   Require(!g.pressure&&InRange(g.pace,.35,2),"Mouse mode requires pressure=false and pace 0.35..2");
   Require(g.strokes!=null&&g.strokes.Length>0,"Empty batch");
   if(count==0&&!p.sameLayer)Require(g.brush!="erase","Cannot erase a fresh layer");
   foreach(var path in g.strokes){
    Require(path!=null&&path.Length>=2&&path.Length<=20000,"Need 2..20000 points per stroke");
    foreach(var pt in path)Require(pt!=null&&(pt.Length==2||(pt.Length==3&&InRange(pt[2],0,5000)))&&InRange(pt[0],0,p.width-.001)&&InRange(pt[1],0,p.height-.001),"Bad point in stroke "+(count+1));
    Require(path.Any(pt=>pt[0]!=path[0][0]||pt[1]!=path[0][1]),"Zero length stroke");
    count++;
   }
  }
  return count;
 }
 internal static int PaintStage(string[] args){
  Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
  try{Console.OutputEncoding=Encoding.UTF8;}catch(IOException){}
  int done=0;
  try{
   bool list=args.Length==1&&args[0]=="--list";
   Require(list||(args.Length==2&&(args[1]=="--check"||args[1]=="--drag")),"Paint.exe --list | stage.json --check | --drag");
   Plan p=null;string output=null;
   if(!list){
    p=json.Deserialize<Plan>(File.ReadAllText(args[0],Encoding.UTF8));
    int total=Validate(p);
    Console.WriteLine("OK {0} batches, {1} strokes",p.batches.Length,total);
    if(args[1]=="--check")return 0;
    output=Path.ChangeExtension(Path.GetFullPath(args[0]),null).Replace('\\','/');
    foreach(var ext in new[]{".psd",".png"})Require(!File.Exists(output+ext),"Output already exists: "+output+ext);
   }
   using(var gate=new Mutex(false,@"Local\PhotoshopPencilRecording")){
    bool acquired=false;
    try{
     try{acquired=gate.WaitOne(0);}catch(AbandonedMutexException){acquired=true;}
     Require(acquired,"Another drawing session is running");
     SetThreadDpiAwarenessContext(new IntPtr(-4));
     var candidates=Process.GetProcessesByName("Photoshop");
     var proc=candidates.FirstOrDefault(x=>x.MainWindowHandle!=IntPtr.Zero);
     if(proc==null){
      Console.WriteLine("PHOTOSHOP "+string.Join(",",candidates.Select(x=>x.Id+":"+x.MainWindowHandle)));
      throw new Exception("No visible Photoshop window");
     }
     h=proc.MainWindowHandle;
     string instance=proc.Id+"-"+proc.StartTime.ToUniversalTime().Ticks+":";
     ps=Marshal.GetActiveObject("Photoshop.Application");
     jsx=File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"paint.jsx"),Encoding.UTF8).Trim();
     if(list){Console.WriteLine(CallPaint("list"));return 0;}
     if(p.previous!=null)Require(p.previous.StartsWith(instance),"Photoshop process changed");
     {
      Guard();left=GetSystemMetrics(76);top=GetSystemMetrics(77);width=GetSystemMetrics(78);height=GetSystemMetrics(79);
      speed=p.speed;
     }
     var specs=p.batches.Select(g=>new{g.brush,g.preset,g.color,g.size,g.opacity,g.flow,g.wet,g.mix,g.load,g.pressure}).ToArray();
     var meta=new{p.width,p.height,p.title,p.layer,p.sameLayer,p.fade,prior=p.previous==null?"":p.previous.Substring(instance.Length)};
      string token=CallPaint("start",meta,specs);
      Console.WriteLine("Canvas "+instance+token);
      vtoken=token;
      string state=CallPaint("snapshot",token,specs);
     try{
      {
       Guard();
       b=CallPaint("view",token,p.zoom,GetDpiForWindow(h)/96.0).Split(';').Select(Double.Parse).ToArray();
       Require(b.Length==10&&b[4]>0&&b[7]>0&&Math.Abs(b[5])+Math.Abs(b[6])<.001,"Unexpected view");
       Console.WriteLine("VIEW "+string.Join(" ",b.Select(v=>v.ToString("0.###",CultureInfo.InvariantCulture))));
       Pause(550);
       double scale=GetDpiForWindow(h)/96.0;
       if(p.pan!=null){
        int sx=(int)Math.Round(b[0]+(p.width*0.5-b[8])*scale/b[4]),sy=(int)Math.Round(b[1]+(p.height*0.5-b[9])*scale/b[7]);
        int ex=(int)Math.Round(sx+p.pan[0]),ey=(int)Math.Round(sy+p.pan[1]);
        Console.WriteLine("PANTOOL "+CallPaint("tool",token,"handTool")+" from "+sx+","+sy+" to "+ex+","+ey);
        Pause(140);
        Target(sx,sy);Send(0xC001,sx,sy);Pause(90);
        Console.WriteLine("PANPTR "+ReadPointer().X+","+ReadPointer().Y);
        Require(GetAsyncKeyState(1)>=0,"Mouse already down");
        Send(2,0,0);held=true;
        for(int k=1;k<=14;k++){
         Pause(16);
         Send(0xC001,sx+(int)Math.Round(p.pan[0]*k/14.0),sy+(int)Math.Round(p.pan[1]*k/14.0));
        }
        Pause(40);Up();Pause(260);
        Console.WriteLine("PANPTR2 "+ReadPointer().X+","+ReadPointer().Y);
        b=CallPaint("viewport",token).Split(';').Select(Double.Parse).ToArray();
        Require(b.Length==10&&b[4]>0&&b[7]>0&&Math.Abs(b[5])+Math.Abs(b[6])<.001,"Unexpected view after pan");
        Console.WriteLine("PAN "+string.Join(" ",b.Select(v=>v.ToString("0.###",CultureInfo.InvariantCulture))));
       }
       if(p.zoomOutTo>0){
        b=CallPaint("zoomout",token,p.zoomOutTo,scale).Split(';').Select(Double.Parse).ToArray();
        Require(b.Length==10&&b[4]>0&&b[7]>0&&Math.Abs(b[5])+Math.Abs(b[6])<.001,"Unexpected view after zoom-out");
        Console.WriteLine("ZOOMOUT "+string.Join(" ",b.Select(v=>v.ToString("0.###",CultureInfo.InvariantCulture))));
       }
       foreach(var batch in p.batches)foreach(var path in batch.strokes)foreach(var pt in path){
        var px=Pixel(pt,scale);Target((int)Math.Round(px.X),(int)Math.Round(px.Y));
       }
      }
      for(int i=0;i<specs.Length;i++){
       Guard();
       var g=p.batches[i];
       string actual=CallPaint("brush",token,specs[i]);
       Console.WriteLine("{0} {1} {2}px",g.brush,actual,g.size);
        foreach(var path in g.strokes){
         if(GetAsyncKeyState(27)<0)throw new Exception("Esc");
         Guard();CallPaint("verify",token,actual,b);
         vspec=specs[i];
         GlideStroke(path,speed*g.pace,GetDpiForWindow(h)/96.0);
        done++;
       }
      }
      Guard();Console.WriteLine("In-stroke moves: "+sent);CallPaint("save",token,output);
     }finally{Up();CallPaint("restore",state);}
     Console.WriteLine("Saved {0}.psd + .png\nprevious={1}{2}",output,instance,token);
     return 0;
    }finally{if(acquired)gate.ReleaseMutex();}
   }
  }catch(Exception e){Console.Error.WriteLine("STOP after "+done+" strokes: "+e.Message+"\n"+e.ToString());return 1;}
 }
}
