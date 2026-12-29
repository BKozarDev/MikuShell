using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace MacShell
{
    static partial class MikuCompanion
    {
        static string Scores { get { return Path.Combine(Log.Dir,"Piapro"); } }
        static string SingPath { get { return Path.Combine(Profile,".agents","skills","mikushell-sing","SKILL.md"); } }
        static string SingSkill()
        {
            using(var resource=typeof(MikuCompanion).Assembly.GetManifestResourceStream("MikuShell.SingSkill"))
            using(var reader=new StreamReader(resource,Utf8))
                return reader.ReadToEnd().Replace("'MikuShell.exe'","'"+Exe.Replace("'","''")+"'");
        }
        static bool SingInstalled() { return File.Exists(SingPath) && Exchange.Read(SingPath)==SingSkill(); }
        static void InstallSing(bool enable)
        {
            if(SingInstalled()) { if(!enable)File.Delete(SingPath);return; }
            if(!enable)return;
            Directory.CreateDirectory(Path.GetDirectoryName(SingPath));
            using(var output=new FileStream(SingPath,FileMode.CreateNew,FileAccess.Write))
            using(var writer=new StreamWriter(output,Utf8))writer.Write(SingSkill());
        }
        static void ExportPart(string dir,string name,string kana,bool replace,bool talk=false)
        {
            var xml=talk?MikuScore.Talk(kana):MikuScore.Create(kana);
            var midi=talk?MikuScore.TalkMidi(kana):MikuScore.Midi(kana);
            string words=MikuScore.Lyrics(kana);
            Directory.CreateDirectory(dir);
            string stem=Path.Combine(dir,name);
            Action<string,byte[]> save=(suffix,bytes)=>{
                string file=stem+suffix;
                if(!replace && File.Exists(file))return;
                string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
                try {
                    File.WriteAllBytes(temp,bytes);
                    if(!File.Exists(file))File.Move(temp,file);
                    else if(replace)File.Replace(temp,file,null);
                } finally { if(File.Exists(temp))File.Delete(temp); }
            };
            save(".mid",midi);
            save(".txt",Utf8.GetBytes(words+Environment.NewLine));
            save(".vsqx",Utf8.GetBytes(xml));
        }
        internal static void ExportExamples(string directory)
        {
            ExportPart(directory,"Talk-Preview","やっほー、みくだよ。げんき？",false,true);
            ExportPart(directory,"Talk-Done","できたよ。みてみて！",false,true);
            ExportPart(directory,"Talk-Ask","ねえ、ちょっといい？",false,true);
            ExportPart(directory,"Talk-Approval","つづけていい？",false,true);
            ExportPart(directory,"Preview","こんにちは、みくだよ。きょうもいっしょに、うたおうね。",false);
            ExportPart(directory,"Done","こたえができたよ。いっしょにみよう。",false);
            ExportPart(directory,"Ask","ひとつ、きいてもいいかな？",false);
            ExportPart(directory,"Approval","つづけてもいいかな？かくにんしてね。",false);
        }
        static int WriteSong()
        {
            try {
                if(!SingInstalled())return 5;
                string words;
                using(var input=Console.OpenStandardInput())
                using(var reader=new BinaryReader(input)){
                    var bytes=reader.ReadBytes(1444);
                    if(bytes.Length>=1444)return 2;
                    words=Utf8.GetString(bytes).TrimStart('\uFEFF').Trim();
                }
                using(var gate=new FileStream(Path.Combine(Log.Dir,"piapro.lock"),FileMode.OpenOrCreate,FileAccess.Write,FileShare.None))
                {
                    ExportPart(Scores,"Reply",words,true);
                    ExportPart(Scores,"Talk-Reply",words,true,true);
                }
                try {Send(PipeName(),"score");}catch{}
                return 0;
            } catch(ArgumentException){return 2;} catch{return 3;}
        }
        static void OpenScores()
        {
            try {
                ExportExamples(Scores);
                Process.Start(new ProcessStartInfo(Scores){UseShellExecute=true});
            } catch(Exception error){Log.Error("piapro",error);}
        }
        static FrameworkElement StudioControls(TextBlock status)
        {
            var holder=new StackPanel {Margin=new Thickness(0,10,0,5)};
            var row=new WrapPanel();
            var button=SettingsWindow.CompanionButton("Папка Piapro",OpenScores);
            button.Margin=new Thickness(0,0,6,3); row.Children.Add(button);
            var details=new StackPanel {Visibility=Visibility.Collapsed};
            var clips=ClipControls(status); clips.Visibility=Visibility.Collapsed;
            var voice=SettingsWindow.CompanionButton("Голос и реплики",delegate {
                details.Visibility=Visibility.Collapsed;
                clips.Visibility=clips.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;
            });
            voice.Margin=new Thickness(0,0,6,3);row.Children.Insert(0,voice);
            row.Children.Add(SettingsWindow.CompanionButton("Японская фраза",delegate {
                clips.Visibility=Visibility.Collapsed;
                details.Visibility=details.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;
            }));
            holder.Children.Add(row);holder.Children.Add(clips);
            details.Children.Add(Text("Введите хирагану или катакану. В Piapro Studio NT2 откройте созданный VSQX и выберите голос. Речевая интонация имитируется нотами.",12,Theme.SubText));
            var draft=new WrapPanel {Margin=new Thickness(0,7,0,0)};
            var input=new TextBox {Text="きょうもいっしょに、うたおうね。",MaxLength=360,Width=295,FontSize=14,
                Padding=new Thickness(6,3,6,3),Foreground=Theme.Text,Background=Theme.Duo(0xff16323b,0xffe8f6f4),
                BorderBrush=Theme.Stroke,CaretBrush=Theme.Text,Margin=new Thickness(0,0,6,3)};
            System.Windows.Automation.AutomationProperties.SetName(input,"Японская фраза");
            draft.Children.Add(input);
            Action<bool> create=talk=>{
                try {
                    string prefix=talk?"Talk-":"Song-";
                    ExportPart(Scores,prefix+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"),input.Text,false,talk);
                    status.Text="Партия готова. В папке Piapro откройте новый файл "+prefix+" в формате VSQX."; OpenScores();
                }catch(ArgumentException e){status.Text=e.Message;}catch{status.Text="Не удалось сохранить ноты.";}
            };
            var talkButton=SettingsWindow.CompanionButton("Как речь",()=>create(true));
            talkButton.Margin=new Thickness(0,0,5,0);draft.Children.Add(talkButton);
            draft.Children.Add(SettingsWindow.CompanionButton("Пение",()=>create(false)));
            details.Children.Add(draft);
            details.Children.Add(Toggle("Ответы для Piapro","Устанавливает навык mikushell-sing для Codex и Dots. По просьбе он сохранит японскую версию ответа в Reply.vsqx и Talk-Reply.vsqx. Новая фраза заменит предыдущую.",
                SingInstalled,on=>{InstallSing(on);status.Text=on?"Откройте новую задачу и попросите «Спой ответ через Мику».":"Навык отключён.";},
                status,"Проверьте папку .agents\\skills\\mikushell-sing и права на запись."));
            holder.Children.Add(details);return holder;
        }
    }
}
