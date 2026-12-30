using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Windows.Media.Control;
using Playback = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace MacShell
{
    // A single outstanding read, off the UI thread. No subscriptions, controls,
    // tab enumeration, screenshots, or access to browser profiles.
    sealed class MikuVideo
    {
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT point);
        GlobalSystemMediaTransportControlsSessionManager manager;
        Task<VideoTarget> pending;
        IntPtr display;
        double next, expires;
        VideoTarget current;

        internal VideoTarget Read(MonitorInfo monitor, double now)
        {
            if(pending!=null && pending.IsCompleted) {
                current=pending.Result;
                pending=null;
            }
            if(pending==null && (display!=monitor.Handle || now>=next)) {
                if(display!=monitor.Handle || now>=expires) current=default(VideoTarget);
                display=monitor.Handle;
                var work=monitor.Work;
                var previous=current.Window;
                next=now+(previous==IntPtr.Zero ? 1.4 : .85);
                expires=now+3;
                pending=Task.Run(()=>Find(work,previous));
            }
            return display==monitor.Handle && now<expires ? current : default(VideoTarget);
        }

        static string BrowserFile(string value)
        {
            switch((value??"").ToLowerInvariant()) {
                case "chrome.exe": case "chromium.exe":return "chrome";
                case "browser.exe":return "browser";
                case "brave.exe":return "brave";
                case "msedge.exe":return "msedge";
                case "firefox.exe":return "firefox";
                case "opera.exe":return "opera";
                case "vivaldi.exe":return "vivaldi";
                case "zen.exe":return "zen";
                default:return "";
            }
        }

        static string Browser(string value)
        {
            var name=(value??"").ToLowerInvariant();
            if(name.Contains("brave"))return "brave";
            if(name.Contains("yandex") || name=="browser.exe")return "browser";
            if(name.Contains("msedge") || name.Contains("microsoftedge"))return "msedge";
            if(name.Contains("chrome") || name.Contains("chromium"))return "chrome";
            if(name.Contains("firefox"))return "firefox";
            if(name.Contains("opera"))return "opera";
            if(name.Contains("vivaldi"))return "vivaldi";
            if(name=="zen.exe" || name.Contains("zenbrowser"))return "zen";
            return "";
        }

        // Some browsers publish a hexadecimal installation id instead of a name.
        static bool PossibleBrowser(string app,string source)
        {
            if(app!="")return true;
            if(string.IsNullOrEmpty(source) || source.Length<8)return false;
            foreach(char c in source)
                if(!Uri.IsHexDigit(c) && c!='-' && c!='{' && c!='}')return false;
            return true;
        }

        static string Clean(string value)
        {
            var chars=new StringBuilder();
            foreach(char c in value??"") {
                if(char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format) continue;
                if(char.IsWhiteSpace(c)) {
                    if(chars.Length>0 && chars[chars.Length-1]!=' ')chars.Append(' ');
                }
                else chars.Append(c);
            }
            return chars.ToString().TrimEnd();
        }

        static string VideoName(string caption)
        {
            const string site=" - YouTube";
            string text=Clean(caption);
            int split=text.LastIndexOf(site,StringComparison.OrdinalIgnoreCase);
            if(split<=0)return "";
            string suffix=text.Substring(split+site.Length);
            // Yandex adds the number of other tabs after a comma.
            if(suffix.Length!=0 && !suffix.StartsWith(", ") && !suffix.StartsWith(" - ") && !suffix.StartsWith(" — ") &&
                !suffix.StartsWith(" – ") && !suffix.StartsWith(" | ")) return "";
            return text.Substring(0,split).TrimEnd();
        }

        // The same browser can be playing audio in a different tab. Require the
        // media title too, allowing a notification count before the tab name.
        internal static bool Matches(string caption, string file, string source, string title)
        {
            string browser=BrowserFile(file), app=Browser(source);
            if(browser=="" || !PossibleBrowser(app,source) || (app!="" && browser!=app)) return false;
            string video=VideoName(caption), name=Clean(title);
            if(video=="" || name=="")return false;
            if(name.EndsWith(" - YouTube",StringComparison.OrdinalIgnoreCase)) name=VideoName(name);
            if(name=="" || !video.EndsWith(name,StringComparison.OrdinalIgnoreCase))return false;
            var prefix=video.Substring(0,video.Length-name.Length).Trim();
            int count;
            return prefix.Length==0 || (prefix.Length>=3 && prefix[0]=='(' && prefix[prefix.Length-1]==')' &&
                int.TryParse(prefix.Substring(1,prefix.Length-2),out count));
        }

        sealed class Candidate
        {
            internal IntPtr Window;
            internal RECT Box;
            internal string Caption, File;
            internal VideoTarget Target(bool playing)
            {
                return new VideoTarget {Window=Window,Box=Box,Playing=playing,
                    Clip=StringComparer.OrdinalIgnoreCase.GetHashCode(VideoName(Caption))};
            }
        }
        static List<Candidate> VisiblePlayers(RECT area)
        {
            var list=new List<Candidate>();
            Native.EnumWindows(delegate(IntPtr window,IntPtr arg) {
                RECT r;
                uint pid;
                if(!Native.IsWindowVisible(window) || Native.IsIconic(window) || !Native.GetWindowRect(window,out r))return true;
                int x=Math.Max(r.Left,area.Left),y=Math.Max(r.Top,area.Top);
                int w=Math.Min(r.Right,area.Right)-x,h=Math.Min(r.Bottom,area.Bottom)-y;
                if(w<240 || h<160)return true;
                string kind=Native.Class(window);
                if(!(kind.StartsWith("Chrome_WidgetWin_",StringComparison.Ordinal) ||
                    kind.StartsWith("Chrome_Yandex_WidgetWin_",StringComparison.Ordinal) || kind=="MozillaWindowClass") ||
                    Shell.Cloaked(window) || Native.GetWindowThreadProcessId(window,out pid)==0)return true;
                var file=Path.GetFileName(Native.ProcessPath(pid)??"");
                if(BrowserFile(file)=="")return true;
                // Ignore covered players, including on non-primary monitors.
                var point=new POINT{X=x+w*2/5,Y=y+h/2};
                if(Native.GetAncestor(WindowFromPoint(point),2)!=window)return true;
                var caption=Native.Text(window);
                if(VideoName(caption)!="")list.Add(new Candidate{Window=window,Box=r,Caption=caption,File=file});
                return true;
            },IntPtr.Zero);
            return list;
        }

        VideoTarget Find(RECT area,IntPtr previous)
        {
            try {
                var windows=VisiblePlayers(area);
                if(windows.Count==0)return default(VideoTarget);
                var yandex=windows.FindAll(c=>BrowserFile(c.File)=="browser");
                bool useStream=yandex.Count==1;
                var best=default(VideoTarget);
                if(manager==null) manager=CcSystem.Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync(),1200);
                foreach(var session in manager.GetSessions()) {
                    try {
                        var state=session.GetPlaybackInfo().PlaybackStatus;
                        if(state!=Playback.Playing && ((previous==IntPtr.Zero && !useStream) ||
                            (state!=Playback.Paused && state!=Playback.Changing)))continue;
                        var source=session.SourceAppUserModelId;
                        var app=Browser(source);
                        if(!PossibleBrowser(app,source))continue;
                        if(app!="" && !windows.Exists(c=>BrowserFile(c.File)==app))continue;
                        var props=CcSystem.Wait(session.TryGetMediaPropertiesAsync(),700);
                        if(props==null)continue;
                        string title=props.Title;
                        // Yandex may keep a stale paused session for a different
                        // tab. A playing session or a matching pause is authoritative.
                        if(useStream && ((app=="browser" && state==Playback.Playing) ||
                            Matches(yandex[0].Caption,yandex[0].File,source,title)))useStream=false;
                        foreach(var c in windows) {
                            if((state!=Playback.Playing && c.Window!=previous) ||
                                !Matches(c.Caption,c.File,source,title))continue;
                            var target=c.Target(state==Playback.Playing);
                            if(c.Window==previous && target.Playing)return target;
                            if(best.Window==IntPtr.Zero || c.Window==previous) best=target;
                        }
                    } catch(Exception) { /* A session can end during a read. */ }
                }
                // If Yandex did not publish this clip, use only the stream's
                // active flag. Never infer a visit from a window caption alone.
                if(useStream && (best.Window==IntPtr.Zero || yandex[0].Window==previous)) {
                    bool active=AppVolume.Active("browser");
                    if(active || yandex[0].Window==previous)return yandex[0].Target(active);
                }
                return best;
            } catch(Exception) {
                manager=null;
                return default(VideoTarget);
            }
        }
    }
}
