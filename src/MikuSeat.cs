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
            if(walk) ConfigureSprite();
            MikuPlay.Apply(walk,walk && Enabled("prank"),message=>{
                if (running) Show("prank","Мини-Мику",message,false);
            });
        }
        static void Seat()
        {
            // Disable movement first. Even a failed preference write should
            // never leave a window minimized until the next session.
            if(running) {
                if(MikuPlay.Custom && MikuPlay.Bounds.Width>0) {
                    try { Exchange.Write(PlaceFile,MikuPlay.Bounds.Left+","+MikuPlay.Bounds.Top,false); } catch(IOException) {}
                }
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

        static FrameworkElement PlayControls(TextBlock status)
        {
            var holder=new StackPanel();
            LoadSprite();
            string snapshot="";
            Func<string> current=()=>Enabled("walk")+"|"+Enabled("prank")+"|"+Enabled("chair")+"|"+File.GetLastWriteTimeUtc(CurrentSprite).Ticks;
            Action paint=null;
            paint=delegate {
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
                string hint=!loaded?"Загрузите ZIP Shimeji, GIF или лист PNG. Сейчас Мику сидит и показывает ответы." :
                    !walking?"Мику на стуле. Прогулка и шалости выключены." : frames.Poses.Count>0?
                    "Поз в наборе · "+frames.Poses.Count+". Потяните мышью, чтобы поднять. Щёлкните, чтобы посадить.":
                    "Перетащите персонажа или щёлкните, чтобы посадить. Для лазания нужен набор Shimeji.";
                holder.Children.Add(Text(hint,12,Theme.SubText));
                if(walking) {
                    holder.Children.Add(Toggle("Шалости","Изредка сворачивать на 3 секунды одно фоновое окно редактора, пока вы не печатаете. Нажатие на реплику вернёт окно сразу.",
                        ()=>Enabled("prank"),on=>{Set("prank",on);Reload(status);},status,"Не удалось изменить режим шалостей."));
                }
            };
            paint();
            var watch=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(1)};
            watch.Tick+=delegate{if(holder.IsVisible && current()!=snapshot)paint();};
            holder.IsVisibleChanged+=delegate{if(holder.IsVisible)watch.Start();else watch.Stop();};
            holder.Unloaded+=delegate{watch.Stop();};
            return holder;
        }
    }
}
