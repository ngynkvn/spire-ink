using System;
using System.IO;
using System.Reflection;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace SpireInk {
    sealed class App {
        [STAThread]
        static int Main(string[] args) {
            try {
                var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
                if(args.Length>=3 && args[0]=="--trace"){
                    try{
                        int px=args.Length>3?int.Parse(args[3]):480;
                        int mode=args.Length>4?int.Parse(args[4]):0;
                        int detail=args.Length>5?int.Parse(args[5]):1;
                        if(px<140||px>840||mode<0||mode>2||detail<0||detail>2||File.Exists(args[2]))return 2;
                        Tests.Export(new Plan(Trace.Make(Trace.Open(args[1]),"Input",mode,detail),px,1),args[2]);
                        return 0;
                    }catch{return 1;}
                }
                var main=new App();
                if(args.Length>=2 && args[0]=="--verify") { Tests.Run(main,args[1],new ArraySegment<string>(args,2,args.Length-2));return 0; }
                bool fresh;
                using(var single=new Mutex(true,@"Local\SpireInk.MapPen.1",out fresh)) {
                    if(!fresh){MessageBox.Show("Close the running copy of Spire Ink before launching v2.1.","Spire Ink");return 0;}
                    main.Enable();
                    if(args.Length==1 && File.Exists(args[0])) main.Import(args[0]);
                    app.Run(main.Win);
                }
                return 0;
            } catch(Exception ex) {
                if(args.Length>=2 && args[0]=="--verify") File.WriteAllText(Path.Combine(args[1],"error.txt"),ex.ToString());
                else MessageBox.Show(ex.Message,"Spire Ink");
                return 1;
            }
        }

        public Window Win;
        public Plan Job;
        public Paper Sheet=new Paper();
        public T Find<T>(string n) where T:class { return (T)Win.FindName(n); }
        TextBlock Text(string n) {return Find<TextBlock>(n);}
        void Bind(string n,Action fn){ Find<Button>(n).Click+=delegate{fn();}; }
        Slider size;
        internal Artwork art;
        BitmapSource source;
        string name;
        int mode=0,detail=1;
        PracticePad pad;
        Ghost ghost;
        IntPtr aiming;
        volatile bool stop;
        Thread worker;
        bool prev7,prev8,prev9;
        readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(18)};
        readonly Stopwatch replay=new Stopwatch();
        public App() {
            using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml")) Win=(Window)XamlReader.Load(s);
            Win.Width=Math.Min(Win.Width,SystemParameters.WorkArea.Width*.96);
            Win.Height=Math.Min(Win.Height,SystemParameters.WorkArea.Height*.95);
            Find<Border>("Paper").Child=Sheet;
            size=Find<Slider>("Size");
            size.ValueChanged+=delegate{Build();};
            foreach(var s in new[]{"Slow","Normal","Fast"}) Find<RadioButton>(s).Checked+=delegate{Build();};
            var order=Find<CheckBox>("HumanOrder");
            order.Checked+=delegate{Build();};
            order.Unchecked+=delegate{Build();};
            Bind("Minus",delegate{size.Value-=20;});
            Bind("Plus",delegate{size.Value+=20;});
            Bind("Load",Open);Bind("Paste",Paste);
            Bind("Mode",delegate{mode=(mode+1)%3;ConvertImage();});
            Bind("Detail",delegate{detail=(detail+1)%3;ConvertImage();});
            Bind("Reset",Example);
            Bind("Save",SavePreview);
            Bind("Practice",delegate{
                if(pad!=null){pad.Activate();return;}
                pad=new PracticePad{Owner=Win};
                pad.Closed+=delegate{stop=true;Hide();pad=null;};pad.Show();
            });
            Bind("Replay",delegate{
                if(Job==null)return;
                if(replay.IsRunning) EndReplay();
                else {replay.Restart();Find<Button>("Replay").Content="Skip  ›";}
            });
            Win.AllowDrop=true;
            Win.PreviewDragOver+=delegate(object sender,DragEventArgs e){
                e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;
            };
            Win.Drop+=delegate(object sender,DragEventArgs e){
                string[] files=e.Data.GetData(DataFormats.FileDrop) as string[];
                if(files!=null && files.Length>0) Import(files[0]);
            };
            Win.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
                if(Keyboard.Modifiers!=ModifierKeys.Control)return;
                if(e.Key==Key.V){Paste();e.Handled=true;}
                if(e.Key==Key.O){Open();e.Handled=true;}
            };
            Win.Closing+=delegate{
                timer.Stop();stop=true;Hide();
                if(worker!=null)worker.Join(500);
            };
            Example();
        }
        void Example(){
            // Render an in-memory raster so even the example uses the full importer.
            var drawing=new System.Windows.Media.DrawingVisual();
            using(var dc=drawing.RenderOpen()){
                var center=new Point(320,320);
                dc.DrawRectangle(System.Windows.Media.Brushes.White,null,new Rect(0,0,640,640));
                var pen=Ink.Pen("163032",6);
                dc.DrawEllipse(null,pen,center,86,86);
                for(int i=0;i<12;i++){
                    dc.PushTransform(new System.Windows.Media.RotateTransform(30*i,320,320));
                    dc.DrawLine(pen,new Point(320,211),new Point(320,188));
                    if(i%3==0){
                        dc.DrawEllipse(null,pen,new Point(320,116),49,49);
                        dc.DrawEllipse(null,pen,new Point(320,116),20,20);
                    } else dc.DrawEllipse(null,pen,new Point(320,116),26,26);
                    dc.Pop();
                }
            }
            var bmp=new RenderTargetBitmap(640,640,96,96,System.Windows.Media.PixelFormats.Pbgra32);
            bmp.Render(drawing);source=Trace.Scale(bmp);
            name="Orbit";mode=0;detail=1;ConvertImage();
        }
        void SavePreview(){
            if(Job==null)return;
            var dialog=new SaveFileDialog{FileName="SpireInk-trace.png",Filter="PNG|*.png"};
            if(dialog.ShowDialog(Win)!=true)return;
            try{Tests.Export(Job,dialog.FileName);SetStatus("Saved the current stroke plan.");}
            catch(Exception ex){SetStatus(ex.Message);}
        }
        void Enable(){timer.Tick+=Tick;timer.Start();}
        void SetStatus(string s){
            Text("Status").Text=s;Text("Status").ToolTip=s;
            if(pad!=null) pad.Report(s);
        }
        void EndReplay(){
            replay.Reset();Sheet.Time=int.MaxValue;Sheet.InvalidateVisual();
            Find<Button>("Replay").Content="▷   Replay";
        }
        void Open(){
            var dlg=new OpenFileDialog{Filter="Pictures|*.png;*.jpg;*.jpeg;*.bmp;*.webp;*.gif;*.tif;*.tiff|All files|*.*"};
            if(dlg.ShowDialog(Win)==true) Import(dlg.FileName);
        }
        void Import(string path) {
            try{source=Trace.Open(path);name=Path.GetFileName(path);ConvertImage();}
            catch(Exception){MessageBox.Show(Win,"Could not decode this image. Try a PNG or paste it from a browser. WebP needs the Windows codec.","Spire Ink");}
        }
        void Paste() {
            try{
                if(Clipboard.ContainsFileDropList() && Clipboard.GetFileDropList().Count>0){Import(Clipboard.GetFileDropList()[0]);return;}
                if(!Clipboard.ContainsImage()){SetStatus("Copy an image first, then press Ctrl+V.");return;}
                source=Trace.Scale(Clipboard.GetImage());name="Clipboard";ConvertImage();
            } catch(Exception){SetStatus("Could not paste. Try opening a PNG instead.");}
        }
        void ConvertImage() {
            if(source==null)return;
            Find<Button>("Mode").Content=new[]{"Illustration","Ink","Edges"}[mode]+"  ↻";
            Find<Button>("Detail").Content="Detail   ·   "+new[]{"Low","Medium","High"}[detail];
            try{
                art=Trace.Make(source,name,mode,detail);
                Text("Hint").Text=new[]{"For shaded art and cartoons. Click Illustration to cycle modes.","For black lines on light paper. Click Ink to switch to Edges.","For contrast boundaries. Click Edges to switch to Illustration."}[mode];
            } catch(Exception ex) {art=null;Text("Hint").Text=ex.Message;}
            Build();
        }
        public void Build(){
            Hide();EndReplay();
            Text("FileName").Text=name;
            Text("FileName").ToolTip=name;
            int speed=Find<RadioButton>("Slow").IsChecked==true?0:Find<RadioButton>("Fast").IsChecked==true?2:1;
            int px=(int)size.Value;
            Text("SizeReadout").Text=px+" px";
            bool human=Find<CheckBox>("HumanOrder").IsChecked==true;
            Job=art==null?null:new Plan(art,px,speed,human);
            if(Job!=null&&Job.Lines.Count==0)Job=null;
            Sheet.Job=Job;Sheet.InvalidateVisual();
            Text("Dimensions").Text=Job==null?"":Job.W+" × "+Job.H+" px";
            Text("Stats").Text=Job==null?"No strokes":string.Format("{0} strokes   /   ~{1:0.#} s",Job.Lines.Count,Job.Duration/1000.0);
            Find<Button>("Replay").IsEnabled=Job!=null;
            Find<Button>("Save").IsEnabled=Job!=null;
            Find<Button>("Practice").IsEnabled=Job!=null;
            SetStatus(Job==null?"Change the trace settings or load another image.":human?"Human order on  •  Replay to check the sequence":"Ready  •  Try the practice pad first");
        }
        void Hide(){
            aiming=IntPtr.Zero;
            if(ghost!=null){ghost.Close();ghost=null;}
        }
        void Tick(object sender,EventArgs args) {
            if(replay.IsRunning) {
                Sheet.Time=(int)replay.ElapsedMilliseconds;Sheet.InvalidateVisual();
                if(Sheet.Time>=Job.Duration)EndReplay();
            }
            bool s7=Native.Key(0x76),s8=Native.Key(0x77),s9=Native.Key(0x78);
            bool f7=s7&&!prev7,f8=s8&&!prev8,f9=s9&&!prev9;
            prev7=s7;prev8=s8;prev9=s9;
            if(worker!=null){if(s9)stop=true;return;}
            if(Job==null)return;
            if(ghost==null&&!f7&&!f8)return;
            IntPtr active=Native.GetForegroundWindow();
            bool practice=pad!=null && active==pad.Handle && active!=IntPtr.Zero;
            if(ghost!=null && (f9||s9||f7||active!=aiming)){
                Hide();SetStatus("Preview off  •  F7 to aim again");return;
            }
            if(ghost==null) {
                if(!practice && !Native.IsGame(active)) {
                    if(Win.IsActive)SetStatus("Open the practice pad or switch to the game first.");
                    return;
                }
                if(!f7 || s9) {SetStatus("Press F7 to preview first.");return;}
                aiming=active;ghost=new Ghost(Job);
                SetStatus("Aim with your mouse.    F8  Draw      F9  Cancel");
                f8=false;
            }
            Native.XY center;
            if(!Native.GetCursorPos(out center)){Hide();return;}
            var origin=new Native.XY(center.X-Job.W/2,center.Y-Job.H/2);
            bool fits=Native.Fits(active,origin,Job,practice?pad.TopMargin:12);
            ghost.At(center,fits);
            if(!f8 || !fits || Native.OtherInput()) return;
            Hide();
            if(Native.GetForegroundWindow()!=active || (!practice && !Native.IsGame(active)))return;
            var plan=Job;stop=false;SetStatus("Drawing  •  Hands off the mouse. F9 stops.");
            var pen=new MousePen(active,origin,center,delegate{return stop;});
            worker=new Thread(new ThreadStart(delegate{
                string message="Finished  •  F7 to draw again";
                bool timing=Native.timeBeginPeriod(1)==0;
                try {pen.Delay(110);Playback.Run(plan,pen);}
                catch(OperationCanceledException){message="Stopped  •  F7 to aim again";}
                catch(Exception e){message=e.Message;}
                finally {
                    if(timing)Native.timeEndPeriod(1);
                    if(!Win.Dispatcher.HasShutdownStarted)Win.Dispatcher.BeginInvoke(new Action(delegate{
                        worker=null;SetStatus(message);
                    }));
                }
            }));
            worker.Start();
        }
    }
}
