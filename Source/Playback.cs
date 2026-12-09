using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

namespace SpireInk {
    static class Native {
        [StructLayout(LayoutKind.Sequential)] public struct XY {
            public int X,Y;
            public XY(int x,int y){ X=x; Y=y; }
        }
        [StructLayout(LayoutKind.Sequential)] public struct Bounds { public int Left,Top,Right,Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct MouseData {
            public int dx,dy;
            public uint data,flags,time;
            public UIntPtr extra;
        }
        [StructLayout(LayoutKind.Sequential)] struct Input { public uint type; public MouseData mouse; }
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out XY p);
        [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr win,out Bounds r);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr win,ref XY p);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(XY p);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd,uint flags);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr win,out int pid);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll",SetLastError=true)] static extern uint SendInput(uint n, ref Input input,int size);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hwnd,int id);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr hwnd,int id,int val);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hwnd,IntPtr z,int x,int y,int w,int h,int flags);
        [DllImport("winmm.dll")] public static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] public static extern uint timeEndPeriod(uint ms);
        public static bool Key(int which) { return (GetAsyncKeyState(which)&0x8000)!=0; }
        public static bool OtherInput() { return Key(1)||Key(2)||Key(4)||Key(16)||Key(17)||Key(18); }
        public static bool Button(bool down) {
            Input i=new Input(); i.mouse.flags=down?8u:16u;
            return SendInput(1,ref i,Marshal.SizeOf(typeof(Input)))==1;
        }
        public static bool IsGame(IntPtr hwnd) {
            if (hwnd==IntPtr.Zero) return false;
            int pid;GetWindowThreadProcessId(hwnd,out pid);
            try {using(var p=Process.GetProcessById(pid))
                return string.Equals(p.ProcessName,"SlayTheSpire2",StringComparison.OrdinalIgnoreCase);
            } catch { return false; }
        }
        public static Rect Client(IntPtr hwnd) {
            Bounds b;var zero=new XY();
            if(!GetClientRect(hwnd,out b)||!ClientToScreen(hwnd,ref zero)) return Rect.Empty;
            return new Rect(zero.X,zero.Y,b.Right,b.Bottom);
        }
        public static bool OnWindow(IntPtr hwnd,XY pt) {
            return GetAncestor(WindowFromPoint(pt),2)==hwnd;
        }
        public static bool Fits(IntPtr hwnd,XY origin,Plan p,int top) {
            Rect r=Client(hwnd);
            return !r.IsEmpty && origin.X>=r.Left+10 && origin.Y>=r.Top+top &&
                origin.X+p.W<r.Right-10 && origin.Y+p.H<r.Bottom-10;
        }
    }

    interface IPen {
        bool Live();
        void Move(int x,int y);
        void Press();
        void Lift();
        void Delay(int ms);
    }
    static class Playback {
        public static void Run(Plan plan,IPen pen) {
            foreach(Point[] stroke in plan.Lines) {
                if(!pen.Live()) throw new OperationCanceledException();
                pen.Move((int)stroke[0].X,(int)stroke[0].Y);
                pen.Delay(plan.Hold);
                if(!pen.Live()) throw new OperationCanceledException();
                try {
                    pen.Press();pen.Delay(plan.Hold);
                    for(int i=1;i<stroke.Length;i++) {
                        if(!pen.Live()) throw new OperationCanceledException();
                        pen.Move((int)stroke[i].X,(int)stroke[i].Y);
                        pen.Delay(plan.Tick);
                    }
                    pen.Delay(plan.Hold);
                } finally { pen.Lift(); }
                pen.Delay(plan.Hold);
            }
        }
    }

    sealed class MousePen : IPen {
        readonly IntPtr target;
        readonly Native.XY origin;
        readonly Rect start;
        readonly Func<bool> cancel;
        Native.XY last;
        bool pressed;
        public MousePen(IntPtr target,Native.XY origin,Native.XY center,Func<bool> cancel) {
            this.target=target;this.origin=origin;this.cancel=cancel;
            start=Native.Client(target);last=center;
        }
        public bool Live() {
            return !cancel() && !Native.Key(0x78) && Native.GetForegroundWindow()==target;
        }
        void Verify() {
            Native.XY pos;
            if(!Live() || Native.Client(target)!=start || !Native.GetCursorPos(out pos) ||
               Math.Abs(pos.X-last.X)>6 || Math.Abs(pos.Y-last.Y)>6 || Native.Key(1)||Native.Key(4))
                throw new OperationCanceledException();
        }
        public void Move(int x,int y) {
            Verify(); var next=new Native.XY(x+origin.X,y+origin.Y);
            if(!Native.OnWindow(target,next) || (!pressed && Native.OtherInput())) throw new OperationCanceledException();
            if(!Native.SetCursorPos(next.X,next.Y)) throw new Exception("Windows refused pointer movement.");
            last=next;
        }
        public void Press() {
            Verify();
            if(Native.OtherInput() || !Native.OnWindow(target,last)) throw new OperationCanceledException();
            if(!Native.Button(true)) throw new Exception("Windows blocked mouse input. Run both apps normally.");
            pressed=true;
        }
        public void Lift() {
            if(!pressed) return;
            if(!Native.Button(false) && !Native.Button(false)) throw new Exception("Right-click once to release the button.");
            pressed=false;
        }
        public void Delay(int ms) {
            var watch=Stopwatch.StartNew();
            while(true) {
                if(!Live()) throw new OperationCanceledException();
                int remaining=ms-(int)watch.ElapsedMilliseconds;
                if(remaining<=0) return;
                Thread.Sleep(Math.Min(remaining,5));
            }
        }
    }
}
