# Only the isolated build gets executed. A packaged shell would manage the live desktop.
param([string]$Screenshots)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$binary = Join-Path $root 'build\base\MikuShell.exe'
$info = [Diagnostics.FileVersionInfo]::GetVersionInfo($binary)
if ($info.ProductName -cne 'MikuShell' -or !$info.LegalCopyright.Contains('fallenqwe/MacShell')) { throw 'Wrong product metadata' }
$proc = Start-Process -FilePath $binary -ArgumentList '--miku-self-test' -WindowStyle Hidden -PassThru
if (!$proc.WaitForExit(20000)) { throw 'Companion timeout' }
if ($proc.ExitCode -ne 0) { throw "Companion self-test failed ($($proc.ExitCode))" }
'OK companion self-test, local channel and hooks'
foreach ($test in 'limits','search','video','merge','maximize') {
    & powershell.exe -NoProfile -NonInteractive -STA -File "$root\tests\miku\$test.ps1" -Assembly $binary
    if ($LASTEXITCODE -ne 0) { throw "$test tests failed" }
}
& "$root\tests\catalog\run.ps1"
& "$root\tests\play\run.ps1"
& "$root\tests\frames\run.ps1"
& "$root\tests\score\run.ps1"
# .NET Framework WPF must run in Windows PowerShell STA, even if invoked in pwsh.
& powershell.exe -NoProfile -NonInteractive -STA -File "$root\wallpapers\check.ps1" -Assembly $binary
if ($LASTEXITCODE -ne 0) { throw 'Wallpaper tests failed' }
$extra = @()
if ($Screenshots) { $extra = @('-Screenshots', $Screenshots) }
& powershell.exe -NoProfile -NonInteractive -STA -File "$root\tests\miku\render.ps1" @extra
if ($LASTEXITCODE -ne 0) { throw 'Product tests failed' }
