# Run on Windows with Edge WebView2 Runtime installed. Optional -Video accepts a local silent sample.
param([string]$Out, [string]$Video)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot\..\..").Path
if (!$Out) { $Out = Join-Path $root 'build\web-tests' }
$run = Join-Path $Out ([Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $run -Force | Out-Null
$run = (Resolve-Path $run).Path
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$csc = & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\Current\Bin\Roslyn\csc.exe' | Select-Object -First 1
if (!$csc) { throw 'Visual Studio Build Tools required.' }
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs = 'mscorlib','System','System.Core','System.Drawing','System.Security','System.Runtime','System.Xaml' | ForEach-Object { "/r:$fw\$_.dll" }
$refs += 'WindowsBase','PresentationCore','PresentationFramework' | ForEach-Object { "/r:$fw\WPF\$_.dll" }
$refs += & "$root\tools\web\resources.ps1"
& $csc /nologo /noconfig /nostdlib+ /codepage:65001 /langversion:7.3 /platform:x64 /target:exe /define:MIKU_WEB_TEST "/out:$run\WebSmoke.exe" $refs "$root\engine\MikuWeb.cs" "$PSScriptRoot\WebSmoke.cs"
if ($LASTEXITCODE) { throw 'WebSmoke compilation failed' }
$oldTemp=$env:TEMP; $oldTmp=$env:TMP
try {
    $env:TEMP=$run; $env:TMP=$run
    if ($Video) { & "$run\WebSmoke.exe" "$run" (Resolve-Path -LiteralPath $Video).Path }
    else { & "$run\WebSmoke.exe" "$run" }
    if ($LASTEXITCODE) { throw "WebSmoke failed: $LASTEXITCODE" }
} finally {
    $env:TEMP=$oldTemp; $env:TMP=$oldTmp
}
