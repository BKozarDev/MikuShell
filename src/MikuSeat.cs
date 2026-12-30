using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace MacShell
{
    static partial class MikuCompanion
    {
        static bool seated;
        static MikuFrames rendered;
        static void ApplyPlay()
        {
            LoadSprite();
            bool walk = frames!=null && Enabled("walk") && !Enabled("chair") && !Enabled("hidden");
            if(walk) {
                ConfigureSprite();
                bool roam=Enabled("roam");
                if(MikuPlay.Roam && !roam && MikuPlay.CurrentScreen!=null)
                    RememberDisplay(MikuPlay.CurrentScreen,MikuPlay.Bounds);
                MikuPlay.PreferredDevice=HomeDisplay();
                MikuPlay.Dropped=RememberDisplay;
                MikuPlay.Roam=roam;
                MikuPlay.WatchYouTube=Enabled("youtube") && frames.Sitting!=null;
            } else if(MikuPlay.Custom && Enabled("chair")) {
                RememberDisplay(MikuPlay.CurrentScreen,MikuPlay.Bounds);
            }
            MikuPlay.Apply(walk,walk && Enabled("prank"),message=>{
                if (running) Show("prank","Мини-Мику",message,false);
            });
        }
        static void Seat()
        {
            // Disable movement first. Even a failed preference write should
            // never leave a window minimized until the next session.
            if(running) {
                if(MikuPlay.Custom)RememberDisplay(MikuPlay.CurrentScreen,MikuPlay.Bounds);
                MikuPlay.Stop();
            }
            Set("chair",true); Set("prank",false); Set("walk",false);
        }

        static FrameworkElement PetView()
        {
            seated=Enabled("chair");rendered=frames;
            var panel=new Grid { Width=Side,Height=Side };
            if(seated) {
                var stool=new DrawingGroup();
                using(var d=stool.Open()) {
                    var leg=new Pen(Theme.Frozen(255,56,116,124),5) { StartLineCap=PenLineCap.Round, EndLineCap=PenLineCap.Round };
                    d.DrawLine(leg,new Point(24,80),new Point(20,98));
                    d.DrawLine(leg,new Point(78,80),new Point(82,98));
                    d.DrawRoundedRectangle(Theme.Frozen(255,17,52,67),new Pen(Theme.Frozen(255,76,198,191),2),new Rect(17,28,68,47),13,13);
                    d.DrawRoundedRectangle(Theme.Frozen(255,20,59,70),new Pen(Theme.Frozen(255,116,247,219),2),new Rect(8,73,86,12),6,6);
                    d.DrawLine(new Pen(Theme.Frozen(255,251,112,157),2),new Point(72,79),new Point(85,79));
                }
                stool.Freeze();
                panel.Children.Add(new Image { Source=new DrawingImage(stool),Width=90,Height=74,VerticalAlignment=VerticalAlignment.Bottom,Stretch=Stretch.Fill });
            }
            int size=seated ? 80 : Side;
            var art=new Image { Source=frames?.Sitting ?? Picture(),Width=size,Height=size,Stretch=Stretch.Uniform,VerticalAlignment=VerticalAlignment.Top };
            RenderOptions.SetBitmapScalingMode(art,BitmapScalingMode.HighQuality);panel.Children.Add(art);
            return panel;
        }

        static FrameworkElement PlayControls(TextBlock status, Image portrait)
        {
            var holder=new StackPanel();
            LoadSprite();
            var preview=new DispatcherTimer(DispatcherPriority.Background);
            var clips=new System.Collections.Generic.List<MikuMotion.ActionClip>(MikuMotion.Moves);
            clips.AddRange(MikuMotion.Breaks);
            clips.Add(MikuMotion.VideoPreview);
            int currentClip=0, step=0;
            TextBlock caption=null;
            Button begin=null, videoDemo=null, end=null;
            Action finish=delegate {
                preview.Stop();
                if(caption!=null)caption.Visibility=Visibility.Collapsed;
                if(begin!=null)begin.Visibility=Visibility.Visible;
                if(videoDemo!=null)videoDemo.Visibility=Visibility.Visible;
                if(end!=null)end.Visibility=Visibility.Collapsed;
                portrait.Source=frames==null ? Picture() :
                    (Enabled("chair") && frames.Sitting!=null ? frames.Sitting : frames.Frames[0]);
            };
            Action advance=delegate {
                if(currentClip>=clips.Count || frames==null || frames.Poses.Count!=55) {
                    finish();return;
                }
                var clip=clips[currentClip];
                if(step==0)caption.Text=clip.Name+"   ·   "+(currentClip+1)+" / "+clips.Count;
                portrait.Source=frames.Poses[clip.Frames[step]];
                preview.Interval=TimeSpan.FromMilliseconds(clip.Milliseconds);
                if(++step==clip.Frames.Length) { step=0;currentClip++; }
            };
            preview.Tick+=delegate {advance();};
            string snapshot="";
            Func<string> current=()=>Enabled("walk")+"|"+Enabled("prank")+"|"+Enabled("chair")+"|"+Enabled("youtube")+"|"+File.GetLastWriteTimeUtc(CurrentSprite).Ticks;
            Action paint=null;
            paint=delegate {
                finish();
                snapshot=current();
                holder.Children.Clear();
                var actions=new WrapPanel { Margin=new Thickness(0,4,0,2) };
                var sit=SettingsWindow.CompanionButton("Посадить на стул",delegate {
                    try {Seat(); Set("hidden",false); paint(); Reload(status);}
                    catch(Exception ex){status.Text="Не удалось сохранить режим.";Log.Error("chair",ex);}
                });
                sit.Margin=new Thickness(0,0,7,3);actions.Children.Add(sit);
                bool loaded=frames!=null;
                bool walking=loaded && Enabled("walk") && !Enabled("chair");
                if(loaded && !walking) {
                    var start=SettingsWindow.CompanionButton("Гулять",delegate {
                        try {
                            Set("walk",true); Set("prank",false); Set("hidden",false); Set("chair",false);
                            paint(); Reload(status);
                        } catch(Exception ex){status.Text="Не удалось переключить прогулку.";Log.Error("walk",ex);}
                    });
                    start.Margin=new Thickness(0,0,7,3); actions.Children.Add(start);
                }
                var upload=SettingsWindow.CompanionButton(loaded?"Сменить анимацию":"Загрузить анимацию",delegate {
                    try {
                        if(!ImportSprite())return;
                        Set("prank",false);Set("hidden",false);Set("chair",false); Set("walk",true);
                        paint(); Reload(status);
                    } catch(Exception ex) {
                        status.Text="Проверьте архив Shimeji, анимированный GIF или PNG с 2–24 кадрами. Лимит 32 МБ.";
                        Log.Error("import sprite",ex);
                    }
                });
                upload.Margin=new Thickness(0,0,7,3);
                upload.ToolTip="ZIP с shime1.png, shime2.png, shime3.png и другими позами, GIF или PNG с кадрами в один ряд.";
                actions.Children.Add(upload);
                if(File.Exists(CurrentSprite)) actions.Children.Add(SettingsWindow.CompanionButton("Убрать анимацию",delegate {
                    try { Seat(); File.Delete(SpritePath); File.Delete(LegacySprite); frames=null;paint();Reload(status); }
                    catch(Exception error){status.Text="Не удалось убрать копию анимации.";Log.Error("remove sprite",error);}
                }));
                holder.Children.Add(actions);
                if(loaded && frames.Poses.Count==55) {
                    var show=new StackPanel { Orientation=Orientation.Horizontal, Margin=new Thickness(0,0,0,3) };
                    Action<int> playFrom=index=>{
                        currentClip=index;step=0;
                        begin.Visibility=videoDemo.Visibility=Visibility.Collapsed;
                        end.Visibility=caption.Visibility=Visibility.Visible;
                        advance(); preview.Start();
                    };
                    begin=SettingsWindow.CompanionButton("Все анимации",()=>playFrom(0));
                    begin.ToolTip="Показать все 55 поз на портрете, не меняя режим Мику.";
                    videoDemo=SettingsWindow.CompanionButton("Реакция на видео",()=>playFrom(clips.Count-1));
                    videoDemo.Margin=new Thickness(7,0,0,0);
                    videoDemo.ToolTip="Показать реакцию на портрете без подключения к браузеру.";
                    end=SettingsWindow.CompanionButton("Остановить показ",finish);
                    caption=Text("",12,Theme.AccentText,true);
                    caption.VerticalAlignment=VerticalAlignment.Center;
                    caption.Margin=new Thickness(10,0,0,0);
                    end.Visibility=caption.Visibility=Visibility.Collapsed;
                    show.Children.Add(begin);show.Children.Add(videoDemo);show.Children.Add(end);show.Children.Add(caption);
                    holder.Children.Add(show);
                }
                string hint=!loaded?"Загрузите ZIP Shimeji, GIF или лист PNG. Сейчас Мику сидит и показывает ответы." :
                    !walking?"Мику на стуле. Прогулка и шалости выключены." : frames.Poses.Count>0?
                    "Поз в наборе · "+frames.Poses.Count+". Потяните мышью, чтобы поднять. Щёлкните, чтобы посадить.":
                    "Перетащите персонажа или щёлкните, чтобы посадить. Для лазания нужен набор Shimeji.";
                holder.Children.Add(Text(hint,12,Theme.SubText));
                if(walking) {
                    holder.Children.Add(Toggle("Гулять между мониторами","Мику сама переходит на соседний экран слева или справа. Если выключить, она остаётся на экране, куда вы её перетащили.",
                        ()=>Enabled("roam"),on=>{
                            Set("roam",on);Reload(status);
                        },status,"Не удалось изменить режим перехода."));
                    if(frames.Sitting!=null) holder.Children.Add(Toggle("Смотреть YouTube","Мику присядет у окна с роликом. Наведите мышь для приветствия, нажмите колёсико для прогулки. Заголовок окна и статус воспроизведения проверяются локально. Для Яндекс Браузера учитывается и активность звукового потока.",
                        ()=>Enabled("youtube"),on=>{Set("youtube",on);Reload(status);},status,"Не удалось изменить реакцию на видео."));
                    holder.Children.Add(Toggle("Шалости","Изредка сворачивать на 3 секунды одно фоновое окно редактора, пока вы не печатаете. Нажатие на реплику вернёт окно сразу.",
                        ()=>Enabled("prank"),on=>{Set("prank",on);Reload(status);},status,"Не удалось изменить режим шалостей."));
                }
            };
            paint();
            var watch=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(1)};
            watch.Tick+=delegate{if(holder.IsVisible && current()!=snapshot)paint();};
            holder.IsVisibleChanged+=delegate{if(holder.IsVisible)watch.Start();else {watch.Stop();finish();}};
            holder.Unloaded+=delegate{watch.Stop();preview.Stop();};
            return holder;
        }
    }
}
