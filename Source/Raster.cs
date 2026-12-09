using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;

namespace SpireInk {
    static partial class Trace {
        public static BitmapSource Open(string path) {
            using(var s=File.OpenRead(path)) {
                var decoder=BitmapDecoder.Create(s,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnDemand);
                var frame=decoder.Frames[0];
                // Copy before closing the source file. Do not pin an imported file.
                var small=Scale(frame);
                var copy=new WriteableBitmap(small);copy.Freeze();return copy;
            }
        }
        public static BitmapSource Scale(BitmapSource src) {
            int w=src.PixelWidth,h=src.PixelHeight;
            if(w<1 || h<1 || (long)w*h>45000000) throw new Exception("Use an image under 45 megapixels.");
            double f=Math.Min(3.0,1280.0/Math.Max(w,h));
            return new FormatConvertedBitmap(new TransformedBitmap(src,new ScaleTransform(f,f)),PixelFormats.Bgra32,null,0);
        }
        static readonly int[] dx={1,1,0,-1,-1,-1,0,1}, dy={0,1,1,1,0,-1,-1,-1};
        // Zhang-Suen thinning, preserving endpoints and single-pixel loops.
        static void Thin(bool[] m,int w,int h,int[] d) {
            var remove=new List<int>();bool changed;var p=new bool[8];
            do {
                changed=false;
                for(int step=0;step<2;step++) {
                    remove.Clear();
                    for(int i=w+1;i<m.Length-w-1;i++) if(m[i]) {
                        int b=0,a=0;
                        for(int k=0;k<8;k++) if(p[k]=m[i+d[k]]) b++;
                        if(b<2||b>6) continue;
                        for(int k=0;k<8;k++) if(!p[k]&&p[(k+1)%8]) a++;
                        if(a!=1)continue;
                        bool e=p[0],s=p[2],west=p[4],north=p[6];
                        if(step==0 ? (north&&e&&s)||(e&&s&&west) : (north&&e&&west)||(north&&s&&west)) continue;
                        remove.Add(i);
                    }
                    foreach(int i in remove) m[i]=false;
                    changed|=remove.Count>0;
                }
            } while(changed);
        }
        internal static void Simplify(List<Point> p,int lo,int hi,double tol,List<Point> result) {
            var ab=p[hi]-p[lo];double sq=ab.LengthSquared,far=tol*tol;int idx=-1;
            for(int i=lo+1;i<hi;i++) {
                double t=(sq==0)?0:Math.Max(0,Math.Min(1,Vector.Multiply(p[i]-p[lo],ab)/sq));
                double dist=(p[i]-(p[lo]+ab*t)).LengthSquared;
                if(dist>far) { far=dist;idx=i; }
            }
            if(idx<0) result.Add(p[hi]);
            else { Simplify(p,lo,idx,tol,result);Simplify(p,idx,hi,tol,result); }
        }
    }
}
