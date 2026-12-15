using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;

partial class Pencil {
 // Speeds in physical screen pixels per second. An arc-length clock keeps point
 // density from controlling the hand. Ease once per stroke, not at every sample.
 struct Tip {
  internal double X,Y;
  internal Tip(double x,double y){X=x;Y=y;}
  internal PointF Float(){return new PointF((float)X,(float)Y);}
  internal double Dist(Tip q){double x=X-q.X,y=Y-q.Y;return Math.Sqrt(x*x+y*y);}
  internal Tip To(Tip q,double t){return new Tip(X+(q.X-X)*t,Y+(q.Y-Y)*t);}
 }
 static string vtoken;
 static object vspec;
 static Tip Pixel(double[] pt,double dpi){
  return new Tip(b[0]+(pt[0]-b[8])*dpi/b[4],b[1]+(pt[1]-b[9])*dpi/b[7]);
 }
 static double Ease(double u){return u*u*(3-2*u);}
 static Tip At(Tip[] path,double[] lengths,double d){
  if(d<=0)return path[0];
  if(d>=lengths[lengths.Length-1])return path[path.Length-1];
  int k=Array.BinarySearch(lengths,d);
  if(k>=0)return path[k];
  k=~k;
  return path[k-1].To(path[k],(d-lengths[k-1])/(lengths[k]-lengths[k-1]));
 }
 static List<Tip> Motion(Tip[] path,double pace,bool lifted){
  double[] arc=new double[path.Length];
  for(int i=1;i<path.Length;i++)arc[i]=arc[i-1]+path[i].Dist(path[i-1]);
  double length=arc[arc.Length-1];
  var seq=new List<Tip>();
  if(length<.01){seq.Add(path[path.Length-1]);return seq;}
  // 200 Hz, with symmetric acceleration limits and anticipation of tight turns.
  double peak=lifted?Math.Min(11,6.5*pace):Math.Min(5.5,2.6*pace);
  double ramp=Math.Min(length*.4,lifted?40:18);
  double d=0;
  while(d<length){
   double edge=Math.Min(1,Math.Min(d+.25,length-d+.25)/ramp);
   double step=peak*Math.Sqrt(edge);
   if(!lifted){
    var a=At(path,arc,d-11);var z=At(path,arc,d+11);
    double span=Math.Min(d,11)+Math.Min(length-d,11);
    double straight=Math.Min(1,a.Dist(z)/span);
    step*=.55+.45*straight;
   }
   d=Math.Min(length,d+Math.Max(.06,step));
   seq.Add(At(path,arc,d));
  }
  // Short accents still have a readable start and finish.
  int min=lifted?4:Math.Max(8,(int)(16/pace));
  if(seq.Count<min){
   seq.Clear();
   for(int i=1;i<=min;i++)seq.Add(At(path,arc,length*Ease((double)i/min)));
  }
  return seq;
 }
 static int sent=0;
 static void Travel(List<Tip> seq,bool lifted){
  double due=Now();
  foreach(var pt in seq){
   due+=5;
   double dt=due-Now();
   if(dt>0)Pause(dt);
   // Do not compress missed events into a burst after a Photoshop stall.
   if(Now()>due+1)due=Now();
   if(lifted&&GetAsyncKeyState(1)<0)throw new Exception("Mouse already down");
   int x=(int)Math.Round(pt.X),y=(int)Math.Round(pt.Y);
   if(!lifted&&(x!=prevX||y!=prevY))sent++;
   Move(x,y);
  }
 }
 static object SpecWithSize(object spec,double size){
  var d=new Dictionary<string,object>();
  foreach(var p in spec.GetType().GetProperties())d[p.Name]=p.GetValue(spec,null);
  d["size"]=size;
  return d;
 }
 // Draw one connected polyline with the current brush size.
 static void GlideUniform(Tip[] pts,double pace){
  foreach(var pt in pts)Target((int)Math.Round(pt.X),(int)Math.Round(pt.Y));
  var frames=Motion(pts,pace,false);
  Guard();Confirm(3);
  Require(GetAsyncKeyState(1)>=0,"Mouse already down");
  var cur=ReadPointer();
  var start=pts[0];
  // Only interpolate in the verified viewport. Outside it, enter pen-up.
  double hx=cur.X-start.X,hy=cur.Y-start.Y;
  double hover=Math.Sqrt(hx*hx+hy*hy);
  if(hover>1.0&&cur.X>=b[0]+8&&cur.X<=b[2]-13&&cur.Y>=b[1]+8&&cur.Y<=b[3]-14)
   Travel(Motion(new[]{new Tip(cur.X,cur.Y),start},speed,true),true);
  else if(hover>0.01) Move((int)Math.Round(start.X),(int)Math.Round(start.Y));
  Pause(10);Guard();Confirm(2);Target(prevX,prevY);
  Require(GetAsyncKeyState(1)>=0,"Mouse already down");
  Send(2,0,0);held=true;
  try{
   Pause(6);
   Travel(frames,false);Pause(8);Guard();Confirm(4);
  }finally{Up();}
  Pause(14);
 }
 static double QWidth(double w){return Math.Max(1,Math.Min(2000,Math.Round(w*2)/2));}
 static void GlideVariable(double[][] path,Tip[] pts,double pace){
  int n=path.Length;
  double[] wt=new double[n];
  double last=0;
  for(int i=0;i<n;i++){if(path[i].Length>=3)last=path[i][2];wt[i]=last;}
  if(last<=0||vtoken==null){GlideUniform(pts,pace);return;}
  int s=0,seg=0;
  long brushMs=0,drawMs=0;
  double q=QWidth(wt[0]);
  for(int i=1;i<=n;i++){
   if(i<n&&Math.Abs(QWidth(wt[i])-q)<1e-9)continue;
   int e=i-1;
   var swv=Stopwatch.StartNew();
   string actual=CallPaint("brush",vtoken,SpecWithSize(vspec,q));
   brushMs+=swv.ElapsedMilliseconds;
   Console.WriteLine("VARSEG "+seg+" "+q.ToString("0.0",System.Globalization.CultureInfo.InvariantCulture)+"px");
   var segPts=new Tip[e-s+1];
   Array.Copy(pts,s,segPts,0,e-s+1);
   var swg=Stopwatch.StartNew();
   GlideUniform(segPts,pace);
   drawMs+=swg.ElapsedMilliseconds;
   seg++;
   if(i==n)break;
   s=e;q=QWidth(wt[i]);
  }
  Console.WriteLine("TIMING segs="+seg+" brush="+brushMs+"ms draw="+drawMs+"ms");
 }
 static void GlideStroke(double[][] path,double pace,double dpi){
  var pts=Array.ConvertAll(path,p=>Pixel(p,dpi));
  bool variable=false;
  for(int i=0;i<path.Length;i++)if(path[i].Length>=3){variable=true;break;}
  if(variable)GlideVariable(path,pts,pace);
  else GlideUniform(pts,pace);
 }
}
