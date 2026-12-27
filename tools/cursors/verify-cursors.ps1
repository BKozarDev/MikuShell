# Checks the generated files without touching the registry: parses them, loads each one with Win32, draws preview.png.
# -ZoomSheet: optional path for an enlarged sheet with the hotspot pixel marked.
param([string]$Dir = (Join-Path $PSScriptRoot '..\..\cursors'), [string]$ZoomSheet)
$ErrorActionPreference = 'Stop'
$Dir = (Resolve-Path -LiteralPath $Dir).ProviderPath
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Runtime.InteropServices;
public static class CurWin32 {
    [StructLayout(LayoutKind.Sequential)] public struct ICONINFO { public bool fIcon; public int x, y; public IntPtr mask, color; }
    [StructLayout(LayoutKind.Sequential)] public struct BITMAP { public int type, w, h, wb; public short planes, bpp; public IntPtr bits; }
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadImage(IntPtr inst, string name, uint type, int cx, int cy, uint flags);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadCursorFromFile(string name);
    [DllImport("user32")] static extern bool GetIconInfo(IntPtr h, out ICONINFO i);
    [DllImport("user32")] static extern bool DestroyCursor(IntPtr h);
    [DllImport("user32")] static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr h, int cx, int cy, int step, IntPtr br, int flags);
    [DllImport("user32")] static extern IntPtr GetCursorFrameInfo(IntPtr h, IntPtr reserved, int step, out int rate, out int steps);
    [DllImport("gdi32")] static extern int GetObject(IntPtr h, int n, out BITMAP b);
    [DllImport("gdi32")] static extern bool DeleteObject(IntPtr h);
    static IntPtr Load(string f, int s) {
        IntPtr h = LoadImage(IntPtr.Zero, f, 2, s, s, 0x10);
        if (h == IntPtr.Zero) throw new Exception("LoadImage failed " + Marshal.GetLastWin32Error() + ": " + f);
        return h;
    }
    public static string Info(string f, int s) { // "w,h,bpp,hx,hy,steps,rate"
        IntPtr h = Load(f, s); ICONINFO i; BITMAP b; int rate, steps;
        if (!GetIconInfo(h, out i)) throw new Exception("GetIconInfo failed: " + f);
        GetObject(i.color, Marshal.SizeOf(typeof(BITMAP)), out b);
        GetCursorFrameInfo(h, IntPtr.Zero, 0, out rate, out steps);
        DeleteObject(i.color); DeleteObject(i.mask); DestroyCursor(h);
        return string.Join(",", new[] { b.w, b.h, (int)b.bpp, i.x, i.y, steps, rate });
    }
    // Draws the loaded cursor on grey and returns the largest channel difference from the image stored in the file.
    public static int Diff(string f, int s, int step, byte[] img) {
        const int G = 128; int max = 0;
        using (Bitmap got = Picture(f, s, step, Color.FromArgb(G, G, G))) {
            Bitmap png = img[0] == 0x89 ? new Bitmap(new System.IO.MemoryStream(img)) : null;
            for (int y = 0; y < s; y++) for (int x = 0; x < s; x++) {
                int o = 40 + ((s - 1 - y) * s + x) * 4;
                Color w = png != null ? png.GetPixel(x, y) : Color.FromArgb(img[o + 3], img[o + 2], img[o + 1], img[o]), c = got.GetPixel(x, y);
                max = Math.Max(max, Math.Abs(c.R - (w.R * w.A + G * (255 - w.A)) / 255));
                max = Math.Max(max, Math.Abs(c.G - (w.G * w.A + G * (255 - w.A)) / 255));
                max = Math.Max(max, Math.Abs(c.B - (w.B * w.A + G * (255 - w.A)) / 255));
            }
        }
        return max;
    }
    public static bool FromFile(string f) { IntPtr h = LoadCursorFromFile(f); if (h == IntPtr.Zero) return false; DestroyCursor(h); return true; }
    [DllImport("user32")] static extern IntPtr GetDC(IntPtr w);
    [DllImport("user32")] static extern int ReleaseDC(IntPtr w, IntPtr dc);
    [DllImport("user32")] static extern int FillRect(IntPtr dc, int[] rect, IntPtr brush);
    [DllImport("gdi32")] static extern IntPtr CreateSolidBrush(int bgr);
    [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32")] static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
    [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    // Goes through a screen-compatible bitmap: on the DC of a GDI+ bitmap DrawIconEx ignores the alpha of cursors.
    public static Bitmap Picture(string f, int s, int step, Color bg) {
        IntPtr h = Load(f, s), screen = GetDC(IntPtr.Zero), dc = CreateCompatibleDC(screen), bmp = CreateCompatibleBitmap(screen, s, s);
        IntPtr old = SelectObject(dc, bmp), brush = CreateSolidBrush(ColorTranslator.ToWin32(bg));
        FillRect(dc, new[] { 0, 0, s, s }, brush);
        bool ok = DrawIconEx(dc, 0, 0, h, s, s, step, IntPtr.Zero, 3);
        SelectObject(dc, old);
        Bitmap res = Image.FromHbitmap(bmp);
        DeleteObject(brush); DeleteObject(bmp); DeleteDC(dc); ReleaseDC(IntPtr.Zero, screen); DestroyCursor(h);
        if (!ok) throw new Exception("DrawIconEx failed: " + f);
        return res;
    }
    public static void Draw(Graphics g, string f, int s, int x, int y, Color bg) {
        using (Bitmap b = Picture(f, s, 0, bg)) g.DrawImage(b, x, y, s, s);
    }
}
'@
$sizes = 32, 48, 64, 96, 128
$roles = 'Arrow', 'Help', 'AppStarting', 'Wait', 'Crosshair', 'IBeam', 'NWPen', 'No', 'SizeNS', 'SizeWE', 'SizeNWSE', 'SizeNESW', 'SizeAll', 'UpArrow', 'Hand', 'Pin', 'Person'
$hot = @{ Wait = 16, 16; Crosshair = 16, 16; IBeam = 16, 16; NWPen = 3, 3; SizeNS = 16, 16; SizeWE = 16, 16; SizeNWSE = 16, 16; SizeNESW = 16, 16; SizeAll = 16, 16; UpArrow = 16, 4; Hand = 11.5, 4 }
function Assert($cond, $msg) { if (-not $cond) { throw "CHECK FAILED: $msg" } }

# Checks one .cur image inside $b at $o; returns the visible box (alpha >= 128) of the 32 px image.
function Test-Cur([byte[]]$b, [int]$o, [int]$len, [string]$role, [int]$frame = 0) {
    Assert ([BitConverter]::ToInt16($b, $o) -eq 0 -and [BitConverter]::ToInt16($b, $o + 2) -eq 2) "$role header"
    Assert ([BitConverter]::ToInt16($b, $o + 4) -eq $sizes.Count) "$role image count"
    $h = if ($hot[$role]) { $hot[$role] } else { 2, 2 }
    $next = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $e = $o + 6 + 16 * $i; $s = $sizes[$i]
        Assert ($b[$e] -eq $s -and $b[$e + 1] -eq $s) "$role size $s"
        Assert ([BitConverter]::ToInt16($b, $e + 4) -eq [Math]::Floor($h[0] * $s / 32)) "$role hot x at $s"
        Assert ([BitConverter]::ToInt16($b, $e + 6) -eq [Math]::Floor($h[1] * $s / 32)) "$role hot y at $s"
        $n = [BitConverter]::ToInt32($b, $e + 8); $at = [BitConverter]::ToInt32($b, $e + 12)
        Assert ($at -eq $next) "$role offset at $s"
        $d = $o + $at
        $img = New-Object byte[] $n; [Array]::Copy($b, $d, $img, 0, $n); $script:images["$frame/$s"] = $img
        $next += $n
        if ($b[$d] -eq 0x89) {
            # PNG: signature, big-endian width and height, 8 bits, colour type 6 (RGBA)
            Assert ([BitConverter]::ToString($b, $d, 8) -eq '89-50-4E-47-0D-0A-1A-0A' -and $b[$d + 19] -eq $s -and $b[$d + 23] -eq $s -and $b[$d + 24] -eq 8 -and $b[$d + 25] -eq 6) "$role PNG at $s"
            continue
        }
        Assert ([BitConverter]::ToInt32($b, $d) -eq 40 -and [BitConverter]::ToInt32($b, $d + 4) -eq $s -and [BitConverter]::ToInt32($b, $d + 8) -eq 2 * $s -and [BitConverter]::ToInt16($b, $d + 14) -eq 32) "$role DIB at $s"
        Assert ($n -eq 40 + $s * $s * 4 + [Math]::Floor(($s + 31) / 32) * 4 * $s) "$role byte count at $s"
    }
    Assert ($next -eq $len) "$role total length"
    if ($b[$o + [BitConverter]::ToInt32($b, $o + 18)] -eq 0x89) { return "(PNG, not measured)" }
    $d = $o + [BitConverter]::ToInt32($b, $o + 18) + 40; $x0 = $y0 = 99; $x1 = $y1 = -1
    for ($y = 0; $y -lt 32; $y++) { for ($x = 0; $x -lt 32; $x++) { if ($b[$d + ((31 - $y) * 32 + $x) * 4 + 3] -ge 128) {
        if ($x -lt $x0) { $x0 = $x }; if ($x -gt $x1) { $x1 = $x }; if ($y -lt $y0) { $y0 = $y }; if ($y -gt $y1) { $y1 = $y } } } }
    "x $x0..$x1 y $y0..$y1"
}

