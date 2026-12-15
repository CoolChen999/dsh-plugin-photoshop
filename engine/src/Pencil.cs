using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Collections.Generic;
partial class Pencil {
 [StructLayout(LayoutKind.Sequential)] struct INPUT {public uint type,padding;public int x,y; public uint data,flags,time;public IntPtr extra;}
 [StructLayout(LayoutKind.Sequential)] struct Point {public int x,y;}
 [DllImport("user32.dll")]static extern IntPtr SetThreadDpiAwarenessContext(IntPtr v);
 [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")]static extern int GetSystemMetrics(int i);
 [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr h);
 [DllImport("user32.dll")]static extern short GetAsyncKeyState(int k);
 [DllImport("user32.dll")]static extern bool GetCursorPos(out Point p);
 [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(Point p);
 [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr h,int op);
 [DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr h,uint cmd);
 [DllImport("user32.dll",SetLastError=true)] static extern uint SendInput(uint n,INPUT[] a,int size);
 static IntPtr h;
 static dynamic ps;
 static int left,top,width,height;
 static string camera,mode,root;
 static string[] settings;
 static double[] b;
 static double speed=1;
 static bool held=false;
 static bool allowMouse=Environment.GetEnvironmentVariable("DSH_PAINT_ALLOW_MOUSE")=="1";
 static bool allowFocusLoss=Environment.GetEnvironmentVariable("DSH_PAINT_ALLOW_FOCUS_LOSS")=="1";
 static int prevX,prevY;
 static bool positioned,showPanel;
 static ProgressFile progress;
 static Stopwatch clock=Stopwatch.StartNew();
 static double Now(){return clock.Elapsed.TotalMilliseconds;}
 static void Pause(double ms){
  double t=Now()+ms,next=Now()+12;
  while(Now()<t){
   if(Now()>=next){Guard();next=Now()+12;}
   if(t-Now()>19)Thread.Sleep(1);else Thread.SpinWait(110);
  }
 }
 static void Guard(){
  if(GetAsyncKeyState(27)<0)throw new Exception("Paused: Esc");
  if(!allowFocusLoss&&GetForegroundWindow()!=h)throw new Exception("Paused: Photoshop lost focus");
  if(showPanel)PencilPanel.Check();
 }
 static void Send(uint flags,int x,int y){
  INPUT ev=new INPUT();ev.flags=flags;ev.x=(int)(((x-left)+.5)*65536/width);ev.y=(int)(((y-top)+.5)*65536/height);
  if(SendInput(1,new INPUT[]{ev},Marshal.SizeOf(typeof(INPUT)))!=1)throw new Exception("SendInput failed");
 }
 static System.Drawing.Point ReadPointer(){
  Point p;
  if(!GetCursorPos(out p))throw new Exception("Cannot read pointer");
  return new System.Drawing.Point(p.x,p.y);
 }
 static void Confirm(int limit){
  if(allowMouse)return;
  if(positioned&&!CursorGuard.AtTarget(prevX,prevY,limit,held,ReadPointer,()=>{Thread.Sleep(5);Guard();}))
   throw new Exception("Paused: pointer moved");
 }
 static void Target(int x,int y){
  Guard();
  if(x<b[0]+7||x>b[2]-12||y<b[1]+7||y>b[3]-13)throw new Exception("Point outside Photoshop canvas "+x+","+y);
  for(int attempt=0;attempt<5;attempt++){
   Point p=new Point();p.x=x;p.y=y;
   IntPtr w=GetAncestor(WindowFromPoint(p),2);
   if(w==h)return;
   bool owned=false;
   for(IntPtr o=GetWindow(w,4);o!=IntPtr.Zero;o=GetWindow(o,4)){if(o==h){owned=true;break;}}
   if(!owned)throw new Exception("Point covered by another window "+x+","+y);
   // A Photoshop tooltip / owned popup is sitting over the target: shake the
   // pointer off it and come back, so the tooltip hides before we keep drawing.
   Send(0xC001,x+30,y-30);Thread.Sleep(90);
   Send(0xC001,x,y);prevX=x;prevY=y;positioned=true;Thread.Sleep(120);
  }
  throw new Exception("Point still covered after retry "+x+","+y);
 }
 static void Move(int x,int y){
  Guard();Confirm(12);Target(x,y);
  if(!positioned||x!=prevX||y!=prevY)Send(0xC001,x,y);
  prevX=x;prevY=y;positioned=true;
 }
 static string JS(string code){return (string)ps.DoJavaScript(code);}
 static string Q(string s){return "'"+s.Replace("\\","\\\\").Replace("'","\\'").Replace("\r","").Replace("\n","")+"'";}
 static string action(string what,string x="0",string y="0",string z="1"){
  string stamp=mode=="P"?progress.Paper:progress.Card;
  Guard(); string ans=JS(camera+"("+Q(mode)+","+x+","+y+","+z+","+(GetDpiForWindow(h)/96.0)+","+Q(what)+","+Q(settings[mode=="P"?0:1])+","+settings[2]+","+settings[3]+","+Q(settings[4])+","+Q(stamp)+")");
  if(ans.StartsWith("ERR"))throw new Exception(ans);
  return ans;
 }
 static void Scene(string[] a){
  mode=a[1];for(int i=2;i<5;i++)a[i]=double.Parse(a[i]).ToString("R",CultureInfo.InvariantCulture);
  string v=action("view",a[2],a[3],a[4]);if(!v.StartsWith("OK;"))throw new Exception(v);
  var parts=v.Split(';');
  if(parts.Length!=12||!System.Text.RegularExpressions.Regex.IsMatch(parts[11],@"^\d+_\d+$"))throw new Exception("Missing Photoshop identity");
  if(mode=="P")progress.Paper=parts[11];else progress.Card=parts[11];
  b=parts.Skip(1).Take(10).Select(Double.Parse).ToArray();
  if(b.Length!=10||b[4]<=0||b[7]<=0||Math.Abs(b[5])+Math.Abs(b[6])>0.001)throw new Exception("Unknown view");
  progress.Label=PencilPanel.Caption(mode,a[5]);
  if(showPanel)PencilPanel.Begin(h,b,GetDpiForWindow(h)/96.0,progress);
  Console.WriteLine(DateTime.Now.ToString("HH:mm:ss")+" "+mode+" "+a[5]+" "+v);
  Pause(610);Guard();
 }
 static void Up(){if(held){Send(4,0,0);held=false;}}
 static void Draw(string line){
  string[] a=line.Split(' ');int n=(a.Length-1)/2;
  var xx=new int[n];var yy=new int[n];
  for(int i=0;i<n;i++){
   xx[i]=(int)Math.Round(b[0]+(Double.Parse(a[1+2*i])-b[8])*(GetDpiForWindow(h)/96.0)/b[4]);
   yy[i]=(int)Math.Round(b[1]+(Double.Parse(a[2+2*i])-b[9])*(GetDpiForWindow(h)/96.0)/b[7]);
   if(xx[i]<b[0]+7||xx[i]>b[2]-12||yy[i]<b[1]+7||yy[i]>b[3]-13)throw new Exception("Outside viewport "+xx[i]+","+yy[i]);
  }
  int first=progress.Partial?progress.PointIndex:0;
  if(first>=n-1){progress.Partial=false;progress.PointIndex=0;return;}
  if(GetAsyncKeyState(1)<0)throw new Exception("Mouse already down");
  Move(xx[first],yy[first]);Pause(26);
  Confirm(2);Target(xx[first],yy[first]);
  if(GetAsyncKeyState(1)<0)throw new Exception("Mouse already down");
  Send(2,0,0);held=true;progress.Partial=true;
  try{
   Pause(15);double start=Now();
   for(int j=first+1;j<n;j++){
    double target=start+(6.6*(j-first)/speed);if(target>Now())Pause(target-Now());
    Move(xx[j],yy[j]);progress.PointIndex=j;
   }
   Pause(15);Guard();Confirm(12);
  }finally{Up();}
  progress.Partial=false;progress.PointIndex=0;
 }
 [STAThread] static int Main(string[] args){
  int scene=-1;bool active=false,locked=false;Mutex singleton=null;
  Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
  Console.OutputEncoding=Encoding.UTF8;
  try{
   // A recording must have no status windows, including on pause, resume or exit.
   // --panel is an explicit per-invocation option for non-recorded rehearsals.
   showPanel=args.Length>1&&args[args.Length-1]=="--panel";
   if(showPanel)args=args.Take(args.Length-1).ToArray();
   if(args.Length<1)throw new Exception("Pencil.exe job.ink start end [speed] [save] | --check | --status | --resume");
   SetThreadDpiAwarenessContext(new IntPtr(-4));
   left=GetSystemMetrics(76);top=GetSystemMetrics(77);width=GetSystemMetrics(78);height=GetSystemMetrics(79);
   root=AppDomain.CurrentDomain.BaseDirectory;
   var jobs=File.ReadAllLines(args[0],Encoding.UTF8);
   settings=File.ReadAllLines(Path.ChangeExtension(args[0],".txt"),Encoding.UTF8);
   if(settings.Length!=5||settings[0]==settings[1])throw new Exception("Expected paper, card, width, height, save folder");
   int w=int.Parse(settings[2]),dt=int.Parse(settings[3]); if(w<=0||dt<=0)throw new Exception("Invalid dimensions");
   settings[2]=w.ToString();settings[3]=dt.ToString();
   settings[4]=Path.GetFullPath(settings[4]).Replace((char)92,(char)47);
   int views=0,strokes=0;
   foreach(string record in jobs){var parts=record.Split(' ');if(parts[0]=="V"&&parts.Length==6&&(parts[1]=="P"||parts[1]=="C")){views++;for(int i=2;i<5;i++){double u=double.Parse(parts[i]);if(!(u>=0&&u<100000)||i==4&&(u<.05||u>8))throw new Exception("Bad view");}}
    else if(parts[0]=="W"&&parts.Length==2&&double.Parse(parts[1])>=0){}
    else if(parts[0]=="D"&&views>0&&parts.Length>=5&&parts.Length%2==1){strokes++;for(int i=1;i<parts.Length;i++){double u=double.Parse(parts[i]);if(!(u>=0&&u<(i%2==1?w:dt)))throw new Exception("Bad point");}}
    else throw new Exception("Invalid record");}
   if(strokes==0)throw new Exception("Empty drawing");
   if(args.Length==2&&args[1]=="--check"){Console.WriteLine("OK "+views+" views and "+strokes+" continuous drags");return 0;}
   string stateFile=Path.GetFullPath(Path.ChangeExtension(args[0],".pencil-state"));
   string hash=ProgressFile.Fingerprint(args[0],Path.ChangeExtension(args[0],".txt"));
   if(args.Length==2&&args[1]=="--status"){
    Console.WriteLine(ProgressFile.Read(stateFile,hash).Describe());return 0;
   }
   bool resume=args.Length==2&&args[1]=="--resume";
   if(resume)progress=ProgressFile.Read(stateFile,hash);
   else{
    if(args.Length<3||args.Length>5||(args.Length==5&&args[4]!="save"))throw new Exception("Specify start, end, speed and optional save, or --resume");
    int from=int.Parse(args[1]),to=int.Parse(args[2]),total=0,at=-1;
    if(from<0||to<from||to>=views)throw new Exception("Invalid view range");
    foreach(var instruction in jobs){
     if(instruction.StartsWith("V "))at++;
     if(at>=from&&at<=to&&instruction.StartsWith("D "))total++;
    }
    if(total==0)throw new Exception("No strokes for this range");
    progress=new ProgressFile{FileName=stateFile,Job=hash,First=from,Last=to,Total=total,
     Save=args.Length==5,Speed=args.Length>3?Double.Parse(args[3]):1};
   }
   int start=progress.First,end=progress.Last;
   speed=progress.Speed;
   if(!(speed>=.35&&speed<=2))throw new Exception("Bad speed");
   camera=File.ReadAllText(Path.Combine(root,"camera.jsx"),Encoding.UTF8).Trim();
   singleton=new Mutex(false,@"Local\PhotoshopPencilRecording");
   try{locked=singleton.WaitOne(0);}catch(AbandonedMutexException){locked=true;}
   if(!locked)throw new Exception("Another pencil session is running");
   var windows=Process.GetProcessesByName("Photoshop").Where(p=>p.MainWindowHandle!=IntPtr.Zero).ToArray();
   if(windows.Length!=1)throw new Exception("Expected one Photoshop window");
   h=windows[0].MainWindowHandle;
   string instance=windows[0].Id+"-"+windows[0].StartTime.ToUniversalTime().Ticks;
   if(resume)progress.ValidateResume(jobs,instance);
   else progress.Instance=instance;
   ps=Marshal.GetActiveObject("Photoshop.Application");Guard();
   if(resume){
    foreach(string doc in new[]{"P","C"}){
     mode=doc;
     if((doc=="P"?progress.Paper:progress.Card)!="-"&&action("verify")!="VERIFIED")throw new Exception("Cannot verify working layer");
    }
   }
   if(!resume&&start==0&&Path.GetFileName(args[0])=="exam19.ink"&&File.Exists(Path.Combine(root,"stage.jsx"))){
    string init=File.ReadAllText(Path.Combine(root,"stage.jsx"),Encoding.UTF8).Trim();
    string dir=Path.GetDirectoryName(Path.GetFullPath(args[0])).Replace((char)92,(char)47);
    var info=JS(init+"("+Q(dir)+","+Q(settings[0])+","+Q(settings[1])+")");
    if(!info.StartsWith("READY"))throw new Exception(info);
    Console.WriteLine(info);Pause(450);Guard();
   }
   int skip=resume?progress.Line:0;
   int firstScene=resume?progress.Scene:start;
   progress.State="running";
   for(int i=0;i<jobs.Length;i++){
    var line=jobs[i];
    if(line.StartsWith("V ")){scene++;if(scene>end)break;}
    if(scene<firstScene)continue;
    if(line.StartsWith("V ")){
     progress.Scene=scene;progress.Line=Math.Max(skip,i);
     Scene(line.Split(' '));
     active=true;progress.Write();continue;
    }
    if(i<skip)continue;
    progress.Line=i;
    if(line.StartsWith("W "))Pause(Math.Min(1500,Double.Parse(line.Substring(2))));
    else if(line.StartsWith("D ")){
     Draw(line);progress.Done++;progress.Line=i+1;
     if(i+1<jobs.Length&&jobs[i+1].StartsWith("V "))progress.Scene=scene+1;
     if(showPanel)PencilPanel.Set("自动书写中",progress);
     progress.Write();
     Pause(32);
     if(progress.Done==1||progress.Done%15==0){
      var check=action("check");
      if(progress.Done==1||progress.Done%60==0)Console.WriteLine("Stroke "+progress.Done+" "+check);
     }
    }
   }
   if(progress.Done!=progress.Total)throw new Exception("Incomplete stroke count");
   Console.WriteLine("Finished "+progress.Done+" "+action("check"));
   if(progress.Save){
    if(showPanel)PencilPanel.Set("正在保存",progress);
    foreach(string doc in new[]{"P","C"}){mode=doc;Console.WriteLine(action("save"));}
   }
   progress.State="finished";progress.Write();active=false;
   if(showPanel){PencilPanel.Set("书写完成",progress,true);Thread.Sleep(1200);}
   return 0;
  }catch(Exception e){
   try{Up();}catch(Exception release){Console.WriteLine("Release error "+release.Message);}
   Console.WriteLine("STOP "+e.Message);
   if(active){
    progress.State=progress.Done==progress.Total?"review":"paused";
    Console.WriteLine(progress.Describe());
    try{progress.Write();}catch(Exception problem){Console.WriteLine("Checkpoint error "+problem.Message);}
    if(showPanel&&PencilPanel.Started){
     string title=e.Message.Contains("pointer moved")?"已暂停 · 鼠标偏移":e.Message.Contains("Esc")?"已停止":"已暂停 · 请检查";
     PencilPanel.Set(title,progress,true);Thread.Sleep(3300);
    }
   }
   return 1;
  }finally{
   try{Up();}finally{
    if(showPanel)PencilPanel.Stop();
    if(locked)singleton.ReleaseMutex();if(singleton!=null)singleton.Dispose();
   }
  }
 }
}
