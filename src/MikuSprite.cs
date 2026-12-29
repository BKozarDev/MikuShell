using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MacShell
{
    static partial class MikuCompanion
    {
        // Only a sprite sheet explicitly imported by the user can be used here.
        static string SpritePath { get { return Path.Combine(Log.Dir,"walk.png"); } }
        static DateTime spriteStamp;
        static BitmapSource[] ReadStrip(byte[] bytes)
        {
            using (var stream = new MemoryStream(bytes,false))
            {
                var decoder = new PngBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.None);
                var sheet = decoder.Frames[0];
                int side = sheet.PixelHeight, count = sheet.PixelWidth / side;
                if (side < 16 || side > 512 || count < 2 || count > 24 || count * side != sheet.PixelWidth)
                    throw new InvalidDataException();
                int stride = sheet.PixelWidth * 4;
                var pixels = new byte[stride * side];
                new FormatConvertedBitmap(sheet,PixelFormats.Pbgra32,null,0).CopyPixels(pixels,stride,0);
                var source = BitmapSource.Create(sheet.PixelWidth,side,96,96,PixelFormats.Pbgra32,null,pixels,stride);
                source.Freeze();
                var frames = new BitmapSource[count];
                for (int i=0; i<count; ++i) {
                    frames[i] = new CroppedBitmap(source,new Int32Rect(i * side,0,side,side));
                    frames[i].Freeze();
                }
                return frames;
            }
        }
        static byte[] ReadSprite(string path)
        {
            using(var input = File.OpenRead(path))
            {
                if(input.Length > 12*1024*1024) throw new InvalidDataException();
                using(var reader = new BinaryReader(input)) return reader.ReadBytes((int)input.Length);
            }
        }
        static bool ImportSprite()
        {
            var dialog = new Microsoft.Win32.OpenFileDialog {
                Title = "Ходьба · PNG из 2–24 квадратных кадров в один ряд",
                Filter = "PNG · кадры в ряд|*.png", CheckFileExists = true
            };
            if (dialog.ShowDialog() != true) return false;
            var png = ReadSprite(dialog.FileName);
            ReadStrip(png);
            string temp = SpritePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try {
                File.WriteAllBytes(temp,png);
                if (File.Exists(SpritePath)) File.Replace(temp,SpritePath,null);
                else File.Move(temp,SpritePath);
            } finally { if (File.Exists(temp)) File.Delete(temp); }
            return true;
        }
        static void ConfigureSprite()
        {
            var updated = File.GetLastWriteTimeUtc(SpritePath);
            if (MikuPlay.Custom && spriteStamp == updated) return;
            if (MikuPlay.Custom) MikuPlay.Stop();
            if (!File.Exists(SpritePath)) return;
            try {
                var frames = ReadStrip(ReadSprite(SpritePath));
                var flip = new ScaleTransform(1,1);
                var art = new Image { Source=frames[0], Stretch=Stretch.Uniform, RenderTransform=flip, RenderTransformOrigin=new Point(.5,.5) };
                RenderOptions.SetBitmapScalingMode(art,BitmapScalingMode.HighQuality);
                MikuPlay.Stop();
                spriteStamp = updated;
                MikuPlay.Setup = w => {
                    w.Content=art; w.Width=w.Height=Side; w.IsHitTestVisible=true;
                    w.ToolTip="Нажмите, чтобы посадить на стул. Правая кнопка откроет настройки.";
                    w.Cursor=Cursors.Hand;
                    w.MouseLeftButtonDown += (o,e) => {
                        e.Handled=true;
                        try { Seat(); Position(); } catch(Exception error) { Log.Error("seat",error); }
                    };
                    w.MouseRightButtonUp += delegate { Program.Open("--companion"); };
                };
                MikuPlay.Pose = (t,direction,moving) => {
                    flip.ScaleX=direction;
                    art.Source = frames[moving ? (int)(t*10 % frames.Length) : 0];
                };
            } catch(Exception error) { Log.Error("walk sprite",error); }
        }
    }
}
