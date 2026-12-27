# Puts back exactly the cursor values saved by install-cursors.ps1 and removes the MacShell scheme entry.
param(
    [string]$CursorDir = (Join-Path $PSScriptRoot '..\..\cursors'),
    [string]$Backend = (Join-Path $PSScriptRoot 'cursor-registry.ps1')  # replaced by test-install.ps1
)
$ErrorActionPreference = 'Stop'
. $Backend

$CursorDir = (Resolve-Path -LiteralPath $CursorDir).ProviderPath.TrimEnd('\')
$backup = Join-Path $CursorDir 'previous.json'
if (-not (Test-Path -LiteralPath $backup)) { "Nothing to restore: $backup does not exist."; return }

$saved = [IO.File]::ReadAllText($backup) | ConvertFrom-Json
# 17 roles, the scheme name, its source and the scheme entry. Checked before anything is written.
if (-not $saved -or @($saved.Values).Count -ne 20) { throw "$backup is damaged. Nothing was changed." }

# If the user has picked other cursors since the install, keep their choice and remove only our scheme entry.
$was = @($saved.Values) | Where-Object { $_.Name -eq "Arrow" }
$now = Read-CursorValue $was.Key "Arrow"
$nowData = if ($now) { [string]$now.Data } else { "" }
if ($nowData -and -not $nowData.StartsWith($CursorDir + "\", [StringComparison]::OrdinalIgnoreCase) -and $nowData -ne [string]$was.Data) {
    $entry = @($saved.Values)[-1]; Remove-CursorValue $entry.Key $entry.Name
    Remove-Item -LiteralPath $backup
    "Other cursors were chosen since; kept them."; return
}

foreach ($v in $saved.Values) {
    if (-not $v.Exists) { Remove-CursorValue $v.Key $v.Name; continue }
    $data = switch ($v.Kind) {
        'DWord' { [int]$v.Data }
        'QWord' { [long]$v.Data }
        'Binary' { , [Convert]::FromBase64String($v.Data) }
        'MultiString' { , [string[]]@($v.Data) }
        default { [string]$v.Data }
    }
    Write-CursorValue $v.Key $v.Name $v.Kind $data
}
$schemes = @($saved.Values)[-1].Key
if (-not $saved.SchemesKeyExisted) { Remove-EmptyCursorKey $schemes }
Update-SystemCursors
Remove-Item -LiteralPath $backup   # last, so that a failed run can be repeated
"Previous cursors restored."
