using System;using System.Text;using System.Threading;using System.Diagnostics;using System.Runtime.InteropServices;
[ComImport,Guid("2246EA2D-CAEA-4444-A3C4-6DE827E44313"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IV{[PreserveSig]int M(IntPtr m,out int o);[PreserveSig]int L(out int v);[PreserveSig]int A(IE e,out uint c);[PreserveSig]int U(uint c);}
[ComImport,ComVisible(true),Guid("6584CE6B-7D82-49C2-89C9-C6BC02BA8C38"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] public interface IE{[PreserveSig]int M(IntPtr m,int a,int b);[PreserveSig]int L(int v);}
public class S:IE{public int M(IntPtr m,int a,int b){V.P("mon "+a+">"+b);return 0;}public int L(int v){V.P("launcher "+v);return 0;}}
static class V{static Stopwatch w=Stopwatch.StartNew();public static void P(string s){Console.WriteLine(w.ElapsedMilliseconds+" "+s);}
[DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();[DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint p);[DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr h,StringBuilder s,int n);
[STAThread]static void Main(string[] a){var v=(IV)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("7E5FE3D9-985F-4908-91F9-EE19F9FD1514")));uint c;P("advise "+v.A(new S(),out c).ToString("X")+" "+c);int last=-1;IntPtr lf=IntPtr.Zero;
int end=int.Parse(a[0]);while(w.ElapsedMilliseconds<end){int x;int e=v.L(out x);if(x!=last){last=x;P("poll "+x+" hr "+e.ToString("X"));}var f=GetForegroundWindow();if(f!=lf){lf=f;uint p;GetWindowThreadProcessId(f,out p);var n="?";try{n=Process.GetProcessById((int)p).ProcessName;}catch{}var s=new StringBuilder(99);GetClassName(f,s,99);P("front "+n+" "+s);}
System.Windows.Forms.Application.DoEvents();Thread.Sleep(10);}v.U(c);}}
