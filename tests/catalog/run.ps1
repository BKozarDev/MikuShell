# No desktop, Steam installation or external libraries required.
param([string]$Out = "$PSScriptRoot\..\..\build\catalog-tests")
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot\..\..").Path
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$csc = & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\Current\Bin\Roslyn\csc.exe' | Select-Object -First 1
if (!$csc) { throw 'Visual Studio Build Tools are required' }
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs = 'mscorlib','System','System.Core','System.Drawing','System.Web.Extensions','System.Xaml','System.Xml' | ForEach-Object { "/r:$fw\$_.dll" }
$refs += 'WindowsBase','PresentationCore','PresentationFramework' | ForEach-Object { "/r:$fw\WPF\$_.dll" }
& $csc /nologo /noconfig /nostdlib+ /codepage:65001 /langversion:7.3 /platform:x64 /target:exe "/out:$Out\CatalogChecks.exe" $refs "$root\engine\Catalog.cs" "$root\engine\MikuThumbnail.cs" "$PSScriptRoot\Checks.cs"
if ($LASTEXITCODE) { throw 'Catalog test compilation failed' }
& "$Out\CatalogChecks.exe" "$root\engine\packs"
if ($LASTEXITCODE) { throw "Catalog test failed ($LASTEXITCODE)" }
