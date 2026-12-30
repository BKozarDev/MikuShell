# Compile the real mascot code with fake window and shell classes only.
param([string]$Out = "$PSScriptRoot\..\..\build\play-tests")
$ErrorActionPreference = 'Stop'
$source = (Resolve-Path "$PSScriptRoot\..\..\src\MikuPlay.cs").Path
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$csc = & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\Current\Bin\Roslyn\csc.exe' | Select-Object -First 1
if (!$csc) { throw 'Visual Studio Build Tools are required' }
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs = 'mscorlib','System','System.Core','System.Xaml','System.Xml' | ForEach-Object { "/r:$fw\$_.dll" }
$refs += 'WindowsBase','PresentationCore','PresentationFramework' | ForEach-Object { "/r:$fw\WPF\$_.dll" }
& $csc /nologo /noconfig /nostdlib+ /codepage:65001 /langversion:7.3 /platform:x64 /target:exe "/out:$Out\PlayChecks.exe" $refs $source "$PSScriptRoot\..\..\src\MikuMotion.cs" "$PSScriptRoot\..\..\src\MikuWatch.cs" "$PSScriptRoot\Probe.cs"
if ($LASTEXITCODE) { throw 'Play test compilation failed' }
& "$Out\PlayChecks.exe"
if ($LASTEXITCODE) { throw "Play test failed ($LASTEXITCODE)" }
