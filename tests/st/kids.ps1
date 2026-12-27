Add-Type -TypeDefinition @'
using System;using System.Text;using System.Runtime.InteropServices;
public class Kd{delegate bool E(IntPtr h,IntPtr l);[DllImport("user32.dll")]static extern bool EnumWindows(E e,IntPtr l);[DllImport("user32.dll")]static extern bool EnumChildWindows(IntPtr p,E e,IntPtr l);[DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr h,StringBuilder s,int n);[DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr h,StringBuilder s,int n);[DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,int[] r);[DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);[DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr h);
static string D(IntPtr h){var c=new StringBuilder(99);GetClassName(h,c,99);var r=new int[4];GetWindowRect(h,r);return c+" "+string.Join(",",r)+" "+(r[2]-r[0])+"x"+(r[3]-r[1])+" vis "+IsWindowVisible(h)+" dpi "+GetDpiForWindow(h);}
public static void Go(){EnumWindows((h,l)=>{var t=new StringBuilder(99);GetWindowText(h,t,99);if(t.ToString().Contains("\u0427\u0430\u0442\u044b Telegram")){Console.WriteLine("TOP "+D(h));EnumChildWindows(h,(k,m)=>{Console.WriteLine("  "+D(k));return true;},IntPtr.Zero);}return true;},IntPtr.Zero);}}
'@
[Kd]::Go()
