// Draws the MacShell cursor set and writes .cur / .ani files. C# 5 only: compiled by Add-Type in Windows PowerShell 5.1.
// All shapes are defined in a 32 x 32 unit box and rendered separately for every pixel size.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace MacShellCursors
{
    public class Role
    {
        public string Name;
        public float HotX, HotY;                 // units of the 32 box; floor(u * size / 32) gives the pixel
        public int Frames = 1, Jiffies;
        public Action<Graphics, int, float> Draw; // graphics in units, pixel size, phase 0..1
        public string FileName { get { return Name + (Frames > 1 ? ".ani" : ".cur"); } }
    }

    public static class Generator
    {
        public static readonly int[] Sizes = { 32, 48, 64, 96, 128 };
        const float Outline = 1f;
        static readonly Color Ink = Color.FromArgb(255, 0, 0, 0);
        static readonly Color Blue = Color.FromArgb(255, 10, 122, 245);
        static readonly Color Red = Color.FromArgb(255, 238, 58, 50);

        public static string[] Build(string folder)
        {
            var log = new List<string>();
            foreach (Role r in Roles())
            {
                var frames = new List<byte[]>();
                for (int f = 0; f < r.Frames; f++) frames.Add(CurFile(r, (float)f / r.Frames, r.Frames > 1));
                byte[] data = r.Frames == 1 ? frames[0] : AniFile(frames, r.Jiffies);
                File.WriteAllBytes(Path.Combine(folder, r.FileName), data);
                log.Add(r.FileName + "  " + data.Length + " bytes");
            }
            return log.ToArray();
        }

        static List<Role> Roles()
        {
            var l = new List<Role>();
            Add(l, "Arrow", 2, 2, delegate(Graphics g, int s, float t) { Arrow(g); });
            Add(l, "Help", 2, 2, delegate(Graphics g, int s, float t) { Arrow(g); HelpBadge(g); });
            Add(l, "AppStarting", 2, 2, delegate(Graphics g, int s, float t) { Arrow(g); Wheel(g, 20f, 20f, 5.6f, t); }).Frames = 30;
            Add(l, "Wait", 16, 16, delegate(Graphics g, int s, float t) { Wheel(g, 16, 16, 9.5f, t); }).Frames = 30;
            Add(l, "Crosshair", 16, 16, Crosshair);
            Add(l, "IBeam", 16, 16, IBeam);
            Add(l, "NWPen", 3, 3, delegate(Graphics g, int s, float t) { Pen(g); });
            Add(l, "No", 2, 2, delegate(Graphics g, int s, float t) { Arrow(g); NoBadge(g); });
            Add(l, "SizeNS", 16, 16, delegate(Graphics g, int s, float t) { DoubleArrow(g, s, 90); });
            Add(l, "SizeWE", 16, 16, delegate(Graphics g, int s, float t) { DoubleArrow(g, s, 0); });
            Add(l, "SizeNWSE", 16, 16, delegate(Graphics g, int s, float t) { DoubleArrow(g, s, 45); });
            Add(l, "SizeNESW", 16, 16, delegate(Graphics g, int s, float t) { DoubleArrow(g, s, -45); });
            Add(l, "SizeAll", 16, 16, delegate(Graphics g, int s, float t) { FourArrow(g, s); });
            Add(l, "UpArrow", 16, 4, delegate(Graphics g, int s, float t) { UpArrow(g, s); });
            Add(l, "Hand", 11.5f, 4, delegate(Graphics g, int s, float t) { Hand(g); });
            Add(l, "Pin", 2, 2, delegate(Graphics g, int s, float t) { Arrow(g); PinBadge(g); });
            Add(l, "Person", 2, 2, delegate(Graphics g, int s, float t) { Arrow(g); PersonBadge(g); });
            foreach (Role r in l) if (r.Frames > 1) r.Jiffies = 2; // 30 frames x 2/60 s = one turn a second
            return l;
        }

        static Role Add(List<Role> l, string name, float hx, float hy, Action<Graphics, int, float> draw)
        {
            var r = new Role { Name = name, HotX = hx, HotY = hy, Draw = draw };
            l.Add(r);
            return r;
        }

        // ---------- shapes ----------

        static PointF P(double x, double y) { return new PointF((float)x, (float)y); }

        // A width in units that is a whole number of device pixels, so straight strokes stay crisp.
        static float SnapWidth(float units, int s) { return Math.Max(1f, (float)Math.Floor(units * s / 32f + 0.5f)) * 32f / s; }

        static GraphicsPath RoundPoly(PointF[] p, params float[] radii)
        {
            var path = new GraphicsPath(FillMode.Winding);
            int n = p.Length;
            for (int i = 0; i < n; i++)
            {
                PointF a = p[(i + n - 1) % n], b = p[i], c = p[(i + 1) % n];
                float r = radii.Length == 1 ? radii[0] : radii[i];
                PointF q0 = Toward(b, a, r), q1 = Toward(b, c, r);
                path.AddBezier(q0, Mix(q0, b, 0.62f), Mix(q1, b, 0.62f), q1);
            }
            path.CloseFigure();
            return path;
        }
        static PointF Mix(PointF a, PointF b, float t) { return new PointF(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t); }
        static PointF Toward(PointF from, PointF to, float d)
        {
            float len = (float)Math.Sqrt((to.X - from.X) * (to.X - from.X) + (to.Y - from.Y) * (to.Y - from.Y));
            return Mix(from, to, Math.Min(0.5f, d / len));
        }

        static void Stroke(Graphics g, GraphicsPath p, Color c, float width)
        {
            using (var pen = new Pen(c, width) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawPath(pen, p);
        }
        static void Fill(Graphics g, GraphicsPath p, Color c) { using (var b = new SolidBrush(c)) g.FillPath(b, p); }
        static void Outlined(Graphics g, GraphicsPath p, Color fill, Color line, float w) { Stroke(g, p, line, w * 2); Fill(g, p, fill); }
        static GraphicsPath Circle(float cx, float cy, float r) { var p = new GraphicsPath(); p.AddEllipse(cx - r, cy - r, r * 2, r * 2); return p; }

        // Symmetric about an axis 22.5 degrees off vertical: left edge vertical, right edge at 45 degrees.
        static void Arrow(Graphics g)
        {
            const double L = 15.2, half = 1.4, end = 17.9, tx = 2, ty = 2;
            double ax = Math.Sin(Math.PI / 8), ay = Math.Cos(Math.PI / 8);
            double notch = L * ay - (L * ax - half) * (ax / ay);
            Func<double, double, PointF> at = delegate(double along, double across) { return P(tx + along * ax + across * ay, ty + along * ay - across * ax); };
            var pts = new[] { P(tx, ty), P(tx, ty + L), at(notch, -half), at(end, -half), at(end, half), at(notch, half), P(tx + L * Math.Sqrt(0.5), ty + L * Math.Sqrt(0.5)) };
            using (var p = RoundPoly(pts, 0.35f, 0.5f, 0.1f, 0.5f, 0.5f, 0.1f, 0.5f)) Outlined(g, p, Ink, Color.White, Outline);
        }

        const float BX = 20f, BY = 20f, BR = 5.4f; // badge circle

        static void Badge(Graphics g, Color c) { using (var p = Circle(BX, BY, BR)) Outlined(g, p, c, Color.White, Outline); }

        static void HelpBadge(Graphics g)
        {
            Badge(g, Blue);
            using (var p = new GraphicsPath())
            {
                p.AddArc(BX - 1.9f, BY - 3.5f, 3.8f, 3.8f, 180, 220);
                p.AddLine(BX, BY + 0.7f, BX, BY + 0.95f);
                Stroke(g, p, Color.White, 1.35f);
            }
            using (var d = Circle(BX, BY + 3.1f, 0.85f)) Fill(g, d, Color.White);
        }

        static void NoBadge(Graphics g)
        {
            const float r = 4.5f, w = 2f;
            float k = r * (float)Math.Sqrt(0.5);
            using (var p = new GraphicsPath())
            {
                p.AddEllipse(BX - r, BY - r, r * 2, r * 2);
                p.StartFigure();
                p.AddLine(BX - k, BY - k, BX + k, BY + k);
                using (var disc = Circle(BX, BY, r)) Fill(g, disc, Color.White);
                Stroke(g, p, Color.White, w + Outline * 2);
                Stroke(g, p, Red, w);
            }
        }

        static void PinBadge(Graphics g)
        {
            const float cx = BX, cy = 18.2f, r = 4.4f, tip = 27.2f;
            using (var p = new GraphicsPath())
            {
                p.AddArc(cx - r, cy - r, r * 2, r * 2, 160, 220);
                p.AddBezier(cx + r * 0.94f, cy + r * 0.342f, cx + 3.2f, cy + 4.4f, cx + 1.2f, cy + 6f, cx, tip);
                p.AddBezier(cx, tip, cx - 1.2f, cy + 6f, cx - 3.2f, cy + 4.4f, cx - r * 0.94f, cy + r * 0.342f);
                p.CloseFigure();
                Outlined(g, p, Red, Color.White, Outline);
            }
            using (var d = Circle(cx, cy, 1.7f)) Fill(g, d, Color.White);
        }

        static void PersonBadge(Graphics g)
        {
            Badge(g, Blue);
            GraphicsState st = g.Save();
            using (var clip = Circle(BX, BY, BR - 0.7f)) g.SetClip(clip, CombineMode.Intersect);
            using (var body = Circle(BX, BY + 5f, 3.7f)) Fill(g, body, Color.White);
            using (var head = Circle(BX, BY - 1.4f, 1.95f)) Fill(g, head, Color.White);
            g.Restore(st);
        }

        static readonly Color[] WheelColors = {
            Color.FromArgb(255, 69, 58), Color.FromArgb(255, 159, 10), Color.FromArgb(255, 214, 10),
            Color.FromArgb(50, 205, 80), Color.FromArgb(20, 140, 255), Color.FromArgb(180, 90, 240) };

        static void Wheel(Graphics g, float cx, float cy, float r, float phase)
        {
            using (var ring = Circle(cx, cy, r)) Stroke(g, ring, Color.White, 1.2f);
            GraphicsState st = g.Save();
            using (var clip = Circle(cx, cy, r + 0.2f))
            {
                // Sectors swirl: the boundary angle grows with the radius. Each one overlaps the next to hide seams.
                const int steps = 28;
                const double twist = Math.PI / 3.2, overlap = 0.03;
                for (int i = 0; i < 6; i++)
                {
                    double a0 = phase * 2 * Math.PI + i * Math.PI / 3, a1 = a0 + Math.PI / 3 + (i < 5 ? overlap : 0);
                    var pts = new List<PointF>();
                    for (int k = 0; k <= steps; k++) pts.Add(Polar(cx, cy, r * k / steps, a0 + twist * k / steps));
                    for (int k = 1; k < steps; k++) pts.Add(Polar(cx, cy, r, a0 + twist + (a1 - a0) * k / steps));
                    for (int k = steps; k > 0; k--) pts.Add(Polar(cx, cy, r * k / steps, a1 + twist * k / steps));
                    using (var b = new SolidBrush(WheelColors[i])) g.FillPolygon(b, pts.ToArray());
                }
                using (var sheen = Circle(cx, cy, r))
                using (var b = new PathGradientBrush(sheen))
                {
                    b.CenterPoint = new PointF(cx - r * 0.3f, cy - r * 0.42f);
                    b.InterpolationColors = new ColorBlend {
                        Colors = new[] { Color.FromArgb(70, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(120, 255, 255, 255) },
                        Positions = new[] { 0f, 0.3f, 0.45f, 1f } };
                    g.FillPath(b, sheen);
                }
            }
            g.Restore(st);
        }
        static PointF Polar(float cx, float cy, double r, double a) { return P(cx + r * Math.Cos(a), cy + r * Math.Sin(a)); }

        // Centre of a stroke w units wide whose edges fall on pixel borders around the hotspot pixel at size / 2.
        static float SnapCentre(float w, int s)
        {
            int n = (int)Math.Round(w * s / 32f);
            return (s / 2 - n / 2 + n / 2f) * 32f / s;
        }

        static void Crosshair(Graphics g, int s, float t)
        {
            float w = SnapWidth(1f, s), o = SnapWidth(Outline, s), c = SnapCentre(w, s);
            const float len = 10.5f;
            using (var white = new SolidBrush(Color.White))
            using (var ink = new SolidBrush(Ink))
            {
                float a = w / 2 + o, b = len + o;
                g.FillRectangle(white, c - b, c - a, b * 2, a * 2);
                g.FillRectangle(white, c - a, c - b, a * 2, b * 2);
                g.FillRectangle(ink, c - len, c - w / 2, len * 2, w);
                g.FillRectangle(ink, c - w / 2, c - len, w, len * 2);
            }
        }

        static void IBeam(Graphics g, int s, float t)
        {
            float w = SnapWidth(1f, s), o = SnapWidth(Outline, s), c = SnapCentre(w, s);
            using (var p = new GraphicsPath())
            {
                foreach (int v in new[] { -1, 1 })
                    foreach (int h in new[] { -1, 1 })
                    {
                        p.StartFigure();
                        p.AddBezier(c + h * 3f, c + v * 9f, c + h * 1.4f, c + v * 9f, c, c + v * 8.6f, c, c + v * 7f);
                    }
                p.StartFigure();
                p.AddLine(c, c - 7f, c, c + 7f);
                Stroke(g, p, Color.White, w + o * 2);
                Stroke(g, p, Ink, w);
            }
        }

        static void Pen(Graphics g)
        {
            GraphicsState st = g.Save();
            g.TranslateTransform(3, 3);
            g.RotateTransform(45);
            using (var p = RoundPoly(new[] { P(0, 0), P(6, -2.3), P(23.5, -2.3), P(23.5, 2.3), P(6, 2.3) }, 0.3f, 0.8f, 1.5f, 1.5f, 0.8f)) Outlined(g, p, Ink, Color.White, Outline);
            using (var p = new GraphicsPath())
            {
                p.AddBezier(6.6f, -2.3f, 7.4f, -1f, 7.4f, 1f, 6.6f, 2.3f);
                p.StartFigure();
                p.AddLine(19.2f, -2.3f, 19.2f, 2.3f);
                using (var pen = new Pen(Color.White, 0.9f)) g.DrawPath(pen, p);
            }
            g.Restore(st);
        }

        static void DoubleArrow(Graphics g, int s, float angle)
        {
            float h = SnapWidth(1f, s);
            const float tip = 10.5f, back = 5.3f, wing = 4.3f;
            GraphicsState st = g.Save();
            g.TranslateTransform(16, 16);
            g.RotateTransform(angle);
            var pts = new[] { P(-tip, 0), P(-back, -wing), P(-back, -h), P(back, -h), P(back, -wing), P(tip, 0), P(back, wing), P(back, h), P(-back, h), P(-back, wing) };
            using (var p = RoundPoly(pts, 0.35f, 0.5f, 0.05f, 0.05f, 0.5f, 0.35f, 0.5f, 0.05f, 0.05f, 0.5f)) Outlined(g, p, Ink, Color.White, Outline);
            g.Restore(st);
        }

        static void FourArrow(Graphics g, int s)
        {
            float h = SnapWidth(1f, s);
            const float tip = 11.5f, back = 7.3f, wing = 3.5f;
            var pts = new List<PointF>();
            var radii = new List<float>();
            for (int q = 0; q < 4; q++)
            {
                var local = new[] { P(h, -h), P(back, -h), P(back, -wing), P(tip, 0), P(back, wing), P(back, h) };
                var r = new[] { 0.05f, 0.05f, 0.5f, 0.35f, 0.5f, 0.05f };
                for (int i = 0; i < local.Length; i++)
                {
                    float x = local[i].X, y = local[i].Y;
                    for (int k = 0; k < q; k++) { float n = -y; y = x; x = n; }
                    pts.Add(P(16 + x, 16 + y));
                    radii.Add(r[i]);
                }
            }
            using (var p = RoundPoly(pts.ToArray(), radii.ToArray())) Outlined(g, p, Ink, Color.White, Outline);
        }

        static void UpArrow(Graphics g, int s)
        {
            float h = SnapWidth(1f, s);
            var pts = new[] { P(16, 4), P(21, 10.5), P(16 + h, 10.5), P(16 + h, 22), P(16 - h, 22), P(16 - h, 10.5), P(11, 10.5) };
            using (var p = RoundPoly(pts, 0.35f, 0.5f, 0.05f, 0.4f, 0.4f, 0.05f, 0.5f)) Outlined(g, p, Ink, Color.White, Outline);
        }

        static void Capsule(GraphicsPath p, float x0, float x1, float top, float bottom)
        {
            float w = x1 - x0;
            p.StartFigure();
            p.AddArc(x0, top, w, w, 180, 180);
            p.AddLine(x1, bottom, x0, bottom);
            p.CloseFigure();
        }

        // White hand with a black outline: overlapping parts are all stroked first and then filled, which merges them.
        static void Hand(Graphics g)
        {
            using (var p = new GraphicsPath(FillMode.Winding))
            using (var palm = new GraphicsPath())
            using (var thumb = new GraphicsPath())
            {
                Capsule(p, 9.8f, 13.2f, 4f, 17f);
                Capsule(p, 13.2f, 16.4f, 9.6f, 17f);
                Capsule(p, 16.4f, 19.4f, 10.3f, 17f);
                Capsule(p, 19.4f, 22f, 11.6f, 17f);
                palm.AddBezier(9.8f, 15f, 9.8f, 19f, 11.6f, 20f, 11.8f, 23.6f);
                palm.AddLine(11.8f, 23.6f, 20.2f, 23.6f);
                palm.AddBezier(20.2f, 23.6f, 20.4f, 20.6f, 22f, 19.4f, 22f, 15f);
                palm.CloseFigure();
                thumb.AddBezier(6.6f, 14.2f, 8.2f, 15f, 8.8f, 18f, 11.4f, 19.6f);
                Stroke(g, thumb, Ink, 3f + 2.1f);
                Stroke(g, palm, Ink, 2.1f);
                Stroke(g, p, Ink, 2.1f);
                Stroke(g, thumb, Color.White, 3f);
                Fill(g, palm, Color.White);
                Fill(g, p, Color.White);
                using (var folds = new GraphicsPath())
                {
                    foreach (float x in new[] { 13.2f, 16.4f, 19.4f }) { folds.StartFigure(); folds.AddLine(x, 11.8f, x, 15.6f); }
                    Stroke(g, folds, Ink, 0.85f);
                }
            }
        }

        // ---------- rendering ----------

        // Straight-alpha BGRA, top-down. Drawn oversampled, box-filtered in premultiplied space, soft shadow added below.
        static byte[] Render(Role r, int s, float phase)
        {
            int k = s <= 48 ? 8 : 6, big = s * k;
            var col = new float[s * s * 4];
            using (var bmp = new Bitmap(big, big, PixelFormat.Format32bppPArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.ScaleTransform(big / 32f, big / 32f);
                    r.Draw(g, s, phase);
                }
                BitmapData d = bmp.LockBits(new Rectangle(0, 0, big, big), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                var raw = new byte[d.Stride * big];
                Marshal.Copy(d.Scan0, raw, 0, raw.Length);
                bmp.UnlockBits(d);
                for (int y = 0; y < big; y++)
                    for (int x = 0; x < big; x++)
                    {
                        int si = y * d.Stride + x * 4, di = ((y / k) * s + x / k) * 4;
                        for (int c = 0; c < 4; c++) col[di + c] += raw[si + c];
                    }
                for (int i = 0; i < col.Length; i++) col[i] /= 255f * k * k;
            }

            float[] shadow = Shadow(col, s);
            var res = new byte[s * s * 4];
            for (int i = 0; i < s * s; i++)
            {
                float a = col[i * 4 + 3], total = a + shadow[i] * (1 - a);
                if (total < 1f / 255f) continue;
                for (int c = 0; c < 3; c++) res[i * 4 + c] = (byte)Math.Min(255, col[i * 4 + c] / total * 255f + 0.5f);
                res[i * 4 + 3] = (byte)Math.Min(255, total * 255f + 0.5f);
            }
            return res;
        }

        static float[] Shadow(float[] col, int s)
        {
            float u = s / 32f, sigma = 0.95f * u, strength = 0.38f;
            int dy = Math.Max(1, (int)Math.Round(0.9f * u)), rad = (int)Math.Ceiling(sigma * 3);
            var w = new float[rad * 2 + 1];
            float sum = 0;
            for (int i = -rad; i <= rad; i++) sum += w[i + rad] = (float)Math.Exp(-i * i / (2 * sigma * sigma));
            var tmp = new float[s * s];
            var res = new float[s * s];
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                    for (int i = -rad; i <= rad; i++)
                        if (x + i >= 0 && x + i < s) tmp[y * s + x] += col[(y * s + x + i) * 4 + 3] * w[i + rad] / sum;
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                    for (int i = -rad; i <= rad; i++)
                    {
                        int yy = y - dy + i;
                        if (yy >= 0 && yy < s) res[y * s + x] += tmp[yy * s + x] * w[i + rad] / sum * strength;
                    }
            return res;
        }

        // ---------- files ----------

        // Animations store every image as PNG. As plain DIBs the five sizes do not load from an .ani: Windows rejects the
        // file when an image starts beyond roughly 64 KB inside its frame. Mixing does not work either: next to a DIB
        // of another size the PNG images are never picked.
        static byte[] CurFile(Role r, float phase, bool png)
        {
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write((short)0); w.Write((short)2); w.Write((short)Sizes.Length);
            int offset = 6 + 16 * Sizes.Length;
            var images = new List<byte[]>();
            foreach (int s in Sizes)
            {
                byte[] pixels = Render(r, s, phase), img = png ? Png(pixels, s) : Dib(pixels, s);
                images.Add(img);
                w.Write((byte)s); w.Write((byte)s); w.Write((byte)0); w.Write((byte)0);
                w.Write((short)Math.Floor(r.HotX * s / 32f)); w.Write((short)Math.Floor(r.HotY * s / 32f));
                w.Write(img.Length); w.Write(offset);
                offset += img.Length;
            }
            foreach (byte[] img in images) w.Write(img);
            w.Flush();
            return ms.ToArray();
        }

        static byte[] Png(byte[] bgra, int s)
        {
            using (var bmp = new Bitmap(s, s, PixelFormat.Format32bppArgb))
            using (var ms = new MemoryStream())
            {
                BitmapData d = bmp.LockBits(new Rectangle(0, 0, s, s), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                Marshal.Copy(bgra, 0, d.Scan0, bgra.Length); // stride is s * 4 at 32 bits
                bmp.UnlockBits(d);
                bmp.Save(ms, ImageFormat.Png);
                return ms.ToArray();
            }
        }

        static byte[] Dib(byte[] bgra, int s)
        {
            int maskStride = (s + 31) / 32 * 4;
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(40); w.Write(s); w.Write(s * 2); w.Write((short)1); w.Write((short)32); w.Write(0);
            w.Write(s * s * 4 + maskStride * s); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
            for (int y = s - 1; y >= 0; y--) w.Write(bgra, y * s * 4, s * 4);
            for (int y = s - 1; y >= 0; y--)
            {
                var row = new byte[maskStride];
                for (int x = 0; x < s; x++) if (bgra[(y * s + x) * 4 + 3] == 0) row[x / 8] |= (byte)(0x80 >> (x % 8));
                w.Write(row);
            }
            w.Flush();
            return ms.ToArray();
        }

        static byte[] AniFile(List<byte[]> frames, int jiffies)
        {
            var list = new MemoryStream();
            var lw = new BinaryWriter(list);
            lw.Write(Encoding.ASCII.GetBytes("fram"));
            foreach (byte[] f in frames) Chunk(lw, "icon", f);
            var anih = new MemoryStream();
            var aw = new BinaryWriter(anih);
            // size, frames, steps, cx, cy, bits, planes, default rate, flags (1 = frames are icon/cursor files)
            foreach (int v in new[] { 36, frames.Count, frames.Count, 0, 0, 32, 1, jiffies, 1 }) aw.Write(v);
            var body = new MemoryStream();
            var bw = new BinaryWriter(body);
            bw.Write(Encoding.ASCII.GetBytes("ACON"));
            Chunk(bw, "anih", anih.ToArray());
            Chunk(bw, "LIST", list.ToArray());
            var file = new MemoryStream();
            Chunk(new BinaryWriter(file), "RIFF", body.ToArray());
            return file.ToArray();
        }

        static void Chunk(BinaryWriter w, string id, byte[] data)
        {
            w.Write(Encoding.ASCII.GetBytes(id)); w.Write(data.Length); w.Write(data);
            if (data.Length % 2 == 1) w.Write((byte)0);
            w.Flush();
        }
    }
}
