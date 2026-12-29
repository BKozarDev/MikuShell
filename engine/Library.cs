using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Web.Script.Serialization;

namespace MikuEngine
{
    internal sealed class Item
    {
        public string File, Title, Preview, Kind;
        public bool Trusted, Miku;
        public bool? Audio;
        public string Ambience, Resolution;
        internal bool Still => Kind=="Image" && !File.EndsWith(".gif",StringComparison.OrdinalIgnoreCase)
            && !File.EndsWith(".webp",StringComparison.OrdinalIgnoreCase);
        internal string Atmosphere
        {
            get {
                if (Kind!="Video") return null;
                switch(Ambience) {
                    case "rain": return "Дождь";
                    case "lake": return "Плеск воды";
                    case "wind": return "Ветер";
                    case "river": return "Река";
                    default: return null;
                }
            }
        }
        internal string SoundPath()
        {
            if (Atmosphere==null) return null;
            string path=Path.Combine(Path.GetDirectoryName(File),"sounds",Ambience+".mp3");
            return Catalog.Local(path) && System.IO.File.Exists(path) ? path : null;
        }
        internal bool? Audible => Kind=="Image" ? (bool?)false : SoundPath()!=null ? true : Audio;
        public Item() {}
        public Item(SceneProject project)
        {
            File = project.File; Title = project.Title; Preview = project.Preview;
            Kind = project.Kind.ToString();
        }
    }

    // A slot can hold a single choice or a rotating playlist. The clock is
    // derived from the saved timestamp so a rotation needs no disk writes.
    internal sealed class Slot
    {
        public string Choice = "Signal", Scale = "Fill";
        public int Fps = 20, Volume, Minutes;
        public bool Paused;
        public long Since, Frozen;
        public List<string> Queue = new List<string>();
        public Dictionary<string,Framing> Frames = new Dictionary<string,Framing>(Library.Same);

        public Framing FrameFor(string id)
        {
            Framing f;
            return id!=null && Frames.TryGetValue(id,out f) ? f.Copy() : new Framing { Mode=Scale };
        }

        public Slot Copy()
        {
            var other = (Slot)MemberwiseClone();
            other.Queue = Queue.ToList();
            other.Frames = Frames.ToDictionary(p=>p.Key,p=>p.Value.Copy(),Library.Same);
            return other;
        }
        public string At(long now)
        {
            if (Minutes < 1 || Queue.Count == 0) return Choice;
            var elapsed = Math.Max(0, (Paused && Frozen > 0 ? Frozen : now) - Since);
            return Queue[(int)(elapsed / (TimeSpan.TicksPerMinute * Minutes) % Queue.Count)];
        }
        public void Select(string id)
        {
            Choice = id; Minutes = 0; Frozen = 0; Paused = false;
        }
        public void Rotate(int minutes, long now)
        {
            Choice = At(now);
            Minutes = Queue.Count >= 2 ? minutes : 0;
            Since = now - Math.Max(0, Queue.IndexOf(Choice)) * (long)Minutes * TimeSpan.TicksPerMinute;
            Frozen = 0; Paused = false;
        }
        public void Pause(long now)
        {
            if (Paused && Frozen > 0) Since += Math.Max(0, now - Frozen);
            Paused = !Paused;
            Frozen = Paused ? now : 0;
        }
        public void Next(long now)
        {
            if (Minutes > 0 && Queue.Count > 1) {
                int i = (Queue.IndexOf(At(now)) + 1) % Queue.Count;
                Since = now - i * (long)Minutes * TimeSpan.TicksPerMinute;
                if (Paused) Frozen = now;
            }
        }
    }

