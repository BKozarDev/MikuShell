# Read-only samples of the main desktop process. Includes time since input, never keys or coordinates.
param([ValidateRange(1,20)][int]$Samples = 1, [ValidateRange(1,600)][int]$Seconds = 60)
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot)
$exe = (Resolve-Path -LiteralPath (Join-Path (Split-Path $root) 'Program\MacShell.exe')).Path
$idFile = Join-Path $env:LOCALAPPDATA 'MacShell\app\macshell.pid'
$program = Get-Process -Id ([int](Get-Content -LiteralPath $idFile))
if ($program.Path -ne $exe) { throw 'The PID does not refer to this MacShell installation' }
if (!('MacShellIdleInfo' -as [type])) {
    Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class MacShellIdleInfo {
    [StructLayout(LayoutKind.Sequential)] struct Input { public uint Size, At; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref Input value);
    public static uint Stamp() {
        var value = new Input { Size = 8 };
        if (!GetLastInputInfo(ref value)) throw new InvalidOperationException("No last input data");
        return value.At;
    }
}
'@
}
for ($n = 1; $n -le $Samples; $n++) {
    $program.Refresh()
    $handles = $program.HandleCount
    $inputAt = [MacShellIdleInfo]::Stamp()
    $time = $program.TotalProcessorTime
    $clock = [Diagnostics.Stopwatch]::StartNew()
    Start-Sleep -Seconds $Seconds
    $program.Refresh()
    if ($program.HasExited) { throw 'MacShell exited during the test' }
    $ms = ($program.TotalProcessorTime - $time).TotalMilliseconds
    $elapsed = $clock.Elapsed.TotalMilliseconds
    [pscustomobject]@{
        Sample = $n
        NoInput = ($inputAt -eq [MacShellIdleInfo]::Stamp())
        Seconds = [Math]::Round($elapsed / 1000, 3)
        CpuMs = $ms
        OneCorePercent = [Math]::Round(100 * $ms / $elapsed, 3)
        PrivateMiB = [Math]::Round($program.PrivateMemorySize64 / 1MB, 1)
        Handles = $program.HandleCount
        HandleDelta = $program.HandleCount - $handles
        Responding = $program.Responding
    }
}
