using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media.Imaging;

namespace SpireInk {
    static partial class Trace {
        // 0: multiscale illustration lines, 1: black ink, 2: contrast edges.
        public static Artwork Make(BitmapSource src,string name,int mode,int detail) {
            int w=src.PixelWidth,h=src.PixelHeight,n=w*h;
            if(w<16||h<16)throw new InvalidOperationException("Image is too narrow to trace.");
            byte[] rgba=new byte[n*4];src.CopyPixels(rgba,w*4,0);
            int[] lum=new int[n],blur=new int[n],d=Enumerable.Range(0,8).Select(k=>dx[k]+dy[k]*w).ToArray();
            for(int i=0;i<n;i++){
                int y=(rgba[i*4]*29+rgba[i*4+1]*150+rgba[i*4+2]*77)>>8;
                lum[i]=255-((255-y)*rgba[4*i+3]+127)/255;
            }
            for(int i=w+1;i<n-w-1;i++)
                blur[i]=(lum[i]*16+4*(lum[i-1]+lum[i+1]+lum[i-w]+lum[i+w])+lum[i-1-w]+lum[i+1-w]+lum[i-1+w]+lum[i+1+w]+18)/36;
            int[] score=new int[n];
            if(mode==0){
                int mid=0,dark=0;
                foreach(int v in lum) {if(v<55)dark++;else if(v<212)mid++;}
                if(dark>n/700 && dark<n/3 && mid<n/20)mode=1;
            }
            if(mode==1) {
                int ink=new[]{90,145,190}[detail];
                for(int y=3;y<h-3;y++)for(int x=3;x<w-3;x++){int i=y*w+x;score[i]=blur[i]<ink?120:0;}
            } else {
                // Signed dark ridges: reward agreement across BOTH flanks of a line.
                // Keep one-sided silhouette edges as a separate, suppressed response.
                int[] offsets={2,2*w,2*w+2,2*w-2,4,4*w,3*w+3,3*w-3,
                    4*w+2,4*w-2,2*w+4,2*w-4,7,7*w,5*w+5,5*w-5,3*w+6,3*w-6,6*w+3,6*w-3};
                int[] mag=new int[n],normal=new int[n];
                for(int y=3;y<h-3;y++)for(int x=3;x<w-3;x++){
                    int i=y*w+x;
                    int u=blur[i+2]-blur[i-2],v=blur[i+2*w]-blur[i-2*w];
                    int ax=Math.Abs(u),ay=Math.Abs(v);
                    mag[i]=Math.Max(ax,ay)+3*Math.Min(ax,ay)/8;
                    normal[i]=ay*5<ax*2?1:ax*5<ay*2?w:(u*v>0?w+1:w-1);
                }
                for(int y=4;y<h-4;y++)for(int x=4;x<w-4;x++){
                    int i=y*w+x;
                    int val=0,m=mag[i],k=normal[i];
                    if(m>=mag[i-k] && m>mag[i+k])
                        val=mode==2?m:(m>58?m/2:0);
                    if(mode==0 && x>=7 && y>=7 && x<w-7 && y<h-7){
                        int c=blur[i];
                        for(int r=0;r<offsets.Length;r++) {
                            int z=offsets[r],a=blur[i-z]-c,b=blur[i+z]-c;
                            int q=Math.Min(a,b);
                            if(q<=0)continue;
                            q+=Math.Min(q,Math.Abs(a-b)/4);
                            if(r>=12)q=q*3/4;
                            if(q>val)val=q;
                        }
                    }
                    score[i]=val;
                }
            }
            int hi=(mode==2?new[]{102,66,38}:new[]{43,29,19})[detail];
            int lo=(mode==2?new[]{47,26,14}:new[]{18,11,8})[detail];
            var mask=Hysteresis(score,d,lo,hi);
            Stroke outline=mode==0?Outside(blur,w,h,d,mask):null;
            Thin(mask,w,h,d);
            var lines=Walk(mask,score,d,w,detail);
            if(outline!=null)lines.Add(outline);
            var art=Assemble(lines,name,detail,Math.Max(w,h));
            if(mode==0) Accents(art,blur,w,h,detail);
            return art;
        }
        // Follow a closed foreground boundary on plain light backgrounds.
        // Moore traversal preserves corners that a skeleton can turn into spurs.
        static Stroke Outside(int[] gray,int w,int h,int[] d,bool[] mask){
            int n=w*h,white=0,total=0;
            for(int i=0;i<n;i++){
                int x=i%w,y=i/w;
                if(x<3||y<3||x>=w-3||y>=h-3)continue;
                if(x==3||y==3||x==w-4||y==h-4){total++;if(gray[i]>239)white++;}
            }
            if(white<total*.98)return null;
            var group=new int[n];int id=0,largest=0,start=-1;
            int[] queue=new int[n];
            for(int i=3*w;i<n-3*w;i++){
                if(i%w<3||i%w>=w-3||gray[i]>219||group[i]!=0)continue;
                int count=1;group[i]=i;queue[0]=i;
                for(int j=0;j<count;j++)foreach(int v in d){
                    int t=queue[j]+v;
                    if(group[t]!=0||gray[t]>219||t<3*w||t>=n-3*w||t%w<3||t%w>=w-3)continue;
                    queue[count++]=t;group[t]=i;
                }
                if(count>largest){largest=count;start=id=i;}
            }
            if(largest<n*.035||largest>n*.90)return null;
            var line=new Stroke();int current=start,back=4;
            var boundary=new List<int>();
            do {
                int k=back;
                for(int z=0;z<8;z++){k=(k+1)%8;if(group[current+d[k]]==id)break;}
                if(group[current+d[k]]!=id||boundary.Count>=n/2)return null;
                boundary.Add(current);
                line.P.Add(new Point(current%w,current/w));
                current+=d[k];back=(k+((k&1)==1?5:6))%8;
            }while(current!=start);
            if(boundary.Count<Math.Min(w,h))return null;
            line.P.Add(line.P[0]);line.Length=boundary.Count;line.Energy=110*line.Length;
            int radius=Math.Max(3,Math.Max(w,h)/155);
            foreach(int i in boundary){
                int x=i%w,y=i/w;
                if(x<=radius||x>=w-radius-1||y<=radius||y>=h-radius-1)return null;
            }
            foreach(int i in boundary)
                for(int y=-radius;y<=radius;y++)Array.Clear(mask,i+y*w-radius,2*radius+1);
            return line;
        }
        // Compact dark marks often collapse to a few skeleton pixels. Measure
        // radial contrast at multiple scales before discarding their area.
        sealed class Spot {public int X,Y,R; public double Score;}
        static void Accents(Artwork art,int[] gray,int w,int h,int detail){
            int m=Math.Min(w,h);if(m<130)return;
            var spots=new List<Spot>();
            for(int r=Math.Max(4,m/160);r<=Math.Max(w,h)/46;r+=(r+1)/2){
                int[] inside=new int[16],outside=new int[16],ring=new int[16];
                for(int k=0;k<16;k++){
                    double x=Math.Cos(Math.PI*k/8),y=Math.Sin(Math.PI*k/8);
                    inside[k]=(int)Math.Round(x*r*.66)+w*(int)Math.Round(y*r*.66);
                    ring[k]=(int)Math.Round(x*r*1.25)+w*(int)Math.Round(y*r*1.25);
                    outside[k]=(int)Math.Round(x*r*2.15)+w*(int)Math.Round(y*r*2.15);
                }
                int b=3*r,step=Math.Max(2,r/4);
                for(int y=b;y<h-b;y+=step)for(int x=b;x<w-b;x+=step){
                    int i=x+w*y;if(gray[i]>110)continue;
                    int core=0,light=0,edge=0,bright=0;
                    for(int k=0;k<16;k++){core+=gray[i+inside[k]];light+=gray[i+outside[k]];edge+=gray[i+ring[k]];}
                    core/=16;light/=16;edge/=16;
                    if(core>110||light-core<60||edge-core<16)continue;
                    for(int k=0;k<16;k++)if(gray[i+outside[k]]>core+40)bright++;
                    if(bright<12 || outside.Count(o=>gray[i+o]>246)>3)continue;
                    int min=256,max=0;
                    for(int k=0;k<16;k++){min=Math.Min(min,gray[i+inside[k]]);max=Math.Max(max,gray[i+ring[k]]);}
                    if(core>83||min>56||max<138||light<125||light-core<88)continue;
                    spots.Add(new Spot{X=x,Y=y,R=r,Score=(light-core+.35*(edge-core))*Math.Pow(r,.18)});
                }
            }
            var chosen=new List<Spot>();
            foreach(var s in spots.OrderByDescending(v=>v.Score)){
                if(s.Score<210 || (chosen.Count>0 && s.Score<.855*chosen[0].Score))break;
                if(chosen.Any(o=>Math.Sqrt((o.X-s.X)*(o.X-s.X)+(o.Y-s.Y)*(o.Y-s.Y))<2.6*Math.Max(o.R,s.R)))continue;
                chosen.Add(s);
                // Short parallel runs follow the measured dark area, clipped at actual highlights.
                var points=new List<Point>();int rad=Math.Max(3,(int)(s.R*.76));
                int cutoff=Math.Min(144,gray[s.X+s.Y*w]+64);
                for(int y=s.Y-rad;y<=s.Y+rad;y+=Math.Max(3,rad/3)){
                    int l=s.X,r=s.X;
                    int half=(int)Math.Round(Math.Sqrt(rad*rad-(y-s.Y)*(y-s.Y)));
                    if(gray[y*w+l]>cutoff)continue;
                    while(l>s.X-half&&gray[y*w+l-1]<cutoff)l--;
                    while(r<s.X+half&&gray[y*w+r+1]<cutoff)r++;
                    if(r-l<3)continue;
                    bool rev=points.Count%4==2;
                    points.Add(new Point(rev?r:l,y));points.Add(new Point(rev?l:r,y));
                }
                if(points.Count>=4)art.Add(points);if(chosen.Count>=new[]{4,8,14}[detail])break;
            }
        }
        static bool[] Hysteresis(int[] score,int[] d,int lo,int hi) {
            bool[] bit=new bool[score.Length];int[] work=new int[score.Length];int count=0;
            for(int i=0;i<score.Length;i++)if(score[i]>=hi){bit[i]=true;work[count++]=i;}
            for(int k=0;k<count;k++){
                int i=work[k];
                foreach(int v in d)if(!bit[i+v] && score[i+v]>=lo){bit[i+v]=true;work[count++]=i+v;}
            }
            return bit;
        }

