Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$r=[System.Windows.Automation.AutomationElement]::RootElement
Add-Type @'
using System;using System.Runtime.InteropServices;
public class U{[DllImport("user32.dll",CharSet=CharSet.Unicode)]public static extern IntPtr FindWindow(string c,string n);[DllImport("user32.dll")]public static extern bool IsWindowVisible(IntPtr h);}
'@
foreach($c in 'Shell_TrayWnd','TopLevelWindowForOverflowXamlIsland','Shell_SecondaryTrayWnd'){
 $h=[U]::FindWindow($c,$null); "$c $h visible $([U]::IsWindowVisible($h))"
 if($h -eq 0){continue}
 $e=[System.Windows.Automation.AutomationElement]::FromHandle($h)
 $all=$e.FindAll('Descendants',[System.Windows.Automation.Condition]::TrueCondition)
 "elements $($all.Count)"
 foreach($x in $all){$i=$x.Current; if($i.ClassName -like 'SystemTray*'){ "  $($i.ClassName) id=$($i.AutomationId) namelen=$($i.Name.Length) rect=$($i.BoundingRectangle) pat=$(($x.GetSupportedPatterns()|%{$_.ProgrammaticName}) -join ',')"}}
}
$k='HKCU:\Control Panel\NotifyIconSettings'
Get-ChildItem $k | % { $p=Get-ItemProperty $_.PSPath; "$([IO.Path]::GetFileName($p.ExecutablePath)) uid=$($p.UID) guid=$($p.IconGuid) promoted=$($p.IsPromoted) snap=$($p.IconSnapshot.Length)" }
