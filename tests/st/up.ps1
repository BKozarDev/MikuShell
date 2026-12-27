param([string]$only,[switch]$tb)
$r='E:\MacShell\Project'; if(!$tb){$a="--only $only --keep-taskbar"}else{$a="--only $only"}
Start-Process "$r\build\all\MacShell.exe" $a -WorkingDirectory "$r\build\all"
