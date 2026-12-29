// Minimal optional host: no Dock, shortcuts, notification hooks or autostart.
using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Forms = System.Windows.Forms;
[assembly: AssemblyTitle("Miku Wallpapers")]
[assembly: AssemblyProduct("Miku Wallpapers")]
[assembly: AssemblyVersion("1.0.0.0")]
static class Standalone
{
    [STAThread]
    static int Main(string[] args)
    {
        var host = typeof(Standalone).Assembly;
        Type module;
        using (var stream = host.GetManifestResourceStream("MikuEngine.dll"))
        using (var output = new MemoryStream())
        {
            stream.CopyTo(output);
            module = Assembly.Load(output.ToArray()).GetType("MikuEngine.Wallpapers", true);
        }
        if (args.Length == 1 && args[0] == "--check") return module.GetMethod("Gallery") == null ? 1 : 0;
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MikuShell","app");
        string data = Path.Combine(folder,"wallpapers");
        try {
            module.GetMethod("Initialize").Invoke(null,new object[]{data,Path.Combine(folder,"settings.json")});
            using (var rendering = (IDisposable)module.GetMethod("Start").Invoke(null,new object[]{data}))
            using (var icon = System.Drawing.Icon.ExtractAssociatedIcon(host.Location))
            using (var tray = new Forms.NotifyIcon { Icon=icon, Text="Miku Wallpapers", Visible=true })
            using (var menu = new Forms.ContextMenuStrip())
            {
                var gallery = (FrameworkElement)module.GetMethod("Gallery").Invoke(null,new object[]{data,false});
                gallery.Margin = new Thickness(23,18,23,25);
                var scroll = new ScrollViewer { Content=gallery, VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
                var window = new Window { Title="Miku Wallpapers", Width=Math.Min(1060,SystemParameters.WorkArea.Width-32), Height=Math.Min(834,SystemParameters.WorkArea.Height-32), MinWidth=570, MinHeight=420,
                    WindowStartupLocation=WindowStartupLocation.CenterScreen, Background=new SolidColorBrush(Color.FromRgb(9,27,35)),
                    Foreground=Brushes.White, Content=scroll, UseLayoutRounding=true };
                Action show = delegate { window.Show(); window.WindowState = WindowState.Normal; window.Activate(); };
                tray.DoubleClick += delegate { show(); };
                menu.Items.Add("Обои", null, delegate { show(); });
                menu.Items.Add("Выйти", null, delegate { window.Close(); });
                tray.ContextMenuStrip = menu;
                window.StateChanged += delegate { if (window.WindowState == WindowState.Minimized) window.Hide(); };
                return app.Run(window);
            }
        }
        catch (Exception e)
        {
            MessageBox.Show("Не удалось открыть галерею. " + e.GetBaseException().Message, "Miku Wallpapers");
            return 1;
        }
    }
}
