Add-Type 'using System;using System.Runtime.InteropServices;public class Z{[DllImport("user32.dll")]public static extern bool ShowWindowAsync(IntPtr h,int c);}'
Get-Process Spotify | ? {$_.MainWindowHandle -ne 0} | % { [void][Z]::ShowWindowAsync($_.MainWindowHandle,6) }
