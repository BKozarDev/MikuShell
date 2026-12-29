using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace MikuEngine
{
    internal sealed partial class GalleryPage
    {
        FrameworkElement MonitorCard(Display screen,string id)
        {
            bool selected=device==screen.Device;
            string title="Экран "+Number(screen)+(screen.Primary?" · основной":"");
            Brush edge=selected?Accent:Soft;
            var panel=new StackPanel { MaxWidth=134 };
            var face=new Grid();
            var cover=Picture(id,double.NaN,66);
            cover.CornerRadius=new CornerRadius(4);
            face.Children.Add(cover);
            if(selected) {
                var mark=TextLine("\uE73E",11,Brushes.White,true);
                mark.FontFamily=icons;
                mark.HorizontalAlignment=HorizontalAlignment.Center;
                face.Children.Add(new Border { Background=Green, CornerRadius=new CornerRadius(10), Child=mark,
                    Width=20,Height=20,Margin=new Thickness(4),HorizontalAlignment=HorizontalAlignment.Right,
                    VerticalAlignment=VerticalAlignment.Top,BorderBrush=Mint,BorderThickness=new Thickness(1) });
            }
            panel.Children.Add(new Border { Child=face,CornerRadius=new CornerRadius(7),BorderBrush=edge,
                BorderThickness=new Thickness(2),Padding=new Thickness(1),Background=Card });
            panel.Children.Add(new Border { Width=12,Height=4,Background=edge });
            panel.Children.Add(new Border { Width=32,Height=2,CornerRadius=new CornerRadius(1),Background=edge });
            var caption=TextLine(title,12,selected?Accent:TextInk,true);
            caption.Margin=new Thickness(0,3,0,0);
            caption.HorizontalAlignment=HorizontalAlignment.Center;
            panel.Children.Add(caption);
            var button=Clickable(title+(selected?" · выбран":""),panel,()=>ChooseScreen(screen),
                null,new Thickness(5,2,5,1),9);
            button.ToolTip=title+"   ·   "+screen.Width+" × "+screen.Height+"\n"+data.Title(id)+
                "\nНажмите, чтобы менять обои только на этом экране.";
            return button;
        }

        FrameworkElement Tile(string id)
        {
            var frame=new Grid { Margin=new Thickness(4,0,4,5) };
            bool chosen=data.Enabled && Library.Same.Equals(Current,id);
            bool miku=tab==MikuTab;
            var cover=Picture(id,double.NaN,miku?102:88);
            var content=new StackPanel();
            content.Children.Add(new Border { Child=cover, BorderBrush=chosen?Accent:Brushes.Transparent,
                BorderThickness=new Thickness(2), CornerRadius=new CornerRadius(12), Padding=new Thickness(2) });
            var line=new DockPanel { Margin=new Thickness(5,4,6,miku?0:6) };
            var item=data.Find(id);
            var marker=TextLine(chosen?"\uE73E":id=="Portrait" || item?.Still==true?"\uEB9F":item?.Kind=="Web"?"\uE774":"\uE768",
                11,chosen?Accent:Muted,true);
            marker.FontFamily=icons; End(line,marker);
            line.Children.Add(TextLine(data.Title(id),13,chosen?Accent:TextInk,true)); content.Children.Add(line);
            if(miku && item!=null) {
                var meta=Row();meta.Margin=new Thickness(5,1,5,7);
                if(item.Audible==true) {
                    var audio=TextLine("\uE767",11,Accent);
                    audio.FontFamily=icons;audio.Margin=new Thickness(0,0,5,0);meta.Children.Add(audio);
                }
                meta.Children.Add(TextLine(MediaLabel(item),11.5,item.Audible==true?Accent:Muted));
                content.Children.Add(meta);
            }
            var choose=Clickable(data.Title(id),content,()=>Select(id),null,new Thickness(1),11);
            if(item!=null) {
                choose.ToolTip=item.Title+"\n"+id+"\nПравый клик — "+(item.Miku?"убрать из «Мику»":"добавить в «Мику»");
                MikuMenu(choose,item);
            }
            frame.Children.Add(choose);
            bool queued=Slot.Queue.Contains(id);
            var queue=Symbol(queued?"Убрать из плейлиста":"В плейлист",queued?"\uE8FD":"\uE710",()=>Queue(id),queued);
            queue.Margin=new Thickness(10,10,0,0);queue.VerticalAlignment=VerticalAlignment.Top;queue.HorizontalAlignment=HorizontalAlignment.Left;
            frame.Children.Add(queue);
            if(item!=null && !miku) {
                var remove=Symbol("Убрать из коллекции, оставить файл на диске","\uE711",()=>{
                    art.Remove(id); Change(v=>v.Remove(id));
                });
                remove.Margin=new Thickness(0,10,10,0);remove.VerticalAlignment=VerticalAlignment.Top;remove.HorizontalAlignment=HorizontalAlignment.Right;
                frame.Children.Add(remove);
            }
            if(item==null && id!="Portrait" && SystemParameters.ClientAreaAnimation) {
                var timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(100)};
                var clock=new Stopwatch();
                Action stop=()=>{timer.Stop();clock.Reset();ShowImage(cover,art[id]);};
                timer.Tick+=delegate {
                    if(!frame.IsMouseOver || !frame.IsVisible || clock.Elapsed.TotalSeconds>=6){stop();return;}
                    ShowImage(cover,Desktop.Preview(id,352,198,2+clock.Elapsed.TotalSeconds));
                };
                frame.MouseEnter+=delegate {clock.Restart();timer.Start();};
                frame.MouseLeave+=delegate {stop();};
                frame.Unloaded+=delegate {stop();};
            }
            return frame;
        }
        Border Picture(string id,double width,double height)
        {
            var tile=new Border { Width=width, Height=height, Background=Rail, CornerRadius=new CornerRadius(8) };
            if(id=="Off" || (data.Find(id)==null && Array.IndexOf(Library.Presets,id)<0)) {
                var label=TextLine(id=="Off"?"Фон Windows":"Нет файла",12,Muted,true);
                label.HorizontalAlignment=HorizontalAlignment.Center;
                tile.Child=label;
                return tile;
            }
            ImageSource source;
            var item=data.Find(id);
            if(!art.TryGetValue(id,out source) && item==null) art[id]=source=Desktop.Preview(id,352,198,2);
            if(source!=null) ShowImage(tile,source);
            else if(item!=null) {
                var label=TextLine(Path.GetExtension(id).TrimStart('.').ToUpperInvariant(),12,Accent,true);
                label.HorizontalAlignment=HorizontalAlignment.Center;tile.Child=label;
                tile.Loaded+=delegate{ LoadImage(tile,item); };
            }
            return tile;
        }
        static void ShowImage(Border target,ImageSource image)
        {
            target.Child=null; target.Background=new ImageBrush(image){Stretch=Stretch.UniformToFill};
        }
        async void LoadImage(Border target,Item item)
        {
            await workers.WaitAsync();
            try {
                if(!target.IsLoaded)return;
                ImageSource image;
                if(!art.TryGetValue(item.File,out image)) {
                    image=await Task.Run(()=>MikuThumbnail.Load(item.Preview,352,198)??MikuThumbnail.Load(item.File,352,198));
                    if(data.Find(item.File)!=null)art[item.File]=image;
                }
                if(image!=null && target.IsLoaded)ShowImage(target,image);
            }
            catch(Exception) { /* keep the format label */ }
            finally {workers.Release();}
        }
    }
}