foreach ($r in $roles) {
    $ani = $r -in 'Wait', 'AppStarting'
    $file = Join-Path $Dir ($r + $(if ($ani) { '.ani' } else { '.cur' }))
    $b = [IO.File]::ReadAllBytes($file)
    $frames = 1; $script:images = @{}; $worst = 0
    if ($ani) {
        $a = [Text.Encoding]::ASCII
        Assert ($a.GetString($b, 0, 4) -eq 'RIFF' -and [BitConverter]::ToInt32($b, 4) -eq $b.Length - 8 -and $a.GetString($b, 8, 8) -eq 'ACONanih') "$r RIFF"
        $frames = [BitConverter]::ToInt32($b, 24)
        Assert ([BitConverter]::ToInt32($b, 16) -eq 36 -and [BitConverter]::ToInt32($b, 20) -eq 36 -and [BitConverter]::ToInt32($b, 52) -eq 1) "$r anih"
        Assert ($a.GetString($b, 56, 4) -eq 'LIST' -and $a.GetString($b, 64, 4) -eq 'fram') "$r LIST"
        $p = 68
        for ($f = 0; $f -lt $frames; $f++) {
            Assert ($a.GetString($b, $p, 4) -eq 'icon') "$r frame $f"
            $n = [BitConverter]::ToInt32($b, $p + 4); $box = Test-Cur $b ($p + 8) $n $r $f; $p += 8 + $n + $n % 2
        }
        Assert ($p -eq $b.Length) "$r trailing data"
    } else { $box = Test-Cur $b 0 $b.Length $r }
    Assert ([CurWin32]::FromFile($file)) "$r LoadCursorFromFile"
    $h = if ($hot[$r]) { $hot[$r] } else { 2, 2 }
    foreach ($s in $sizes) {
        $want = "$s,$s,32,$([Math]::Floor($h[0] * $s / 32)),$([Math]::Floor($h[1] * $s / 32)),$frames,"
        $got = [CurWin32]::Info($file, $s)
        Assert ($got.StartsWith($want)) "$r at $s via LoadImage: got $got, want $want"
        if ($ani) { Assert ($got -eq "${want}2") "$r rate: $got" }
        foreach ($f in @(0, [int][Math]::Floor($frames / 2)) | Select-Object -Unique) {
            $diff = [CurWin32]::Diff($file, $s, $f, $script:images["$f/$s"]); $worst = [Math]::Max($worst, $diff)
            Assert ($diff -le 3) "$r at $s frame ${f}: drawn pixels differ from the file by $diff"
        }
    }
    '{0,-12} OK  frames {1,2}  visible at 32 px: {2}  max pixel difference {3}' -f $r, $frames, $box, $worst
}

