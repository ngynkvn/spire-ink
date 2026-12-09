using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Globalization;
using System.Collections.Generic;

namespace SpireInk {
    static class Ink {
        public static SolidColorBrush Color(string hex) {
            var b=(SolidColorBrush)new BrushConverter().ConvertFromString("#"+hex);b.Freeze();return b;
        }
        public static Pen Pen(string hex, double width) {
            var p=new Pen(Color(hex),width){LineJoin=PenLineJoin.Round,StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};p.Freeze();return p;
        }
        public static FormattedText Label(string t,double size,string color) {
            return new FormattedText(t,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI Semibold"),size,Color(color),1.0);
        }
    }
    sealed class Paper : FrameworkElement {
        public Plan Job;
        public int Time=int.MaxValue;
        protected override void OnRender(DrawingContext dc) {
            if(Job==null) return;
            var dots=Ink.Color("DCDAC9");double w=ActualWidth,h=ActualHeight;
            for(double y=h/2%18;y<h;y+=18) for(double x=w/2%18;x<w;x+=18)
                dc.DrawEllipse(dots,null,new Point(x,y),.85,.85);
            var tick=Ink.Pen("94A396",1.35);
            for(int i=0;i<4;i++) {
                int dx=i%2==0?1:-1,dy=i<2?1:-1;
                var pt=new Point(dx==1?4:w-4,dy==1?4:h-4);
                dc.DrawLine(tick,pt,pt+new Vector(dx*11,0));
                dc.DrawLine(tick,pt,pt+new Vector(0,dy*11));
            }
            double sc=Math.Min((w-20)/(Job.W+1),(h-20)/(Job.H+1));
            dc.PushTransform(new TranslateTransform((w-Job.W*sc)/2,(h-Job.H*sc)/2));
            dc.PushTransform(new ScaleTransform(sc,sc));
            Job.Paint(dc,Ink.Pen("142F32",3.6),Time);
            dc.Pop();dc.Pop();
        }
    }

    // A non-activating, click-through window. Physical pixels are used for input,
    // and the preview is scaled to the same client area on each monitor.
    sealed class Ghost : Window {
        readonly IntPtr handle;
        readonly Plan job;
        bool valid;
        int pw,ph;
        public Ghost(Plan plan) {
            job=plan;pw=Math.Max(246,plan.W+20);ph=plan.H+56;
            WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;
            Background=Brushes.Transparent;ShowInTaskbar=false;Topmost=true;Focusable=false;
            IsHitTestVisible=false;ShowActivated=false;Width=pw;Height=ph;
            handle=new WindowInteropHelper(this).EnsureHandle();
            Native.SetWindowLong(handle,-20,Native.GetWindowLong(handle,-20)|0x08000000|0x20|0x80);
        }
        public void At(Native.XY pos,bool fits) {
            if(valid!=fits){valid=fits;InvalidateVisual();}
            if(!IsVisible)Show();
            Native.SetWindowPos(handle,new IntPtr(-1),pos.X-pw/2,pos.Y-job.H/2-45,pw,ph,0x10);
        }
        protected override void OnRender(DrawingContext dc) {
            base.OnRender(dc);if(job==null || ActualWidth<1||ActualHeight<1)return;
            dc.PushTransform(new ScaleTransform(ActualWidth/pw,ActualHeight/ph));
            dc.DrawRoundedRectangle(Ink.Color("F0172024"),null,new Rect((pw-240)*.5,2,240,32),6,6);
            string color=valid?"92FFE4":"FF9977";
            var label=Ink.Label(valid?"F8   Draw      /      F9   Cancel":"Move inward or reduce size",14,color);
            dc.DrawText(label,new Point((pw-label.Width)*.5,8));
            dc.PushTransform(new TranslateTransform(pw/2-job.W/2,45));
            job.Paint(dc,Ink.Pen("CE101A20",5.2),int.MaxValue);
            job.Paint(dc,Ink.Pen(color,2.35),int.MaxValue);
            dc.Pop();dc.Pop();
        }
    }

    sealed class PracticePad : Window {
        public IntPtr Handle;
        public readonly Canvas Paper=new Canvas{Background=Ink.Color("F5F0DE"),ClipToBounds=true};
        System.Windows.Shapes.Polyline line;
        public void StartLine(Point at) {
            line=new System.Windows.Shapes.Polyline{Stroke=Ink.Color("143437"),StrokeThickness=3.6,
                StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
            line.Points.Add(at);Paper.Children.Add(line);
        }
        public void AddPoint(Point at) {if(line!=null)line.Points.Add(at);}
        public void EndLine() {line=null;}
        public int TopMargin {
            get {
                var src=PresentationSource.FromVisual(this);
                return src==null?100:(int)Math.Ceiling(src.CompositionTarget.TransformToDevice.M22*80);
            }
        }
        public Action<string> Report;
        public PracticePad() {
            Title="Spire Ink   /   Practice pad";Background=Ink.Color("121619");
            WindowStartupLocation=WindowStartupLocation.CenterScreen;
            Width=Math.Min(SystemParameters.WorkArea.Width*.92,980);
            Height=Math.Min(SystemParameters.WorkArea.Height*.9,790);
            var grid=new Grid();Content=grid;
            grid.RowDefinitions.Add(new RowDefinition{Height=new GridLength(68)});
            grid.RowDefinitions.Add(new RowDefinition());
            var header=new Grid{Margin=new Thickness(20,0,20,0)};grid.Children.Add(header);
            var status=new TextBlock{Text="Aim on the paper.    F7  Preview      F8  Draw      F9  Stop",FontSize=15,
                Foreground=Ink.Color("DAE8E5"),VerticalAlignment=VerticalAlignment.Center};
            Report=delegate(string message){status.Text=message;};
            var clear=new Button{Content="Clear pad",Width=102,Height=34,HorizontalAlignment=HorizontalAlignment.Right,
                Background=Ink.Color("A6F5DB"),BorderThickness=new Thickness(0),FontSize=14,FontWeight=FontWeights.SemiBold};
            header.Children.Add(status);header.Children.Add(clear);
            var paper=Paper;
            Grid.SetRow(paper,1);grid.Children.Add(paper);
            clear.Click+=delegate{paper.Children.Clear();};
            paper.MouseRightButtonDown+=delegate(object s,MouseButtonEventArgs e){
                StartLine(e.GetPosition(paper));paper.CaptureMouse();e.Handled=true;
            };
            paper.MouseMove+=delegate(object s,MouseEventArgs e){
                if(e.RightButton==MouseButtonState.Pressed) AddPoint(e.GetPosition(paper));
            };
            paper.MouseRightButtonUp+=delegate(object s,MouseButtonEventArgs e){
                AddPoint(e.GetPosition(paper));EndLine();paper.ReleaseMouseCapture();e.Handled=true;
            };
            paper.LostMouseCapture+=delegate{EndLine();};
            SourceInitialized+=delegate{Handle=new WindowInteropHelper(this).Handle;};
        }
    }
}
