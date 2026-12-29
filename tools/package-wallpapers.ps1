# Additional, opt-in downloads. The signed shell package remains exactly four files.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$changes = [IO.File]::ReadAllText("$root\docs\miku-changes.md")
if ($changes -cnotmatch '(?m)^## ([0-9]+\.[0-9]+(?:\.[0-9]+)?) \(') { throw 'Missing release version' }
$version=$Matches[1]
& "$root\engine\build.ps1" -Standalone
$exe = "$root\build\engine\MikuWallpapers.exe"
$proc = Start-Process -FilePath $exe -ArgumentList '--check' -PassThru -WindowStyle Hidden
if (!$proc.WaitForExit(15000) -or $proc.ExitCode -ne 0) { throw 'Standalone engine failed its startup check' }
$guide=[IO.File]::ReadAllText("$root\docs\miku-guide.txt")
$body=$guide.Substring($guide.IndexOf('ОБОИ'),$guide.IndexOf('МИНИ-МИКУ')-$guide.IndexOf('ОБОИ'))
$notice=$guide.Substring($guide.IndexOf('Проект и подробные инструкции'))
$readme = "$root\build\engine\Readme.txt"
$intro = "Miku Wallpapers $version / Windows 11 x64" + [Environment]::NewLine + [Environment]::NewLine
[IO.File]::WriteAllText($readme, $intro+$body+$notice,[Text.UTF8Encoding]::new($false))
Add-Type -AssemblyName System.IO.Compression.FileSystem
function New-WallpaperPackage([string]$Name,[Collections.IDictionary]$Files) {
    $path="$root\build\$Name-$version.zip"
    $temp="$path.$([guid]::NewGuid().ToString('N')).tmp"
    $zip = [IO.Compression.ZipFile]::Open($temp,'Create',[Text.Encoding]::UTF8)
    try {
        foreach ($entry in $Files.Keys) {
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$Files[$entry],$entry,'Optimal') | Out-Null
        }
    } finally { $zip.Dispose() }
    Move-Item -LiteralPath $temp -Destination $path -Force
    Get-FileHash -LiteralPath $path -Algorithm SHA256
}
New-WallpaperPackage 'MikuWallpapers' ([ordered]@{'MikuWallpapers.exe'=$exe; 'LICENSE.txt'="$root\LICENSE"; 'Readme.txt'=$readme})
$files = [ordered]@{'LICENSE.txt'="$root\LICENSE"}
foreach ($pack in 'afterglow','phase-bloom') {
    foreach ($file in 'miku.json','preview.png','index.html') {
        $files["$pack/$file"]="$root\engine\packs\$pack\$file"
    }
}
New-WallpaperPackage 'MikuPacks' $files
