// Compile the real walking and watching logic against this fake desktop. No shell bootstrap,
// operating-system window handles, input sampling or on-disk preferences.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Media;

namespace MacShell
{
    struct RECT
    {
        public int Left, Top, Right, Bottom;
        public int Width => Right - Left;
        public int Height => Bottom - Top;
    }
    struct POINT { public int X, Y; }
    sealed class MikuVideo
    {
        internal static VideoTarget Sample;
        internal static int Calls;
        internal static MonitorInfo LastMonitor;
        internal VideoTarget Read(MonitorInfo monitor, double now)
        {
            ++Calls;
            LastMonitor=monitor;
            return Sample;
        }
    }
    class MonitorInfo
    {
        public bool Primary;
        public double Scale;
        public IntPtr Handle;
        public string Device;
        public RECT Bounds, Work;
        public MonitorInfo(int id=1, int x=0, int y=0, int width=1920, int height=1080, double scale=1, int inset=0)
        {
            Primary=id==1; Device=@"\\.\DISPLAY"+id; Handle=new IntPtr(19+id); Scale=scale;
            Bounds=new RECT { Left=x, Top=y, Right=x+width, Bottom=y+height };
            Work=new RECT { Left=x+inset, Top=y+inset, Right=x+width-inset, Bottom=y+height-inset };
        }
        public static MonitorInfo[] Screens = { new MonitorInfo() };
        public static List<MonitorInfo> All() => new List<MonitorInfo>(Screens);
    }
    static class Shell
    {
        public static bool Full;
        static string fullDevice;
        public static event Action FullscreenChanged;
        public static event Action DisplaysChanged;
        public static bool IsFullscreen(MonitorInfo m) => Full || (m!=null && m.Device==fullDevice);
        public static bool Cloaked(IntPtr h) => false;
        public static void Displays(params MonitorInfo[] screens)
        {
            MonitorInfo.Screens=screens;
            DisplaysChanged?.Invoke();
        }
        public static void FullscreenOn(MonitorInfo monitor)
        {
            fullDevice=monitor?.Device;
            FullscreenChanged?.Invoke();
        }
        public static void ChangeScreen(bool full)
        {
            Full = full;
            FullscreenChanged?.Invoke();
            DisplaysChanged?.Invoke();
        }
    }

    // These names shadow the two WPF types inside the test executable only.
    // The note can draw into memory, but an actual Window cannot be created.
    sealed class Window
    {
        public static Window Current;
        public string Title;
        public WindowStyle WindowStyle;
        public ResizeMode ResizeMode;
        public WindowStartupLocation WindowStartupLocation;
        public bool AllowsTransparency, Focusable, IsHitTestVisible, ShowActivated, Topmost, ShowInTaskbar, IsVisible;
        public double Width, Height;
        public Brush Background;
        public object Content;
        public event EventHandler SourceInitialized;
        bool initialized;

        public Window() { Current = this; }
        public void Init()
        {
            if (initialized) return;
            initialized = true;
            SourceInitialized?.Invoke(this, EventArgs.Empty);
        }
        public void Show() { IsVisible = true; }
        public void Hide() { IsVisible = false; }
        public void Close() { IsVisible = false; Current = null; }
    }
    sealed class WindowInteropHelper
    {
        readonly Window window;
        public WindowInteropHelper(Window window) { this.window = window; }
        public IntPtr Handle => new IntPtr(22);
        public IntPtr EnsureHandle() { window.Init(); return Handle; }
    }

    static class Log
    {
        public static bool Test => true;
        public static void Error(string where, Exception error) { throw new Exception(where, error); }
    }
    static class DockNative
    {
        public static short GetAsyncKeyState(int key) { throw new Exception("Input must not be sampled"); }
    }
    static class Native
    {
        public static uint Pid = 111;
        public static RECT ForegroundRect;
        public static bool Minimized, Refuse, ClickThrough, Hidden, Crossing;
        public static readonly List<int> Commands = new List<int>();
        public const uint SWP_NOACTIVATE = 16, SWP_NOZORDER = 4;
        public const int GWL_EXSTYLE = -20, SW_SHOWNOACTIVATE = 4;

