Add-Type -Name K -Namespace N -MemberDefinition '[DllImport("user32.dll")] public static extern short GetAsyncKeyState(int k);'
foreach($k in 9,16,17,18,91){ if([N.K]::GetAsyncKeyState($k) -lt 0){"STUCK $k"} }; "checked"
