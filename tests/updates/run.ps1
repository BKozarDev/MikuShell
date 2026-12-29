# Test an actual signed release in isolated build folders. No desktop changes,
# no network, no real profile, no private key. Run on Windows with the build tools.
param([Parameter(Mandatory)][string]$Manifest)
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot)
$testRoot = Join-Path $root ('build\update-' + [guid]::NewGuid().ToString('N').Substring(0,8))
$null = New-Item -ItemType Directory -Path $testRoot
$manifestPath = (Get-Item -LiteralPath $Manifest).FullName
$release = [IO.File]::ReadAllText($manifestPath) | ConvertFrom-Json
if ($release.version -cnotmatch '^[1-9]\d*\.\d+(\.[1-9]\d*)?$') { throw 'Unexpected package version' }
$zip = Join-Path (Split-Path $manifestPath) "MikuShell-$($release.version).zip"
$utf = [Text.UTF8Encoding]::new($false)
# Only these two source files in the test build differ from the real installer.
# For rollback, ask the new app to exit before its health signal arrives.
$settings = [IO.File]::ReadAllText("$root\src\Settings.cs")
$older = $settings -replace 'AssemblyVersion\("[0-9.]+"\)','AssemblyVersion("1.0.0.0")'
$installer = [IO.File]::ReadAllText("$root\src\UpdateInstaller.cs")
$fault = $installer.Replace('Start(Target, "--updated " + nonce)','Start(Target, File.Exists(Path.Combine(Log.Home, "test-failure")) ? "--apply-update" : "--updated " + nonce)')
if ($settings -ceq $older -or $installer -ceq $fault) { throw 'Test fixture no longer matches the source' }
[IO.File]::WriteAllText("$testRoot\Settings.cs",$older,$utf)
[IO.File]::WriteAllText("$testRoot\UpdateInstaller.cs",$fault,$utf)
$files = @(Get-ChildItem -Path "$root\src\*.cs" | Where-Object { $_.Name -notin 'Settings.cs','UpdateInstaller.cs' } | ForEach-Object FullName)
$files += @("$testRoot\Settings.cs","$testRoot\UpdateInstaller.cs","$PSScriptRoot\UpdateProbe.cs")
& "$root\build.ps1" -Out $testRoot -Sources $files -Target @('/target:winexe','/main:MikuShell.UpdateProbe')
$oldHash = (Get-FileHash -LiteralPath "$testRoot\MikuShell.exe").Hash
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($zip)
try {
    $stream = $archive.GetEntry('MikuShell.exe').Open()
    try { $newHash = (Get-FileHash -InputStream $stream).Hash } finally { $stream.Dispose() }
} finally { $archive.Dispose() }

function Wait-UpdateCheck([scriptblock]$Condition,[string]$Purpose,[int]$Limit = 30) {
    $until = [DateTime]::UtcNow.AddSeconds($Limit)
    while (!(& $Condition)) {
        if (Test-Path -LiteralPath "$dir\problem.log") { throw [IO.File]::ReadAllText("$dir\problem.log") }
        if ([DateTime]::UtcNow -gt $until) { throw "Timed out waiting for $Purpose in $dir" }
        Start-Sleep -Milliseconds 100
    }
}
function Stop-UpdateProbe {
    if (!(Test-Path -LiteralPath "$dir\mikushell.pid")) { return }
    $processId = [int][IO.File]::ReadAllText("$dir\mikushell.pid")
    $running = Get-Process -Id $processId -ErrorAction SilentlyContinue
    if (!$running) { return }
    if ($running.Path -ine $app -or !$dir.StartsWith("$testRoot\probe-") -or $dir -notlike '*\build\*') { throw 'Wrong test process' }
    $event = [Threading.EventWaitHandle]::OpenExisting("MikuShell.Fallen.$(Split-Path -Leaf $dir).Quit")
    try { $null = $event.Set() } finally { $event.Dispose() }
    if (!$running.WaitForExit(10000)) { throw 'Test application did not quit' }
}

