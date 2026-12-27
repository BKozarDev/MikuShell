# console tests of single parts: build\o\MacShell.exe <mode>, see T.cs
$r='E:\MacShell\Project'; & "$r\build.ps1" -Out "$r\build\o" -Target '/target:exe','/main:MacShell.T' -Sources (@(Get-ChildItem "$r\src\*.cs" | % FullName)+"$r\tests\st\tt\T.cs")
