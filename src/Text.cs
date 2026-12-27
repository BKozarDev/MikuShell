// Text for our panels. The Mac font on this PC is SF Pro Display, the cut for large headings: its letters stand so close that small
// text sticks together. A Mac spaces it out at small sizes; WPF has no setting for that, so the letters are placed here.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace MacShell
{
    // Laid out once, drawn many times. Width and height are known after creation.
    public class MacLine
    {
        class Part { public Geometry Shape; public double At, Low, For; public GlyphTypeface Face; public ushort[] Glyphs; public double[] Steps; public double X; }
        class Row { public readonly List<Part> Parts = new List<Part>(); public double Width; }
        readonly List<Row> rows = new List<Row>(); readonly FormattedText plain; readonly Brush brush; readonly double size, line, rise;
        public double Width { get; private set; } public double Height { get; private set; } public double WidthIncludingTrailingWhitespace { get; private set; }

        internal bool Trimmed { get; private set; }

        struct FaceKey { public string Family; public int Weight; }
        static readonly Dictionary<FaceKey, GlyphTypeface[]> faces = new Dictionary<FaceKey, GlyphTypeface[]>();
        static readonly string[] Spare = { "Segoe UI Variable Text", "Segoe UI", "Segoe UI Symbol" };
        // The first of the family's fonts that is installed, then the ones that fill in for missing characters.
        static GlyphTypeface[] Faces(FontFamily f, FontWeight w)
        {
            var key = new FaceKey { Family = f.Source, Weight = w.ToOpenTypeWeight() }; GlyphTypeface[] r; lock (faces) if (faces.TryGetValue(key, out r)) return r;
            var l = new List<GlyphTypeface>(); var known = new HashSet<string>(Fonts.SystemFontFamilies.Select(x => x.Source), StringComparer.OrdinalIgnoreCase);
            foreach (string n in f.Source.Split(',').Select(x => x.Trim()).Concat(Spare).Distinct())
            {
                GlyphTypeface g; if (known.Contains(n) && new Typeface(new FontFamily(n), FontStyles.Normal, w, FontStretches.Normal).TryGetGlyphTypeface(out g)) l.Add(g);
            }
            r = l.ToArray(); lock (faces) faces[key] = r; return r;
        }
        // What the text cut of the font has more than the heading cut, as a part of the size.
        static double Spacing(double size) { return size >= 22 ? 0 : size <= 11 ? 0.034 : 0.034 * (22 - size) / 11; }

        public MacLine(string text, FontFamily family, double size, FontWeight weight, Brush brush, double max = 0, bool wrap = false, bool cut = true, double high = 0, int most = int.MaxValue, double scale = 1, bool checkTip = false)
        {
            this.brush = brush; this.size = size; text = Clean(text ?? ""); line = high > 0 ? high : Math.Ceiling(family.LineSpacing * size); rise = family.Baseline * size + (line - family.LineSpacing * size) / 2;
            var f = Faces(family, weight);
            // Emoji, right-to-left and joined scripts need the full layout of WPF.
            if (f.Length == 0 || text.Any(c => c > 0x7F && !char.IsWhiteSpace(c) && (char.IsSurrogate(c) || (c >= 0x300 && c <= 0x36F) || (c >= 0x590 && c < 0x1100) || f.All(g => !g.CharacterToGlyphMap.ContainsKey(c)))))
            {
                plain = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(family, FontStyles.Normal, weight, FontStretches.Normal), size, brush ?? Brushes.White, 1) { Trimming = cut || wrap ? TextTrimming.CharacterEllipsis : TextTrimming.None };
                if (checkTip && !wrap && max > 0) Trimmed = text.IndexOf('\n') >= 0 || plain.Width > max;
                if (max > 0) plain.MaxTextWidth = max; if (high > 0) plain.LineHeight = high;
                double full = checkTip && wrap && most < int.MaxValue ? plain.Height : 0;
                plain.MaxLineCount = wrap ? Math.Max(1, most) : max > 0 ? 1 : text.Count(c => c == '\n') + 1; if (full > plain.Height) Trimmed = true;
                Width = plain.Width; Height = Math.Ceiling(plain.Height); WidthIncludingTrailingWhitespace = plain.WidthIncludingTrailingWhitespace; return;
            }
            double add = f[0].FamilyNames.Values.Any(n => n.StartsWith("SF Pro Display", StringComparison.OrdinalIgnoreCase)) ? Spacing(size / scale) * size : 0; // the size that is seen decides
            foreach (string s in text.Split('\n')) Break(new string(s.Select(c => char.IsWhiteSpace(c) && f.All(g => !g.CharacterToGlyphMap.ContainsKey(c)) ? ' ' : c).ToArray()), f, add, max > 0 ? max : double.PositiveInfinity, wrap, cut, most);
            foreach (var r in rows) Width = Math.Max(Width, r.Width); Height = rows.Count * line;
        }
        // Without characters that are not meant to be seen: control characters, soft hyphens, marks without a width.
        static string Clean(string s) { return s.Any(Unseen) ? new string(s.Select(c => c == '\t' ? ' ' : c).Where(c => !Unseen(c)).ToArray()) : s; }
        static bool Unseen(char c) { return (char.IsControl(c) && c != '\n') || c == 0xAD || c == 0x200B || c == 0x2060 || c == 0xFEFF; }
        static double Step(GlyphTypeface[] f, char c, double size, double add, out GlyphTypeface face, out ushort glyph)
        {
            glyph = 0; face = f[0]; foreach (var g in f) if (g.CharacterToGlyphMap.TryGetValue(c, out glyph)) { face = g; break; }
            return face.AdvanceWidths[glyph] * size + (face == f[0] ? add : 0);
        }
        void Break(string s, GlyphTypeface[] f, double add, double max, bool wrap, bool cut, int most)
        {
            if (rows.Count >= most) { Trimmed = true; return; } var w = new double[s.Length]; GlyphTypeface face; ushort glyph; for (int i = 0; i < s.Length; i++) w[i] = Step(f, s[i], size, add, out face, out glyph);
            if (!wrap) { WidthIncludingTrailingWhitespace = Math.Max(WidthIncludingTrailingWhitespace, w.Sum()); Fit(s, w, f, add, max, cut); return; }
            int from = 0;
            while (true)
            {
                if (rows.Count == most - 1) { Fit(s.Substring(from), w.Skip(from).ToArray(), f, add, max, true); return; } // the last line that has room
                double sum = 0; int end = from, space = -1;
                while (end < s.Length && (sum + w[end] <= max || s[end] == ' ' || end == from)) { sum += w[end]; if (s[end] == ' ') space = end; end++; }
                if (end < s.Length && space >= from) end = space + 1; // whole words
                Put(s.Substring(from, end - from).TrimEnd(), f, add); from = end; if (from >= s.Length) return;
            }
        }
        void Fit(string s, double[] w, GlyphTypeface[] f, double add, double max, bool cut)
        {
            if (!cut || w.Sum() <= max + 0.5) { Put(s, f, add); return; }
            GlyphTypeface face; ushort glyph; double room = max - Step(f, '\u2026', size, add, out face, out glyph); int n = 0; while (n < s.Length && room >= w[n]) room -= w[n++];
            Trimmed = true; Put(s.Substring(0, n).TrimEnd() + "\u2026", f, add);
        }
        void Put(string s, GlyphTypeface[] f, double add)
        {
            var r = new Row(); rows.Add(r); var g = new List<ushort>(); var st = new List<double>(); GlyphTypeface now = null; double start = 0, x = 0;
            Action flush = delegate { if (g.Count > 0) r.Parts.Add(new Part { Face = now, Glyphs = g.ToArray(), Steps = st.ToArray(), X = start }); g.Clear(); st.Clear(); start = x; };
            foreach (char c in s)
            {
                GlyphTypeface face; ushort glyph; double w = Step(f, c, size, add, out face, out glyph); if (face != now) { flush(); now = face; }
                g.Add(glyph); st.Add(w); x += w;
            }
            flush(); r.Width = Math.Max(0, x - (s.Length > 0 ? add : 0));
        }
        // room and align: for several lines side by side in a wider box. px: device pixels per unit, the base line stands on a whole one.
        public void Draw(DrawingContext dc, Point p, Brush other = null, double room = 0, TextAlignment align = TextAlignment.Left, double px = 1)
        {
            if (plain != null) { if (other != null) plain.SetForegroundBrush(other); if (room > 0) p.X += Math.Max(0, room - plain.Width) * (align == TextAlignment.Center ? 0.5 : align == TextAlignment.Right ? 1 : 0); dc.DrawText(plain, p); return; }
            double y = p.Y + rise;
            foreach (var r in rows)
            {
                double x = p.X + (room > 0 ? (room - r.Width) * (align == TextAlignment.Center ? 0.5 : align == TextAlignment.Right ? 1 : 0) : 0); x = Math.Round(x * px) / px;
                foreach (var t in r.Parts) Letters(dc, other ?? brush, t, x + t.X, Math.Round(y * px) / px, px);
                y += line;
            }
        }
        // Windows smooths small letters only from left to right: round ones get steps at the top and at the bottom and look squashed.
        // As shapes they are smooth in both directions, like on a Mac, which also makes them a trace bolder. Signs are made of straight
        // lines and stay as they are, and so do large letters, which Windows smooths well.
        void Letters(DrawingContext dc, Brush b, Part t, double x, double y, double px)
        {
            if (size * px >= 26 || Signs(t.Face)) { dc.DrawGlyphRun(b, Run(t, x, y, px)); return; }
            if (t.Shape == null || t.At != x || t.Low != y || t.For != px) { var g = Run(t, x, y, px).BuildGeometry(); if (g.CanFreeze) g.Freeze(); t.Shape = g; t.At = x; t.Low = y; t.For = px; }
            dc.DrawGeometry(b, Edge(b, px), t.Shape);
        }
        GlyphRun Run(Part t, double x, double y, double px) { return new GlyphRun(t.Face, 0, false, size, (float)px, t.Glyphs, new Point(x, y), t.Steps, null, null, null, null, null, null); }
        static readonly Dictionary<GlyphTypeface, bool> signs = new Dictionary<GlyphTypeface, bool>();
        static bool Signs(GlyphTypeface f) { bool r; lock (signs) if (signs.TryGetValue(f, out r)) return r; r = f.Symbol || f.FamilyNames.Values.Any(n => n.Contains("Icons") || n.Contains("MDL2")); lock (signs) signs[f] = r; return r; }
        static Pen Edge(Brush b, double px)
        {
            var s = b as SolidColorBrush; if (s == null) return null; var c = s.Color; bool pale = c.R * 0.3 + c.G * 0.59 + c.B * 0.11 > 128;
            var p = new Pen(b, (pale ? 0.24 : 0.1) / px) { LineJoin = PenLineJoin.Round }; if (p.CanFreeze) p.Freeze(); return p;
        }
    }

    // Takes the place of TextBlock: same property names, same inheritance of font and colour.
    public class MacText : FrameworkElement
    {
        static readonly FrameworkPropertyMetadataOptions Both = FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender, Down = Both | FrameworkPropertyMetadataOptions.Inherits;
        public static readonly DependencyProperty TextProperty = DependencyProperty.Register("Text", typeof(string), typeof(MacText), new FrameworkPropertyMetadata("", Both));
        public static readonly DependencyProperty FontFamilyProperty = TextElement.FontFamilyProperty.AddOwner(typeof(MacText), new FrameworkPropertyMetadata(SystemFonts.MessageFontFamily, Down));
        public static readonly DependencyProperty FontSizeProperty = TextElement.FontSizeProperty.AddOwner(typeof(MacText), new FrameworkPropertyMetadata(13.0, Down));
        public static readonly DependencyProperty FontWeightProperty = TextElement.FontWeightProperty.AddOwner(typeof(MacText), new FrameworkPropertyMetadata(FontWeights.Normal, Down));
        public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(typeof(MacText), new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.Inherits));
        public static readonly DependencyProperty TextWrappingProperty = TextBlock.TextWrappingProperty.AddOwner(typeof(MacText), new FrameworkPropertyMetadata(TextWrapping.NoWrap, Both));
        public static readonly DependencyProperty TextTrimmingProperty = TextBlock.TextTrimmingProperty.AddOwner(typeof(MacText), new FrameworkPropertyMetadata(TextTrimming.None, Both));
        public static readonly DependencyProperty TextAlignmentProperty = Block.TextAlignmentProperty.AddOwner(typeof(MacText), new FrameworkPropertyMetadata(TextAlignment.Left, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.Inherits));
        public string Text { get { return (string)GetValue(TextProperty); } set { SetValue(TextProperty, value); } }
        public FontFamily FontFamily { get { return (FontFamily)GetValue(FontFamilyProperty); } set { SetValue(FontFamilyProperty, value); } }
        public double FontSize { get { return (double)GetValue(FontSizeProperty); } set { SetValue(FontSizeProperty, value); } }
        public FontWeight FontWeight { get { return (FontWeight)GetValue(FontWeightProperty); } set { SetValue(FontWeightProperty, value); } }
        public Brush Foreground { get { return (Brush)GetValue(ForegroundProperty); } set { SetValue(ForegroundProperty, value); } }
        public TextWrapping TextWrapping { get { return (TextWrapping)GetValue(TextWrappingProperty); } set { SetValue(TextWrappingProperty, value); } }
        public TextTrimming TextTrimming { get { return (TextTrimming)GetValue(TextTrimmingProperty); } set { SetValue(TextTrimmingProperty, value); } }
        public TextAlignment TextAlignment { get { return (TextAlignment)GetValue(TextAlignmentProperty); } set { SetValue(TextAlignmentProperty, value); } }

        public double LineHeight { get; set; } // 0: what the font asks for
        // Opt in only where a full label is safe to show. Keep explicit tips on parent controls intact.
        public bool TipWhenTrimmed { get; set; }
        MacLine now; double room = -1;
        MacLine Lay(double max)
        {
            bool wrap = TextWrapping != TextWrapping.NoWrap, cut = !wrap && TextTrimming != TextTrimming.None; if (double.IsInfinity(max) || (!wrap && !cut)) max = 0;
            if (now == null || room != max) { now = new MacLine(Text, FontFamily, FontSize, FontWeight, null, max, wrap, cut, LineHeight, wrap && !double.IsInfinity(MaxHeight) ? Math.Max(1, (int)((MaxHeight + 0.5) / (LineHeight > 0 ? LineHeight : Math.Ceiling(FontFamily.LineSpacing * FontSize)))) : int.MaxValue, checkTip: TipWhenTrimmed); room = max; }
            return now;
        }
        protected override Size MeasureOverride(Size a) { now = null; var t = Lay(a.Width); double w = Math.Ceiling(t.Width); return new Size(TextWrapping == TextWrapping.NoWrap && TextTrimming == TextTrimming.None ? w : Math.Min(a.Width, w), Math.Min(a.Height, t.Height)); }
        protected override Size ArrangeOverride(Size a)
        {
            var t = Lay(a.Width + 0.5); if (TipWhenTrimmed) ToolTip = t.Trimmed ? Text : null; return a;
        }
        protected override void OnRender(DrawingContext dc)
        {
            // TextAlignment only matters when the element is wider than its text.
            Lay(ActualWidth + 0.5).Draw(dc, new Point(0, 0), Foreground, ActualWidth, TextAlignment, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        }
        protected override HitTestResult HitTestCore(PointHitTestParameters p) { return new PointHitTestResult(this, p.HitPoint); }
        protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() { return new Peer(this); }
        class Peer : System.Windows.Automation.Peers.FrameworkElementAutomationPeer
        {
            public Peer(MacText t) : base(t) { }
            protected override string GetNameCore() { string s = base.GetNameCore(); return string.IsNullOrEmpty(s) ? ((MacText)Owner).Text : s; }
            protected override System.Windows.Automation.Peers.AutomationControlType GetAutomationControlTypeCore() { return System.Windows.Automation.Peers.AutomationControlType.Text; }
        }
    }
}
