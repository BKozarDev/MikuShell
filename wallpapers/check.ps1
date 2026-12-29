# Compatibility entry point for a normal shell build or a standalone DLL.
param([string]$Assembly = "$PSScriptRoot\..\build\base\MikuShell.exe")
$ErrorActionPreference = 'Stop'
if ([IO.Path]::GetExtension($Assembly) -ieq '.exe') {
    $Assembly = Join-Path (Split-Path $Assembly) 'engine\MikuEngine.dll'
}
& "$PSScriptRoot\..\tests\engine\library.ps1" -Assembly $Assembly
& "$PSScriptRoot\..\tests\engine\desktop.ps1" -Assembly $Assembly
