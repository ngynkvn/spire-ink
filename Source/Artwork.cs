using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;

namespace SpireInk {
    // All paths are open pen strokes. A discontinuity always lifts the button.
    sealed class Artwork {
        public List<Point[]> Lines = new List<Point[]>();
        public string Name;
        public Rect Box = Rect.Empty;
        public Artwork(string name) { Name=name; }
        public void Add(IEnumerable<Point> input) {
            var pts=input.ToArray();
            if (pts.Length<2) return;
            foreach (var p in pts) Box.Union(p);
            Lines.Add(pts);
        }

    }

    // A screen-space plan, shared by preview, replay, tests and mouse playback.
    sealed class Plan {
        public readonly List<Point[]> Lines = new List<Point[]>();
        public int W,H,Tick,Hold,Duration,Count;
        public Plan(Artwork img, int size, int speed, bool humanOrder=false) {
            double scale=size/Math.Max(1,Math.Max(img.Box.Width,img.Box.Height));
            W=(int)Math.Ceiling(img.Box.Width*scale);
            H=(int)Math.Ceiling(img.Box.Height*scale);
            Tick=new[]{25,16,10}[speed]; Hold=new[]{45,27,19}[speed];
            double step=new[]{7.0,11.0,15.0}[speed];
            foreach(var src in img.Lines) {
                var line=new List<Point>();
                Point prev=new Point();
                var reduced=new List<Point>{src[0]};
                Trace.Simplify(new List<Point>(src),0,src.Length-1,new[]{.32,.55,.85}[speed]/scale,reduced);
                foreach(Point p in reduced) {
                    Point end=new Point(Math.Round((p.X-img.Box.Left)*scale),Math.Round((p.Y-img.Box.Top)*scale));
                    if(line.Count==0) { line.Add(end);prev=end;continue; }
                    double len=(end-prev).Length;
                    if(len<1) continue;
                    int n=(int)Math.Ceiling(len/step);
                    for(int i=1;i<=n;i++) {
                        Point pt=prev+(end-prev)*((double)i/n);
                        line.Add(new Point(Math.Round(pt.X),Math.Round(pt.Y)));
                    }
                    prev=end;
                }
                if(line.Count<2) continue;
                Count+=line.Count;
                Duration+=4*Hold+Tick*(line.Count-1);
                Lines.Add(line.ToArray());
            }
            if(humanOrder)StrokeOrder.Arrange(Lines,W,H);
        }

        public void Paint(DrawingContext dc,Pen pen,int ms) {
            int t=0;
            foreach(var line in Lines) {
                t+=2*Hold;
                if(ms<t) break;
                int last=Math.Min(line.Length-1,(ms-t)/Tick);
                if(last>0) {
                    var geo=new StreamGeometry();
                    using (var c=geo.Open()) {
                        c.BeginFigure(line[0],false,false);
                        for(int i=1;i<=last;i++) c.LineTo(line[i],true,true);
                    }
                    geo.Freeze();dc.DrawGeometry(null,pen,geo);
                }
                t+=Tick*(line.Length-1)+2*Hold;
            }
        }
    }

}
