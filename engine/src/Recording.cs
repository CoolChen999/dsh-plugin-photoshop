using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

// No mouse moves while we wait for Windows to report an earlier pen-up move.
// In a drag, even the first mismatch aborts the stroke and releases the button.
internal static class CursorGuard {
 internal static bool AtTarget(int x,int y,int limit,bool down,Func<Point> read,Action delay){
  for(int attempt=0;;attempt++){
   Point p=read();
   if(Math.Abs((long)p.X-x)<=limit && Math.Abs((long)p.Y-y)<=limit)return true;
   if(down||attempt>=3)return false;
   delay();
  }
 }
}

internal sealed class ProgressFile {
 internal string FileName,Job,Instance,Paper="-",Card="-",State="running";
 internal int First,Last,Total,Done,Scene,Line,PointIndex;
 internal double Speed;
 internal bool Save,Partial;
 internal string Label="";
 internal static string Fingerprint(string job,string txt){
  using(var sha=SHA256.Create()){
   string a=BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(job)));
   string b=BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(txt)));
   return a+b;
  }
 }
 internal void Write(){
  string tmp=FileName+".new";
  string[] data={"ps-pencil-2",Job,Instance,Paper,Card,State,First.ToString(),Last.ToString(),Total.ToString(),Done.ToString(),Scene.ToString(),Line.ToString(),PointIndex.ToString(),Speed.ToString("R",System.Globalization.CultureInfo.InvariantCulture),Save.ToString(),Partial.ToString(),Label};
  File.WriteAllLines(tmp,data,new UTF8Encoding(false));
  for(int i=0;;i++){
   try{
    if(File.Exists(FileName))File.Replace(tmp,FileName,null);
    else File.Move(tmp,FileName);
    break;
   }catch(IOException){if(i==3)throw;Thread.Sleep(10);}
  }
 }
 internal static ProgressFile Read(string file,string hash){
  string[] v;
  using(var f=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete))
  using(var reader=new StreamReader(f,Encoding.UTF8)){
   v=reader.ReadToEnd().Replace("\r","").TrimEnd('\n').Split('\n');
  }
  if(v.Length!=17||v[0]!="ps-pencil-2"||v[1]!=hash)throw new Exception("Different ink or settings. Checkpoint not used.");
  return new ProgressFile{FileName=file,Job=hash,Instance=v[2],Paper=v[3],Card=v[4],State=v[5],First=int.Parse(v[6]),Last=int.Parse(v[7]),Total=int.Parse(v[8]),Done=int.Parse(v[9]),Scene=int.Parse(v[10]),Line=int.Parse(v[11]),PointIndex=int.Parse(v[12]),Speed=double.Parse(v[13],System.Globalization.CultureInfo.InvariantCulture),Save=bool.Parse(v[14]),Partial=bool.Parse(v[15]),Label=v[16]};
 }
 internal void ValidateResume(string[] lines,string instance){
  if(instance!=Instance||State!="paused"||Done>=Total||Done<0||First<0||Last<First||Line<0||Line>=lines.Length||Scene<First||Scene>Last||!(Speed>=.35&&Speed<=2))
   throw new Exception("No paused run for this Photoshop process.");
  int scene=-1,done=0,total=0;
  for(int i=0;i<lines.Length;i++){
   if(lines[i].StartsWith("V "))scene++;
   if(i==Line&&Scene!=scene)throw new Exception("Scene mismatch");
   if(scene>=First&&scene<=Last&&lines[i].StartsWith("D ")){total++;if(i<Line)done++;}
  }
  if(total!=Total||done!=Done||Last>scene||PointIndex<0||(!Partial&&PointIndex!=0)||
    (Partial&&(!lines[Line].StartsWith("D ")||PointIndex>=(lines[Line].Split(' ').Length-1)/2)))
   throw new Exception("Invalid checkpoint");
 }
 internal string Describe(){
  return String.Format("{0} {1} {2}/{3} scene={4} record={5} partial={6} point={7}",State,Label,Done,Total,Scene,Line+1,Partial,PointIndex);
 }
}

