$p=Get-Process MacShell|?{$_.Path -like '*build\t1*'}|sort CPU -desc|select -first 1; $a=$p.CPU; sleep 15; $p.Refresh(); "{0} ms / 15 s, {1} MB" -f [int](($p.CPU-$a)*1000),[int]($p.WorkingSet64/1MB)
