# Windows PowerShell, independent of an installed editor, no audio output.
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$exe=Join-Path $root 'build\base\MikuShell.exe'
$v=(Get-Item -LiteralPath $exe).VersionInfo.FileVersion -replace '(\.0){1,2}$',''
$dir=Join-Path $root ('build\piapro-'+[Guid]::NewGuid().ToString('N').Substring(0,8))
Add-Type -AssemblyName PresentationFramework
$app=[Reflection.Assembly]::LoadFrom($exe)
if(![MikuShell.Log]::Test){throw 'Use a test build'}
$companion=$app.GetType('MikuShell.MikuCompanion',$true)
$companion.GetMethod('ExportExamples',[Reflection.BindingFlags]'Static,NonPublic').Invoke($null,@([string]$dir))
Copy-Item -LiteralPath "$root\docs\piapro-ru.txt" -Destination "$dir\Readme.txt"
if((Get-ChildItem -LiteralPath $dir -File).Count -ne 25){throw 'Missing example files'}
$archive=Join-Path $root "build\MikuPiapro-$v.zip"
Compress-Archive -Path "$dir\*" -DestinationPath $archive -Force
Get-FileHash -LiteralPath $archive -Algorithm SHA256
