using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MacShell
{
    // Keep emoji as indivisible inline objects so trimming cannot split a surrogate pair,
    // a skin-tone modifier or a sequence joined by U+200D. Names never enter the image cache.
    sealed class ChatLabel : TextBlock
    {
        internal static readonly FontFamily Family = new FontFamily("Segoe UI Variable Text, Segoe UI, Segoe UI Symbol, Segoe UI Emoji");
        static readonly FontFamily EmojiFont = new FontFamily("Segoe UI Emoji, Segoe UI Symbol");
        string caption;
        internal ChatLabel(string text, double size, FontWeight weight, Brush ink = null)
        {
            FontFamily = Family; FontSize = size; FontWeight = weight; Foreground = ink ?? Theme.Text;
            VerticalAlignment = VerticalAlignment.Center; TextTrimming = TextTrimming.CharacterEllipsis;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            SetCaption(text);
        }
        internal void SetCaption(string text)
        {
            text = MacLine.Clean(text);
            if (caption == text) return;
            caption = text; AutomationProperties.SetName(this, text);
            Inlines.Clear();
            int first = 0;
            for (int i = 0; i < text.Length;)
            {
                int n = EmojiLength(text, i);
                if (n == 0) { i += char.IsSurrogatePair(text, i) ? 2 : 1; continue; }
                if (i > first) Inlines.Add(new Run(text.Substring(first, i - first)));
                string part = text.Substring(i, n);
                var size = Math.Round(FontSize * 1.4);
                var box = new Border { Width = size, Height = size, IsHitTestVisible = false,
                    Child = new TextBlock { Text = part, FontSize = FontSize, FontFamily = EmojiFont, FontWeight = FontWeights.Normal,
                        VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Foreground = Foreground } };
                EmojiCache.Show(part, box);
                Inlines.Add(new InlineUIContainer(box) { BaselineAlignment = BaselineAlignment.Center });
                first = i += n;
            }
            if (first == 0) Text = text;
            else if (first < text.Length) Inlines.Add(new Run(text.Substring(first)));
        }
        static int Scalar(string s, int i)
        {
            if (i >= s.Length) return -1;
            return char.IsSurrogatePair(s, i) ? char.ConvertToUtf32(s, i) : s[i];
        }
        static bool Regional(int n) { return n >= 0x1F1E6 && n <= 0x1F1FF; }
        static bool Icon(int n)
        {
            return (n >= 0x1F000 && n <= 0x1FAFF) || (n >= 0x2600 && n <= 0x27BF) ||
                (n >= 0x231A && n <= 0x231B) || (n >= 0x23E9 && n <= 0x23FA) ||
                n == 0x2B50 || n == 0x2B55 || n == 0x3030 || n == 0x303D;
        }
        internal static int EmojiLength(string s, int i)
        {
            int start = i, cp = Scalar(s, i);
            if (cp < 0) return 0;
            if (cp == '#' || cp == '*' || (cp >= '0' && cp <= '9'))
            {
                i++; if (Scalar(s, i) == 0xFE0F) i++;
                return Scalar(s, i) == 0x20E3 ? i - start + 1 : 0;
            }
            if (!Icon(cp) && !(cp >= 0xA9 && cp < 0x3000 && Scalar(s, i + 1) == 0xFE0F)) return 0;
            if (Regional(cp) && Regional(Scalar(s, i + 2))) return 4;
            do
            {
                i += cp >= 0x10000 ? 2 : 1;
                if (Scalar(s, i) == 0xFE0E) return 0;
                if (Scalar(s, i) == 0xFE0F) i++;
                int next = Scalar(s, i); if (next >= 0x1F3FB && next <= 0x1F3FF) i += 2;
                if (cp == 0x1F3F4) while (Scalar(s, i) >= 0xE0020 && Scalar(s, i) <= 0xE007F) i += 2; // the flags of England, Scotland and Wales
                if (Scalar(s, i) != 0x200D || i - start > 25 || !Icon(cp = Scalar(s, i + 1))) break;
                i++;
            } while (true);
            return i - start;
        }
    }

    // Emoji for MacLine, on any thread and at once: a line is often drawn into a picture that is not made again. Only the emoji
    // themselves are kept, never a text.
    static class EmojiInk
    {
        internal static readonly FontFamily Font = new FontFamily("Segoe UI Emoji, Segoe UI Symbol"); internal const double Side = EmojiRaster.Size / EmojiRaster.Em; const int Limit = 256; static readonly object gate = new object();
        static readonly Dictionary<string, BitmapSource> ready = new Dictionary<string, BitmapSource>(); static readonly Queue<string> order = new Queue<string>();
        static EmojiRaster raster; static bool failed; static System.Threading.Timer rest;
        // Null: it has no colours, or Windows cannot draw it.
        public static BitmapSource Get(string s)
        {
            lock (gate)
            {
                BitmapSource p; if (ready.TryGetValue(s, out p)) return p; if (failed) return null;
                try { if (raster == null) raster = new EmojiRaster(); p = raster.Render(s); } catch (Exception e) { failed = true; Log.Write("emoji rendering: " + e.GetType().Name); Rest(); return null; }
                if (order.Count >= Limit) ready.Remove(order.Dequeue()); order.Enqueue(s); ready[s] = p;
                if (rest == null) rest = new System.Threading.Timer(delegate { lock (gate) Rest(); }); rest.Change(10000, -1); return p; // what draws them is not needed for long
            }
        }
        static void Rest() { if (raster != null) raster.Dispose(); raster = null; }
    }

    static class EmojiCache
    {
        const int Limit = 256;
        static readonly Dictionary<string, BitmapSource> ready = new Dictionary<string, BitmapSource>();
        static readonly Queue<string> order = new Queue<string>();
        static readonly Dictionary<string, List<WeakReference<Border>>> waiting = new Dictionary<string, List<WeakReference<Border>>>();
        static DockWorker worker;
        static EmojiRaster batch; // used exclusively on the worker
        static volatile bool failed;
        internal static int Pending { get { return waiting.Count; } }
        static void Set(Border slot, BitmapSource source)
        {
            if (source == null) return;
            var icon = new Image { Source = source, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
            slot.Child = icon;
        }
        internal static void Show(string key, Border slot)
        {
            BitmapSource pic;
            if (ready.TryGetValue(key, out pic)) { Set(slot, pic); return; }
            List<WeakReference<Border>> pending;
            var receiver = new WeakReference<Border>(slot);
            if (waiting.TryGetValue(key, out pending)) { pending.Add(receiver); return; }
            if (waiting.Count >= Limit || failed) return;
            var dispatcher = slot.Dispatcher;
            waiting[key] = new List<WeakReference<Border>> { receiver };
            if (worker == null) worker = new DockWorker();
            worker.Post(delegate
            {
                BitmapSource result = null;
                try
                {
                    if (batch == null) batch = new EmojiRaster();
                    result = batch.Render(key);
                }
                catch (Exception e)
                {
                    if (!failed) Log.Write("emoji rendering: " + e.GetType().Name);
                    failed = true;
                }
                dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate { Complete(key, result); }));
            });
        }
        static void Complete(string key, BitmapSource pic)
        {
            if (order.Count >= Limit) ready.Remove(order.Dequeue());
            order.Enqueue(key); ready[key] = pic;
            var slots = waiting[key]; waiting.Remove(key);
            foreach (var slot in slots) { Border target; if (slot.TryGetTarget(out target)) Set(target, pic); }
            if (waiting.Count == 0)
            {
                var done = batch; batch = null;
                if (done != null) worker.Post(done.Dispose);
                worker.Stop(); worker = null;
            }
        }
    }
}
