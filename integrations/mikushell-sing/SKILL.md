---
name: mikushell-sing
description: Prepare a Japanese Piapro Studio vocal part for a Russian reply when the user requests singing through MikuShell or has explicitly asked for Japanese sung replies. Use for «подготовь японскую реплику», «спой через Мику», «Мику, спой ответ», «ответ на японском для Piapro».
---

# Japanese replies for Piapro Studio

Keep the chat answer in the user's requested language. For a requested musical reply, translate its meaning naturally into Japanese. Use a short, accurate summary for a long answer and keep uncertainties. Write the pronunciation with hiragana, including particles as pronounced (わ, え, お), Japanese punctuation and no kanji, numerals, code or Latin letters. Use at most 360 characters. Do not reuse song lyrics or request a tune from an existing song.

Only send a reply the user asked to prepare. Exclude secrets, personal identifiers, commands, file paths and hidden context. Do not access chat history or read transcripts. The app saves the latest vocal part locally until replaced or removed. Do not change the user's preferences, open the editor or start playback.

Send one literal phrase on stdin, never interpolate the words into commands. The following PowerShell example uses the configured executable. Replace only the example lyrics.

```powershell
$phrase = 'こたえができたよ。いっしょにみよう。'
$info = [System.Diagnostics.ProcessStartInfo]::new('MikuShell.exe', '--miku-sing')
$info.UseShellExecute = $false
$info.RedirectStandardInput = $true
$info.CreateNoWindow = $true
$process = [System.Diagnostics.Process]::Start($info)
try {
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($phrase)
    $process.StandardInput.BaseStream.Write($bytes, 0, $bytes.Length)
    $process.StandardInput.Close()
    if ($process.WaitForExit(6000)) { $process.ExitCode } else { 'Timeout' }
} finally { $process.Dispose() }
```

Exit 0 means Talk-Reply.vsqx (conversational approximation), Reply.vsqx (singing) and corresponding MIDI and text files were created in the local MikuShell Piapro folder. The user can open them via **Мини-Мику → Папка Piapro**. The user selects their own voicebank and starts playback in Piapro Studio NT2. Never report that singing was heard or recorded. Exit 2 means invalid pronunciation text, 3 means local export failed and 5 means the feature is turned off.
