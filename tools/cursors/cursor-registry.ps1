# Registry access shared by install-cursors.ps1 and uninstall-cursors.ps1. Every read and write goes through these
# functions, so test-install.ps1 can replace them with an in-memory copy.

function Read-CursorValue([string]$Key, [string]$Name) {
    $k = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($Key)
    if (-not $k) { return $null }
    try {
        if ($k.GetValueNames() -notcontains $Name) { return $null }
        $data = $k.GetValue($Name, $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
        [pscustomobject]@{ Kind = [string]$k.GetValueKind($Name); Data = $data }
    } finally { $k.Close() }
}

function Write-CursorValue([string]$Key, [string]$Name, [string]$Kind, $Data) {
    $k = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($Key)
    try { $k.SetValue($Name, $Data, [Microsoft.Win32.RegistryValueKind]$Kind) } finally { $k.Close() }
}

function Remove-CursorValue([string]$Key, [string]$Name) {
    $k = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($Key, $true)
    if ($k) { try { $k.DeleteValue($Name, $false) } finally { $k.Close() } }
}

function Test-CursorKey([string]$Key) {
    $k = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($Key)
    if ($k) { $k.Close(); $true } else { $false }
}

# Deletes the key only when it holds no values and no subkeys.
function Remove-EmptyCursorKey([string]$Key) {
    $k = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($Key)
    if (-not $k) { return }
    try { $empty = $k.ValueCount -eq 0 -and $k.SubKeyCount -eq 0 } finally { $k.Close() }
    if ($empty) { [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKey($Key, $false) }
}

# Makes Windows re-read the cursors from the registry: SPI_SETCURSORS (0x57) with SPIF_SENDCHANGE (2).
function Update-SystemCursors {
    Add-Type -Namespace MacShellCursors -Name Spi -MemberDefinition '[DllImport("user32.dll", SetLastError = true)] public static extern bool SystemParametersInfo(uint action, uint param, System.IntPtr data, uint flags);'
    if (-not [MacShellCursors.Spi]::SystemParametersInfo(0x57, 0, [IntPtr]::Zero, 2)) {
        throw "SPI_SETCURSORS failed, Win32 error $([Runtime.InteropServices.Marshal]::GetLastWin32Error())"
    }
}
