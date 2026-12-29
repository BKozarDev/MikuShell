using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using MikuEngine;

static class CatalogChecks
{
    static int count;

    static void Check(bool value, string name)
    {
        if (!value) throw new Exception("Catalog failed: " + name);
        ++count;
    }

    static string Put(string folder, string name, string contents)
    {
        var file = Path.Combine(folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllText(file, contents);
        return file;
    }

    static string Fixture(string folder, string name, ImageFormat format)
    {
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, name);
        using (var b = new Bitmap(300, 100))
        {
            using (var g = Graphics.FromImage(b))
            {
                g.Clear(Color.Red);
                g.FillRectangle(Brushes.Lime, 100, 0, 100, 100);
            }
            b.Save(file, format);
        }
        return file;
    }

    static void Main(string[] args)
    {
        var root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Guid.NewGuid().ToString("N"));
        var album = Path.Combine(root, "Album");
        var a = Path.Combine(album, "A");
        var b = Path.Combine(album, "B");
        var c = Path.Combine(album, "C");
        Check(Catalog.Accepts("project.JSON") && Catalog.Accepts("miku.json") && Catalog.Accepts("p.Mp4") &&
            !Catalog.Accepts("x.json") && !Catalog.Accepts("x.mp4.exe"), "extension filter");
        Check(!Catalog.Local(@"\\server\share\a.png") && !Catalog.Local(@"\\?\C:\p.jpg") &&
            !Catalog.Local(@"C:\NUL.png") && !Catalog.Local("https://example.org"), "no network or devices");
        Put(a, "index.html", "<html>preview must not run this document</html>");
        Put(a, "miku.json", @"{""version"":1,""type"":""web"",""file"":""./index.html"",""title"":""Sky\u202E\nDay""}");
        string image = Fixture(a, "preview.png", ImageFormat.Png);
        var web = Catalog.Open(a);
        Check(web != null && web.Title == "Sky Day" && web.Kind == WallpaperKind.Web &&
            web.Preview == image && web.File == Path.Combine(a, "index.html"), "web + automatic cover");
        Check(MikuThumbnail.Load(web.File, 120, 90) == null, "HTML never opened as a thumbnail");
        var thumb = Task.Run(() => (BitmapSource)MikuThumbnail.Load(web, 70, 70)).Result;
        Check(thumb != null && thumb.PixelWidth == 70 && thumb.PixelHeight == 70 && thumb.IsFrozen, "frozen thumbnail");
        byte[] pixels = new byte[70 * 70 * 4];
        thumb.CopyPixels(pixels, 70 * 4, 0);
        Check(Enumerable.Range(0, 4900).Count(i => pixels[i * 4 + 1] > 220 && pixels[i * 4 + 2] < 35) > 4650, "center crop");
        using (File.Open(image, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
        bool mirror;
        var fit = MikuThumbnail.Still(image, 90, 90, out mirror, "Fit");
        var stretch = MikuThumbnail.Still(image, 90, 90, out mirror, "Stretch");
        Check(fit.PixelWidth == 90 && fit.PixelHeight == 30 && stretch.PixelHeight >= 90, "fit and stretch");

        Put(b, "media/clip.mp4", "not a playable file");
        Put(b, "project.json", @"{""type"":""Video"",""file"":""media/clip.mp4"",""preview"":""art.gif""}");
        string poster = Fixture(b, "art.gif", ImageFormat.Gif);
        var video = Catalog.Open(b);
        Check(video.Kind == WallpaperKind.Video && video.Preview == poster &&
            MikuThumbnail.Load(video, 70, 70) != null, "Workshop video and GIF");
        Check(MikuThumbnail.Load(video.File, 70, 70) == null, "never fallback to application icon");
        string photo = Fixture(c, "picture.jpg", ImageFormat.Jpeg);
        var entry = Put(c, "project.json", @"{""type"":""image"",""file"":""picture.jpg"",""preview"":""../B/art.gif""}");
        var scene = Catalog.Open(entry);
        Check(scene.Kind == WallpaperKind.Image && scene.File == photo && scene.Preview == null &&
            MikuThumbnail.Load(entry, 70, 70) != null, "blocked preview traversal and JPEG fallback");
        Check(Catalog.Scan(album).Count() == 3 && Catalog.Scan(a).Count() == 1, "one card per package");

        var bad = Path.Combine(album, "Bad");
        Put(bad, "index.html", "example");
        Put(bad, "wallpaper.exe", "example");
        foreach (string field in new[] { "../A/preview.png", "/picture.jpg", "https://example.org/a.jpg",
            "index.html:stream.jpg", "C:/wallpaper.png", "wallpaper.exe", "scene.pkg", "file:///x.jpg" })
        {
            Put(bad, "project.json", "{\"file\":\"" + field + "\"}");
            Check(Catalog.Open(bad) == null && !Catalog.Scan(bad).Any(), "invalid package " + field);
        }
        foreach (string invalid in new[] { "{", "{ \"file\":0 }", new string('x', 1048577),
            @"{""type"":""application"",""file"":""index.html""}", @"{""type"":""video"",""file"":""index.html""}" })
        {
            Put(bad, "project.json", invalid);
            Check(Catalog.Open(bad) == null, "invalid manifest");
        }

        var steam = Path.Combine(root, "Steam");
        var other = Path.Combine(root, "SteamLibrary");
        var vdfPath = other.Replace(@"\", @"\\");
        Put(steam, @"steamapps\libraryfolders.vdf", "\"libraryfolders\" {\n \"1\" { \"path\" \"" + vdfPath + "\" }\n}");
        foreach (string home in new[] { steam, other })
        {
            var item = Path.Combine(home, @"steamapps\workshop\content\431960\3456");
            Put(item, "project.json", @"{""type"":""Web"",""file"":""page.html""}");
            Put(item, "page.html", "example");
        }
        Check(Catalog.Workshop(steam).Count() == 2, "Steam workshop on two libraries");
        if (args.Length > 0)
            foreach (var pack in Catalog.Scan(args[0]))
                Check(pack.Kind == WallpaperKind.Web && MikuThumbnail.Load(pack, 220, 120) != null, "bundled " + pack.Title);
        Console.WriteLine("Catalog OK, " + count + " checks");
    }
}
