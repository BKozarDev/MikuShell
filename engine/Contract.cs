using System;
using System.Reflection;
[assembly: AssemblyTitle("MikuEngine")]
[assembly: AssemblyProduct("MikuEngine")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace MikuEngine
{
    // All renderer input is data. No shell windows, settings, native handles or callbacks into MacShell.
    internal sealed class Track
    {
        public string Device = "*", Scene = "Signal", File = "", Scale = "Fill";
        public string Ambience;
        internal string AudioSource { get { return string.IsNullOrEmpty(Ambience) ? File : Ambience; } }
        public Framing Frame = new Framing();
        public int Fps = 20, Volume;
        public bool Paused, PauseCovered = true, PauseBattery = true;
    }

    // Scale around the viewport centre, then translate in viewport units.
    // Normalized coordinates keep a crop portable across resolution changes.
    internal sealed class Framing
    {
        public int Width = 100, Height = 100, X, Y;
        public string Mode = "Fill";
        public Framing Copy() { return (Framing)MemberwiseClone(); }
        public void Normalize()
        {
            Width = Math.Max(10, Math.Min(300, Width));
            Height = Math.Max(10, Math.Min(300, Height));
            X = Math.Max(-100, Math.Min(100, X));
            Y = Math.Max(-100, Math.Min(100, Y));
            if (Mode != "Fit" && Mode != "Stretch") Mode = "Fill";
        }
        internal System.Windows.Media.Matrix Matrix(double width, double height)
        {
            double sx = Width / 100.0, sy = Height / 100.0;
            return new System.Windows.Media.Matrix(sx,0,0,sy,
                width * ((1-sx)*.5 + X/100.0), height * ((1-sy)*.5 + Y/100.0));
        }
    }

    internal sealed class Display
    {
        public string Device;
        public int Left, Top, Width, Height;
        public bool Primary;
    }
}