foreach ($case in 'button','launch','corrupt','rollback') {
    $dir = "$testRoot\probe-$case-$([guid]::NewGuid().ToString('N').Substring(0,6))"
    $cache = "$dir\updates"
    $null = New-Item -ItemType Directory -Path $cache
    $app = "$dir\MikuShell.exe"
    Copy-Item -LiteralPath "$testRoot\MikuShell.exe" -Destination $app
    Copy-Item -LiteralPath $manifestPath -Destination "$cache\release.json"
    Copy-Item -LiteralPath $zip -Destination "$cache\ready.zip"
    Copy-Item -LiteralPath "$root\LICENSE" -Destination "$dir\LICENSE.txt"
    [IO.File]::WriteAllText("$dir\Прочитай меня.txt",'edited by the user',$utf)
    [IO.File]::WriteAllText("$dir\start.txt",'keep pins',$utf)
    $mode = if ($case -in 'button','corrupt') { 'ask' } else { 'launch' }
    $config = '{"dock":false,"updates":"' + $mode + '","dockSize":64}'
    [IO.File]::WriteAllText("$dir\settings.json",$config,$utf)
    if ($case -eq 'rollback') { [IO.File]::WriteAllText("$dir\test-failure",'1') }
    if ($case -eq 'corrupt') {
        $bytes = [IO.File]::ReadAllBytes("$cache\ready.zip")
        $bytes[300] = $bytes[300] -bxor 1
        [IO.File]::WriteAllBytes("$cache\ready.zip",$bytes)
    }
    try {
        if ($case -eq 'button') {
            $shell = Start-Process -FilePath $app -ArgumentList '--standby' -WindowStyle Hidden -PassThru
            Wait-UpdateCheck { Test-Path -LiteralPath "$dir\mikushell.pid" } 'old test shell'
        }
        $parent = Start-Process -FilePath $app -ArgumentList '--exercise',$case -WindowStyle Hidden -PassThru
        if (!$parent.WaitForExit(35000) -or $parent.ExitCode -ne 0) { throw "Test parent failed ($case) $dir" }
        $success = $case -in 'button','launch'
        if ($case -eq 'button') {
            if (!$shell.WaitForExit(10000) -or $shell.ExitCode -or !(Test-Path -LiteralPath "$dir\stopped.ok")) { throw 'No graceful shell exit' }
        }
        if ($success) {
            Wait-UpdateCheck { (Test-Path -LiteralPath "$dir\mikushell.pid") -and !(Test-Path -LiteralPath "$cache\release.json") } 'new shell'
            if ((Test-Path -LiteralPath "$cache\ready.zip") -or (Test-Path -LiteralPath "$cache\failed.txt")) { throw 'Cache not cleared' }
            if ([IO.File]::ReadAllText("$dir\mikushell.log") -notmatch 'started') { throw 'Missing health check' }
        } else {
            Wait-UpdateCheck { Test-Path -LiteralPath "$cache\failed.txt" } 'failure marker'
            if ($case -eq 'rollback') { Wait-UpdateCheck { Test-Path -LiteralPath "$dir\recovered.ok" } 'rollback' }
        }
        Wait-UpdateCheck { !(Get-ChildItem -LiteralPath $dir -Force | Where-Object { $_.Name -like 'MikuShell.Update.*' -or $_.Name -like '.MikuShell-*' }) } 'worker cleanup'
        $expected = if ($success) { $newHash } else { $oldHash }
        if ((Get-FileHash -LiteralPath $app).Hash -ne $expected) { throw 'Wrong application file' }
        if ((Test-Path -LiteralPath "$dir\settings.json.bad") -or [IO.File]::ReadAllText("$dir\settings.json") -cne $config -or [IO.File]::ReadAllText("$dir\start.txt") -cne 'keep pins' -or
            [IO.File]::ReadAllText("$dir\Прочитай меня.txt") -cne 'edited by the user') { throw 'User files changed' }
    } finally { Stop-UpdateProbe }
    "PASS $case"
}