Add-Type -AssemblyName System.Drawing
$light = [Drawing.Color]::FromArgb(245, 245, 247); $dark = [Drawing.Color]::FromArgb(30, 30, 32)
$cw = 392; $ch = 164
$bmp = New-Object Drawing.Bitmap ($cw * 3), ($ch * 6), ([Drawing.Imaging.PixelFormat]::Format32bppRgb)
$g = [Drawing.Graphics]::FromImage($bmp); $g.Clear([Drawing.Color]::FromArgb(120, 120, 124))
$font = New-Object Drawing.Font 'Segoe UI', 9
for ($i = 0; $i -lt $roles.Count; $i++) {
    $r = $roles[$i]; $file = (Get-Item (Join-Path $Dir "$r.*") | Where-Object Extension -in '.cur', '.ani').FullName
    $x = ($i % 3) * $cw + 6; $y = [Math]::Floor($i / 3) * $ch + 4
    $g.DrawString($r, $font, [Drawing.Brushes]::White, $x, $y)
    $y += 20; $cell = 0
    foreach ($bg in $light, $dark) {
        $br = New-Object Drawing.SolidBrush $bg
        $g.FillRectangle($br, $x + $cell, $y, 186, 136)
        [CurWin32]::Draw($g, $file, 32, $x + $cell + 6, $y + 52, $bg)
        [CurWin32]::Draw($g, $file, 128, $x + $cell + 48, $y + 4, $bg)
        $cell += 190
    }
}
$g.Dispose(); $bmp.Save((Join-Path $Dir 'preview.png'), [Drawing.Imaging.ImageFormat]::Png)
"preview.png written"

