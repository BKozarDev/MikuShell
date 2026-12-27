param($t,[int]$x,[int]$y,[int]$w,[int]$h)
Add-Type 'using System;using System.Runtime.InteropServices;public class U{[DllImport("user32.dll",CharSet=CharSet.Unicode)]public static extern IntPtr FindWindow(string c,string t);[DllImport("user32.dll")]public static extern bool SetWindowPos(IntPtr h,IntPtr a,int x,int y,int w,int g,uint f);}'
$h1=[U]::FindWindow([NullString]::Value,$t); [void][U]::SetWindowPos($h1,[IntPtr]::Zero,$x,$y,$w,$h,0x14)