        sealed class Stroke {
            public List<Point> P=new List<Point>();
            public double Energy,Length,Space;
            public double Weight { get {return (Length+Space)*(.55+Math.Min(1.4,Energy/Math.Max(1,P.Count)/65));} }
            public Point End(int e){return P[e==0?0:P.Count-1];}
            public Vector Direction(int e) {
                int i=Math.Min(P.Count-1,9);
                var v=End(e)-P[e==0?i:P.Count-i-1]; if(v.Length>0)v.Normalize();return v;
            }
        }
        static List<Stroke> Walk(bool[] mask,int[] score,int[] d,int w,int detail) {
            int n=mask.Length;var links=new byte[n];var degree=new byte[n];
            for(int i=0;i<n;i++) if(mask[i]) for(int k=0;k<8;k++) {
                if(!mask[i+d[k]])continue;
                if((k&1)!=0 && (mask[i+d[k-1]]||mask[i+d[(k+1)%8]]))continue;
                links[i]|=(byte)(1<<k);degree[i]++;
            }
            var paths=new List<Stroke>();
            // Prefer open tips, then solve remaining junctions and loops.
            for(int pass=0;pass<3;pass++)for(int i=0;i<n;i++) {
                if(links[i]==0 || (pass==0&&degree[i]!=1) || (pass==1&&degree[i]<3))continue;
                while(links[i]!=0){
                    int j=i;var line=new Stroke();
                    line.P.Add(new Point(i%w,i/w));line.Energy=score[i];
                    do {
                        int best=-1;double quality=-2;
                        Vector incoming=line.P[line.P.Count-1]-line.P[Math.Max(0,line.P.Count-9)];
                        if(incoming.Length>0)incoming.Normalize();
                        for(int k=0;k<8;k++)if((links[j]&(1<<k))!=0){
                            int z=j+d[k],previous=j;
                            if(degree[j]>2)for(int t=0;t<7 && degree[z]==2;t++){
                                int next=-1;
                                for(int l=0;l<8;l++) if((links[z]&(1<<l))!=0 && z+d[l]!=previous){next=z+d[l];break;}
                                if(next<0)break; previous=z;z=next;
                            }
                            Vector dir=new Point(z%w,z/w)-line.P[line.P.Count-1];
                            if(dir.Length>0)dir.Normalize();
                            double q=incoming*dir;
                            if(q>quality){quality=q;best=k;}
                        }
                        if(best<0 || (quality<-.3 && degree[j]>2 && line.P.Count>3))break;
                        links[j]&=(byte)~(1<<best);j+=d[best];links[j]&=(byte)~(1<<((best+4)%8));
                        line.P.Add(new Point(j%w,j/w));line.Energy+=score[j];
                        line.Length+=1+(best&1)*.4142;
                    }while(j!=i&&links[j]!=0);
                    if(line.P.Count>=4 && line.Length>=4){
                        if(degree[i]==1 && degree[j]==1 && line.Length<=80){
                            // A small, isolated mark can be the only feature in an otherwise blank patch.
                            int close=0;var mid=line.P[line.P.Count/2];
                            int span=Math.Min(24,Math.Max(w,n/w)/48);
                            for(int y=Math.Max(0,(int)mid.Y-span);y<=Math.Min(n/w-1,(int)mid.Y+span);y++)
                                for(int x=Math.Max(0,(int)mid.X-span);x<=Math.Min(w-1,(int)mid.X+span);x++)
                                    if(mask[y*w+x])close++;
                            line.Space=close-line.P.Count<18?82:16;
                        }
                        paths.Add(line);
                    }
                }
            }
            return paths;
        }
        sealed class Join {public int A,B;public double Cost;}
        static List<Stroke> Stitch(List<Stroke> src,double gap) {
            // Endpoint graph. Spatial buckets bound matching on noisy photographs.
            var cells=new Dictionary<int,List<int>>();var pairs=new List<Join>();
            int n=2*src.Count;
            for(int a=0;a<n;a++) {
                var l=src[a/2];var p=l.End(a&1);
                if((l.P[0]-l.P[l.P.Count-1]).Length<2)continue;
                int cx=(int)(p.X/gap)+1,cy=(int)(p.Y/gap)+1;
                var dir=l.Direction(a&1);List<int> near;
                for(int y=cy-1;y<=cy+1;y++)for(int x=cx-1;x<=cx+1;x++) {
                    if(!cells.TryGetValue(y*4096+x,out near))continue;
                    foreach(int b in near){
                        if(a/2==b/2)continue;
                        var r=src[b/2];var v=r.End(b&1)-p;double distance=v.Length;
                        if(distance>gap)continue;
                        var back=r.Direction(b&1);double align=-(dir*back);
                        if(align<.44)continue;
                        if(distance>0)v/=distance;
                        double forward=dir*v,reverse=-(back*v);
                        if(distance>2.5&&(forward<.48||reverse<.48))continue;
                        if(distance>6&&(forward<.75||reverse<.75||align<.70))continue;
                        pairs.Add(new Join{A=a,B=b,Cost=distance+(1-align)*6+(distance>2.5?(2-forward-reverse)*4:0)});
                    }
                }
                if(!cells.TryGetValue(cy*4096+cx,out near))cells[cy*4096+cx]=near=new List<int>();
                near.Add(a);
            }
            var mate=Enumerable.Repeat(-1,n).ToArray();
            foreach(var pair in pairs.OrderBy(j=>j.Cost)){
                if(mate[pair.A]!=-1||mate[pair.B]!=-1)continue;
                mate[pair.A]=pair.B;mate[pair.B]=pair.A;
            }
            var taken=new bool[src.Count];var output=new List<Stroke>();
            for(int pass=0;pass<2;pass++)for(int a=0;a<n;a++){
                if(taken[a/2]||(pass==0&&mate[a]>=0))continue;
                var result=new Stroke();int j=a;
                while(j>=0&&!taken[j/2]){
                    var next=src[j/2];taken[j/2]=true;
                    if((j&1)!=0)next.P.Reverse();
                    result.P.AddRange(next.P);result.Energy+=next.Energy;result.Length+=next.Length;result.Space=Math.Max(result.Space,next.Space);
                    j=mate[j^1];
                }
                if(j==a)result.P.Add(result.P[0]);
                output.Add(result);
            }
            return output;
        }
        static Artwork Assemble(List<Stroke> input,string name,int detail,int maxSide) {
            double scale=Math.Max(.5,maxSide/1280.0);
            var joined=Stitch(input,Math.Max(5,scale*14));
            int limit=new[]{58,112,160}[detail];
            double minLength=scale*new[]{22,10,7}[detail],tol=scale*new[]{2.8,2.0,1.45}[detail];
            var result=new Artwork(name);
            foreach(var s in joined.Where(t=>t.Length>=minLength).OrderByDescending(t=>t.Weight).Take(limit)) {
                var p=s.P;var smoothed=new List<Point>{p[0]};
                for(int j=1;j<p.Count-1;j++){
                    int r=Math.Min(6,Math.Min(j,p.Count-1-j));Vector mean=new Vector();double wt=0;
                    for(int k=-r;k<=r;k++){
                        int a=r+1-Math.Abs(k);wt+=a;mean+=(Vector)p[j+k]*a;
                    }
                    smoothed.Add((Point)(mean/wt));
                }
                smoothed.Add(p[p.Count-1]);
                var line=new List<Point>{smoothed[0]};Simplify(smoothed,0,smoothed.Count-1,tol,line);
                if(line.Count==2&&(line[0]-line[1]).Length<4)continue;
                // Cut corners gently, holding the actual line ends and hard cusps.
                var curve=new List<Point>{line[0]};
                for(int i=1;i<line.Count-1;i++){
                    var a=line[i-1]-line[i];var b=line[i+1]-line[i];
                    if(a*b>0.18*a.Length*b.Length){curve.Add(line[i]);continue;}
                    curve.Add(line[i]+a*Math.Min(.27,7/Math.Max(1,a.Length)));
                    curve.Add(line[i]+b*Math.Min(.27,7/Math.Max(1,b.Length)));
                }
                curve.Add(line[line.Count-1]);result.Add(curve);
            }
            if(result.Lines.Count==0)throw new Exception("No lines found. Try a different mode or more detail.");
            return result;
        }
    }
}
