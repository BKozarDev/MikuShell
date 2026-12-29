using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MikuEngine
{
    internal sealed partial class GalleryPage
    {
        readonly Grid columns=new Grid();
        readonly ScrollViewer inspector=new ScrollViewer { Width=340,HorizontalAlignment=HorizontalAlignment.Right,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled };
        readonly DispatcherTimer frameSave=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(150)};
        bool inspectorOpen=true, compact, arranged;
        Action<Library> pendingFrame;
        Window owner;
        void BuildColumns(StackPanel list)
        {
            columns.ColumnDefinitions.Add(new ColumnDefinition());
            columns.ColumnDefinitions.Add(new ColumnDefinition { Width=GridLength.Auto });
            var scroll=new ScrollViewer { Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled };
            inspector.Background=Card;
            columns.Children.Add(scroll);columns.Children.Add(inspector);
            Children.Add(columns);
            frameSave.Tick+=delegate { FlushFrame(); };
            columns.SizeChanged+=delegate {
                if(columns.ActualWidth<1)return;
                bool small=columns.ActualWidth<840;
                if(arranged && compact==small)return;
                compact=small;arranged=true;inspectorOpen=!small;
                Paint();
            };
            Loaded+=delegate {
                owner=Window.GetWindow(this);
                if(owner!=null) { owner.SizeChanged+=FitHeight; FitHeight(null,null); }
            };
            Unloaded+=delegate { if(owner!=null) owner.SizeChanged-=FitHeight; owner=null; };
        }
        void FitHeight(object sender,SizeChangedEventArgs args)
        {
            if(owner!=null && owner.ActualHeight>0) columns.Height=Math.Max(260,owner.ActualHeight-92);
        }
        void FlushFrame()
        {
            frameSave.Stop();
            if(pendingFrame==null)return;
            var write=pendingFrame; pendingFrame=null;
            try {
                bool reload=stamp!=System.IO.File.GetLastWriteTimeUtc(store.PathName);
                data=store.Change(write);
                stamp=reload?DateTime.MinValue:System.IO.File.GetLastWriteTimeUtc(store.PathName);
            } catch {stamp=DateTime.MinValue;Feedback("Не удалось сохранить положение обоев.");}
        }
        void AdjustWallpaper() { if(tab!=MikuTab)tab=0; inspectorOpen=true; Paint(); }

        void PaintInspector()
        {
            inspector.Content=null;
            inspector.Visibility=Visibility.Collapsed;
            if(!inspectorOpen || tab==2 || !data.Enabled || duringTrial)return;
            Grid.SetColumn(inspector,compact?0:1);
            inspector.Margin=new Thickness(compact?0:14,0,0,0);
            string id=lastId, target=device;
            var item=data.Find(id);
            var active=SelectedDisplay ?? displays.FirstOrDefault(x=>x.Primary) ?? displays.FirstOrDefault();
            if(active==null || id=="Off") return;
            int width=active.Width, height=active.Height;
            if(target=="+") {
                width=displays.Max(x=>x.Left+x.Width)-displays.Min(x=>x.Left);
                height=displays.Max(x=>x.Top+x.Height)-displays.Min(x=>x.Top);
            }
            string name=target=="+"?"Панорама":target=="*"?"Все экраны":"Экран "+Number(active);
            var frame=Slot.FrameFor(id);
            var body=new StackPanel { Margin=new Thickness(14,14,14,16) };
            var heading=new DockPanel();
            End(heading,Symbol("Скрыть настройки обоев","\uE711",()=>{inspectorOpen=false;Paint();}));
            heading.Children.Add(TextLine("Настройки обоев",17,TextInk,true));
            body.Children.Add(heading);
            var title=TextLine(data.Title(id),13,Accent,true);
            title.ToolTip=data.Title(id);title.Margin=new Thickness(0,8,0,2);
            body.Children.Add(title);
            body.Children.Add(TextLine(name+"   ·   "+width+" × "+height,12,Muted));
            double ratio=(double)width/height;
            double w=Math.Min(276,170*ratio), h=w/ratio;
            var stage=new Canvas { Width=w, Height=h, Background=Brushes.Black, ClipToBounds=true, Cursor=Cursors.SizeAll };
            var wrap=new Border { Child=stage, Background=Rail, Padding=new Thickness(6),
                CornerRadius=new CornerRadius(10),Margin=new Thickness(0,10,0,4) };
            body.Children.Add(wrap);
            var info=TextLine("Тяните мышью. Колесо меняет масштаб.",12,Muted,false,true);
            body.Children.Add(info);
            if(item?.Kind=="Video" && item.Audible!=false) {
                var headingSound=TextLine(item.Atmosphere==null?"Громкость":"Громкость   ·   "+item.Atmosphere,13,TextInk,true);
                headingSound.Margin=new Thickness(0,12,0,3);body.Children.Add(headingSound);
                var volume=VolumeControl(true);
                volume.Width=double.NaN; body.Children.Add(volume);
            }
            var image=new Image { Stretch=Stretch.Fill, IsHitTestVisible=false };
            stage.Children.Add(image);
            double sw=w, sh=h;
            bool mirror=false;
            Action draw=()=>{
                var rect=Scene.Destination(w,h,sw,sh,frame.Mode,id=="Portrait"?.68:.5,id=="Portrait"?.35:.5);
                rect.Transform(frame.Matrix(w,h));
                image.Width=rect.Width;image.Height=rect.Height;
                Canvas.SetLeft(image,rect.Left);Canvas.SetTop(image,rect.Top);
                image.RenderTransform=mirror?new ScaleTransform(-1,1,rect.Width*.5,0):Transform.Identity;
            };
            Action<BitmapSource> display=b=>{
                if(b==null)return;
                sw=b.PixelWidth;sh=b.PixelHeight;image.Source=b;draw();
            };
            // A muted, paused frame preserves the true aspect ratio of a video.
            // Never execute a wallpaper's HTML just to provide a preview.
            MediaPlayer player=null;
            bool closed=false;
            var ui=body.Dispatcher;
            int generation=0;
            body.Unloaded+=delegate { closed=true; if(player!=null)player.Close(); };
            body.Loaded+=async delegate {
                closed=false;
                int request=++generation;
                try {
                    if(id=="Portrait") { display(Scene.PortraitImage); return; }
                    if(item==null) { display((BitmapSource)Desktop.Preview(id,(int)Math.Ceiling(w*2),(int)Math.Ceiling(h*2),1)); return; }
                    if(!Catalog.Local(item.File)) { info.Text="Файл обоев недоступен.";return; }
                    if(item.Kind=="Video") {
                        player=new MediaPlayer { IsMuted=true,Volume=0,ScrubbingEnabled=true };
                        player.MediaOpened+=delegate {
                            if(closed || player.NaturalVideoWidth<1 || player.NaturalVideoHeight<1)return;
                            mirror=false;sw=player.NaturalVideoWidth;sh=player.NaturalVideoHeight;
                            var drawing=new VideoDrawing { Player=player, Rect=new Rect(0,0,sw,sh) };
                            image.Source=new DrawingImage(drawing);
                            player.Pause();
                            player.Position=player.NaturalDuration.HasTimeSpan ?
                                TimeSpan.FromSeconds(Math.Min(1.5,player.NaturalDuration.TimeSpan.TotalSeconds*.2)) :
                                TimeSpan.FromMilliseconds(160);
                            draw();
                        };
                        player.MediaFailed+=delegate {
                            if(!closed)info.Text="Показана миниатюра. Перетащите её для смещения кадра.";
                        };
                        player.Open(new Uri(item.File,UriKind.Absolute));
                    }
                    var pic=await Task.Run(()=>{
                        bool flip;
                        var photo=MikuThumbnail.Still(item.File,1100,640,out flip,"Fit");
                        if(photo!=null)return Tuple.Create(photo,flip);
                        var poster=MikuThumbnail.Still(item.Preview,1100,640,out flip,"Fit");
                        if(poster==null) poster=MikuThumbnail.ShellFrame(item.File,720);
                        return Tuple.Create(poster,flip);
                    }).ConfigureAwait(false);
                    // A standalone WPF host can raise Loaded before it installs
                    // a SynchronizationContext. Only touch the controls on their dispatcher.
                    await ui.InvokeAsync(()=>{
                        if(closed || request!=generation || image.Source!=null)return;
                        if(pic.Item1==null) { info.Text="Миниатюра недоступна. Настройте размер ползунками."; return; }
                        mirror=pic.Item2;display(pic.Item1);
                    }).Task.ConfigureAwait(false);
                } catch {
                    if(!ui.HasShutdownStarted) _=ui.InvokeAsync(()=>{
                        if(!closed && request==generation && image.Source==null)
                            info.Text="Предпросмотр недоступен. Настройте размер ползунками.";
                    });
                }
            };

            var modeRow=new DockPanel { Margin=new Thickness(0,9,0,6) };
            body.Children.Add(modeRow);
            var sliders=new VolumeSlider[4];
            var labels=new TextBlock[4];
            bool changing=false, live=false;
            Action refresh=()=>{
                changing=true;
                int[] values={frame.Width,frame.Height,frame.X,frame.Y};
                for(int i=0;i<4;i++) {
                    sliders[i].Value=values[i];
                    labels[i].Text=(i>=2 && values[i]>0?"+":"")+values[i]+" %";
                }
                changing=false;
                draw();
                if(!live)return;
                var saved=frame.Copy();
                pendingFrame=v=>{
                    if((target=="*" && v.Mode=="Mirror") || (target=="+" && v.Mode=="Span") ||
                        (target!="+" && target!="*" && v.Mode=="Separate")) {
                        if(v.Find(id)!=null || Library.Presets.Contains(id)) v.Edit(target).Frames[id]=saved;
                    }
                };
                if(!frameSave.IsEnabled)frameSave.Start();
            };
            Action paintModes=null;
            paintModes=()=>{
                modeRow.Children.Clear();
                var modes=Options(new[]{"Заполнить","Вписать","Растянуть"},frame.Mode=="Fill"?0:frame.Mode=="Fit"?1:2,
                    i=>{frame.Mode=new[]{"Fill","Fit","Stretch"}[i];refresh();paintModes();});
                modes.HorizontalAlignment=HorizontalAlignment.Left;modeRow.Children.Add(modes);
            };
            string[] names={"Ширина","Высота","Сдвиг X","Сдвиг Y"};
            for(int i=0;i<4;i++) {
                int n=i;
                var line=new DockPanel { Margin=new Thickness(0,2,0,2) };
                var label=TextLine(names[i],12.5,TextInk,true);label.Width=63;line.Children.Add(label);
                labels[i]=TextLine("",12.5,Accent,true);
                labels[i].Width=52;labels[i].TextAlignment=TextAlignment.Right;End(line,labels[i]);
                sliders[i]=new VolumeSlider { Maximum=i<2?300:100, Minimum=i<2?10:-100, Background=Soft,Foreground=Accent,
                    ToolTip=i==2?"Влево и вправо":i==3?"Вверх и вниз":names[i] };
                sliders[i].LostMouseCapture+=delegate {FlushFrame();};
                AutomationProperties.SetName(sliders[i],names[i]);
                sliders[i].ValueChanged+=(s,e)=>{
                    if(changing)return;
                    int v=(int)Math.Round(e.NewValue);
                    if(n==0)frame.Width=v;else if(n==1)frame.Height=v;else if(n==2)frame.X=v;else frame.Y=v;
                    refresh();
                };
                line.Children.Add(sliders[i]);body.Children.Add(line);
            }
            Point start=new Point();int x0=0,y0=0;
            stage.MouseLeftButtonDown+=(s,e)=>{
                start=e.GetPosition(stage);x0=frame.X;y0=frame.Y;stage.CaptureMouse();e.Handled=true;
            };
            stage.MouseMove+=(s,e)=>{
                if(!stage.IsMouseCaptured)return;
                var delta=e.GetPosition(stage)-start;
                frame.X=x0+(int)Math.Round(delta.X*100/w); frame.Y=y0+(int)Math.Round(delta.Y*100/h);
                frame.Normalize();refresh();
            };
            stage.MouseLeftButtonUp+=(s,e)=>{stage.ReleaseMouseCapture();FlushFrame();e.Handled=true;};
            stage.PreviewMouseWheel+=(s,e)=>{
                e.Handled=true;
                double factor=Math.Pow(1.05,e.Delta/120.0);
                frame.Width=(int)Math.Round(frame.Width*factor);frame.Height=(int)Math.Round(frame.Height*factor);
                frame.Normalize();refresh();
            };
            var helpers=Row();helpers.Margin=new Thickness(0,7,0,5);
            Action<int> half=x=>{frame=new Framing { Mode="Stretch",Width=200,X=x };refresh();paintModes();};
            helpers.Children.Add(ButtonFor("Левая половина",()=>half(50)));
            var right=ButtonFor("Правая половина",()=>half(-50));right.Margin=new Thickness(7,0,7,0);helpers.Children.Add(right);
            if(item?.Kind=="Video" || item?.Kind=="Image")body.Children.Add(helpers);
            var footer=new DockPanel { Margin=new Thickness(0,8,0,0) };
            End(footer,ButtonFor("Сбросить",()=>{frame=new Framing();refresh();paintModes();},false,null,true));
            var center=ButtonFor("По центру",()=>{frame.X=frame.Y=0;refresh();});
            center.HorizontalAlignment=HorizontalAlignment.Left;footer.Children.Add(center);
            body.Children.Add(footer);
            var notice=TextLine("Изменения сохраняются автоматически.",12,Muted,false,true);
            notice.Margin=new Thickness(0,12,0,0);body.Children.Add(notice);
            refresh();paintModes();live=true;
            inspector.Content=body;inspector.Visibility=Visibility.Visible;inspector.ScrollToTop();
        }
    }
}
