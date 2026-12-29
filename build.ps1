# Offline build. Generate the branded sources in build/ so future upstream changes
# don't conflict with a wholesale rename of every namespace, IPC name and path.
# -Out: output folder; -Sources: source files (default: everything in src)
param([string]$Out = "$PSScriptRoot\build\base", [string[]]$Sources, [string[]]$Target = '/target:winexe', [switch]$WithoutWallpapers)
$ErrorActionPreference = 'Stop'
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$csc = & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\Current\Bin\Roslyn\csc.exe' | Select-Object -First 1
$metadata = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\UnionMetadata\10.*\Windows.winmd" |
    Sort-Object { [version]$_.Directory.Name } -Descending | Select-Object -First 1
if (!$csc -or !$metadata) { throw 'Install Visual Studio Build Tools with .NET Desktop and Windows 10/11 SDK.' }
$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
if (-not $Sources) { $Sources = Get-ChildItem "$PSScriptRoot\src\*.cs" | ForEach-Object FullName }
New-Item -ItemType Directory -Force $Out | Out-Null
$gen = Join-Path $Out 'generated'
New-Item -ItemType Directory -Force $gen | Out-Null
$utf = [Text.UTF8Encoding]::new($false)
$notes = [IO.File]::ReadAllText("$PSScriptRoot\docs\miku-changes.md")
if ($notes -cnotmatch '(?m)^## ([0-9]+\.[0-9]+(?:\.[0-9]+)?) \(') { throw 'No MikuShell version in changelog' }
$v = [version]$Matches[1]
$version = '{0}.{1}.{2}.0' -f $v.Major, $v.Minor, [Math]::Max($v.Build,0)
$manifest = [IO.File]::ReadAllText("$PSScriptRoot\src\app.manifest").Replace('MacShell','MikuShell')
$manifest = $manifest -replace 'assemblyIdentity version="[0-9.]+"', ('assemblyIdentity version="' + $version + '"')
[IO.File]::WriteAllText("$gen\app.manifest",$manifest,$utf)
$Sources = foreach ($file in $Sources) {
    $source = [IO.File]::ReadAllText($file)
    $source = $source.Replace('fallenqwe/MacShell','BKozarDev/MikuShell').Replace('MacShell','MikuShell').Replace('macshell','mikushell')
    # Keep the exact attribution from LICENSE on the executable, too.
    $source = $source -creplace '(?m)^(\[assembly: AssemblyCopyright.*)BKozarDev/MikuShell', '$1fallenqwe/MacShell'
    if ($Target -notcontains '/main:MikuShell.UpdateProbe') {
        $source = $source -creplace 'AssemblyVersion\("[\d.]+"\)', ('AssemblyVersion("' + $version + '")')
    }
    $targetFile = Join-Path $gen ([IO.Path]::GetFileName($file))
    [IO.File]::WriteAllText($targetFile,$source,$utf)
    $targetFile
}
$Target = $Target -creplace 'MacShell\.', 'MikuShell.'
$refs = 'mscorlib','System','System.Core','System.Drawing','System.Windows.Forms','System.Xaml','System.Xml','Microsoft.CSharp','System.Data','System.Security','System.Web.Extensions' | ForEach-Object { "/r:$fw\$_.dll" }
$refs += 'WindowsBase','PresentationCore','PresentationFramework','WindowsFormsIntegration','UIAutomationClient','UIAutomationTypes' | ForEach-Object { "/r:$fw\WPF\$_.dll" }
# Windows.Data.Pdf, for the PDF preview in QuickLook.cs. Windows.winmd (Windows SDK) is needed only to compile.
$refs += "/r:$fw\System.Runtime.dll", "/r:$fw\System.Runtime.WindowsRuntime.dll", "/r:$fw\System.Runtime.InteropServices.WindowsRuntime.dll"
$refs += "/r:$($metadata.FullName)"
$refs += "/resource:$PSScriptRoot\LICENSE,MikuShell.LICENSE"
$refs += "/r:$fw\System.Net.Http.dll", "/r:$fw\System.IO.Compression.dll"
$refs += "/resource:$PSScriptRoot\assets\miku-update.pub,MikuShell.UpdateKey", "/resource:$PSScriptRoot\docs\miku-changes.md,MikuShell.Changes", "/resource:$PSScriptRoot\docs\miku-guide.txt,MikuShell.Guide"
$refs += "/resource:$PSScriptRoot\assets\chibi.png,MikuShell.Chibi"
if (!$WithoutWallpapers) {
    & "$PSScriptRoot\engine\build.ps1" -Out "$Out\engine"
    $refs += "/resource:$Out\engine\MikuEngine.dll,MikuEngine.dll"
}
$refs += "/resource:$PSScriptRoot\integrations\mikushell-say\SKILL.md,MikuShell.DotSkill"
$refs += "/resource:$PSScriptRoot\integrations\mikushell-sing\SKILL.md,MikuShell.SingSkill"
$refs += Get-ChildItem "$PSScriptRoot\cursors\*" -Include *.cur, *.ani | ForEach-Object { "/resource:$($_.FullName),cursors.$($_.Name)" }
& $csc /nologo /noconfig /nostdlib+ /codepage:65001 /langversion:7.3 $Target "/pathmap:$PSScriptRoot=MikuShell" /platform:x64 /optimize+ /debug:pdbonly "/win32manifest:$gen\app.manifest" "/win32icon:$PSScriptRoot\assets\miku.ico" "/out:$Out\MikuShell.exe" $refs $Sources
if ($LASTEXITCODE -ne 0) { throw "csc failed: $LASTEXITCODE" }
"OK $Out\MikuShell.exe"
