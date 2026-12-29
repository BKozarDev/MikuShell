# Local publisher tool. A normal build never needs the private key.
[CmdletBinding(DefaultParameterSetName='Sign')]
param(
    [Parameter(Mandatory,ParameterSetName='Sign')][string]$Archive,
    [Parameter(Mandatory,ParameterSetName='New')][switch]$Initialize,
    [string]$KeyFile = (Join-Path (Split-Path $PSScriptRoot) 'backup\publisher\MikuShell.key.dpapi')
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$public = "$root\assets\miku-update.pub"
$utf = [Text.UTF8Encoding]::new($false)
Add-Type -AssemblyName System.Security
$csp = [Security.Cryptography.CspParameters]::new(24)
$csp.Flags = [Security.Cryptography.CspProviderFlags]::CreateEphemeralKey
$rsa = [Security.Cryptography.RSACryptoServiceProvider]::new(3072, $csp)
try {
    if ($Initialize) {
        if ((Test-Path -LiteralPath $public) -or (Test-Path -LiteralPath $KeyFile)) {
            throw 'Signing identity exists. Refusing to replace a pinned or private key.'
        }
        $key = $rsa.ExportCspBlob($true)
        try { $protected = [Security.Cryptography.ProtectedData]::Protect($key, $null, 'CurrentUser') }
        finally { [Array]::Clear($key,0,$key.Length) }
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($KeyFile)) | Out-Null
        $out = [IO.File]::Open($KeyFile,'CreateNew','Write','None')
        try { $out.Write($protected,0,$protected.Length) } finally { $out.Dispose() }
        [IO.File]::WriteAllText($public, [Convert]::ToBase64String($rsa.ExportCspBlob($false)) + [char]10, $utf)
        'Created a current-user protected signing identity and its public key.'
        return
    }
    $zip = (Get-Item -LiteralPath $Archive -ErrorAction Stop).FullName
    if ([IO.Path]::GetFileName($zip) -cnotmatch '^MikuShell-([1-9][0-9]*\.[0-9]+(?:\.[1-9][0-9]*)?)\.zip$') { throw 'Unexpected archive name' }
    $version = $Matches[1]
    $log = [IO.File]::ReadAllText("$root\docs\miku-changes.md").Replace([string][char]13,'')
    $section = [regex]::Match($log,'(?ms)^## ([0-9.]+) [^\n]*\n(.*?)(?=^## |\z)')
    if (!$section.Success -or $section.Groups[1].Value -cne $version) { throw 'Latest changelog section and ZIP version must match' }
    $notes = $section.Groups[2].Value.Trim()
    if (!$notes -or $notes.Length -gt 6000) { throw 'Invalid release notes' }
    $key = [Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($KeyFile),$null,'CurrentUser')
    try { $rsa.ImportCspBlob($key) } finally { [Array]::Clear($key,0,$key.Length) }
    if ($rsa.KeySize -ne 3072 -or [Convert]::ToBase64String($rsa.ExportCspBlob($false)) -cne [IO.File]::ReadAllText($public).Trim()) {
        throw 'Wrong signing key for this checkout'
    }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $file = [IO.File]::Open($zip,'Open','Read','Read')
    try {
        $expected = @{'MikuShell.exe'="$root\build\base\MikuShell.exe"; 'LICENSE.txt'="$root\LICENSE"; 'Прочитай меня.txt'="$root\docs\miku-guide.txt"; 'Что нового.txt'="$root\docs\miku-changes.md"}
        $binary = $expected['MikuShell.exe']
        if (([Diagnostics.FileVersionInfo]::GetVersionInfo($binary).FileVersion -replace '(\.0){1,2}$','') -ne $version) { throw 'Wrong binary version' }
        $asm = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($binary))
        $pin = $asm.GetManifestResourceStream('MikuShell.UpdateKey')
        if (!$pin) { throw 'Missing update trust key in build' }
        try {
            if ((Get-FileHash -InputStream $pin).Hash -ne (Get-FileHash -LiteralPath $public).Hash) { throw 'Embedded public key differs' }
        } finally { $pin.Dispose() }
        $archiveReader = [IO.Compression.ZipFile]::OpenRead($zip)
        try {
            if ($archiveReader.Entries.Count -ne $expected.Count) { throw 'Unexpected archive entries' }
            foreach ($e in $archiveReader.Entries) {
                if ($e.FullName -cnotin $expected.Keys) { throw 'Unexpected archive file' }
                $s = $e.Open()
                try {
                    if ((Get-FileHash -InputStream $s).Hash -ne (Get-FileHash -LiteralPath $expected[$e.FullName]).Hash) {
                        throw "Wrong content in $($e.FullName)"
                    }
                } finally { $s.Dispose() }
                $expected.Remove($e.FullName)
            }
        } finally { $archiveReader.Dispose() }
        $bytes = $file.Length
        if ($bytes -lt 1 -or $bytes -gt 32MB) {throw 'Invalid package size'}
        $sha = (Get-FileHash -InputStream $file).Hash.ToLowerInvariant()
        $message = $utf.GetBytes((@('MikuShell/1',$version,$bytes.ToString([Globalization.CultureInfo]::InvariantCulture),$sha,$notes) -join [char]10))
        $signature = $rsa.SignData($message, 'SHA256')
        if (!$rsa.VerifyData($message, 'SHA256', $signature)) { throw 'Signature verification failed' }
        $manifest = [ordered]@{version=$version; bytes=$bytes; sha256=$sha; changes=$notes; signature=[Convert]::ToBase64String($signature)}
        $destination = [IO.Path]::ChangeExtension($zip, 'update.json')
        [IO.File]::WriteAllText($destination, ($manifest | ConvertTo-Json -Compress) + [char]10, $utf)
        Get-FileHash -LiteralPath $destination
    } finally { $file.Dispose() }
} finally { $rsa.Dispose() }