    internal sealed class Library
    {
        internal static readonly string[] Presets = { "Signal", "Mint", "Orbit", "Portrait" };
        internal static readonly string[] Names = { "Сигнал", "Рассвет", "Орбита", "Мику" };
        internal static readonly StringComparer Same = StringComparer.OrdinalIgnoreCase;
        public int Version = 1;
        public bool Enabled = true, PauseCovered = true, PauseBattery = true;
        public string Mode = "Mirror";
        public Slot Default = new Slot();
        public Dictionary<string, Slot> Screens = new Dictionary<string, Slot>();
        public List<Item> Items = new List<Item>();
        public string Trial, TrialDevice;
        public long Until;
        public bool Trying(string device, long now)
        {
            return !string.IsNullOrEmpty(Trial) && TrialDevice == device && Until > now &&
                Until - now <= TimeSpan.TicksPerMinute;
        }
        public void Cancel() { Trial = TrialDevice = null; Until = 0; }
        public Slot Get(string device)
        {
            Slot s;
            return device == "*" || device == "+" || !Screens.TryGetValue(device, out s) ? Default : s;
        }
        public Slot Edit(string device)
        {
            if (device == "*" || device == "+") return Default;
            if (!Screens.ContainsKey(device)) Screens.Add(device, Default.Copy());
            return Screens[device];
        }
        // A monitor click starts from what is on screen now. Old assignments
        // left behind by a previous shared mode must not pop back into view.
        internal void Separate(IEnumerable<string> connected)
        {
            if (Mode == "Separate") return;
            Cancel();
            foreach (var id in connected) Screens[id] = Default.Copy();
            Mode = "Separate";
        }
        internal bool DifferentWallpapers(IEnumerable<string> connected, long now)
        {
            Slot first = null;
            foreach (var id in connected) {
                var slot = Get(id);
                if (first == null) { first = slot; continue; }
                if (!Same.Equals(first.At(now),slot.At(now)) || first.Minutes != slot.Minutes ||
                    !first.Queue.SequenceEqual(slot.Queue,Same) || first.Volume != slot.Volume ||
                    first.Scale!=slot.Scale || first.Frames.Count!=slot.Frames.Count ||
                    first.Frames.Any(p=>!slot.Frames.ContainsKey(p.Key) ||
                        slot.Frames[p.Key].Mode!=p.Value.Mode || slot.Frames[p.Key].Matrix(1,1)!=p.Value.Matrix(1,1))) return true;
            }
            return false;
        }
        internal void Share(string mode, string source)
        {
            Cancel();
            if (Mode == "Separate") Default = Get(source).Copy();
            Mode = mode;
        }
        public Item Find(string id) { return Items.FirstOrDefault(i => Same.Equals(i.File,id)); }
        public string Title(string id)
        {
            int n = Array.IndexOf(Presets, id);
            return n >= 0 ? Names[n] : id == "Off" ? "Фон Windows" : Find(id)?.Title ?? "Файл недоступен";
        }
        public void Remove(string id)
        {
            Items.RemoveAll(i => Same.Equals(i.File, id));
            foreach (var s in Screens.Values.Concat(new[] { Default })) {
                s.Queue.RemoveAll(x => Same.Equals(x, id));
                s.Frames.Remove(id);
                if (s.Queue.Count < 2) s.Minutes = 0;
                if (Same.Equals(s.Choice, id)) s.Choice = s.Queue.FirstOrDefault() ?? "Off";
            }
            if (Same.Equals(Trial,id)) Cancel();
        }
        public void Normalize()
        {
            if (Version != 1) throw new InvalidDataException("Unsupported wallpaper configuration");
            if (Mode != "Span" && Mode != "Separate") Mode = "Mirror";
            var used = new HashSet<string>(Same);
            Items = (Items ?? new List<Item>()).Where(x => x != null && Catalog.Accepts(x.File) &&
                !string.IsNullOrWhiteSpace(x.Title) && used.Add(x.File)).Take(240).ToList();
            if (Screens == null) Screens = new Dictionary<string, Slot>();
            Screens = Screens.Where(x => x.Value != null && !string.IsNullOrEmpty(x.Key)).Take(64).ToDictionary(x => x.Key,x => x.Value);
            if (Default == null) Default = new Slot();
            foreach (var s in Screens.Values.Concat(new[] { Default }))
            {
                if (!Presets.Contains(s.Choice) && !used.Contains(s.Choice)) s.Choice = "Off";
                if (s.Scale != "Fit" && s.Scale != "Stretch") s.Scale = "Fill";
                var frames=new Dictionary<string,Framing>(Same);
                if(s.Frames!=null) foreach(var entry in s.Frames)
                    if(entry.Value!=null && (Presets.Contains(entry.Key) || used.Contains(entry.Key))) {
                        entry.Value.Normalize(); frames[entry.Key]=entry.Value;
                    }
                s.Frames=frames;
                if (s.Fps != 12 && s.Fps != 30 && s.Fps != 60) s.Fps = 20;
                s.Volume = Math.Max(0,Math.Min(100,s.Volume));
                s.Queue = (s.Queue ?? new List<string>()).Where(x => Presets.Contains(x) || used.Contains(x)).Distinct(Same).ToList();
                if (s.Minutes < 1 || s.Minutes > 1440 || s.Queue.Count < 2) s.Minutes = 0;
                if (s.Since < 0 || s.Since > DateTime.MaxValue.Ticks) s.Since = 0;
                if (s.Frozen < 0 || s.Frozen > DateTime.MaxValue.Ticks) s.Frozen = 0;
            }
        }
        internal Track Resolve(string device, long now, out string problem)
        {
            problem = "";
            Slot s = Get(device);
            bool preview = Trying(device, now);
            string id = preview ? Trial : s.At(now);
            var frame = s.FrameFor(id);
            var t = new Track { Device = device, Scene = id, Scale = frame.Mode, Frame = frame, Volume = s.Volume, Fps = s.Fps,
                Paused = s.Paused && !preview, PauseBattery = PauseBattery, PauseCovered = PauseCovered };
            if (!Enabled) { t.Scene = "Off"; return t; }
            if (Presets.Contains(id) || id == "Off") return t;
            Item entry = Find(id);
            var project = entry == null ? null : Catalog.Open(entry.File);
            if (project == null || (project.Kind == WallpaperKind.Web && !entry.Trusted)) {
                problem = "Не удалось открыть «" + Title(id) + "». Проверьте файл и выберите его снова.";
                t.Scene = "Off";
            } else {
                t.Scene = "Custom"; t.File = project.File;
                if (project.Kind==WallpaperKind.Video) t.Ambience = entry.SoundPath();
            }
            return t;
        }
    }

