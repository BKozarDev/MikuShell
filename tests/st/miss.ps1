$k=@{}; gci 'HKCU:\Control Panel\NotifyIconSettings' | % { $p=gp $_.PSPath; if($p.ExecutablePath){$n=($p.ExecutablePath -split '\\')[-1]; if($p.IsPromoted -eq 1 -or -not $k[$n]){$k[$n]="promoted=$($p.IsPromoted)"}} }
$seen=gc E:\MacShell\Project\tests\st\tt\h.txt | % { if($_ -match '^(.+?\.exe) v'){$matches[1]} }
gps | group Name | % { $n="$($_.Name).exe"; if($k[$n] -and $seen -notcontains $n){ $e=''; try{$null=$_.Group[0].Handle}catch{$e='no access (elevated?)'}; if(-not $_.Group[0].Path){$e='no path (elevated)'}; "$n $($k[$n]) $e" } }
