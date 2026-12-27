using System;using System.Drawing;using System.Windows.Forms;
// a borderless full-screen window on the main monitor, in place of a game; goes away by itself
class P{[STAThread]static void Main(){var f=new Form{Text="MT game",FormBorderStyle=FormBorderStyle.None,StartPosition=FormStartPosition.Manual,Bounds=Screen.PrimaryScreen.Bounds,BackColor=Color.FromArgb(30,40,60)};var t=new Timer{Interval=30000};t.Tick+=delegate{f.Close();};t.Start();Application.Run(f);}}
