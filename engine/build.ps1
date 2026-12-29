# Standalone C# library. Does not compile or reference any shell sources.
param([string]$Out = "$PSScriptRoot\..\build\engine", [switch]$Standalone)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$csc = & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\Current\Bin\Roslyn\csc.exe' | Select-Object -First 1
if (!$csc) { throw 'Visual Studio Build Tools are required' }
New-Item -ItemType Directory -Force $Out | Out-Null
$Out = (Resolve-Path $Out).Path
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$common = @('/nologo','/noconfig','/nostdlib+','/codepage:65001','/langversion:7.3','/platform:x64','/optimize+','/deterministic+',"/pathmap:$root=MikuShell")
$common += 'mscorlib','System','System.Core','System.Drawing','System.Windows.Forms','System.Xaml','System.Xml','System.Web.Extensions','System.Runtime','System.Security','System.Net.Http','Microsoft.CSharp','System.Data' | ForEach-Object { "/r:$fw\$_.dll" }
$common += 'WindowsBase','PresentationCore','PresentationFramework','WindowsFormsIntegration' | ForEach-Object { "/r:$fw\WPF\$_.dll" }
$refs = @("/resource:$root\assets\portrait.png,MikuShell.Portrait")
$refs += & "$root\tools\web\resources.ps1"
$sources = Get-ChildItem "$PSScriptRoot\*.cs" | Sort-Object Name | ForEach-Object FullName
& $csc $common /target:library "/out:$Out\MikuEngine.dll" $refs $sources
if ($LASTEXITCODE) { throw 'MikuEngine build failed' }
if ($Standalone) {
    & $csc $common /target:winexe "/out:$Out\MikuWallpapers.exe" "/win32icon:$root\assets\miku.ico" "/win32manifest:$PSScriptRoot\host\app.manifest" "/resource:$Out\MikuEngine.dll,MikuEngine.dll" "$PSScriptRoot\host\Standalone.cs"
    if ($LASTEXITCODE) { throw 'Standalone build failed' }
}
