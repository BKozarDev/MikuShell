# Emit CSC arguments, with no network access. Both DLLs are original signed
# Microsoft.Web.WebView2 1.0.4402.50 redistributables for .NET Framework x64.
$ErrorActionPreference = 'Stop'
$files = [ordered]@{
    'Microsoft.Web.WebView2.Core.dll' = 'E0D7CE1A7CD11F5BA3CA15986EEF8FEE405B40B72AA69D0FA98030BAA910B9E7'
    'WebView2Loader.dll' = 'AAB9CEDC175F7C4173A864E4D8B5708CCDE7A2BD5FD07EA7365E85944E6AAFF3'
    'LICENSE.txt' = '0AF8F1B807512AAE39C2AC1AA4D0CAE65CABECB6FD554B8439A5162A0D6ECA55'
    'NOTICE.txt' = '106423785C5B7EBA0A8E61D1837F2132E9C828E20AD530F565D981C1DF60DD90'
}
foreach ($file in $files.Keys) {
    $path = Join-Path $PSScriptRoot $file
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $files[$file]) {
        throw "WebView2 resource validation failed for $file"
    }
    "/resource:$path,MikuWeb.$file"
}
"/r:$PSScriptRoot\Microsoft.Web.WebView2.Core.dll"
"/resource:$PSScriptRoot\player.js,MikuWeb.player.js"
