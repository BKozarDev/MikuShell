using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MacShell
{
    static partial class MikuCompanion
    {
        static string SpritePath { get { return Path.Combine(Log.Dir,"walk.asset"); } }
        static string LegacySprite { get { return Path.Combine(Log.Dir,"walk.png"); } }
        static string CurrentSprite { get { return File.Exists(SpritePath) ? SpritePath : LegacySprite; } }
        static DateTime spriteStamp;
        static MikuFrames frames;
        static BitmapSource[] ReadStrip(byte[] data) { return MikuFrames.Decode(data).Frames; }
        static byte[] ReadSprite(string path)
        {
            using (var input=File.OpenRead(path)) {
                if (input.Length > 32*1024*1024) throw new InvalidDataException();
                using (var reader=new BinaryReader(input)) return reader.ReadBytes((int)input.Length);
            }
        }
        static bool ImportSprite()
        {
            var dialog=new Microsoft.Win32.OpenFileDialog {
                Title="Анимация питомца", Filter="Shimeji ZIP, GIF или кадры PNG|*.zip;*.gif;*.png", CheckFileExists=true
            };
            if (dialog.ShowDialog()!=true) return false;
            var data=ReadSprite(dialog.FileName);
            var decoded=MikuFrames.Decode(data);
            string temp=SpritePath+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                File.WriteAllBytes(temp,data);
                if (File.Exists(SpritePath)) File.Replace(temp,SpritePath,null); else File.Move(temp,SpritePath);
            } finally { if (File.Exists(temp)) File.Delete(temp); }
            frames=decoded; spriteStamp=File.GetLastWriteTimeUtc(SpritePath);
            return true;
        }
        static void LoadSprite()
        {
            var path=CurrentSprite;
            var stamp=File.GetLastWriteTimeUtc(path);
            if (frames!=null && spriteStamp==stamp) return;
            if (MikuPlay.Custom) MikuPlay.Stop();
            frames=null;
            if (!File.Exists(path)) return;
            try { frames=MikuFrames.Decode(ReadSprite(path)); spriteStamp=stamp; }
            catch(Exception error) { Log.Error("sprite",error); }
        }
        static void ConfigureSprite()
        {
            if (MikuPlay.Custom || frames==null) return;
            var pack=frames;
            var flip=new ScaleTransform(1,1);
            var lean=new RotateTransform();
            var transform=new TransformGroup();
            transform.Children.Add(flip);
            transform.Children.Add(lean);
            var art=new Image { Source=pack.Frames[0], Stretch=Stretch.Uniform, RenderTransform=transform, RenderTransformOrigin=new Point(.5,.94) };
            var mark=new TextBlock {Text="?",FontSize=18,FontWeight=FontWeights.Bold,
                Foreground=Theme.Frozen(255,119,255,227),IsHitTestVisible=false,
                Margin=new Thickness(9,2,9,0),Visibility=Visibility.Hidden,
                Effect=new System.Windows.Media.Effects.DropShadowEffect {ShadowDepth=1,BlurRadius=3}};
            var panel=new Grid();
            panel.Children.Add(art); panel.Children.Add(mark);
            const string normalTip="Перетащите на любой монитор. Щелчок посадит на стул. Правая кнопка откроет настройки.";
            RenderOptions.SetBitmapScalingMode(art,BitmapScalingMode.HighQuality);
            MikuPlay.Motion.Detailed=pack.Poses.ContainsKey(12) && pack.Poses.ContainsKey(13) && pack.Poses.ContainsKey(14);
            MikuPlay.Motion.FullPack=pack.Poses.Count==55;
            int total=pack.Durations.Sum();
            MikuPlay.Setup=w=>{
                w.Content=panel; w.Width=w.Height=Side; w.IsHitTestVisible=true;
                w.ToolTip=normalTip;
                w.Cursor=Cursors.Hand;
                w.MouseEnter+=delegate { MikuPlay.Motion.Greet(); };
                w.MouseDown+=(o,e)=>{
                    if(e.ChangedButton==MouseButton.Middle && MikuPlay.Motion.Interested) {
                        MikuPlay.Motion.LeaveVideo(); e.Handled=true;
                    }
                };
                POINT press=default(POINT);
                bool dragged=false;
                w.MouseLeftButtonDown+=(o,e)=>{
                    if (!Native.GetCursorPos(out press) || !w.CaptureMouse()) return;
                    e.Handled=true; dragged=false;
                    if (popup!=null) popup.Close();
                    MikuPlay.Pointer(press.X,press.Y,true);
                };
                w.MouseMove+=(o,e)=>{
                    POINT p;
                    if (!w.IsMouseCaptured || !Native.GetCursorPos(out p)) return;
                    dragged |= Math.Abs(press.X-p.X)>4 || Math.Abs(press.Y-p.Y)>4;
                    if (dragged) MikuPlay.Pointer(p.X,p.Y,false);
                };
                w.LostMouseCapture+=delegate { MikuPlay.ReleasePointer(); };
                w.MouseLeftButtonUp+=(o,e)=>{
                    if(!w.IsMouseCaptured)return;
                    POINT p;
                    if(Native.GetCursorPos(out p)){
                        dragged |= Math.Abs(press.X-p.X)>4 || Math.Abs(press.Y-p.Y)>4;
                        if(dragged)MikuPlay.Pointer(p.X,p.Y,false);
                    }
                    e.Handled=true; w.ReleaseMouseCapture(); MikuPlay.ReleasePointer();
                    if(!dragged) try { Seat(); Position(); } catch(Exception error){Log.Error("seat",error);}
                };
                w.MouseRightButtonUp+=delegate { Program.Open("--companion"); };
            };
            MikuPlay.Pose=(time,direction,moving)=>{
                flip.ScaleX=pack.FacesLeft ? -direction : direction;
                var motion=MikuPlay.Motion;
                lean.Angle=motion.Lean;
                mark.Visibility=motion.Waiting ? Visibility.Visible : Visibility.Hidden;
                if(motion.Waiting) mark.HorizontalAlignment=direction>0 ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                panel.ToolTip=motion.Interested ? "Смотрю YouTube. Нажми колёсико, и я пойду дальше." : null;
                int index=0, phase=(int)(time*1000%total);
                if(moving) while(index+1<pack.Frames.Length && phase>=pack.Durations[index])phase-=pack.Durations[index++];
                BitmapSource pose;
                art.Source=pack.Poses.TryGetValue(MikuPlay.Motion.Pose,out pose) ? pose : pack.Frames[index];
            };
        }
    }
}
