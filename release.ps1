# Build the distribution from the installed copy, or from build\base on a clean checkout.
param([switch]$FromBuild)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$from = if ($FromBuild) { "$root\build\base" } else { Join-Path (Split-Path $root) 'MikuShell-Portable' }
$exe = "$from\MikuShell.exe"
$info = [Diagnostics.FileVersionInfo]::GetVersionInfo($exe)
$version = $info.FileVersion -replace '(\.0){1,2}$', ''
$changes = [IO.File]::ReadAllText("$root\docs\miku-changes.md")
$manifest = [xml][IO.File]::ReadAllText("$root\build\base\generated\app.manifest")
if (!$version -or $info.FileVersion -ne $manifest.assembly.assemblyIdentity.version -or !$changes.Contains("## $version (")) {
    throw "Version mismatch between MikuShell.exe, app.manifest and CHANGELOG.md"
}

# A standalone EXE must carry the same notice and terms as the archive.
$license = "$root\LICENSE"
$notice = [IO.File]::ReadAllLines($license) | Where-Object { $_.StartsWith('Copyright (c) ') } | Select-Object -First 1
if (!$notice -or $notice -cne $info.LegalCopyright) { throw "Copyright in MikuShell.exe differs from LICENSE" }
$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($exe))
$stream = $assembly.GetManifestResourceStream('MikuShell.LICENSE')
if (!$stream) { throw "The license is missing from MikuShell.exe" }
try {
    if ((Get-FileHash -InputStream $stream).Hash -ne (Get-FileHash -LiteralPath $license).Hash) {
        throw "The embedded license differs from LICENSE"
    }
} finally { $stream.Dispose() }

# Only these four paths can enter the ZIP, even when a build directory also contains test data.
$files = [ordered]@{
    'MikuShell.exe' = $exe
    'LICENSE.txt' = $license
    'Прочитай меня.txt' = "$root\docs\miku-guide.txt"
    'Что нового.txt' = "$root\docs\miku-changes.md"
}
if (!$FromBuild) {
    $extra = Get-ChildItem -LiteralPath $from -Force | Where-Object { $_.PSIsContainer -or !$files.Contains($_.Name) }
    if ($extra) { throw "Unexpected files in Program: $($extra.Name)" }
    foreach ($name in $files.Keys) {
        if ((Get-FileHash -LiteralPath "$from\$name").Hash -ne (Get-FileHash -LiteralPath $files[$name]).Hash) {
            throw "Installed $name differs from the project"
        }
    }
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = "$root\build\MikuShell-$version.zip"
$stage = "$zip.$([Guid]::NewGuid().ToString('N')).tmp"
$archive = [IO.Compression.ZipFile]::Open($stage, 'Create', [Text.Encoding]::UTF8)
try {
    foreach ($name in $files.Keys) {
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $files[$name], $name, 'Optimal') | Out-Null
    }
} finally { $archive.Dispose() }
Move-Item -LiteralPath $stage -Destination $zip -Force
Get-FileHash -Algorithm SHA256 -LiteralPath $zip
