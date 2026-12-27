$r='E:\MacShell\Project'; $p=[IO.File]::ReadAllText("$r\src\Program.cs"); $a='Log.Write("started");'; if(!$p.Contains($a)){throw 'anchor'}; [IO.File]::WriteAllText("$r\tests\all-src\Program.cs",$p.Replace($a,$a+' MissionTest.Start();'))
$s=Get-ChildItem $r\src\*.cs | ? Name -ne 'Program.cs' | % FullName; $s+="$r\tests\all-src\Program.cs","$r\tests\all-src\Test.cs"
& $r\build.ps1 -Out $r\build\all -Sources $s
