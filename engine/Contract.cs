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
        public int Fps = 20, Volume;
        public bool Paused, PauseCovered = true, PauseBattery = true;
    }

    internal sealed class Display
    {
        public string Device;
        public int Width, Height;
        public bool Primary;
    }
}
