# Synthetic rectangles only. No user files, desktop, shell bootstrap or network.
param([string]$Out = "$PSScriptRoot\..\..\build\frames-tests")
$ErrorActionPreference = 'Stop'
$source = (Resolve-Path "$PSScriptRoot\..\..\src\MikuFrames.cs").Path
$vswhere = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$csc = & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\Current\Bin\Roslyn\csc.exe' | Select-Object -First 1
if (!$csc) { throw 'Visual Studio Build Tools are required' }
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$Out = (Resolve-Path -LiteralPath $Out).Path
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs = 'mscorlib','System','System.Core','System.Xaml','System.Xml','System.IO.Compression' | ForEach-Object { "/r:$fw\$_.dll" }
$refs += 'WindowsBase','PresentationCore','PresentationFramework' | ForEach-Object { "/r:$fw\WPF\$_.dll" }
$test = @'
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MacShell;

static class Probe
{
    static int checks;
    const int Red = unchecked((int)0xffff0000), Green = unchecked((int)0xff00ff00);
    static void Check(bool value,string reason)
    {
        if (!value) throw new Exception(reason);
        checks++;
    }
    static void Reject(byte[] data, string reason)
    {
        try { MikuFrames.Decode(data); }
        catch (InvalidDataException) { checks++; return; }
        catch (EndOfStreamException) { checks++; return; }
        throw new Exception(reason);
    }
    static byte[] Png(int w, int h, int color)
    {
        var pixels = new int[w*h];
        for (int i=0; i<pixels.Length; ++i) pixels[i] = color == 0 ? (i%w < w/2 ? Red : Green) : color;
        var image = BitmapSource.Create(w,h,96,96,PixelFormats.Pbgra32,null,pixels,w*4);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(image));
        using (var s = new MemoryStream()) { enc.Save(s); return s.ToArray(); }
    }
    static int[] Pixels(BitmapSource source)
    {
        int w = source.PixelWidth;
        var pixels = new int[w*source.PixelHeight];
        source.CopyPixels(pixels,w*4,0);
        return pixels;
    }
    static void Entry(ZipArchive zip, string path, byte[] data)
    {
        using (var s = zip.CreateEntry(path).Open()) s.Write(data,0,data.Length);
    }
    static byte[] Pack(int count, string extra = null, int side = 16)
    {
        using (var s = new MemoryStream())
        {
            var a = Png(side,side,Red); var b = Png(side,side,Green);
            using (var zip = new ZipArchive(s,ZipArchiveMode.Create,true))
            {
                for(int i=1;i<=count;++i)
                    Entry(zip,"img/Pet/shime"+i+".png", i%2==1 ? a : b);
                Entry(zip,"conf/actions.xml",new byte[]{255,0,9});
                Entry(zip,"img/Pet/shime56.png",new byte[]{255,0,9});
                if (extra!=null) Entry(zip,extra,a);
            }
            return s.ToArray();
        }
    }
    static void Rect(BinaryWriter b, byte x, byte disposal, byte delay, params int[] pixels)
    {
        b.Write(new byte[]{0x21,0xf9,4,(byte)(disposal*4+1),delay,0,0,0,0x2c,x,0,0,0,(byte)pixels.Length,0,1,0,0});
        // Minimal LZW with a clear before each pixel keeps the codes three bits wide.
        int bits = 0, count = 0;
        foreach (var pixel in pixels) { bits |= (4 | pixel << 3) << count; count+=6; }
        bits |= 5 << count;
        int size = (count+3+7)/8;
        b.Write((byte)2); b.Write((byte)size);
        for (int i=0;i<size;i++) b.Write((byte)(bits >> (8*i)));
        b.Write((byte)0);
    }
    static byte[] Gif(int count)
    {
        using (var s = new MemoryStream())
        using (var b = new BinaryWriter(s))
        {
            b.Write(System.Text.Encoding.ASCII.GetBytes("GIF89a"));
            b.Write(new byte[]{3,0,1,0,0x81,0,0, 0,0,0, 255,0,0, 0,255,0, 0,0,255});
            Rect(b,0,1,5,1,0,1);
            if(count>=2) Rect(b,2,3,12,2);
            if(count>=3) Rect(b,0,2,6,0,2);
            for(int i=3;i<count;i++) Rect(b,2,1,0,2);
            b.Write((byte)0x3b);
            return s.ToArray();
        }
    }
    [STAThread] static int Main()
    {
        try
        {
            var strip = MikuFrames.Decode(Png(32,16,0));
            Check(!strip.FacesLeft && strip.Frames.Length==2 && strip.Durations.SequenceEqual(new[]{100,100}),"strip");
            Check(Pixels(strip.Frames[0]).All(x=>x==Red) && Pixels(strip.Frames[1]).All(x=>x==Green),"strip crop");
            Check(strip.Frames.All(x=>x.IsFrozen) && strip.Sitting==null && strip.Poses.Count==0,"strip immutability");
            Reject(Png(16,16,Red),"single PNG");
            Reject(Png(33,16,Red),"partial PNG");
            Reject(Png(400,16,Red),"too many PNG frames");
            var zip = MikuFrames.Decode(Pack(55));
            Check(zip.Poses.Count==55 && zip.Poses.Values.All(x=>x.IsFrozen) && zip.Poses.ContainsKey(55),"pose map");
            Check(zip.FacesLeft && zip.Frames.SequenceEqual(new[]{zip.Poses[1],zip.Poses[2],zip.Poses[1],zip.Poses[3]}),"walk order");
            Check(zip.Sitting==zip.Poses[11] && Pixels(zip.Poses[10])[0]==Green && Pixels(zip.Poses[55])[0]==Red,"pose references");
            Check(MikuFrames.Decode(Pack(3)).Sitting==null,"optional sitting");
            Reject(Pack(2),"missing step");
            Reject(Pack(3,"img/Pet/SHIME1.PNG"),"duplicate pose");
            Reject(Pack(3,"other/Shime11.png"),"mixed sets");
            Reject(Pack(3,"../shime11.png"),"unsafe member");
            Reject(Pack(17,null,1024),"total pixel limit");
            var gif = MikuFrames.Decode(Gif(4));
            Check(gif.Durations.SequenceEqual(new[]{50,120,60,100}) && !gif.FacesLeft,"delays");
            Check(gif.Frames.All(x=>x.IsFrozen),"immutable gif");
            Check(Pixels(gif.Frames[0]).SequenceEqual(new[]{Red,0,Red}),"transparent start");
            Check(Pixels(gif.Frames[1]).SequenceEqual(new[]{Red,0,Green}),"partial offset");
            Check(Pixels(gif.Frames[2]).SequenceEqual(new[]{Red,Green,Red}),"restore previous and skip transparent");
            Check(Pixels(gif.Frames[3]).SequenceEqual(new[]{0,0,Green}),"restore background");
            Reject(Gif(1),"static GIF");
            Reject(Gif(181),"frame limit");
            var invalid = Gif(2); invalid[7]=255;
            Reject(invalid,"logical screen limit");
            invalid = Gif(2); invalid[6]=2;
            Reject(invalid,"out-of-bounds patch");
            Reject(Gif(3).Take(30).ToArray(),"missing trailer");
            Reject(new byte[32*1024*1024+1],"file limit");
            Console.WriteLine("Frames OK: {0} PNG, GIF and Shimeji checks",checks);
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
'@
[IO.File]::WriteAllText("$Out\Probe.cs",$test,[Text.UTF8Encoding]::new($false))
& $csc /nologo /noconfig /nostdlib+ /codepage:65001 /langversion:7.3 /platform:x64 /target:exe "/out:$Out\FrameChecks.exe" $refs $source "$Out\Probe.cs"
if ($LASTEXITCODE) { throw 'Frame test compilation failed' }
& "$Out\FrameChecks.exe"
if ($LASTEXITCODE) { throw "Frame test failed ($LASTEXITCODE)" }
