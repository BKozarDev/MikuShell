# Builds MacShell with the compiler already on this PC. Nothing is downloaded.
# -Out: output folder; -Sources: source files (default: everything in src)
param([string]$Out = "$PSScriptRoot\build\base", [string[]]$Sources, [string[]]$Target = '/target:winexe')
$ErrorActionPreference = 'Stop'
$csc = 'C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe'
$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
if (-not $Sources) { $Sources = Get-ChildItem "$PSScriptRoot\src\*.cs" | ForEach-Object FullName }
New-Item -ItemType Directory -Force $Out | Out-Null
$refs = 'mscorlib','System','System.Core','System.Drawing','System.Windows.Forms','System.Xaml','System.Xml','Microsoft.CSharp','System.Data','System.Security','System.Web.Extensions' | ForEach-Object { "/r:$fw\$_.dll" }
$refs += 'WindowsBase','PresentationCore','PresentationFramework','WindowsFormsIntegration','UIAutomationClient','UIAutomationTypes' | ForEach-Object { "/r:$fw\WPF\$_.dll" }
# Windows.Data.Pdf, for the PDF preview in QuickLook.cs. Windows.winmd (Windows SDK) is needed only to compile.
$refs += "/r:$fw\System.Runtime.dll", "/r:$fw\System.Runtime.WindowsRuntime.dll", "/r:$fw\System.Runtime.InteropServices.WindowsRuntime.dll"
$refs += "/r:C:\Program Files (x86)\Windows Kits\10\UnionMetadata\10.0.22621.0\Windows.winmd"
$refs += "/resource:$PSScriptRoot\LICENSE,MacShell.LICENSE"
$refs += "/r:$fw\System.Net.Http.dll", "/r:$fw\System.IO.Compression.dll"
$refs += "/resource:$PSScriptRoot\src\update-key.pub,MacShell.UpdateKey", "/resource:$PSScriptRoot\CHANGELOG.md,MacShell.Changes", "/resource:$PSScriptRoot\docs\friend.txt,MacShell.Guide"
$refs += Get-ChildItem "$PSScriptRoot\cursors\*" -Include *.cur, *.ani | ForEach-Object { "/resource:$($_.FullName),cursors.$($_.Name)" }
& $csc /nologo /noconfig /nostdlib+ /codepage:65001 /langversion:7.3 $Target "/pathmap:$PSScriptRoot=MacShell" /platform:x64 /optimize+ /debug:pdbonly "/win32manifest:$PSScriptRoot\src\app.manifest" "/win32icon:$PSScriptRoot\src\app.ico" "/out:$Out\MacShell.exe" $refs $Sources
if ($LASTEXITCODE -ne 0) { throw "csc failed: $LASTEXITCODE" }
"OK $Out\MacShell.exe"
