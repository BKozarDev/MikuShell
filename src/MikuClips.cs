using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace MacShell
{
    static partial class MikuCompanion
    {
        // Selection stores only a reference to a local file. Original clips are never overwritten.
        static string ClipOption(string kind) { return Path.Combine(Log.Dir,"companion-"+kind+".clip"); }
        static string ClipPath(string kind)
        {
            string file=Exchange.Read(ClipOption(kind));
            if(!string.IsNullOrEmpty(file))return file;
            string stem=kind=="done"?"Done":kind=="ask"?"Ask":kind=="approval"?"Approval":"Preview";
            string local=Path.Combine(Scores,"Talk-"+stem+".wav");
            return File.Exists(local)?local:Path.Combine(Scores,stem+".wav");
        }
        static bool ClipAllowed(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || path.Length<4 || path[1]!=':' || path[2]!='\\' ||
                path.IndexOf(':',2)>=0 || path.IndexOfAny(Path.GetInvalidPathChars())>=0)return false;
            string ext=Path.GetExtension(path).ToLowerInvariant();
            if(ext!=".wav" && ext!=".mp3" && ext!=".m4a")return false;
            if(new DriveInfo(path.Substring(0,3)).DriveType!=DriveType.Fixed)return false;
            var info=new FileInfo(path);
            for(var parent=info.Directory;parent!=null;parent=parent.Parent)
                if((parent.Attributes&FileAttributes.ReparsePoint)!=0)return false;
            if(!info.Exists || (info.Attributes & (FileAttributes.ReparsePoint|FileAttributes.Offline))!=0 ||
                info.Length<44 || info.Length>16*1024*1024)return false;
            using(var r=new BinaryReader(File.OpenRead(path))) {
                uint head=r.ReadUInt32(); uint type=r.ReadUInt32();
                if(ext==".wav")return head==0x46464952 && r.ReadUInt32()==0x45564157;
                if(ext==".m4a")return type==0x70797466; // ftyp
                return (head&0xffffff)==0x334449 || (head&0xe0ff)==0xe0ff;
            }
        }
        static MediaPlayer singer;
        static DispatcherTimer clipLimit;
        static void StopWave()
        {
            if(clipLimit!=null)clipLimit.Stop();
            clipLimit=null;
            var old=singer; singer=null;
            if(old!=null)try{old.Close();}catch{}
        }
        static bool PlayWave(string kind, DispatcherTimer popupTimer=null)
        {
            if(Log.Test)return false;
            try {
                Silence();
                string path=ClipPath(kind);
                if(!ClipAllowed(path))return false;
                var player=singer=new MediaPlayer();
                if(popupTimer!=null)player.MediaOpened+=delegate {
                    if(!ReferenceEquals(player,singer) || !popupTimer.IsEnabled || !player.NaturalDuration.HasTimeSpan)return;
                    var length=TimeSpan.FromSeconds(Math.Min(23,player.NaturalDuration.TimeSpan.TotalSeconds+.3));
                    if(length>popupTimer.Interval)popupTimer.Interval=length;
                };
                Action end=delegate{if(ReferenceEquals(player,singer))StopWave();};
                player.MediaEnded+=delegate {end();};
                player.MediaFailed+=delegate {end();};
                clipLimit=new DispatcherTimer {Interval=TimeSpan.FromSeconds(23)};
                clipLimit.Tick+=delegate {end();};clipLimit.Start();
                player.Open(new Uri(path,UriKind.Absolute));
                player.Play();return true;
            }catch{StopWave();return false;}
        }
        static FrameworkElement ClipControls(TextBlock status)
        {
            var box=new StackPanel();
            box.Children.Add(Toggle("Говорить при событиях","Для каждого события выберите свою запись голоса. Подходят локальные WAV, MP3 и M4A без защиты. Без записи останется текст.",
                ()=>Enabled("sing-wav"),on=>{Set("sing-wav",on);Reload(status);},status,"Не удалось сохранить настройку звука."));
            foreach(var name in new[]{"preview","done","ask","approval"}){
                string kind=name;
                var row=new DockPanel { Margin=new Thickness(0,3,0,2) };
                var title=Text(kind=="done"?"Ответ готов":kind=="ask"?"Вопрос":kind=="approval"?"Разрешение":"Проверка",12,Theme.Text,true);
                title.Width=110;title.VerticalAlignment=VerticalAlignment.Center;row.Children.Add(title);
                var file=Text("",12,Theme.SubText);file.VerticalAlignment=VerticalAlignment.Center;
                file.TextWrapping=TextWrapping.NoWrap;file.TextTrimming=TextTrimming.CharacterEllipsis;
                Action update=delegate{
                    try{string path=ClipPath(kind);file.Text=File.Exists(path)?Path.GetFileName(path):"Нет записи";}
                    catch{file.Text="Файл недоступен";}
                };
                update();
                Action<string,Action> add=(caption,action)=>{
                    var button=SettingsWindow.CompanionButton(caption,action);
                    DockPanel.SetDock(button,Dock.Right);button.Margin=new Thickness(5,0,0,0);row.Children.Add(button);
                };
                add("Сбросить",delegate{
                    try{File.Delete(ClipOption(kind));update();Request("silence",status);}
                    catch{status.Text="Не удалось сбросить выбор.";}
                });
                add("Слушать",()=>Request("clip-"+kind,status));
                add("Выбрать",delegate{
                    try{
                        var d=new OpenFileDialog {Title="Голос для события",Filter="Запись голоса|*.wav;*.mp3;*.m4a",CheckFileExists=true};
                        if(d.ShowDialog()!=true)return;
                        if(!ClipAllowed(d.FileName)){status.Text="Выберите WAV, MP3 или M4A до 16 МБ с локального диска.";return;}
                        Exchange.Write(ClipOption(kind),d.FileName,false);update();
                        status.Text="Запись выбрана. Для автоматического звука включите «Говорить при событиях».";
                    }catch{status.Text="Не удалось подключить запись.";}
                });
                row.Children.Add(file);box.Children.Add(row);
            }
            var stop=SettingsWindow.CompanionButton("Остановить звук",()=>Request("silence",status));
            stop.HorizontalAlignment=HorizontalAlignment.Left;stop.Margin=new Thickness(0,5,0,0);box.Children.Add(stop);
            return box;
        }
    }
}