if ($ZoomSheet) {
    $z = 6; $c = 32 * $z + 8
    $big = New-Object Drawing.Bitmap ($c * 6), ($c * 3)
    $g = [Drawing.Graphics]::FromImage($big); $g.InterpolationMode = 'NearestNeighbor'; $g.PixelOffsetMode = 'Half'
    for ($i = 0; $i -lt $roles.Count; $i++) {
        $r = $roles[$i]; $file = (Get-Item (Join-Path $Dir "$r.*") | Where-Object Extension -in '.cur', '.ani').FullName
        $t = New-Object Drawing.Bitmap 32, 32, ([Drawing.Imaging.PixelFormat]::Format32bppRgb)
        $tg = [Drawing.Graphics]::FromImage($t)
        [CurWin32]::Draw($tg, $file, 32, 0, 0, [Drawing.Color]::FromArgb(150, 170, 190)); $tg.Dispose()
        $x = ($i % 6) * $c; $y = [Math]::Floor($i / 6) * $c
        $g.DrawImage($t, $x, $y, 32 * $z, 32 * $z)
        $h = if ($hot[$r]) { $hot[$r] } else { 2, 2 }
        $g.DrawRectangle([Drawing.Pens]::Magenta, $x + [Math]::Floor($h[0]) * $z, $y + $h[1] * $z, $z - 1, $z - 1)
    }
    $g.Dispose(); $big.Save($ZoomSheet, [Drawing.Imaging.ImageFormat]::Png)
}
