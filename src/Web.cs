// The web view that Windows 11 brings along (Edge WebView2), through its COM interfaces and without its SDK: only what Telegram.cs needs.
// The order of the methods is that of Microsoft's metadata; what is not used is only counted. UI thread only.
using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace MacShell
{
    class WebView : IDisposable
    {
        // allow: may this address be opened here. Everything else goes to outside, when the user asked for it.
        readonly IntPtr parent; readonly string folder; readonly Func<Uri, bool> allow; public Func<Uri, bool> Frames; /* the same for what is inside a page; without it allow */ readonly Action<Uri> outside; readonly Action<string> done; bool disposed; IWebController controller; IWebCore core; object environment;
        public string Script;                                       // runs in every page before the page itself; set it before Begin
        public event Action<string> Message;                        // what that script has sent
        public event Action<string> Title; public event Action Failed; public bool Ready { get { return core != null; } }

        // done: null when it is ready, otherwise what went wrong.
        public WebView(IntPtr parent, string folder, Func<Uri, bool> allow, Action<Uri> outside, Action<string> done)
        {
            this.parent = parent; this.folder = folder; this.allow = allow; this.outside = outside; this.done = done;
        }
        static Create create; // the runtime stays loaded while its callbacks can still arrive
        public void Begin()
        {
            try
            {
                if (create == null)
                {
                    string dll = Find(); if (dll == null) { done("В Windows нет компонента Microsoft Edge WebView2"); return; }
                    IntPtr m; using (var file = File.Open(dll, FileMode.Open, FileAccess.Read, FileShare.Read))
                        m = Publisher.Of(file) == "Microsoft Corporation" ? LoadLibraryEx(dll, IntPtr.Zero, 0x900) : IntPtr.Zero; // only its own folder and System32
                    IntPtr f = m == IntPtr.Zero ? IntPtr.Zero : GetProcAddress(m, "CreateWebViewEnvironmentWithOptionsInternal");
                    if (f == IntPtr.Zero) { if (m != IntPtr.Zero) FreeLibrary(m); done("Не удалось запустить встроенный браузер Windows"); return; }
                    create = (Create)Marshal.GetDelegateForFunctionPointer(f, typeof(Create));
                }
                Directory.CreateDirectory(folder); int e = create(true, 0, folder, null, new OnEnvironment(this)); if (e != 0) Wrong("environment", e);
            }
            catch (Exception e) { Wrong("environment", e.HResult); }
        }
        static string Find()
        {
            const string key = @"Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";
            foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
                foreach (var k in new[] { @"SOFTWARE\WOW6432Node\", @"SOFTWARE\" })
                using (var root = hive.OpenSubKey(k + key))
                {
                    if (root == null) continue;
                    string v = root.GetValue("pv") as string, at = root.GetValue("location") as string; Version version;
                    if (!Version.TryParse(v, out version) || v == "0.0.0.0" || string.IsNullOrEmpty(at) || at.Length < 3 || at[1] != ':' || at[2] != '\\') continue;
                    string f = Path.Combine(at, v, "EBWebView", "x64", "EmbeddedBrowserWebView.dll"); if (File.Exists(f)) return f;
                }
            return null;
        }
        void Wrong(string where, int e) { if (disposed) return; Log.Write("web view: " + where + " failed, " + e.ToString("X8")); done("Встроенный браузер не запустился (" + e.ToString("X8") + ")"); }
        void Guard(Action a) { if (!disposed) try { a(); } catch (Exception e) { Log.Error("web view", e); } }
        void Fail() { if (!disposed && Failed != null) Failed(); }

        void Got(int e, IWebEnvironment env) { if (disposed) return; if (e != 0 || env == null) { Wrong("environment", e); return; } environment = env; e = env.CreateController(parent, new OnController(this)); if (e != 0) Wrong("controller", e); }
        void Got(int e, IWebController c)
        {
            if (c == null || e != 0) { Wrong("controller", e); return; } if (disposed) { c.Close(); return; } controller = c;
            try
            {
                IWebCore w; c.GetCore(out w); IntPtr p; w.GetSettings(out p); try { Slot(p, 10, 0); Slot(p, 12, 0); Slot(p, 16, 0); } finally { Marshal.Release(p); } // no status bar, no developer tools, no host objects
                long t; var starting = new OnStarting(this); w.AddNavigationStarting(starting, out t); w.AddFrameNavigationStarting(Frames == null ? starting : new OnStarting(this, Frames), out t); w.AddNavigationCompleted(new OnCompleted(this), out t); w.AddPermissionRequested(new OnPermission(), out t); w.AddProcessFailed(new OnFailed(this), out t); w.AddNewWindowRequested(new OnWindow(this), out t); w.AddTitleChanged(new OnTitle(this), out t); core = w;
                // The script is there only once Windows says so; a page opened before that would run without it.
                if (Script != null) { w.AddWebMessageReceived(new OnMessage(this), out t); w.AddScript(Script, new OnScript(this)); return; }
            }
            catch (Exception x) { Log.Error("web view", x); done("Встроенный браузер не запустился"); return; }
            done(null);
        }
        public void Navigate(string address) { if (core != null) core.Navigate(address); }
        public void Post(string s) { if (core != null) core.PostString(s); }
        public void Place(RECT r) { if (controller != null) controller.SetBounds(r); }
        public void Moved() { if (controller != null) controller.ParentMoved(); }
        public void Focus() { if (controller != null) try { controller.MoveFocus(0); } catch (ArgumentException) { } } // refused while it is hidden
        // Hidden it draws nothing and makes no sound.
        public void Show(bool on)
        {
            if (controller == null) return; controller.SetVisible(on ? 1 : 0);
            bool muted = false; With(core, new Guid("E9632730-6E1E-43AB-B7B8-7B2C9E62E094"), p => muted = Slot(p, 84, on ? 0 : 1) >= 0);
            if (!on && !muted) throw new InvalidOperationException(); // do not keep a hidden player that we cannot mute
        }
        public void Colours(bool light, uint back)
        {
            With(controller, new Guid("C979903E-D4CA-4228-92EB-47EE3FA96EAB"), p => Slot(p, 27, unchecked((int)(0xFFu | ((back >> 16 & 0xFF) << 8) | ((back >> 8 & 0xFF) << 16) | ((back & 0xFF) << 24))))); // bytes A, R, G, B
            With(core, new Guid("F75F09A8-667E-4983-88D6-C8773F315E84"), delegate (IntPtr p) { IntPtr q; if (((Get)Method(p, 105, typeof(Get)))(p, out q) != 0 || q == IntPtr.Zero) return; try { Slot(q, 9, light ? 1 : 2); } finally { Marshal.Release(q); } });
        }
        public void Dispose()
        {
            if (disposed) return; disposed = true; var c = controller; if (c != null) try { c.Close(); } catch (Exception e) { Log.Error("web view", e); }
            foreach (object o in new object[] { core, c, environment }) if (o != null) try { Marshal.ReleaseComObject(o); } catch (Exception) { } core = null; controller = null; environment = null;
        }

        // ---------------------------------------------------------------- single methods by their place, counted from IUnknown
        static Delegate Method(IntPtr p, int slot, Type t) { return Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(p), slot * IntPtr.Size), t); }
        static int Slot(IntPtr p, int slot, int value) { return ((Put)Method(p, slot, typeof(Put)))(p, value); }
        static void With(object o, Guid id, Action<IntPtr> use) { if (o == null) return; IntPtr u = Marshal.GetIUnknownForObject(o), p; try { if (Marshal.QueryInterface(u, ref id, out p) != 0) return; try { use(p); } finally { Marshal.Release(p); } } finally { Marshal.Release(u); } }
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int Put(IntPtr me, int value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int Get(IntPtr me, out IntPtr value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int Create([MarshalAs(UnmanagedType.I1)] bool check, int kind, [MarshalAs(UnmanagedType.LPWStr)] string folder, [MarshalAs(UnmanagedType.IUnknown)] object options, IOnEnvironment done);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryEx(string f, IntPtr z, uint flags);
        [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr m);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true, SetLastError = true)] static extern IntPtr GetProcAddress(IntPtr m, string n);

        // ---------------------------------------------------------------- what it tells us
        class OnEnvironment : IOnEnvironment { readonly WebView o; public OnEnvironment(WebView o) { this.o = o; } public int Invoke(int e, IWebEnvironment r) { try { o.Got(e, r); } catch (Exception x) { o.Wrong("environment", x.HResult); } return 0; } }
        class OnController : IOnController { readonly WebView o; public OnController(WebView o) { this.o = o; } public int Invoke(int e, IWebController r) { try { o.Got(e, r); } catch (Exception x) { o.Wrong("controller", x.HResult); } return 0; } }
        class OnScript : IOnScript { readonly WebView o; public OnScript(WebView o) { this.o = o; } public int Invoke(int e, IntPtr id) { o.Guard(delegate { if (e != 0) o.Wrong("script", e); else o.done(null); }); return 0; } }
        class OnTitle : IOnTitle { readonly WebView o; public OnTitle(WebView o) { this.o = o; } public int Invoke(IntPtr s, IntPtr a) { o.Guard(delegate { string t; o.core.GetTitle(out t); if (o.Title != null) o.Title(t ?? ""); }); return 0; } }
        class OnMessage : IOnMessage
        {
            readonly WebView o; public OnMessage(WebView o) { this.o = o; }
            public int Invoke(IntPtr s, IWebMessage a) { o.Guard(delegate { string from, t; Uri x; a.GetSource(out from); if (!Uri.TryCreate(from, UriKind.Absolute, out x) || !o.allow(x) || a.TryGetString(out t) != 0 || t == null) return; if (o.Message != null) o.Message(t); }); return 0; }
        }
        class OnFailed : IOnFailed { readonly WebView o; public OnFailed(WebView o) { this.o = o; } public int Invoke(IntPtr s, IntPtr a) { o.Guard(delegate { Log.Write("web view: a process ended"); o.Fail(); }); return 0; } }
        // Microphone and clipboard: Windows' own question. Notifications come from Telegram itself already.
        class OnPermission : IOnPermission { public int Invoke(IntPtr s, IWebPermission a) { try { int k; a.GetKind(out k); if (k != 0 && k != 1 && k != 2 && k != 6) a.SetState(2); } catch (Exception e) { Log.Error("web view", e); } return 0; } }
        class OnStarting : IOnStarting
        {
            readonly WebView o; readonly Func<Uri, bool> allow; public OnStarting(WebView o, Func<Uri, bool> allow = null) { this.o = o; this.allow = allow ?? o.allow; }
            public int Invoke(IntPtr s, IWebStarting a) { o.Guard(delegate { string u; int by, redirect; Uri x; try { a.GetUri(out u); if (Uri.TryCreate(u, UriKind.Absolute, out x) && allow(x)) return; } catch { a.SetCancel(1); throw; } a.SetCancel(1); a.GetByUser(out by); a.GetRedirected(out redirect); if (x != null && by != 0 && redirect == 0) o.outside(x); }); return 0; }
        }
        class OnCompleted : IOnCompleted
        {
            readonly WebView o; public OnCompleted(WebView o) { this.o = o; }
            // A link sent to the user's browser also finishes here, as a cancelled navigation.
            public int Invoke(IntPtr s, IWebCompleted a) { o.Guard(delegate { int ok, status; a.GetSuccess(out ok); if (ok == 0) { a.GetStatus(out status); if (status != 14) o.Fail(); } }); return 0; }
        }
        class OnWindow : IOnWindow
        {
            readonly WebView o; public OnWindow(WebView o) { this.o = o; }
            public int Invoke(IntPtr s, IWebWindow a) { o.Guard(delegate { a.SetHandled(1); string u; int by; a.GetUri(out u); a.GetByUser(out by); Uri x; if (by != 0 && Uri.TryCreate(u, UriKind.Absolute, out x)) o.outside(x); }); return 0; }
        }
    }

    // ==================================================================== the interfaces
    [ComImport, Guid("B96D755E-0319-4E92-A296-23436F46A1FC"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IWebEnvironment { [PreserveSig] int CreateController(IntPtr parent, IOnController done); }
    [ComImport, Guid("4D00C0D1-9434-4EB6-8078-8697A560334F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IWebController
    {
        void _0();
        void SetVisible(int on);
        void _2();
        void SetBounds(RECT r);
        void _4(); void _5(); void _6(); void _7(); void _8();
        void MoveFocus(int reason);
        void _10(); void _11(); void _12(); void _13(); void _14(); void _15(); void _16(); void _17(); void _18(); void _19();
        void ParentMoved();
       
        void Close();
       
        void GetCore(out IWebCore core);
       
    }
    [ComImport, Guid("76ECEACB-0462-4D94-AC83-423A6793775E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IWebCore
    {
       
        void GetSettings(out IntPtr settings);
        void _1();
        void Navigate([MarshalAs(UnmanagedType.LPWStr)] string address);
        void _3();
        void AddNavigationStarting(IOnStarting h, out long token);
        void _5(); void _6(); void _7(); void _8(); void _9(); void _10(); void _11(); void AddNavigationCompleted(IOnCompleted h, out long token); void _13(); void AddFrameNavigationStarting(IOnStarting h, out long token); void _15(); void _16(); void _17(); void _18(); void _19();
        void AddPermissionRequested(IOnPermission h, out long token);
        void _21();
        void AddProcessFailed(IOnFailed h, out long token);
        void _23();
        void AddScript([MarshalAs(UnmanagedType.LPWStr)] string script, IOnScript done);
        void _25(); void _26(); void _27(); void _28(); void _29();
        void PostString([MarshalAs(UnmanagedType.LPWStr)] string s);
        void AddWebMessageReceived(IOnMessage h, out long token);
        void _32(); void _33(); void _34(); void _35(); void _36(); void _37(); void _38(); void _39(); void _40();
        void AddNewWindowRequested(IOnWindow h, out long token);
        void _42();
        void AddTitleChanged(IOnTitle h, out long token);
        void _44();
        void GetTitle([MarshalAs(UnmanagedType.LPWStr)] out string title);
       
    }
    [ComImport, Guid("5B495469-E119-438A-9B18-7604F25F2E49"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IWebStarting
    {
       
        void GetUri([MarshalAs(UnmanagedType.LPWStr)] out string uri);
       
        void GetByUser(out int by);
        void GetRedirected(out int redirect); void _3(); void _4();
        void SetCancel(int cancel);
       
    }
    [ComImport, Guid("0F99A40C-E962-4207-9E92-E3D542EFF849"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IWebMessage { void GetSource([MarshalAs(UnmanagedType.LPWStr)] out string uri); void _1(); [PreserveSig] int TryGetString([MarshalAs(UnmanagedType.LPWStr)] out string s); }
    [ComImport, Guid("57213F19-00E6-49FA-8E07-898EA01ECBD2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IOnMessage { [PreserveSig] int Invoke(IntPtr sender, IWebMessage args); }
    [ComImport, Guid("D33A35BF-1C49-4F98-93AB-006E0533FE1C"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IOnCompleted { [PreserveSig] int Invoke(IntPtr sender, IWebCompleted args); }
    [ComImport, Guid("30D68B7D-20D9-4752-A9CA-EC8448FBB5C1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IWebCompleted { void GetSuccess(out int ok); void GetStatus(out int status); }
    [ComImport, Guid("973AE2EF-FF18-4894-8FB2-3C758F046810"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IWebPermission
    {
        void _0();
        void GetKind(out int kind);
        void _2(); void _3();
        void SetState(int state);
       
    }
    [ComImport, Guid("34ACB11C-FC37-4418-9132-F9C21D1EAFB9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IWebWindow
    {
       
        void GetUri([MarshalAs(UnmanagedType.LPWStr)] out string uri);
        void _1(); void _2();
        void SetHandled(int handled);
        void _4();
        void GetByUser(out int by);
       
    }
    [ComImport, Guid("4E8A3389-C9D8-4BD2-B6B5-124FEE6CC14D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IOnEnvironment { [PreserveSig] int Invoke(int error, IWebEnvironment result); }
    [ComImport, Guid("6C4819F3-C9B7-4260-8127-C9F5BDE7F68C"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IOnController { [PreserveSig] int Invoke(int error, IWebController result); }
    [ComImport, Guid("9ADBE429-F36D-432B-9DDC-F8881FBD76E3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IOnStarting { [PreserveSig] int Invoke(IntPtr sender, IWebStarting args); }
    [ComImport, Guid("15E1C6A3-C72A-4DF3-91D7-D097FBEC6BFD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IOnPermission { [PreserveSig] int Invoke(IntPtr sender, IWebPermission args); }
    [ComImport, Guid("79E0AEA4-990B-42D9-AA1D-0FCC2E5BC7F1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IOnFailed { [PreserveSig] int Invoke(IntPtr sender, IntPtr args); }
    [ComImport, Guid("D4C185FE-C81C-4989-97AF-2D3FA7AB5651"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IOnWindow { [PreserveSig] int Invoke(IntPtr sender, IWebWindow args); }
    [ComImport, Guid("B99369F3-9B11-47B5-BC6F-8E7895FCEA17"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IOnScript { [PreserveSig] int Invoke(int error, IntPtr id); }
    [ComImport, Guid("F5F2B923-953E-4042-9F95-F3A118E1AFD4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IOnTitle { [PreserveSig] int Invoke(IntPtr sender, IntPtr args); }
}
