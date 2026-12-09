using System;
using System.Collections.Generic;
using System.Windows;

namespace SpireInk {
    // Work on sampled pixels, after selection and simplification. Only whole
    // strokes are reordered. In particular, never add an edge across a pen lift.
    static class StrokeOrder {
        sealed class Path {
            internal readonly Point[] Points;
            internal readonly bool Closed;
            internal readonly double Span;
            internal readonly Point Center;
            internal Path(Point[] points) {
                Points=points;
                Closed=points.Length>2 && points[0]==points[points.Length-1];
                var bounds=Rect.Empty;
                foreach(var point in points)bounds.Union(point);
                Center=new Point(bounds.X+bounds.Width*.5,bounds.Y+bounds.Height*.5);
                Span=(bounds.BottomRight-bounds.TopLeft).Length;
            }

            // Open strokes can be reversed. A closed loop can be entered at
            // any existing vertex without changing a single drawn segment.
            internal int Entry(Point cursor) {
                int last=Points.Length-1;
                if(!Closed) return (Points[last]-cursor).LengthSquared <
                    (Points[0]-cursor).LengthSquared ? last : 0;
                int nearest=0;
                for(int i=1;i<last;i++)
                    if((Points[i]-cursor).LengthSquared < (Points[nearest]-cursor).LengthSquared)nearest=i;
                return nearest;
            }

            internal Point[] Orient(int start) {
                if(start==0)return Points;
                if(!Closed){
                    var reversed=(Point[])Points.Clone();
                    Array.Reverse(reversed);
                    return reversed;
                }
                int n=Points.Length-1;
                var rotated=new Point[n+1];
                for(int i=0;i<=n;i++)rotated[i]=Points[(start+i)%n];
                return rotated;
            }

            internal Vector Heading(int start) {
                int last=Points.Length-1,step=Math.Min(3,last);
                int sample=Closed?(start+Math.Min(step,last-1))%last:(start==0?step:last-step);
                return Unit(Points[sample]-Points[start]);
            }
        }

        static Vector Unit(Vector v) {
            if(v.LengthSquared>0)v.Normalize();
            return v;
        }

        internal static double Travel(List<Point[]> lines) {
            double distance=0;
            for(int i=1;i<lines.Count;i++)distance+=(lines[i][0]-lines[i-1][lines[i-1].Length-1]).Length;
            return distance;
        }

        internal static void Arrange(List<Point[]> lines,int width,int height) {
            if(lines.Count<2)return;
            var paths=lines.ConvertAll(points=>new Path(points));
            var route=new List<Point[]>(paths.Count);
            double side=Math.Max(1,Math.Max(width,height));
            Point pen=new Point(width*.32,0);
            Vector heading=new Vector();
            while(paths.Count>0) {
                int winner=0,start=0;
                double best=double.PositiveInfinity;
                for(int i=0;i<paths.Count;i++) {
                    var path=paths[i];
                    int entry=path.Entry(pen);
                    double gap=(path.Points[entry]-pen).Length/side;
                    double span=path.Span/side;
                    double score;
                    if(route.Count==0) {
                        // Establish a major contour. Prefer the upper part of the
                        // drawing when several strokes have comparable extent.
                        score=.32*gap+.15*path.Center.Y/side-span;
                    } else {
                        // Stay in the current region. Locally prefer a flowing
                        // continuation and the main shapes over tiny details.
                        double flow=heading*path.Heading(entry);
                        double locality=Math.Max(0,1-gap/.09);
                        double detail=.033/(1+span*20);
                        score=gap+detail-.023*flow*locality
                            +.042*path.Center.Y/side+.014*path.Center.X/side;
                    }
                    if(score<best){best=score;winner=i;start=entry;}
                }
                var next=paths[winner].Orient(start);
                paths.RemoveAt(winner);
                route.Add(next);
                pen=next[next.Length-1];
                heading=Unit(pen-next[Math.Max(0,next.Length-4)]);
            }
            lines.Clear();
            lines.AddRange(route);
        }
    }
}
