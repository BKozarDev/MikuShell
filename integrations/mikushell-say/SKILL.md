---
name: mikushell-say
description: Show a short message on this Windows desktop with the MikuShell chibi and optional local speech. Use when the user asks their dot or Codex to relay a phrase through MikuShell or «сказать через Мику».
---

# Speak through MikuShell

Use the user's connected Windows computer. Relay only the requested phrase or a short, requested status in the user's language. Keep it under 180 characters. People nearby can hear it. Leave out secrets, private details and unrequested chat content.

Use the installed executable below. Supply the phrase as UTF-8 data, never as a command. For a PowerShell literal, double each apostrophe in the phrase. Do not interpolate it into another script.

```powershell
$phrase = 'Готово! Можно посмотреть результат.'
$info = [System.Diagnostics.ProcessStartInfo]::new('MikuShell.exe', '--miku-say')
$info.UseShellExecute = $false
$info.RedirectStandardInput = $true
$info.CreateNoWindow = $true
$process = [System.Diagnostics.Process]::Start($info)
try {
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($phrase)
    $process.StandardInput.BaseStream.Write($bytes, 0, $bytes.Length)
    $process.StandardInput.Close()
    if ($process.WaitForExit(4000)) { $process.ExitCode } else { 'Timeout' }
} finally { $process.Dispose() }
```

Exit 0 means the message was accepted for display and speech. Exit 4 means display only. Exit 2 indicates invalid text. Exit 3 or a timeout means the local companion is unavailable. Exit 5 means the skill is disconnected. If unavailable, provide the phrase here and explain the outcome. Never enable voice, change system volume, open private transcripts or grant local access yourself.
