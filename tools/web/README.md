# WebView2 inside MikuEngine

The Windows x64 renderer uses the installed Microsoft Edge WebView2 Runtime. The offline build embeds two unmodified Microsoft-signed redistributables from [Microsoft.Web.WebView2 1.0.4402.50 on NuGet](https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.4402.50), plus the package's [license](LICENSE.txt) and [notices](NOTICE.txt). Include the license and notices with binary distributions. The source package SHA-256 is `CE932A5FC2E49A050839434EEC3D31F8FF0B7CB8E2FFCC79CB541B256F4B1F2B`.

| File in NuGet | Role |
| --- | --- |
| `lib/net462/Microsoft.Web.WebView2.Core.dll` | .NET API, loaded from the engine assembly in memory |
| `runtimes/win-x64/native/WebView2Loader.dll` | Native loader cached under `%TEMP%\MikuEngine\WebView2-1.0.4402.50-x64` |

`resources.ps1` checks the hashes of all four files at build time. The loader also checks both DLLs before loading them. Updating this SDK requires updating both sets of hashes and the versioned cache path.

## Local pages

Each page receives a unique synthetic origin. The renderer handles [local resource requests](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/working-with-local-content) without starting a server. For HTML projects put the entry page and supporting scripts, styles, fonts and media in their own directory. Keep sensitive files out of it. Only select trusted projects. JavaScript runs locally and can use CPU and GPU time.

The renderer uses a dedicated InPrivate WebView2 profile under `%TEMP%\MikuEngine\PrivateWeb`. Browser engine cache files may remain there. The page receives no privileged message channel or host objects. External requests are blocked by the page policy and resource filter. New windows, external scheme launches, child frames, downloads, permissions and service workers are disabled. This follows [Microsoft's WebView2 security guidance](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/security). These controls govern page content. They do not control independent Windows or Edge runtime updates.

The FPS control limits JavaScript `requestAnimationFrame` callbacks. CSS animations and media decoders have their own clocks. HTML pages stay muted. Directly opened video starts muted and can use the engine volume control. Playback depends on the host's installed codecs.

## Test

From the repository root, run `./tests/web/test.ps1` on Windows with WebView2 and Visual Studio Build Tools. Add `-Video C:\path\sample.mp4` to cover a local video as well. The test creates its own HTML, WebM, GIF and WebP fixtures in a fresh build directory. It runs inside a hidden HWND without attaching to Explorer. The JavaScript inspection helper is excluded from production builds.
