using System;using System.Drawing;using System.Windows.Forms;using System.Runtime.InteropServices;
static class F{[DllImport("user32.dll")]static extern bool SetProcessDPIAware();
[STAThread]static void Main(string[] a){SetProcessDPIAware();var s=Screen.PrimaryScreen;var f=new Form{Text="MT full",FormBorderStyle=FormBorderStyle.None,StartPosition=FormStartPosition.Manual,Bounds=s.Bounds,BackColor=Color.FromArgb(40,70,60)};
var t=new Timer{Interval=int.Parse(a[0])*1000};t.Tick+=delegate{f.Close();};t.Start();Application.Run(f);}}
