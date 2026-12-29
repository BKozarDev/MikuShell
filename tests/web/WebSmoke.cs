using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Interop;
using System.Windows.Threading;
using MikuEngine;

// Standalone hidden HWND. No Explorer, shell configuration, default media or user's browser profile.
static class WebSmoke
{
    static int code = 1;
    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        Console.WriteLine("OK " + label);
    }
    static async Task<MikuWeb> Ready(IntPtr h, string path)
    {
        var web = new MikuWeb(h, path, 12, Console.Error.WriteLine);
        web.Resize(320, 200);
        for (int i = 0; i < 200 && !web.IsReady && web.LastError == null; ++i) await Task.Delay(100);
        if (!web.IsReady)
        {
            web.Dispose();
            throw new Exception(web.LastError ?? "Timeout for " + Path.GetFileName(path));
        }
        Console.WriteLine("OK loaded " + Path.GetExtension(path));
        return web;
    }

    static async Task Test(string root, string sample)
    {
        Directory.CreateDirectory(root);
        var dir = Path.Combine(root, "scene");
        Directory.CreateDirectory(dir);
        var html = Path.Combine(dir, "Тест страницы.htm");
        File.WriteAllText(Path.Combine(root, "outside.json"), "{}");
        File.WriteAllText(Path.Combine(dir, "local.js"), "window.fromFile=39");
        File.WriteAllText(Path.Combine(dir, "data.json"), "{\"ok\":true}");
        File.WriteAllText(html, @"<!doctype html><meta charset=utf-8><canvas width=160 height=90></canvas>
<script src='local.js'></script><script>
let count=0;
function tick(){count++;requestAnimationFrame(tick)}
requestAnimationFrame(tick)
window.answer = false;
Promise.all([fetch('data.json').then(r=>r.json()),fetch('../outside.json').then(r=>r.ok),
fetch('https://network-block-test.invalid/bad').then(()=>true,()=>false)])
.then(([local,outside,network])=>window.answer=(local.ok && !outside && !network && typeof open==='undefined' && window.fromFile===39));
</script>", new UTF8Encoding(false));

        var p = new HwndSourceParameters("MikuEngine renderer test", 320, 200) { WindowStyle = unchecked((int)0x80000000) };
        using (var hidden = new HwndSource(p))
        {
            using (var web = await Ready(hidden.Handle, html))
            {
                await Task.Delay(1100);
                Check(await web.Inspect("window.answer") == "true", "local scripts, JSON, blocked network and popup");
                int count = int.Parse(await web.Inspect("count"));
                Console.WriteLine("Frame count: " + count);
                Check(count > 0 && count <= 19, "requestAnimationFrame cap");
                var context = SynchronizationContext.Current;
                try { SynchronizationContext.SetSynchronizationContext(null); web.Pause(true); }
                finally { SynchronizationContext.SetSynchronizationContext(context); }
                await Task.Delay(600);
                web.Pause(false);
                await Task.Delay(200);
                int delta = int.Parse(await web.Inspect("count")) - count;
                Console.WriteLine("Frames on restart " + delta + " visibility=" + await web.Inspect("document.visibilityState"));
                Check(delta >= 1 && delta <= 6, "pause and resume");
                web.Resize(480, 260);
                web.SetFps(24);
                await Task.Delay(500);
                Check(int.Parse(await web.Inspect("count")) > count + delta, "resize and FPS change");
                var data = await web.Inspect("document.querySelector('canvas').toDataURL('image/webp').split(',')[1]");
                File.WriteAllBytes(Path.Combine(dir,"one.webp"), Convert.FromBase64String(data.Trim('"')));
                // Generate a short, silent synthetic WebM using the local runtime itself.
                await web.Inspect(@"(()=>{
                    const c=document.querySelector('canvas'), ctx=c.getContext('2d');
                    let n=0;const chunks=[]; const stream=c.captureStream(12);
                    const recorder=new MediaRecorder(stream,{mimeType:'video/webm;codecs=vp8'});
                    recorder.ondataavailable=e=>chunks.push(e.data);
                    recorder.onstop=()=>{const r=new FileReader();r.onload=()=>window.result=r.result.split(',')[1];r.readAsDataURL(new Blob(chunks))};
                    recorder.start();
                    let timer=setInterval(()=>{ctx.fillStyle=n%2?'#123456':'#334455'; ctx.fillRect(0,0,c.width,c.height);
                    if(++n>15){clearInterval(timer);recorder.stop();}},75);
                })()");
                string encoded = null;
                for(int i=0;i<60;i++)
                {
                    await Task.Delay(100);
                    encoded = await web.Inspect("window.result||''");
                    if(encoded.Length>100)break;
                }
                Check(encoded != null && encoded.Length > 100, "synthetic WebM sample");
                File.WriteAllBytes(Path.Combine(dir,"probe.webm"),Convert.FromBase64String(encoded.Trim('"')));
            }

            foreach(string path in new[] { Path.Combine(dir,"probe.webm"), sample }.Where(f => !string.IsNullOrEmpty(f)))
            using (var web = await Ready(hidden.Handle, path))
            {
                web.SetFit("Fit");
                await Task.Delay(400);
                Check(await web.Inspect("(()=>{const v=document.getElementById('file');return v.muted && v.loop && !v.paused && v.videoWidth>0 && v.currentTime>0 && v.style.objectFit==='contain'})()")=="true", "silent loop, fit, decoded video");
                web.Pause(true);
                await Task.Delay(300);
                web.Pause(false);
                await Task.Delay(300);
                Check(await web.Inspect("!document.getElementById('file').paused")=="true","video resumed");
            }

            var gif = Path.Combine(dir, "one.gif");
            File.WriteAllBytes(gif, Convert.FromBase64String("R0lGODlhAQABAIAAAAAAAP///ywAAAAAAQABAAACAUwAOw=="));
            foreach (string path in new[] {gif, Path.Combine(dir,"one.webp")})
            using (var image = await Ready(hidden.Handle, path))
            {
                image.Pause(true); await Task.Delay(200);
                image.Pause(false); await Task.Delay(200);
                Check(await image.Inspect("document.getElementById('file').naturalWidth>0") == "true","image wrapper");
            }
            bool unexpected = false;
            var opening = new MikuWeb(hidden.Handle, html, 12, _ => unexpected = true);
            opening.Dispose(); opening.Dispose();
            await Task.Delay(300);
            Check(!opening.IsReady && !unexpected, "dispose during initialization");
        }
    }

    [STAThread] static int Main(string[] args)
    {
        var ui = Dispatcher.CurrentDispatcher;
        ui.BeginInvoke(new Action(async delegate
        {
            try { await Test(args[0], args.Length > 1 ? args[1] : ""); code = 0; }
            catch(Exception e) { Console.Error.WriteLine(e); }
            finally { ui.BeginInvokeShutdown(DispatcherPriority.Background); }
        }));
        Dispatcher.Run();
        return code;
    }
}
