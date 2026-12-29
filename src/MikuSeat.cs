using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace MacShell
{
    static partial class MikuCompanion
    {
        static bool seated, walking;
        static void ApplyPlay()
        {
            bool walk = Enabled("walk") && !Enabled("chair") && !Enabled("hidden");
            if(walk) ConfigureSprite();
            MikuPlay.Apply(walk,walk && Enabled("prank"),message=>{
                if (running) Show("prank","♪",message,false);
            });
        }
        static void Seat()
        {
            // Disable movement first. Even a failed preference write should
            // never leave a window minimized until the next session.
            if(running) MikuPlay.Stop();
            Set("chair",true); Set("prank",false); Set("walk",false);
        }

        static FrameworkElement PetView()
        {
            seated=Enabled("chair");walking=Enabled("walk");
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
            var art=new Image { Source=Picture(),Width=size,Height=size,Stretch=Stretch.Uniform,VerticalAlignment=VerticalAlignment.Top };
            RenderOptions.SetBitmapScalingMode(art,BitmapScalingMode.HighQuality);panel.Children.Add(art);
            if(walking && !seated) {
                // A single click is enough even if the Settings process is closed.
                var chair=new Border { Width=25, Height=25, Background=Theme.Frozen(253,13,54,64),
                    BorderBrush=Theme.Frozen(255,102,225,205),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12),
                    HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,
                    ToolTip="Посадить на стул и прекратить шалости",
                    Child=new System.Windows.Shapes.Path { Data=Geometry.Parse("M 2 1 L 2 9 L 13 9 L 13 15 M 3 9 L 3 15 M 6 6 L 13 6"),
                        Stroke=Brushes.White, StrokeThickness=1.7, HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center } };
                chair.MouseLeftButtonDown+=(o,e)=>{
                    e.Handled=true;
                    try { Seat(); Position(); } catch(Exception ex){Log.Error("chair",ex);}
                };
                panel.Children.Add(chair);
            }
            return panel;
        }

        static FrameworkElement PlayControls(TextBlock status)
        {
            var holder=new StackPanel();
            string snapshot="";
            Func<string> current=()=>Enabled("walk")+"|"+Enabled("prank")+"|"+Enabled("chair")+"|"+System.IO.File.Exists(SpritePath);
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
                bool custom=System.IO.File.Exists(SpritePath);
                string caption=custom ? (Enabled("walk")?"Остановить прогулку":"Гулять") :
                    (Enabled("walk")?"Остановить нотку":"Выпустить нотку");
                var start=SettingsWindow.CompanionButton(caption,delegate {
                    try {
                        bool startWalk=!Enabled("walk");
                        Set("walk",startWalk);Set("prank",false);
                        if(startWalk) { Set("hidden",false);Set("chair",false); }
                        paint(); Reload(status);
                    } catch(Exception ex){status.Text="Не удалось переключить прогулку.";Log.Error("walk",ex);}
                });
                start.Margin=new Thickness(0,0,7,3); actions.Children.Add(start);
                var upload=SettingsWindow.CompanionButton("Своя ходьба · PNG",delegate {
                    try {
                        if(!ImportSprite())return;
                        Set("prank",false);Set("hidden",false);Set("chair",false); Set("walk",true);
                        paint(); Reload(status);
                    } catch(Exception ex){
                        status.Text="Нужен PNG до 12 МБ. От 2 до 24 квадратных кадров в ряд, сторона 16–512 пикселей.";
                        Log.Error("import sprite",ex);
                    }
                });
                upload.Margin=new Thickness(0,0,7,3);
                upload.ToolTip="От 2 до 24 квадратных кадров в ряд, шаг вправо. Например, 8 кадров по 128 × 128.";
                actions.Children.Add(upload);
                if(custom) actions.Children.Add(SettingsWindow.CompanionButton("Вернуть нотку",delegate {
                    try { System.IO.File.Delete(SpritePath); Set("prank",false);paint();Reload(status); }
                    catch(Exception error){status.Text="Не удалось убрать копию спрайта.";Log.Error("remove sprite",error);}
                }));
                holder.Children.Add(actions);
                if(Enabled("walk")) {
                    holder.Children.Add(Toggle(custom?"Шалости":"Шалости нотки","Изредка сворачивать на 3 секунды одно фоновое окно редактора, пока вы не печатаете. Нажатие на реплику вернёт окно сразу.",
                        ()=>Enabled("prank"),on=>{Set("prank",on);Reload(status);},status,"Не удалось изменить режим шалостей."));
                } else {
                    holder.Children.Add(Text(Enabled("chair")?"Мику на стуле. Прогулка и шалости выключены.":custom?"Для прогулки выбран ваш PNG. Нажмите «Гулять».":"Нотка может погулять по экрану. Мику останется на месте.",12,Theme.SubText));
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
