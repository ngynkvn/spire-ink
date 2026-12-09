using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Text;
using System.Linq;
using System.Runtime.InteropServices;

namespace SpireInk {
    static class Tests {
        public static void Export(Plan p,string filename) {
            var v=new DrawingVisual();
            using(var dc=v.RenderOpen()) {
                dc.DrawRectangle(Brushes.White,null,new Rect(0,0,p.W+40,p.H+40));
                dc.PushTransform(new TranslateTransform(20,20));
                p.Paint(dc,Ink.Pen("142F32",3.6),int.MaxValue);dc.Pop();
            }
            Save(Render(v,p.W+40,p.H+40),filename);
        }
        sealed class PadDriver : IPen {
            public PracticePad pad;
            Point pos;
            public bool Live(){return true;}
            public void Delay(int ms){}
            public void Move(int x,int y){pos=new Point(x+30,y+20);pad.AddPoint(pos);}
            public void Press(){pad.StartLine(pos);}
            public void Lift(){pad.EndLine();}
        }
        sealed class Recorder : IPen {
            public int elapsed,downs,ups,moves,abort=int.MaxValue,fail=int.MaxValue;
            public bool held;
            public Plan p;
            public bool Live(){return moves<abort;}
            public void Move(int x,int y) {
                Require(x>=0&&y>=0&&x<=p.W&&y<=p.H,"out of range");
                if(++moves==fail) throw new IOException();
            }
            public void Delay(int ms){elapsed+=ms;}
            public void Press(){Require(!held,"double press");held=true;downs++;}
            public void Lift(){Require(held,"double release");held=false;ups++;}
        }
        static void Require(bool condition,string message){if(!condition) throw new Exception(message);}
        static void Save(BitmapSource b,string dest) {
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(b));
            using(var s=File.Create(dest))encoder.Save(s);
        }
        static RenderTargetBitmap Render(Visual v,int w,int h) {
            var r=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);r.Render(v);return r;
        }
        public static void Run(App a,string dest) {
            var report=new StringBuilder();
            var art=a.art;
            var plan=a.Job;
            report.AppendFormat("Raster sample  {0} x {1} px, {2} strokes, {3} points, {4} ms planned\n",plan.W,plan.H,plan.Lines.Count,plan.Count,plan.Duration);
            Require(plan.Lines.Count>10 && plan.W>=385 && plan.H==480,"raster sample");
            foreach(int size in new[]{140,360,840}) for(int speed=0;speed<=2;speed++){
                var p=new Plan(art,size,speed);
                var pen=new Recorder{p=p};Playback.Run(p,pen);
                Require(!pen.held && pen.downs==p.Lines.Count && pen.downs==pen.ups && pen.elapsed==p.Duration && pen.moves==p.Count,"schedule");
                for(int k=0;k<p.Count;k++) {
                    var stopped=new Recorder{p=p,abort=k};
                    try {Playback.Run(p,stopped);throw new Exception("abort ignored");} catch(OperationCanceledException){}
                    Require(!stopped.held && stopped.downs==stopped.ups,"abort leaked button");
                }
                var failed=new Recorder{p=p,fail=4};
                try{Playback.Run(p,failed);throw new Exception("missing fault");}catch(IOException){}
                Require(!failed.held && failed.ups==1,"error leaked button");
            }
            report.AppendLine("PASS 9 plans, bounds, timings, release at every interruption, simulated input failure");
            var ui=(FrameworkElement)a.Win.Content;
            a.Win.Content=null;
            var frame=new Border {Background=a.Win.Background,Child=ui,Resources=a.Win.Resources};
            System.Windows.Documents.TextElement.SetForeground(frame,a.Win.Foreground);
            System.Windows.Documents.TextElement.SetFontFamily(frame,a.Win.FontFamily);
            frame.Measure(new Size(876,594));frame.Arrange(new Rect(0,0,876,594));frame.UpdateLayout();
            Save(Render(frame,876,594),Path.Combine(dest,"UI.png"));
            plan=new Plan(art,360,1);
            var v=new DrawingVisual();
            using(var dc=v.RenderOpen()) {
                dc.DrawRectangle(Brushes.White,null,new Rect(0,0,400,400));
                dc.PushTransform(new TranslateTransform(20,20));
                plan.Paint(dc,Ink.Pen("142F32",3.6),int.MaxValue);dc.Pop();
            }
            string file=Path.Combine(dest,"plan.png");
            Save(Render(v,400,400),file);
            var src=Trace.Open(file);
            for(int mode=0;mode<3;mode++) for(int detail=0;detail<3;detail++){
                var result=Trace.Make(src,"fixture",mode,detail);
                var p=new Plan(result,360,1);
                Require(p.Lines.Count>5 && p.W>300 && p.H>300,"raster import");
                var pen=new Recorder{p=p};Playback.Run(p,pen);
                report.AppendFormat("PASS raster roundtrip mode={0} detail={1}, {2} strokes\n",mode,detail,p.Lines.Count);
            }
            var blank=BitmapSource.Create(40,40,96,96,PixelFormats.Bgra32,null,new byte[40*40*4],160);
            bool empty=false; try{Trace.Make(blank,"blank",0,1);}catch(Exception ex){empty=ex.Message.StartsWith("No lines");}
            Require(empty,"transparent image should yield no strokes");
            Require(!Native.IsGame(IntPtr.Zero),"no target");
            var pad=new PracticePad();
            Playback.Run(plan,new PadDriver{pad=pad});
            var paper=pad.Paper;
            Require(paper.Children.Count==plan.Lines.Count,"pad stroke count");
            for(int i=0;i<plan.Lines.Count;i++){
                var points=((System.Windows.Shapes.Polyline)paper.Children[i]).Points;
                Require(points.Count==plan.Lines[i].Length,"pad sampled points");
                for(int j=0;j<points.Count;j++)
                    Require(points[j]==plan.Lines[i][j]+new Vector(30,20),"pad position");
            }
            paper.Measure(new Size(400,400));paper.Arrange(new Rect(0,0,400,400));paper.UpdateLayout();
            Save(Render(paper,400,400),Path.Combine(dest,"pad.png"));
            report.AppendLine("PASS simulated practice playback including every pen lift and coordinate");
            var ghost=new Ghost(plan);ghost.Close();pad.Close();
            report.AppendLine("PASS transparent rejection, window guard, UI layout, practice and preview construction");
            File.WriteAllText(Path.Combine(dest,"results.txt"),report.ToString());
        }
    }
}