    internal sealed class Store
    {
        internal readonly string Folder, PathName, Status;
        static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength = 4194304, RecursionLimit = 16 }; }
        internal Store(string root)
        {
            Folder = Path.GetFullPath(root);
            Directory.CreateDirectory(Folder);
            PathName = Path.Combine(Folder, "library.json");
            Status = Path.Combine(Folder, "status.txt");
        }
        internal static string Read(string file)
        {
            using (var input = new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite | FileShare.Delete))
            using (var text = new StreamReader(input, Encoding.UTF8)) {
                if (input.Length > 4194304) throw new InvalidDataException();
                return text.ReadToEnd();
            }
        }
        internal static void Write(string path, string value, bool backup)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try {
                File.WriteAllText(temp,value,new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temp,path,backup ? path + ".bak" : null);
                else File.Move(temp,path);
            } finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        internal Library Load()
        {
            foreach (var file in new[] { PathName, PathName + ".bak" }) {
                if (!File.Exists(file)) continue;
                try {
                    var v = Json().Deserialize<Library>(Read(file));
                    if (v.Version != 1) throw new NotSupportedException();
                    v.Normalize(); return v;
                } catch (NotSupportedException) { throw; }
                catch { if (file.EndsWith(".bak") || !File.Exists(PathName + ".bak")) throw; }
            }
            return new Library();
        }
        internal Library Change(Action<Library> edit, bool initialize = false)
        {
            // A file lock works even if a separate gallery has the library open.
            FileStream gate = null;
            for (int i=0; gate == null; ++i)
                try { gate = new FileStream(Path.Combine(Folder,"library.lock"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None); }
                catch (IOException) { if (i > 25) throw; Thread.Sleep(12); }
            using (gate)
            {
                var next = Load();
                if (initialize && File.Exists(PathName)) return next;
                edit(next); next.Normalize();
                Write(PathName,Json().Serialize(next),true);
                return next;
            }
        }
        static Dictionary<string,object> Previous(string legacy)
        {
            if (string.IsNullOrEmpty(legacy)) return null;
            Exception failure = null;
            foreach (string path in new[] { legacy, legacy + ".bak" })
            {
                try
                {
                    var values = Json().Deserialize<Dictionary<string,object>>(Read(path));
                    if (values == null) throw new InvalidDataException("Empty settings");
                    if (values.ContainsKey("scene")) return values;
                    // A build without the module may already have saved shell-only settings.
                    if (path == legacy) failure = null;
                }
                catch (FileNotFoundException) {}
                catch (DirectoryNotFoundException) {}
                catch (Exception error) { failure = error; }
            }
            if (failure != null) throw new InvalidDataException("Could not read previous wallpaper settings", failure);
            return null;
        }
        internal void Initialize(string legacy)
        {
            if (File.Exists(PathName)) return;
            Change(v => {
                if (File.Exists(PathName + ".bak")) return;
                var values = Previous(legacy);
                if (values == null) return;
                Func<string,string> get = key => values.ContainsKey(key) ? Convert.ToString(values[key]) : "";
                string scene = get("scene");
                if (scene == "") return;
                if (scene == "Off") v.Enabled = false;
                else if (Library.Presets.Contains(scene)) v.Default.Choice = scene;
                bool paused; int fps;
                if (bool.TryParse(get("scenePaused"),out paused)) v.Default.Paused = paused;
                if (int.TryParse(get("sceneFps"),out fps)) v.Default.Fps = fps;
                string selected = Uri.UnescapeDataString(get("sceneFile"));
                var paths = get("library").Split('|').Select(Uri.UnescapeDataString).ToList();
                if (scene == "Custom") paths.Insert(0,selected);
                foreach (string name in paths.Distinct(Library.Same).Take(240)) {
                    if (!Catalog.Accepts(name)) continue;
                    string ext = Path.GetExtension(name).ToLowerInvariant();
                    bool web = ext == ".htm" || ext == ".html";
                    var entry = new Item { File = name, Title = Path.GetFileNameWithoutExtension(name),
                        Kind = web ? "Web" : new[] { ".bmp", ".jpg", ".jpeg", ".png" }.Contains(ext) ? "Image" : "Video" };
                    v.Items.Add(entry);
                    // Old HTML used a different browser. Require confirmation in the new one.
                    if (scene == "Custom" && Library.Same.Equals(name,selected)) v.Default.Choice = web ? "Off" : name;
                }
            },true);
        }
    }
}