internal sealed class PencilPanel : Form {
 [StructLayout(LayoutKind.Sequential)] struct WinRect {public int L,T,R,B;}
 [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out WinRect rect);
 [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr value);
 [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
 internal sealed class Display {
  internal readonly string Title,Label;
  internal readonly int Done,Total;
  internal readonly bool Warning;
  internal Display(string title,string label,int done,int total,bool warning){
   Title=title;Label=label;Done=done;Total=total;Warning=warning;
  }
 }
 internal static string Caption(string side,string raw){
  if(raw=="Signature"||raw.EndsWith("name"))return "姓名";
  string digits=System.Text.RegularExpressions.Regex.Match(raw,@"\d+").Value;
  string prefix=digits.Length>0?"第 "+digits+" 题":raw;
  return prefix+(side=="P"?" · 试卷":" · 答题卡");
 }
 internal static Rectangle Place(Rectangle app,Rectangle canvas,Rectangle screen,float scale){
  var a=Rectangle.Intersect(app,screen);
  int gap=(int)Math.Ceiling(8*scale),w=(int)Math.Ceiling(306*scale),h=(int)Math.Ceiling(62*scale);
  int min=(int)Math.Ceiling(262*scale);
  int right=a.Right-canvas.Right-2*gap, left=canvas.Left-a.Left-2*gap;
  if(a.Height>=h+gap*2 && Math.Max(right,left)>=min){
   w=Math.Min(w,Math.Max(right,left));
   int x=right>=left?a.Right-gap-w:a.Left+gap;
   int y=Math.Min(a.Bottom-h-gap,Math.Max(a.Top+gap,canvas.Top+gap));
   return new Rectangle(x,y,w,h);
  }
  if(a.Width>=w+2*gap){
   if(canvas.Top-a.Top>=h+gap*2)return new Rectangle(a.Left+(a.Width-w)/2,a.Top+gap,w,h);
   if(a.Bottom-canvas.Bottom>=h+gap*2)return new Rectangle(a.Left+(a.Width-w)/2,a.Bottom-h-gap,w,h);
  }
  throw new Exception("No visible space for the recording indicator outside the canvas. Show the right panel.");
 }
 internal static void PaintStatus(Graphics g,Rectangle rect,Display d){
  float scale=rect.Height/62f;
  g.Clear(Color.FromArgb(30,34,42));
  g.SmoothingMode=SmoothingMode.AntiAlias;
  using(var hi=new SolidBrush(d.Warning?Color.FromArgb(255,188,91):Color.FromArgb(70,223,185)))
  using(var muted=new SolidBrush(Color.FromArgb(205,212,224)))
  using(var rail=new SolidBrush(Color.FromArgb(58,68,82)))
  using(var head=new Font("Microsoft YaHei UI",13f*scale,FontStyle.Bold,GraphicsUnit.Pixel))
  using(var body=new Font("Microsoft YaHei UI",12f*scale,FontStyle.Regular,GraphicsUnit.Pixel))
  using(var align=new StringFormat{Alignment=StringAlignment.Far}){
   g.FillEllipse(hi,12*scale,14*scale,8*scale,8*scale);
   g.DrawString("PS 铅笔  ·  "+d.Title,head,Brushes.White,26*scale,6*scale);
   if(!d.Warning)g.DrawString("Esc 停止",body,muted,rect.Width-10*scale,8*scale,align);
   g.DrawString(d.Label,body,muted,10*scale,32*scale);
   g.DrawString(d.Done+" / "+d.Total+" 笔",body,muted,rect.Width-10*scale,32*scale,align);
   g.FillRectangle(rail,0,rect.Height-3*scale,rect.Width,3*scale);
   g.FillRectangle(hi,0,rect.Height-3*scale,rect.Width*(d.Done/(float)Math.Max(1,d.Total)),3*scale);
  }
 }
 static Thread thread;
 static volatile string failure;
 static volatile bool shutdown;
 static volatile Display latest;
 static volatile int tick;
 static IntPtr owner;
 static float ratio;
 static Rectangle target;
 static readonly ManualResetEvent ready=new ManualResetEvent(false);
 static readonly object sync=new object();
 static Rectangle Target {get{lock(sync)return target;}set{lock(sync)target=value;}}
 internal static void Set(string title,ProgressFile p,bool warning=false){latest=new Display(title,p.Label,p.Done,p.Total,warning);}
 internal static void Begin(IntPtr ps,double[] b,double dpi,ProgressFile p){
  WinRect r;
  if(!GetWindowRect(ps,out r))throw new Exception("Cannot place recording indicator");
  owner=ps;ratio=(float)dpi;
  var view=Rectangle.FromLTRB((int)b[0],(int)b[1],(int)b[2],(int)b[3]);
  Target=Place(Rectangle.FromLTRB(r.L,r.T,r.R,r.B),view,Screen.FromHandle(ps).WorkingArea,ratio);
  Set("自动书写中",p);
  if(thread==null){
   thread=new Thread(Run){IsBackground=true,Name="PS pencil status"};
   thread.SetApartmentState(ApartmentState.STA);thread.Start();
   if(!ready.WaitOne(3000))throw new Exception("Recording indicator timeout");
  }
  Check();
 }
 internal static void Check(){
  if(failure!=null)throw new Exception("Recording indicator: "+failure);
  if(thread!=null&&(!thread.IsAlive||unchecked(Environment.TickCount-tick)>1200))throw new Exception("Recording indicator stopped");
 }
 internal static void Stop(){
  shutdown=true;
  if(thread!=null)thread.Join(1000);
 }
 internal static bool Started {get{return thread!=null&&thread.IsAlive;}}
 static void Run(){
  try{
   SetThreadDpiAwarenessContext(new IntPtr(-4));
   Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException,true);
   using(var panel=new PencilPanel()){Application.Run(panel);}
  }catch(Exception ex){failure=ex.Message;ready.Set();}
 }
 protected override bool ShowWithoutActivation{get{return true;}}
 protected override CreateParams CreateParams{
  get{var c=base.CreateParams;c.ExStyle|=0x08000000|0x80|0x20|0x80000;return c;}
 }
 readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=90};
 Display painted;
 PencilPanel(){
  AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.None;
  StartPosition=FormStartPosition.Manual;ShowInTaskbar=false;TopMost=true;DoubleBuffered=true;
  Text="PS 铅笔 · 书写状态";Opacity=.97;Bounds=Target;
  timer.Tick+=(s,e)=>{
   if(shutdown){Close();return;}
   if(GetForegroundWindow()!=owner){if(Visible)Hide();tick=Environment.TickCount;return;}
   if(!Visible)Show();
   if(Bounds!=Target)Bounds=Target;
   if(!IsWindowVisible(Handle))throw new Exception("Indicator invisible");
   if(painted!=latest)Refresh();
   tick=Environment.TickCount;
  };
 }
 protected override void OnShown(EventArgs e){
  base.OnShown(e);Refresh();tick=Environment.TickCount;timer.Start();ready.Set();
 }
 protected override void OnPaint(PaintEventArgs e){var state=latest;PaintStatus(e.Graphics,ClientRectangle,state);painted=state;}
 protected override void Dispose(bool disposing){if(disposing)timer.Dispose();base.Dispose(disposing);}
}

