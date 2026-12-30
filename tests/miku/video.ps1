# Windows PowerShell -STA. Test the compiled detector with synthetic titles only.
param([Parameter(Mandatory=$true)][string]$Assembly)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework
$module=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Assembly).Path)
$matchesVideo=$module.GetType('MikuShell.MikuVideo',$true).GetMethod('Matches',[Reflection.BindingFlags]'Static,NonPublic')
$dash=[char]0x2014
$mark=[char]0x200f
$cases=@(
    @('Sample - YouTube - Brave','brave.exe','Brave','Sample',$true),
    @("(42) Sample - YouTube $dash Browser",'browser.exe','Yandex.YandexBrowser','Sample',$true),
    @("Sample - YouTube, 12 more tabs $dash Browser",'browser.exe','Yandex.YandexBrowser','Sample',$true),
    @("A $mark B - YouTube $dash Mozilla Firefox",'firefox.exe','308046B0AF4A39CB','A B',$true),
    @('Sample - YouTube - Profile - Microsoft Edge','msedge.exe','MSEdge','Sample - YouTube',$true),
    @('Sample - YouTube','chrome.exe','chrome.exe','Sample',$true),
    @('Sample - YouTube - Google Chrome','chrome.exe','Chrome','Another tab',$false),
    @('Sample - YouTube Music - Brave','brave.exe','Brave','Sample',$false),
    @('Sample - YouTube - Brave','brave.exe','Spotify.exe','Sample',$false),
    @('Sample - YouTube - Brave','brave.exe','Chrome','Sample',$false),
    @('Sample - YouTube - Brave','brave.exe','','Sample',$false),
    @('Sample - YouTube - Brave','not-brave.exe','Brave','Sample',$false),
    @('Sample - YouTube - Brave','brave.exe','Brave','',$false),
    @('Longer Sample - YouTube - Brave','brave.exe','Brave','Sample',$false),
    @('Sample - YouTube tutorials - Brave','brave.exe','Brave','Sample',$false),
    @('Sample - Another site - Brave','brave.exe','Brave','Sample',$false),
    @('YouTube - Google Chrome','chrome.exe','chrome.exe','YouTube',$false)
)
foreach ($case in $cases) {
    if ($matchesVideo.Invoke($null,$case[0..3]) -ne $case[4]) { throw "Incorrect YouTube match for $case" }
}
"OK video detector, $($cases.Length) synthetic captions and media sessions"
