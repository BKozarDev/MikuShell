using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace MikuEngine
{
    // Own the UI here so no private SettingsWindow templates cross the boundary.
    internal sealed partial class GalleryPage : StackPanel
    {
        readonly bool light;
        readonly FontFamily font = new FontFamily("Segoe UI Variable Text, Segoe UI");
        readonly FontFamily icons = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        static SolidColorBrush ColorOf(uint value)
        {
            var brush = new SolidColorBrush(Color.FromRgb((byte)(value>>16),(byte)(value>>8),(byte)value));
            brush.Freeze(); return brush;
        }
        Brush TextInk { get { return ColorOf(light ? 0x123238u : 0xF0FCFAu); } }
        Brush Muted { get { return ColorOf(light ? 0x426168u : 0xA6BFC4u); } }
        Brush Card { get { return ColorOf(light ? 0xFFFFFFu : 0x112932u); } }
        Brush Rail { get { return ColorOf(light ? 0xE0F1F0u : 0x16333Du); } }
        Brush Soft { get { return ColorOf(light ? 0xD4EAE7u : 0x24434Bu); } }
        Brush Accent { get { return ColorOf(light ? 0x006C68u : 0x69E9D9u); } }
        static readonly Brush Mint = ColorOf(0x77EDDB), Green = ColorOf(0x076E69), Pink = ColorOf(0xFF78A5);
        TextBlock TextLine(string value, double size = 13, Brush color = null, bool bold = false, bool wrap = false)
        {
            return new TextBlock { Text = value, FontFamily = font, FontSize = size, Foreground = color ?? TextInk,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center };
        }
        static StackPanel Row() { return new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment=VerticalAlignment.Center }; }
        static void End(DockPanel line, FrameworkElement item, double left=7)
        {
            item.Margin = new Thickness(left,0,0,0); DockPanel.SetDock(item,Dock.Right); line.Children.Add(item);
        }
        Border Block(UIElement content,double top=8) {
            return new Border { Child=content, Background=Card, Padding=new Thickness(14,11,14,11),
                CornerRadius=new CornerRadius(11), Margin=new Thickness(0,top,0,0) };
        }
        Button Clickable(string title, UIElement content, Action run, Brush background, Thickness padding, double radius = 8)
        {
            var shell = new FrameworkElementFactory(typeof(Border),"face");
            shell.SetValue(Border.BackgroundProperty,background ?? Brushes.Transparent);
            shell.SetValue(Border.PaddingProperty,padding);
            shell.SetValue(Border.CornerRadiusProperty,new CornerRadius(radius));
            shell.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            var template = new ControlTemplate(typeof(Button)) { VisualTree = shell };
            template.Triggers.Add(new Trigger { Property=IsMouseOverProperty, Value=true,
                Setters={ new Setter(OpacityProperty, .84,"face") } });
            template.Triggers.Add(new Trigger { Property=ButtonBase.IsPressedProperty, Value=true,
                Setters={ new Setter(OpacityProperty, .65,"face") } });
            template.Triggers.Add(new Trigger { Property=IsKeyboardFocusedProperty, Value=true,
                Setters={ new Setter(Border.BorderBrushProperty,Accent,"face"), new Setter(Border.BorderThicknessProperty,new Thickness(1),"face") } });
            var b = new Button { Content=content, Template=template, Cursor=Cursors.Hand, VerticalAlignment=VerticalAlignment.Center,
                HorizontalContentAlignment=HorizontalAlignment.Stretch, ToolTip=title };
            AutomationProperties.SetName(b,title);
            b.Click += delegate { try { run(); } catch (Exception e) { Feedback("Не удалось выполнить действие. " + e.GetBaseException().Message); } };
            return b;
        }
        Button ButtonFor(string name,Action run,bool active=false,string glyph=null,bool plain=false)
        {
            Brush ink = active ? Brushes.White : plain ? Accent : TextInk;
            var row = Row(); row.HorizontalAlignment=HorizontalAlignment.Center;
            if (glyph != null) {
                var symbol = TextLine(glyph,13,ink);
                symbol.FontFamily = icons; symbol.Margin=new Thickness(0,0,7,0); row.Children.Add(symbol);
            }
            row.Children.Add(TextLine(name,12.5,ink,true));
            return Clickable(name,row,run,active ? Green : plain ? Brushes.Transparent : Soft,new Thickness(11,7,11,7));
        }
        Button Symbol(string title,string glyph,Action run,bool on=false)
        {
            var symbol=TextLine(glyph,13,Brushes.White); symbol.FontFamily=icons;
            symbol.HorizontalAlignment=HorizontalAlignment.Center;
            return Clickable(title,symbol,run,on ? Green : ColorOf(0x16303A),new Thickness(6),13);
        }
        // Keep Slider's keyboard commands and range automation. Only the
        // horizontal track and pointer hit area are drawn by the gallery.
        sealed class VolumeSlider : Slider
        {
            public VolumeSlider()
            {
                Template=null; Focusable=true; Cursor=Cursors.Hand;
                Height=26;MinWidth=80;Maximum=100;SmallChange=1;LargeChange=10;
                TickFrequency=1;IsSnapToTickEnabled=true;
                IsKeyboardFocusedChanged+=delegate{InvalidateVisual();};
                IsMouseCaptureWithinChanged+=delegate{InvalidateVisual();};
            }
            protected override void OnValueChanged(double oldValue,double newValue)
            {
                base.OnValueChanged(oldValue,newValue);
                InvalidateVisual();
            }
            protected override void OnRender(DrawingContext dc)
            {
                double w=Math.Max(0,ActualWidth-18),y=ActualHeight/2,x=9+w*(Value-Minimum)/Math.Max(1,Maximum-Minimum);
                dc.DrawRectangle(Brushes.Transparent,null,new Rect(RenderSize));
                dc.DrawRoundedRectangle(Background,null,new Rect(9,y-2.5,w,5),2.5,2.5);
                dc.DrawRoundedRectangle(Foreground,null,new Rect(9,y-2.5,x-9,5),2.5,2.5);
                dc.DrawEllipse(Foreground,null,new Point(x,y),6,6);
                if(IsMouseCaptured || IsKeyboardFocused)
                    dc.DrawEllipse(null,new Pen(Foreground,1),new Point(x,y),8,8);
            }
            void Adjust(MouseEventArgs e)
            {
                double amount=Minimum+(Maximum-Minimum)*(e.GetPosition(this).X-9)/Math.Max(1,ActualWidth-18);
                Value=Math.Max(Minimum,Math.Min(Maximum,Math.Round(amount)));
            }
            protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
            {
                e.Handled=true;Focus();CaptureMouse();Adjust(e);
            }
            protected override void OnMouseMove(MouseEventArgs e)
            {
                if(IsMouseCaptured)Adjust(e);
            }
            protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
            {
                if(!IsMouseCaptured)return;
                e.Handled=true;Adjust(e);ReleaseMouseCapture();
            }
        }
        FrameworkElement VolumeControl(bool settings)
        {
            string target=device, key=target=="+"?"*":target;
            if(Slot.Volume>0)audible[key]=Slot.Volume;
            var line=new DockPanel { Width=settings?245:double.NaN };
            if(!settings) {
                var heading=TextLine("Громкость обоев",12,TextInk,true);
                heading.Margin=new Thickness(0,0,10,0);
                line.Children.Add(heading);
            }
            var slider=new VolumeSlider { Value=Slot.Volume,Background=Soft,Foreground=Accent,
                VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6,0,0,0),
                ToolTip="Стрелки меняют громкость на 1 %, Page Up и Page Down — на 10 %" };
            soundLevel=slider;
            AutomationProperties.SetName(slider,"Громкость обоев");
            var glyph=TextLine("",15,Accent);
            glyph.FontFamily=icons;glyph.Width=18;glyph.TextAlignment=TextAlignment.Center;
            var mute=Clickable("",glyph,()=>{
                int previous;
                if(slider.Value>0) {
                    audible[key]=(int)slider.Value;
                    slider.Value=0;
                } else slider.Value=audible.TryGetValue(key,out previous)?previous:25;
                FlushVolume();
            },Rail,new Thickness(5,4,5,4),7);
            line.Children.Add(mute);
            var percent=TextLine("",12,Accent,true);
            percent.Width=44;percent.TextAlignment=TextAlignment.Right;
            End(line,percent,2);
            line.Children.Add(slider);
            Action show=()=>{
                int level=(int)Math.Round(slider.Value);
                percent.Text=level+" %";
                glyph.Text=level==0?"\uE74F":level<34?"\uE993":level<67?"\uE994":"\uE995";
                glyph.Foreground=level==0?Muted:Accent;
                string action=level==0?"Включить звук обоев":"Выключить звук обоев";
                AutomationProperties.SetName(mute,action);mute.ToolTip=action;
            };
            show();
            slider.ValueChanged+=delegate {
                if(soundLevel!=slider)return;
                show();
                int level=(int)Math.Round(slider.Value);
                if(level>0 && !slider.IsMouseCaptured)audible[key]=level;
                SetVolume(target,level);
            };
            slider.LostMouseCapture+=delegate {
                if(slider.Value>0)audible[key]=(int)slider.Value;
                FlushVolume();
            };
            slider.LostKeyboardFocus+=delegate { FlushVolume(); };
            if(settings)return line;
            return new Border { Background=Card,CornerRadius=new CornerRadius(10),Child=line,
                Padding=new Thickness(12,5,12,5),Margin=new Thickness(0,0,0,8) };
        }
        FrameworkElement Options(string[] labels,int selected,Action<int> apply)
        {
            var row=Row();
            for(int i=0;i<labels.Length;i++) {
                int choice=i;
                var label=TextLine(labels[i],12.5,i==selected ? Brushes.White : Muted,true);
                row.Children.Add(Clickable(labels[i],label,() => apply(choice),i==selected ? Green : Brushes.Transparent,new Thickness(10,6,10,6),7));
            }
            return new Border { Background=Rail, CornerRadius=new CornerRadius(9), Padding=new Thickness(3), Child=row, VerticalAlignment=VerticalAlignment.Center };
        }
        void MonitorStrip()
        {
            if(displays.Length==0)return;
            var panel=new StackPanel();
            var header=new DockPanel { Margin=new Thickness(1,0,1,6) };
            if(pendingMode!=null) {
                var mode=pendingMode;
                End(header,ButtonFor("Отмена",()=>{pendingMode=null;Paint();}));
                End(header,ButtonFor("Применить",()=>Share(mode,true),true));
                string question=mode=="Span"?"Растянуть обои экрана ":"Повторить обои экрана ";
                header.Children.Add(TextLine(question+Number(SelectedDisplay)+" на всех мониторах? Разные обои и плейлисты будут заменены.",12,TextInk,true,true));
            } else {
                var modes=Options(new[]{"Все экраны","Панорама"},data.Mode=="Mirror"?0:data.Mode=="Span"?1:-1,
                    i=>Share(i==0?"Mirror":"Span",false));
                End(header,modes);
                string title=data.Mode=="Separate"?"Только экран "+Number(SelectedDisplay):"Выберите экран";
                header.Children.Add(TextLine(title,14,TextInk,true));
            }
            panel.Children.Add(header);
            var grid=new UniformGrid { Columns=Math.Min(4,displays.Length),MaxWidth=displays.Length*176 };
            long now=Now;
            foreach(var d in displays.OrderBy(x=>x.Left).ThenBy(x=>x.Top))
                grid.Children.Add(MonitorCard(d,ShownOn(d,now)));
            panel.Children.Add(grid);
            body.Children.Add(new Border { Background=Card, CornerRadius=new CornerRadius(13),
                Padding=new Thickness(12,7,12,8),Child=panel,Margin=new Thickness(0,3,0,3) });
        }
        void Setting(string name,string hint,FrameworkElement widget)
        {
            var line = new DockPanel();
            End(line,widget,12);
            var copy = new StackPanel { VerticalAlignment=VerticalAlignment.Center };
            copy.Children.Add(TextLine(name,13,TextInk,true));
            if (!string.IsNullOrEmpty(hint)) {
                var note=TextLine(hint,12,Muted,false,true);
                note.Margin=new Thickness(0,3,0,0); copy.Children.Add(note);
            }
            line.Children.Add(copy);
            body.Children.Add(Block(line));
        }
    }
}