        public static void MakeOverlay(IntPtr h, bool transparent) { ClickThrough = transparent; }
        public static void SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int height, uint flags)
        {
            bool inside=Array.Exists(MonitorInfo.Screens,m=>x>=m.Work.Left && y>=m.Work.Top &&
                x+w<=m.Work.Right && y+height<=m.Work.Bottom);
            // While held or crossing, the sprite can cover a shared edge,
            // including the inset between the two monitors' work areas.
            if(!inside && (MikuPlay.Motion.Held || (Crossing && MikuPlay.Roam)))
                inside=Array.Exists(MonitorInfo.Screens,a=>Array.Exists(MonitorInfo.Screens,b=>
                    a.Bounds.Right==b.Bounds.Left && x<b.Work.Left && x+w>a.Work.Right &&
                    x>=a.Bounds.Left && x+w<=b.Bounds.Right &&
                    y>=Math.Min(a.Bounds.Top,b.Bounds.Top) && y+height<=Math.Max(a.Bounds.Bottom,b.Bounds.Bottom)));
            if (h != new IntPtr(22) || (flags & SWP_NOACTIVATE) == 0 || !inside)
                throw new Exception("Unexpected overlay position or activation");
        }
        public static bool IsWindowVisible(IntPtr h) => !Hidden;
        public static bool IsWindowEnabled(IntPtr h) => true;
        public static bool IsIconic(IntPtr h) => Minimized;
        public static IntPtr GetWindow(IntPtr h, int i) => IntPtr.Zero;
        public static IntPtr GetLastActivePopup(IntPtr h) => h;
        public static IntPtr GetForegroundWindow() => new IntPtr(23);
        public static bool GetWindowRect(IntPtr h, out RECT r) { r = h==GetForegroundWindow() ? ForegroundRect : new RECT(); return true; }
        public static IntPtr GetAncestor(IntPtr h, int i) => h;
        public static IntPtr MonitorFromWindow(IntPtr h, int i) => h;
        public static IntPtr GetWindowLongPtr(IntPtr h, int i) => h;
        public static string Class(IntPtr h) => "Notepad";
        public static string ProcessPath(uint id) => "notepad.exe";
        public static uint GetWindowThreadProcessId(IntPtr h, out uint pid) { pid = Pid; return 123; }
        public static void EnumWindows(Func<IntPtr, IntPtr, bool> cb, IntPtr data)
        {
            throw new Exception("No desktop enumeration in a test");
        }
        public static bool ShowWindowAsync(IntPtr h, int cmd)
        {
            if (h != new IntPtr(24) || (cmd != 4 && cmd != 7)) throw new Exception("Unsafe window command");
            if (Refuse) return false;
            Commands.Add(cmd);
            Minimized = cmd == 7;
            return true;
        }
    }

    static class Probe
    {
        const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Static;
        static int checks;
        static void Check(bool ok, string label)
        {
            if (!ok) throw new Exception("Failed: " + label);
            ++checks;
        }
        // Exercise the real time-limited state transition without waiting for
        // the random schedule or asking Windows for the last input timestamp.
        static bool Begin(int handle = 24) => (bool)typeof(MikuPlay).GetMethod("Begin", Hidden)
            .Invoke(null, new object[] { new IntPtr(handle) });
        static bool Allowed(string exe = "notepad.exe", string kind = "Notepad", long style = 0x10CF0000, long extra = 0)
            => (bool)typeof(MikuPlay).GetMethod("Allowed", Hidden).Invoke(null, new object[] { exe, kind, style, extra });

        static void Bind()
        {
            MikuPlay.Setup = window => { window.Width = window.Height = 102; };
            MikuPlay.Pose = (time,direction,moving) => {};
        }
        static void TestMotion()
        {
            var m = new MikuMotion { Detailed=true };
            m.Bounds(800,600);
            m.Pick(m.X+10,m.Y+10); m.Drag(310,110); m.Step(.04);
            Check(m.Held && m.X==300 && m.Y==100 && m.Pose>=5 && m.Pose<=10,"held by pointer");
            m.Release(); m.Step(.04);
            Check(m.Pose==4 && m.Y>100,"gravity");
            for(int i=0;i<36;i++) m.Step(.04);
            Check(m.Moving && m.Y==600,"land then walk");
            m.Pick(m.X,m.Y); m.Drag(0,55); m.Release();
            Check(m.State==MikuMotion.Mode.Wall,"wall catch");
            for(int i=0;i<20;i++) m.Step(.04);
            Check(m.State==MikuMotion.Mode.Ceiling && m.X>0 && m.Y==0,"ceiling");
            for(int i=0;i<150;i++) m.Step(.04);
            Check(m.Y==600,"ceiling drop");
            m=new MikuMotion {Detailed=true};
            m.Bounds(800,600); m.Ledge(true,m.X,772,200,590);
            for(int i=0;i<115;i++)m.Step(.04);
            Check(m.State==MikuMotion.Mode.Ledge,"sitting on window");
            m.Ledge(false,0,0,0,0);
            Check(m.State==MikuMotion.Mode.Falling,"lost ledge");
        }

        static void TestPackMotion(bool full)
        {
            var m = new MikuMotion { Detailed=true, FullPack=full };
            m.Bounds(50000,600);
            var rests = new HashSet<int>();
            bool resumed=false;
            for(int i=0;i<210*25;i++) {
                m.Step(.04);
                if(m.State==MikuMotion.Mode.Rest && m.Pose!=0) rests.Add(m.Pose);
                if(m.Moving && rests.Count>0) resumed=true;
            }
            Check(resumed,"walking resumes after rest");
            if(full) {
                foreach(int pose in new[]{11,15,16,17,20,21,22,26,27,28,29,30,31,32,33,34,35,36,37,38,
                    39,40,41,42,43,44,45,46,48,49,50,51,54,55})
                    Check(rests.Contains(pose),"full pack rest "+pose);

                // Interrupt each distinct rest pose in its own run so grabbing one
                // frame cannot hide the remaining frames in the same sequence.
                foreach(int pose in rests) {
                    var held = new MikuMotion { Detailed=true, FullPack=true };
                    held.Bounds(50000,600);
                    for(int i=0;i<210*25;i++) {
                        held.Step(.04);
                        if(held.State==MikuMotion.Mode.Rest && held.Pose==pose) break;
                    }
                    Check(held.State==MikuMotion.Mode.Rest && held.Pose==pose,"reached rest "+pose);
                    held.Pick(held.X,held.Y); held.Drag(held.X,100); held.Step(.04);
                    Check(held.Held && held.Y==100 && held.Pose>=5 && held.Pose<=10,"interrupt rest "+pose);
                    held.Release();
                    for(int i=0;i<250 && !held.Moving;i++) held.Step(.04);
                    Check(held.Moving && held.Y==600,"resume after pickup "+pose);
                }
            }
            else Check(rests.SetEquals(new[]{11,26}),"partial pack rests");

            var climb = new HashSet<int>();
            m.Pick(m.X,m.Y); m.Drag(0,500); m.Release();
            Check(m.State==MikuMotion.Mode.Wall,"pack wall catch");
            for(int i=0;i<750 && !m.Moving;i++) {
                if(m.State==MikuMotion.Mode.Wall || m.State==MikuMotion.Mode.Ceiling) climb.Add(m.Pose);
                m.Step(.04);
            }
            Check(climb.Contains(13) && climb.Contains(23) && m.Moving && m.Y==600,"wall to ceiling to floor");
            Check(climb.Contains(52)==full && climb.Contains(53)==full,"pack climbing variations");

            var fall = new HashSet<int>();
            m.Bounds(50000,3600);
            m.Pick(m.X,m.Y); m.Drag(25000,20); m.Release();
            for(int i=0;i<500 && !m.Moving;i++) {
                fall.Add(m.Pose);
                m.Step(.04);
            }
            Check(fall.Contains(4) && fall.Contains(47)==full,"pack long fall");
            Check(fall.Contains(18) && fall.Contains(19) && m.Moving && m.Y==3600,"long fall landing");
        }

        static void TestPopupMotion()
        {
            // Advance the actual overlay loop on the fake monitor with a fixed
            // clock. The popup must follow the sprite even during a long reply.
            var walk = typeof(MikuPlay).GetMethod("Walk", Hidden);
            double now=0;
            Action step=()=>walk.Invoke(null,new object[]{now+=.04,.04});
            Bind();
            MikuPlay.Motion.Detailed=MikuPlay.Motion.FullPack=true;
            bool animated=false;
            RECT anchor=default(RECT);
            MikuPlay.Pose=(time,direction,moving)=>animated=moving;
            MikuPlay.OnMove=box=>anchor=box;
            MikuPlay.Apply(true,false,null);
            MikuPlay.PopupVisible=true;
            var start=MikuPlay.Bounds;
            animated=false;
            step();
            Check(animated && MikuPlay.Bounds.Left>start.Left,"popup allows animated walking");
            Check(anchor.Equals(MikuPlay.Bounds),"popup follows walking bounds");

            MikuPlay.Pointer(anchor.Left,anchor.Top,true);
            MikuPlay.Pointer(anchor.Left,100,false);
            step();
            Check(MikuPlay.Motion.Held && anchor.Top==100,"popup follows pickup");
            MikuPlay.Motion.Release();
            step();
            Check(MikuPlay.Motion.State==MikuMotion.Mode.Falling && !animated && anchor.Top>100 &&
                anchor.Equals(MikuPlay.Bounds),"popup follows falling bounds");
            for(int i=0;i<250 && !MikuPlay.Motion.Moving;i++) step();
            step();
            Check(MikuPlay.PopupVisible && MikuPlay.Motion.Moving && animated && anchor.Top==start.Top &&
                anchor.Equals(MikuPlay.Bounds),"popup survives landing and resumed walking");
            MikuPlay.Stop();
            Check(MikuPlay.OnMove==null && !MikuPlay.PopupVisible,"stop releases popup tracking");
        }

        static bool OnScreen(MonitorInfo monitor)
        {
            var box=MikuPlay.Bounds;
            int size=(int)Math.Round(102*monitor.Scale);
            return MikuPlay.CurrentScreen?.Device==monitor.Device && box.Width==size && box.Height==size &&
                box.Left>=monitor.Work.Left && box.Top>=monitor.Work.Top &&
                box.Right<=monitor.Work.Right && box.Bottom<=monitor.Work.Bottom;
        }

        // The same time base, display transforms and window-ledge checks as a
        // real walk. Only the video source and native desktop are simulated.
        sealed class VideoWalk : IDisposable
        {
            static readonly MethodInfo Walk=typeof(MikuPlay).GetMethod("Walk",Hidden);
            static double now=100;
            readonly MonitorInfo home;
            internal VideoWalk(MonitorInfo screen, params MonitorInfo[] others)
            {
                home=screen;
                var screens=new List<MonitorInfo>(others){screen};
                Shell.Displays(screens.ToArray());
                MikuVideo.Calls=0;
                MikuVideo.LastMonitor=null;
                Bind();
                MikuPlay.PreferredDevice=screen.Device;
                MikuPlay.Motion.Detailed=MikuPlay.Motion.FullPack=true;
                MikuPlay.Apply(true,false,null);
                MikuPlay.Motion.X=300;
                MikuPlay.Motion.Facing=1;
            }
            internal void Video(MonitorInfo monitor, bool playing=true, int left=500, int right=1200)
            {
                var work=monitor.Work;
                MikuVideo.Sample=new VideoTarget {
                    Window=Native.GetForegroundWindow(), Playing=playing, Clip=42,
                    Box=new RECT {
                        Left=work.Left+(int)Math.Round(left*monitor.Scale),
                        Right=work.Left+(int)Math.Round(right*monitor.Scale),
                        Top=work.Top+(int)Math.Round(180*monitor.Scale), Bottom=work.Bottom
                    }
                };
            }
            internal void Step(int count=1)
            {
                for (int i=0;i<count;++i) Walk.Invoke(null,new object[]{now+=.04,.04});
            }
            internal void Enable(bool enabled=true)
            {
                MikuPlay.WatchYouTube=enabled;
                MikuPlay.Apply(true,false,null);
            }
            internal void Sit(int direction=1)
            {
                Video(home);
                // An ordinary foreground window this close would trigger a climb.
                Native.ForegroundRect=MikuVideo.Sample.Box;
                Enable();
                var motion=MikuPlay.Motion;
                bool approached=false;
                for(int i=0;i<150 && motion.State!=MikuMotion.Mode.Watch;i++) {
                    Step();
                    approached|=motion.State==MikuMotion.Mode.Approach;
                }
                Check(approached && motion.Interested && motion.State==MikuMotion.Mode.Watch,
                    "video: approach and sit before climbing the window");
                Step(30);
                Check(motion.State==MikuMotion.Mode.Watch && motion.Pose==54 && motion.Facing==direction,
                    "video: sit facing the picture");
                Check(OnScreen(home) && MikuVideo.LastMonitor==home,"video: matching screen and physical bounds");
                int gap=direction>0 ? MikuVideo.Sample.Box.Left-MikuPlay.Bounds.Right :
                    MikuPlay.Bounds.Left-MikuVideo.Sample.Box.Right;
                Check(Math.Abs(gap-5*home.Scale)<=1,"video: five DIP gap to the near edge");
            }
            public void Dispose()
            {
                MikuPlay.Stop();
                Native.Crossing=false;
                Native.ForegroundRect=default(RECT);
                MikuVideo.Sample=default(VideoTarget);
                MikuVideo.LastMonitor=null;
                Shell.Displays(new MonitorInfo());
            }
        }

        static void TestWatchSwitch()
        {
            var screen=new MonitorInfo(inset:16);
            using(var run=new VideoWalk(screen)) {
                run.Video(screen);
                run.Enable(false);
                run.Step(90);
                Check(MikuVideo.Calls==0 && !MikuPlay.Motion.Interested,"video: no reads while disabled");
                MikuPlay.Motion.X=300;
                run.Video(screen,false);
                run.Enable();
                run.Step(70);
                Check(MikuVideo.Calls>0 && !MikuPlay.Motion.Interested,"video: skip an already paused player");
            }
            Check(!MikuPlay.WatchYouTube,"video: stop clears permission");
            using(var run=new VideoWalk(screen)) {
                run.Sit();
                run.Enable(false);
                int reads=MikuVideo.Calls;
                run.Step(30);
                Check(!MikuPlay.Motion.Interested && MikuVideo.Calls==reads,"video: switching off ends a visit");
            }
        }

        static void TestWatchPause()
        {
            var center=new MonitorInfo(inset:16);
            var left=new MonitorInfo(2,-2560,-125,2560,1440,1.25,25);
            using(var run=new VideoWalk(left,center)) {
                run.Sit();
                int x=MikuPlay.Bounds.Left;
                Check(x<0,"video: left edge on a negative 125% desktop");
                run.Video(left,false);
                run.Step(60); // 2.4 s
                Check(MikuPlay.Motion.Waiting && MikuPlay.Bounds.Left==x,"video: wait through a short pause");
                run.Video(left);
                run.Step(150);
                Check(MikuPlay.Motion.State==MikuMotion.Mode.Watch && !MikuPlay.Motion.Waiting && MikuPlay.Bounds.Left==x,
                    "video: resuming cancels the departure timer");
                run.Video(left,false);
                run.Step(200); // 8 s
                Check(!MikuPlay.Motion.Interested && MikuPlay.Bounds.Left!=x,"video: leave after a long pause");
            }
            using(var run=new VideoWalk(center,left)) {
                MikuPlay.Motion.X=1300;
                MikuPlay.Motion.Facing=-1;
                run.Sit(-1);
                MikuVideo.Sample=default(VideoTarget);
                Native.ForegroundRect=default(RECT);
                run.Step(200);
                Check(!MikuPlay.Motion.Interested && OnScreen(center),"video: missing window releases the visitor");
            }
            using(var run=new VideoWalk(left,center)) {
                run.Video(center);
                run.Enable();
                run.Step(100);
                Check(MikuVideo.LastMonitor==left && !MikuPlay.Motion.Interested && OnScreen(left),
                    "video: ignore a player on another screen");
            }
        }

        static void TestWatchInterruptions()
        {
            var center=new MonitorInfo(inset:16);
            using(var run=new VideoWalk(center)) {
                run.Sit();
                MikuPlay.PopupVisible=true;
                run.Step(30);
                Check(MikuPlay.Motion.Moving && !MikuPlay.Motion.Interested,"video: messages take priority");
            }
            using(var run=new VideoWalk(center)) {
                run.Sit();
                var pos=MikuPlay.Bounds;
                MikuPlay.Pointer(pos.Left+30,pos.Top+30,true);
                MikuPlay.Pointer(pos.Left+30,pos.Top-90,false);
                run.Step(45);
                Check(MikuPlay.Motion.Held && !MikuPlay.Motion.Interested && MikuPlay.Bounds.Top==pos.Top-120,
                    "video: pointer always wins");
                MikuPlay.ReleasePointer();
                run.Step();
                Check(MikuPlay.Motion.State==MikuMotion.Mode.Falling,"video: drop still obeys gravity");
                run.Step(45);
                Check(!MikuPlay.Motion.Interested,"video: no immediate return after dragging away");
            }
            var right=new MonitorInfo(2,1920,0,1920,1080,1,32);
            using(var run=new VideoWalk(center,right)) {
                Native.Crossing=MikuPlay.Roam=true;
                MikuPlay.Motion.X=center.Work.Width-Window.Current.Width-4;
                run.Step();
                run.Video(right,true,0,780);
                run.Enable();
                run.Step();
                bool uninterrupted=MikuPlay.CurrentScreen==right && MikuPlay.Bounds.Left<right.Work.Left;
                // Includes the sprite width and both monitors' insets.
                for(int i=0;i<85 && MikuPlay.Bounds.Left<right.Work.Left;i++) {
                    uninterrupted&=!MikuPlay.Motion.Interested;
                    run.Step();
                }
                Check(uninterrupted && OnScreen(right),"video: do not intercept a monitor crossing");
            }
        }

        static void TestWatchReactions()
        {
            var main=new MonitorInfo(width:2560,height:1440);
            using(var run=new VideoWalk(main)) {
                run.Video(main,true,-8,2568);
                MikuPlay.Motion.X=2300;
                run.Enable();
                run.Step(110);
                Check(MikuPlay.Motion.State==MikuMotion.Mode.Watch && MikuPlay.Motion.Facing==-1 &&
                    MikuPlay.Bounds.Right==main.Work.Right-6,"video: maximized Yandex, turn inward at the right corner");
                MikuPlay.Motion.LeaveVideo();
                run.Step();
                Check(!MikuPlay.Motion.Interested && MikuPlay.Motion.Moving,"video: dismiss and keep walking");
            }
            using(var run=new VideoWalk(main)) {
                run.Video(main,true,-8,2568);
                MikuPlay.Motion.X=120;
                MikuPlay.Motion.Facing=-1;
                MikuPlay.Motion.FullPack=false;
                run.Enable();
                run.Step(90);
                Check(MikuPlay.Motion.State==MikuMotion.Mode.Watch && MikuPlay.Motion.Facing==1 &&
                    MikuPlay.Motion.Pose==11 && MikuPlay.Bounds.Left==6,"video: short pack, left corner");
                Shell.ChangeScreen(true);
                Check(!MikuPlay.Motion.Interested && !Window.Current.IsVisible,"video: fullscreen ends visit");
                Shell.ChangeScreen(false);
            }
            using(var run=new VideoWalk(new MonitorInfo())) {
                run.Sit();
                var motion=MikuPlay.Motion;
                motion.Greet();
                run.Step(7);
                Check(motion.Interested && motion.Pose==28,"video: friendly reaction");
                run.Step(35);
                Check(motion.Pose==54,"video: settle again");
                ++MikuVideo.Sample.Clip;
                run.Step(7);
                Check(motion.Interested && motion.Pose==55,"video: new clip reaction");
                run.Step(65*25);
                Check(!motion.Interested && motion.Moving,"video: bounded visit even during continuous playback");
            }
        }

        static void TestWideDesktop()
        {
            // Enumeration order differs from both geometric and primary order.
            var left=new MonitorInfo(3,-2560,0,2560,1440);
            var center=new MonitorInfo(2,0,0,2560,1440) { Primary=true };
            var right=new MonitorInfo(1,2560,0,2560,1440) { Primary=false };
            foreach(var m in new[]{left,center,right})
                m.Work=new RECT{Left=m.Bounds.Left+8,Right=m.Bounds.Right-8,Top=36,Bottom=1352};
            Shell.Displays(right,center,left);
            Bind();
            MikuPlay.Motion.Detailed=MikuPlay.Motion.FullPack=true;
            string home=null;
            MikuPlay.Dropped=(monitor,box)=>home=monitor.Device;
            MikuPlay.Apply(true,false,null);
            Check(OnScreen(center),"initial primary by flag");
            var walk=typeof(MikuPlay).GetMethod("Walk",Hidden);
            double t=0;
            foreach(var dest in new[]{left,right,center,right,left}){
                MikuPlay.Pointer(MikuPlay.Bounds.Left+51,MikuPlay.Bounds.Top+51,true);
                MikuPlay.Pointer(dest.Bounds.Left+1280,720,false);
                MikuPlay.ReleasePointer();
                Check(home==dest.Device && OnScreen(dest),"fast cross-monitor drop "+dest.Device);
                for(int i=0;i<80;i++)walk.Invoke(null,new object[]{t+=.04,.04});
                Check(OnScreen(dest) && MikuPlay.Motion.Moving,"walk on drop display "+dest.Device);
            }
            MikuPlay.Stop();
            Bind();
            MikuPlay.PreferredDevice=home;
            MikuPlay.Apply(true,false,null);
            Check(OnScreen(left),"reopen on last dropped display");
            MikuPlay.Stop();
            Shell.Displays(new MonitorInfo());
        }

        static void TestMonitors()
        {
            var left=new MonitorInfo(2,-1600,-160,1600,900,1.25,28);
            var primary=new MonitorInfo(inset:16);
            var right=new MonitorInfo(3,1920,-80,2560,1440,1.5,24);
            var walk=typeof(MikuPlay).GetMethod("Walk",Hidden);
            double now=0;
            Action step=()=>walk.Invoke(null,new object[]{now+=.04,.04});
            Shell.Displays(left,primary,right);
            Bind();
            int drops=0;
            string device=null;
            RECT saved=default(RECT);
            MikuPlay.PreferredDevice=right.Device;
            MikuPlay.Dropped=(monitor,box)=>{ drops++; device=monitor.Device; saved=box; };
            MikuPlay.Apply(true,false,null);
            Check(OnScreen(right),"startup on preferred display");
            Check(!MikuPlay.Roam,"manual display changes by default");

            // Grab 24 x 32 DIPs from the corner on the 150% display. The same
            // point must stay under the pointer through 100% and 125% scaling.
            MikuPlay.Pointer(MikuPlay.Bounds.Left+36,MikuPlay.Bounds.Top+48,true);
            foreach(var screen in new[]{primary,left}) {
                if(screen==left) {
                    MikuPlay.Pointer(-2,240,false);
                    step();
                    Check(MikuPlay.Bounds.Left<0 && MikuPlay.Bounds.Right>0,"drag across shared edge");
                }
                int x=screen.Work.Left+620, y=screen.Work.Top+240;
                MikuPlay.Pointer(x,y,false);
                step();
                Check(MikuPlay.Motion.Held && OnScreen(screen),"drag onto "+screen.Device);
                Check(Math.Abs(MikuPlay.Bounds.Left-(x-24*screen.Scale))<=1 &&
                    Math.Abs(MikuPlay.Bounds.Top-(y-32*screen.Scale))<=1,"scaled pickup "+screen.Device);
            }
            Check(drops==0,"crossing displays does not commit a drag");
            var released=MikuPlay.Bounds;
            MikuPlay.ReleasePointer();
            MikuPlay.ReleasePointer();
            Check(drops==1 && device==left.Device && saved.Equals(released),"single drop at physical bounds");
            step();
            Check(OnScreen(left) && MikuPlay.Motion.State==MikuMotion.Mode.Falling &&
                MikuPlay.Bounds.Top>released.Top,"fall on negative display");
            for(int i=0;i<250 && !MikuPlay.Motion.Moving;i++) step();
            Check(OnScreen(left) && MikuPlay.Motion.Moving,"land and walk on destination");
            Shell.Displays(right,left,primary);
            Check(OnScreen(left),"reordered monitors preserve manual drag");
            Shell.FullscreenOn(primary);
            Check(OnScreen(left) && Window.Current.IsVisible,"fullscreen elsewhere");
            Shell.FullscreenOn(left);
            Check(!Window.Current.IsVisible,"fullscreen on selected display");
            Shell.FullscreenOn(null);
            Check(OnScreen(left) && Window.Current.IsVisible,"return after fullscreen");
            Shell.Displays(right,primary);
            Check(OnScreen(primary),"missing monitor falls back to primary");
            left=new MonitorInfo(2,-1600,-160,1600,900,1.25,28) {Handle=new IntPtr(90)};
            Shell.Displays(primary,right,left);
            Check(OnScreen(left) && drops==1,"reattach restores chosen device without a new drop");
            MikuPlay.PreferredDevice=primary.Device;
            MikuPlay.Apply(true,false,null);
            Check(OnScreen(primary),"explicit display choice on apply");

            Action reachEdge=()=>{
                MikuPlay.Motion.X=primary.Work.Width/primary.Scale-Window.Current.Width;
                MikuPlay.Motion.Facing=1;
                step();
            };
            reachEdge();
            Check(OnScreen(primary),"ordinary walking stays on the chosen monitor");
            MikuPlay.Roam=true;
            Shell.FullscreenOn(right);
            reachEdge();
            Check(OnScreen(primary) && Window.Current.IsVisible,"do not roam onto fullscreen display");
            Shell.FullscreenOn(null);
            Native.Crossing=true;
            reachEdge();
            Check(MikuPlay.CurrentScreen?.Device==right.Device,"roam to physically adjacent display");
            int entry=MikuPlay.Bounds.Left;
            bool crossed=false, stayed=true;
            for(int i=0;i<100;i++) {
                step();
                crossed|=MikuPlay.Bounds.Left<right.Bounds.Left && MikuPlay.Bounds.Right>right.Bounds.Left;
                stayed&=MikuPlay.CurrentScreen?.Device==right.Device;
            }
            Native.Crossing=false;
            Check(crossed && stayed,"cross seam smoothly without oscillating");
            Check(OnScreen(right) && MikuPlay.Bounds.Left>entry,"continue inside new work area");

            // Mouse-up may arrive before the first timer tick on the new device.
            MikuPlay.Pointer(MikuPlay.Bounds.Left+36,MikuPlay.Bounds.Top+48,true);
            MikuPlay.Pointer(primary.Bounds.Left+4,300,false);
            MikuPlay.ReleasePointer();
            Check(drops==2 && device==primary.Device && saved.Left==primary.Work.Left &&
                saved.Top==268 && saved.Equals(MikuPlay.Bounds) && OnScreen(primary),"fast drop clamps to work area");
            MikuPlay.Stop();
            Check(MikuPlay.CurrentScreen==null && MikuPlay.Dropped==null && !MikuPlay.Roam &&
                string.IsNullOrEmpty(MikuPlay.PreferredDevice),
                "release display tracking");
            Shell.Displays(new MonitorInfo());
        }

        static void TestRestoration(Action stop, string label)
        {
            if (!MikuPlay.Custom) Bind();
            MikuPlay.Apply(true, true, null);
            Check(Begin() && Native.Minimized && MikuPlay.CanUndo, "setup " + label);
            stop();
            Check(!Native.Minimized && !MikuPlay.CanUndo, label);
        }

        [STAThread]
        static void Main()
        {
            Check(Allowed(), "Notepad");
            Check(Allowed("Notepad++.exe", "Notepad++"), "Notepad++");
            Check(!Allowed("explorer.exe", "CabinetWClass"), "shell");
            Check(!Allowed("game.exe", "Notepad"), "game");
            Check(!Allowed("notepad.exe", "#32770"), "dialog");
            foreach (long n in new long[] { 0x80000000L, 0x40000000, 0x20000000, 0x08000000, 0x01000000 })
                Check(!Allowed(style: n | 0x10CF0000), "unsafe style " + n);
            foreach (long n in new long[] { 8, 128, 0x80000, 0x20, 0x08000000, 1 })
                Check(!Allowed(extra: n), "unsafe extended style " + n);

            MikuPlay.Apply(false, true, null);
            Check(Window.Current == null && !Begin(), "no walking");
            MikuPlay.Apply(true, false, null);
            Check(Window.Current==null && !Begin(), "no second character when frames missing");
            TestMotion(); TestPackMotion(false); TestPackMotion(true); TestPopupMotion();
            TestWideDesktop(); TestMonitors();
            TestWatchSwitch(); TestWatchPause(); TestWatchInterruptions(); TestWatchReactions();
            Bind();
            MikuPlay.Apply(true,false,null);
            Check(!Begin(), "no pranks");
            Check(!Native.ClickThrough && Window.Current.IsHitTestVisible && !Window.Current.Focusable &&
                !Window.Current.ShowActivated && !Window.Current.ShowInTaskbar, "single interactive character");
            MikuPlay.Apply(true, true, null);
            var attempt = typeof(MikuPlay).GetField("nextAttempt", Hidden);
            double first = (double)attempt.GetValue(null);
            Check(first >= 300, "no immediate prank at startup");
            MikuPlay.Apply(true, true, null);
            Check((double)attempt.GetValue(null) == first, "refresh preserves cooldown");
            Shell.ChangeScreen(true);
            Check(!Window.Current.IsVisible && !Begin(), "fullscreen");
            Shell.ChangeScreen(false);
            Check(Window.Current.IsVisible && !Begin(23), "active window excluded");
            Native.Hidden = true;
            Check(!Begin(), "hidden window");
            Native.Hidden = false;
            Native.Minimized = true;
            Check(!Begin(), "window already minimized");
            Native.Minimized = false;
            Native.Refuse = true;
            Check(!Begin() && !MikuPlay.CanUndo, "refused minimize");
            Native.Refuse = false;
            Check(Begin() && MikuPlay.CanUndo && !Begin(), "single window");
            MikuPlay.Undo();
            MikuPlay.Undo();
            Check(!Native.Minimized && !MikuPlay.CanUndo && Native.Commands.Count == 2 &&
                Native.Commands[0] == 7 && Native.Commands[1] == 4, "undo exactly once without activation");

            TestRestoration(() => MikuPlay.Apply(false, false, null), "both disabled");
            TestRestoration(MikuPlay.Stop, "stop");
            TestRestoration(() => MikuPlay.Apply(true, false, null), "pranks disabled");
            TestRestoration(() => MikuPlay.Apply(false, true, null), "walking disabled");
            TestRestoration(() => Shell.ChangeScreen(true), "game enters fullscreen");
            Shell.ChangeScreen(false);
            Check(Begin(), "reuse setup");
            ++Native.Pid;
            MikuPlay.Undo();
            Check(Native.Minimized && !MikuPlay.CanUndo, "window handle reused by another process");
            Native.Minimized = false;

            var timer = Stopwatch.StartNew();
            Check(Begin() && Native.Minimized, "timer setup");
            while (MikuPlay.CanUndo && timer.ElapsedMilliseconds < 4100) Thread.Sleep(10);
            Check(!MikuPlay.CanUndo && !Native.Minimized && timer.ElapsedMilliseconds <= 4000,
                "timer restores even without dispatcher messages");
            MikuPlay.Stop();
            Check(Window.Current == null, "overlay released");
            timer.Stop();

            // No artwork or image loading needed to exercise the optional view callbacks.
            int setups = 0, poses = 0;
            MikuPlay.Setup = window => { ++setups; window.Width = 96; window.Height = 90; };
            MikuPlay.Pose = (seconds, direction, moving) => { ++poses; };
            MikuPlay.Apply(true, false, null);
            Check(setups == 1 && poses > 0 && !Window.Current.ShowActivated, "custom view initialized");
            int before = poses;
            Shell.ChangeScreen(true);
            Check(!Window.Current.IsVisible && poses == before, "custom view pauses in fullscreen");
            Shell.ChangeScreen(false);
            Check(setups == 1 && poses > before, "custom view resumes");
            MikuPlay.Stop();
            Check(!MikuPlay.Custom && MikuPlay.Pose == null, "custom view callbacks released");
            Console.WriteLine("Play OK: " + checks + " mock checks, auto-restore " + timer.ElapsedMilliseconds + " ms");
        }
    }
}
