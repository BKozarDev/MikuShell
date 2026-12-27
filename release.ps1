# Makes build\MacShell-<version>.zip from E:\MacShell\Program, the archive for GitHub Releases and for friends.
$ErrorActionPreference = 'Stop'; $from = Join-Path (Split-Path $PSScriptRoot) 'Program'; $v = [Diagnostics.FileVersionInfo]::GetVersionInfo("$from\MacShell.exe").FileVersion -replace '(\.0){1,2}$', ''
$extra = Get-ChildItem $from -Recurse | Where-Object Name -notin 'MacShell.exe', 'Прочитай меня.txt', 'Что нового.txt'; if ($extra) { throw "Not ours in Program: $($extra.Name -join ', ')" }
$zip = "$PSScriptRoot\build\MacShell-$v.zip"; Compress-Archive "$from\*" $zip -Force; Get-Item $zip | Select-Object Name, Length
