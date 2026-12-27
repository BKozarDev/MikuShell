# Makes the MacShell cursors the current ones for this user. The previous values go to cursors\previous.json first;
# an existing previous.json is never overwritten. Undo with uninstall-cursors.ps1.
param(
    [string]$CursorDir = (Join-Path $PSScriptRoot '..\..\cursors'),
    [string]$Key = 'Control Panel\Cursors',                             # under HKEY_CURRENT_USER
    [string]$Backend = (Join-Path $PSScriptRoot 'cursor-registry.ps1')  # replaced by test-install.ps1
)
$ErrorActionPreference = 'Stop'
. $Backend

$scheme = 'macOS (MacShell)'
$CursorDir = (Resolve-Path -LiteralPath $CursorDir).ProviderPath.TrimEnd('\')
$backup = Join-Path $CursorDir 'previous.json'
# The order is the one Windows expects in a scheme entry.
$roles = 'Arrow', 'Help', 'AppStarting', 'Wait', 'Crosshair', 'IBeam', 'NWPen', 'No', 'SizeNS', 'SizeWE', 'SizeNWSE', 'SizeNESW', 'SizeAll', 'UpArrow', 'Hand', 'Pin', 'Person'
$files = [ordered]@{}
foreach ($r in $roles) {
    $f = Join-Path $CursorDir ($r + $(if ($r -in 'AppStarting', 'Wait') { '.ani' } else { '.cur' }))
    if (-not (Test-Path -LiteralPath $f)) { throw "Missing $f. Run make-cursors.ps1 first." }
    if ($f.Contains(',')) { throw "The path must not contain a comma, a scheme entry is a comma-separated list: $f" }
    $files[$r] = $f
}

if (Test-Path -LiteralPath $backup) {
    $old = [IO.File]::ReadAllText($backup) | ConvertFrom-Json
    if (-not $old -or @($old.Values).Count -ne 20) { throw "$backup is damaged. Nothing was changed." }
    "Keeping the values saved earlier in $backup"
} else {
    $arrow = Read-CursorValue $Key 'Arrow'
    if ($arrow -and $arrow.Data -eq $files['Arrow']) { throw "These cursors are already set, but $backup is missing, so the original values are unknown. Nothing was changed." }
    # '' is the default value of the key: the name of the current scheme.
    $targets = @(foreach ($n in @('', 'Scheme Source') + $roles) { , @($Key, $n) }) + , @("$Key\Schemes", $scheme)
    $values = foreach ($t in $targets) {
        $v = Read-CursorValue $t[0] $t[1]
        $data = if ($v) { $v.Data }
        if ($v -and $v.Kind -eq 'Binary') { $data = [Convert]::ToBase64String([byte[]]$data) }
        [ordered]@{ Key = $t[0]; Name = $t[1]; Exists = [bool]$v; Kind = $(if ($v) { $v.Kind }); Data = $data }
    }
    $json = [ordered]@{ Saved = (Get-Date).ToString('s'); SchemesKeyExisted = (Test-CursorKey "$Key\Schemes"); Values = @($values) } | ConvertTo-Json -Depth 5
    # Written under another name first, so an interrupted run cannot leave half a backup.
    [IO.File]::WriteAllText("$backup.tmp", $json, (New-Object Text.UTF8Encoding $true))
    [IO.File]::Move("$backup.tmp", $backup)
    "Previous values saved to $backup"
}

foreach ($r in $roles) { Write-CursorValue $Key $r 'String' $files[$r] }
Write-CursorValue "$Key\Schemes" $scheme 'String' (@($files.Values) -join ',')
Write-CursorValue $Key '' 'String' $scheme
Write-CursorValue $Key 'Scheme Source' 'DWord' 1   # 1 = a scheme of the user, 2 = a scheme of the system
Update-SystemCursors
"Cursors installed: $scheme"
