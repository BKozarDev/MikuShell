using System;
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
