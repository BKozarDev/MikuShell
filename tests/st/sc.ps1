Add-Type 'using System;using System.Runtime.InteropServices;public class Q{[DllImport("user32.dll")]public static extern IntPtr FindWindow(string c,string t);[DllImport("user32.dll")]public static extern bool PostMessage(IntPtr h,uint m,IntPtr w,IntPtr l);}'
$h=[Q]::FindWindow('TaskManagerWindow',[NullString]::Value); "found $h"; if($h -ne 0){[Q]::PostMessage($h,0x112,[IntPtr]0xF060,[IntPtr]0)}
