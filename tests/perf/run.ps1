# Isolated STA tests, no shell modules, global hotkeys or desktop changes.
param([switch]$Baseline, [switch]$Previous, [switch]$Pictures, [switch]$ChecksOnly)
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot)
if ($Previous -and $Baseline) { throw 'Choose one reference version' }
$base = if ($Previous) { "$root\build\review-1.1" } elseif ($Baseline) { "$root\build\review-1.0" }
$src = if ($base) { "$base\src" } else { "$root\src" }
$out = if ($base) { "$base\perf" } else { "$root\build\perf" }
if ($Previous -and !(Test-Path -LiteralPath "$src\Settings.cs")) { throw "Provide the MacShell 1.1 source snapshot in $src" }
if ($Baseline -and !(Test-Path -LiteralPath $src)) {
    $dir = Split-Path $src
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    & git -C $root archive --format=zip "--output=$dir\baseline.zip" c6f4873 src
    if ($LASTEXITCODE -ne 0) { throw 'Could not get the MacShell 1.0 sources (c6f4873)' }
    Expand-Archive -LiteralPath "$dir\baseline.zip" -DestinationPath $dir
}
$sources = @(Get-ChildItem "$src\*.cs" | ForEach-Object FullName)
if (!$sources.Count) { throw "No sources in $src" }
$sources += "$PSScriptRoot\Perf.cs","$PSScriptRoot\Interactions.cs"
$target = @('/target:exe','/main:MacShell.Perf','/nowarn:0649')
if (!$base) { $target += '/define:CURRENT'; $sources += "$PSScriptRoot\LauncherChecks.cs", "$PSScriptRoot\ChatChecks.cs", "$PSScriptRoot\FocusChecks.cs", "$PSScriptRoot\MonitorChecks.cs", "$PSScriptRoot\SpotifyChecks.cs", "$PSScriptRoot\YandexChecks.cs", "$PSScriptRoot\DockChecks.cs", "$PSScriptRoot\UpdateChecks.cs", "$PSScriptRoot\DesktopChecks.cs", "$PSScriptRoot\ShelfChecks.cs", "$PSScriptRoot\GenieChecks.cs", "$PSScriptRoot\FeedbackChecks.cs", "$PSScriptRoot\ToastChecks.cs", "$PSScriptRoot\CopyChecks.cs" }
if (!$base) { $sources += "$PSScriptRoot\CentreChecks.cs", "$PSScriptRoot\CalendarChecks.cs", "$PSScriptRoot\TaskbarChecks.cs", "$PSScriptRoot\WeatherChecks.cs", "$PSScriptRoot\BarChecks.cs", "$PSScriptRoot\BandChecks.cs", "$PSScriptRoot\ActsChecks.cs", "$PSScriptRoot\StillChecks.cs" }
& "$root\build.ps1" -Sources $sources -Out $out -Target $target
$options = @()
if ($Pictures) { $options += 'pictures' }
if ($ChecksOnly) { $options += 'quick' }
& "$out\MacShell.exe" @options
if ($LASTEXITCODE -ne 0) { throw "Tests failed ($LASTEXITCODE)" }
