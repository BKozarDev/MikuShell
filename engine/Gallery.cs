using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace MikuEngine
{
    internal sealed partial class GalleryPage
    {
        readonly Store store;
        readonly StackPanel body = new StackPanel();
        readonly Dictionary<string,ImageSource> art = new Dictionary<string,ImageSource>(Library.Same);
        static readonly SemaphoreSlim workers = new SemaphoreSlim(3);
        readonly TextBlock feedback, status;
        readonly DispatcherTimer update = new DispatcherTimer(DispatcherPriority.Background) { Interval=TimeSpan.FromSeconds(1) };
        Library data;
        Display[] displays;
        string device, lastId;
        bool preview, duringTrial, importing;
        int tab, page, ticks;
        DateTime stamp;
        TextBlock countdown;
        Slot Slot { get { return data.Get(device); } }
        static long Now { get { return DateTime.UtcNow.Ticks; } }
        string Current { get { return data.Trying(device,Now) ? data.Trial : Slot.At(Now); } }

        internal GalleryPage(Store store, bool light)
        {
            this.store = store; this.light = light;
            data=store.Load(); stamp=File.GetLastWriteTimeUtc(store.PathName);
            displays=Desktop.Displays();
            Children.Add(Header());
            feedback=TextLine("",12,Accent,false,true);
            status=TextLine("",12,light ? ColorOf(0xA9234D) : Pink,false,true);
            foreach (var t in new[]{feedback,status}) {
                t.Margin=new Thickness(1,8,1,0); t.Visibility=Visibility.Collapsed; Children.Add(t);
            }
            Children.Add(body);
            AllowDrop=true;
            PreviewDragOver += (o,e) => {
                e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled=true;
            };
            Drop += (o,e) => {
                var files=e.Data.GetData(DataFormats.FileDrop) as string[];
                if(files!=null) Import(files,false);
                e.Handled=true;
            };
            update.Tick += Poll;
            IsVisibleChanged += delegate { if(IsVisible) { update.Start(); Poll(null,null); } else update.Stop(); };
            Unloaded += delegate { update.Stop(); };
            Paint();
        }
        FrameworkElement Header()
        {
            var hero = new Border { Height=138, CornerRadius=new CornerRadius(16), Padding=new Thickness(22,0,0,0),
                Background=new ImageBrush(Desktop.Preview("Portrait",1400,514)){Stretch=Stretch.UniformToFill} };
            var copy = new StackPanel { VerticalAlignment=VerticalAlignment.Center, HorizontalAlignment=HorizontalAlignment.Left };
            var tag=Row();
            tag.Children.Add(new Border { Width=3,Height=11,Background=Pink,Margin=new Thickness(0,0,7,0) });
            tag.Children.Add(TextLine("MIKU   /   02",11,Mint,true));
            copy.Children.Add(tag);
            var title=TextLine("Обои",29,Brushes.White,true);
            title.Margin=new Thickness(-1,0,0,8); copy.Children.Add(title);
            var actions=Row();
            actions.Children.Add(ButtonFor("Добавить",PickFiles,true,"\uE710"));
            var folder=ButtonFor("Папка",PickFolder,true,"\uE8B7"); folder.Margin=new Thickness(7,0,0,0);
            actions.Children.Add(folder); copy.Children.Add(actions); hero.Child=copy; return hero;
        }

        void Feedback(string text)
        {
            feedback.Text=text;
            feedback.Visibility=string.IsNullOrEmpty(text)?Visibility.Collapsed:Visibility.Visible;
        }
        void Poll(object sender,EventArgs args)
        {
            if (!IsVisible) return;
            try {
                DateTime time=File.GetLastWriteTimeUtc(store.PathName);
                bool refresh=stamp!=time;
                if(refresh) { data=store.Load(); stamp=time; }
                if(++ticks%3==0) {
                    var next=Desktop.Displays();
                    if(!next.Select(Describe).SequenceEqual(displays.Select(Describe))) { displays=next; refresh=true; }
                }
                if(refresh || lastId!=Current || duringTrial!=data.Trying(device,Now)) Paint();
                if(countdown!=null) countdown.Text="Примерка   ·   " + Remaining() + " с";
                var issue=File.Exists(store.Status) ? Store.Read(store.Status) : "";
                status.Text=issue; status.Visibility=string.IsNullOrEmpty(issue) ? Visibility.Collapsed : Visibility.Visible;
            } catch (IOException) {} catch (Exception) { Feedback("Не удалось прочитать настройки обоев."); }
        }
        static string Describe(Display d) { return d.Device+" "+d.Width+"×"+d.Height; }
        int Remaining() { return (int)Math.Max(0,Math.Ceiling((data.Until-Now)/(double)TimeSpan.TicksPerSecond)); }
        void Change(Action<Library> mutate)
        {
            data=store.Change(mutate); stamp=File.GetLastWriteTimeUtc(store.PathName);
            Feedback(""); Paint();
        }
        void Alter(Action<Slot> mutate)
        {
            Change(v=>{ v.Cancel(); mutate(v.Edit(device)); });
        }
        void Paint()
        {
            body.Children.Clear(); countdown=null;
            if(data.Mode=="Separate") {
                if(!displays.Any(x=>x.Device==device))
                    device=(displays.FirstOrDefault(x=>x.Primary) ?? displays.FirstOrDefault())?.Device ?? "*";
            } else device=data.Mode=="Span"?"+":"*";
            duringTrial=data.Trying(device,Now); lastId=Current;
            var menu=new DockPanel { Margin=new Thickness(0,13,0,6) };
            End(menu,ButtonFor(data.Enabled?"Выключить":"Включить",()=>Change(v=>{v.Enabled=!v.Enabled;preview=false;v.Cancel();}), !data.Enabled,"\uE7E8"));
            var tabs=Options(new[]{"Коллекция","Плейлист","Экраны и звук"},tab,n=>{tab=n;page=0;preview=false;Paint();});
            tabs.HorizontalAlignment=HorizontalAlignment.Left; menu.Children.Add(tabs); body.Children.Add(menu);
            if(!data.Enabled) {
                var off=TextLine("Сейчас виден фон Windows. Выберите обои или включите модуль, чтобы продолжить.",12,Muted,false,true);
                off.Margin=new Thickness(1,5,0,8); body.Children.Add(off);
            }
            if(data.Mode=="Separate" && displays.Length>0) {
                var monitors=new WrapPanel { Margin=new Thickness(0,5,0,5) };
                for(int i=0;i<displays.Length;++i) {
                    var d=displays[i];
                    var button=ButtonFor((i+1)+"   ·   "+d.Width+" × "+d.Height+(d.Primary?"   ★":""),()=>{device=d.Device;Paint();},device==d.Device,"\uE7F4");
                    button.Margin=new Thickness(0,0,6,4); button.ToolTip=Describe(d); monitors.Children.Add(button);
                }
                body.Children.Add(monitors);
            }
            if(duringTrial) {
                var test=new DockPanel();
                End(test,ButtonFor("Оставить",()=>Change(v=>{if(v.Trying(device,Now)) v.Edit(device).Select(v.Trial); v.Cancel();}),true));
                End(test,ButtonFor("Вернуть",()=>Change(v=>v.Cancel())));
                countdown=TextLine("Примерка   ·   "+Remaining()+" с",14,Accent,true);
                test.Children.Add(countdown); body.Children.Add(Block(test,3));
            }
            if(tab==2) { Settings(); return; }
            var now=new DockPanel { Margin=new Thickness(1,8,0,12) };
            if(tab==0 && data.Enabled) End(now,ButtonFor(preview?"Отменить":"Примерить",()=>{preview=!preview;Paint();},preview,"\uE890"));
            if(Slot.Minutes>0 && !duringTrial) End(now,Symbol("Следующие обои","\uE893",()=>Alter(s=>s.Next(Now))));
            var active=data.Find(lastId);
            bool still=lastId=="Portrait" || lastId=="Off" || (active!=null && active.Kind=="Image" && !active.File.EndsWith(".gif",StringComparison.OrdinalIgnoreCase) && !active.File.EndsWith(".webp",StringComparison.OrdinalIgnoreCase));
            if(data.Enabled && !duringTrial && (!still || Slot.Minutes>0))
                End(now,ButtonFor(Slot.Paused?"Продолжить":"Пауза",()=>Alter(s=>s.Pause(Now)),false,Slot.Paused?"\uE768":"\uE769"));
            var label=new StackPanel { VerticalAlignment=VerticalAlignment.Center };
            label.Children.Add(TextLine(data.Title(lastId),16,TextInk,true));
            string hint=data.Mode=="Mirror"?"Все экраны":data.Mode=="Span"?"Панорама":"Экран "+(Array.FindIndex(displays,x=>x.Device==device)+1);
            if(Slot.Minutes>0) hint+="   ·   каждые "+Slot.Minutes+" мин";
            if(Slot.Paused && !duringTrial) hint+="   ·   на паузе";
            if(preview) hint="Выберите карточку для примерки на 60 с";
            label.Children.Add(TextLine(hint,12,Accent)); now.Children.Add(label); body.Children.Add(now);
            if(tab==1) Playlist();
            else Collection();
        }

        void Settings()
        {
            Setting("Мониторы",null,Options(new[]{"Повтор","Панорама","Отдельно"}, data.Mode=="Mirror"?0:data.Mode=="Span"?1:2,
                i=>Change(v=>{v.Cancel();v.Mode=new[]{"Mirror","Span","Separate"}[i];})));
            Setting("Размер","Для своих фото и видео",Options(new[]{"Заполнить","Вписать","Растянуть"},Slot.Scale=="Fill"?0:Slot.Scale=="Fit"?1:2,
                i=>Alter(s=>s.Scale=new[]{"Fill","Fit","Stretch"}[i])));
            int[] fps={12,20,30,60};
            Setting("Кадров в секунду","Для сцен и веб-обоев",Options(fps.Select(x=>x.ToString()).ToArray(),Array.IndexOf(fps,Slot.Fps),
                i=>Alter(s=>s.Fps=fps[i])));
            int[] volume={0,10,25,50,100};
            Setting("Громкость","Для видео",Options(new[]{"Выкл.","10%","25%","50%","100%"},Array.IndexOf(volume,Slot.Volume),
                i=>Alter(s=>s.Volume=volume[i])));
            Setting("Пауза под окнами","Когда игра или развёрнутое окно закрывают фон",Options(new[]{"Нет","Да"},data.PauseCovered?1:0,
                i=>Change(v=>v.PauseCovered=i==1)));
            Setting("Пауза при экономии заряда",null,Options(new[]{"Нет","Да"},data.PauseBattery?1:0,
                i=>Change(v=>v.PauseBattery=i==1)));
            if(data.Mode=="Separate") Setting("Этот экран",null,ButtonFor("Фон Windows",()=>Alter(s=>s.Select("Off"))));
        }

        void Playlist()
        {
            int[] mins={0,1,5,15,30,60};
            Setting("Смена обоев","Интервал в минутах",Options(new[]{"Выкл.","1","5","15","30","60"},Array.IndexOf(mins,Slot.Minutes),i=>{
                if(i>0 && Slot.Queue.Count<2) {Feedback("Добавьте в плейлист хотя бы две карточки кнопкой + в коллекции.");return;}
                Change(v=>{v.Cancel();v.Enabled=true;v.Edit(device).Rotate(mins[i],Now);});
            }));
            if(Slot.Queue.Count==0) {
                var empty=new StackPanel();
                empty.Children.Add(TextLine("Добавляйте обои кнопкой + в углу карточки. Выберите интервал после добавления двух обоев.",13,Muted,false,true));
                var back=ButtonFor("В коллекцию",()=>{tab=0; Paint();},false,null,true); back.HorizontalAlignment=HorizontalAlignment.Left;empty.Children.Add(back);
                body.Children.Add(Block(empty)); return;
            }
            for(int i=0;i<Slot.Queue.Count;++i) {
                int n=i; string id=Slot.Queue[n];
                var line=new DockPanel();
                End(line,Symbol("Убрать из плейлиста","\uE711",()=>Queue(id)));
                if(i<Slot.Queue.Count-1) End(line,Symbol("Вниз","\uE74B",()=>Move(id,1)));
                if(i>0) End(line,Symbol("Вверх","\uE74A",()=>Move(id,-1)));
                var sample=Picture(id,74,42);
                sample.Margin=new Thickness(0,0,13,0); line.Children.Add(sample);
                line.Children.Add(TextLine((i+1).ToString("00")+"    "+data.Title(id),13,id==lastId ? Accent : TextInk,true));
                body.Children.Add(Block(line));
            }
        }
        void Queue(string id)
        {
            if(!Slot.Queue.Contains(id) && !Allow(id)) return;
            Change(v=>{
                var s=v.Edit(device); if(!s.Queue.Remove(id)) { s.Queue.Add(id); Trust(v,id); }
                if(s.Queue.Count<2 && s.Minutes>0) s.Select(s.Queue.FirstOrDefault()??"Off");
            });
        }
        void Move(string id,int by)
        {
            Alter(s=>{
                int i=s.Queue.IndexOf(id); if(i<0 || i+by<0 || i+by>=s.Queue.Count)return;
                s.Queue.RemoveAt(i); s.Queue.Insert(i+by,id);
            });
        }

        void Collection()
        {
            var grid=new UniformGrid { Columns=4,Margin=new Thickness(-5,0,-5,0) };
            foreach(string id in Library.Presets) grid.Children.Add(Tile(id));
            body.Children.Add(grid);
            var line=new DockPanel { Margin=new Thickness(1,12,0,7) };
            End(line,ButtonFor("Steam Workshop",()=>Import(null,true),false,"\uE72C",true));
            const int batch=16;
            int pages=Math.Max(1,(data.Items.Count+batch-1)/batch);
            page=Math.Max(0,Math.Min(page,pages-1));
            if(pages>1) {
                End(line,Symbol("Следующая страница","\uE76C",()=>{page=(page+1)%pages;Paint();}));
                End(line,TextLine((page+1)+" / "+pages,12,Muted));
                End(line,Symbol("Предыдущая страница","\uE76B",()=>{page=(page+pages-1)%pages;Paint();}));
            }
            line.Children.Add(TextLine("Моя коллекция"+(data.Items.Count>0?"   ·   "+data.Items.Count:""),16,TextInk,true));
            body.Children.Add(line);
            if(data.Items.Count==0) {
                var empty=new StackPanel { Margin=new Thickness(12,21,12,21) };
                var intro=TextLine("Перетащите файлы или папку с обоями",14,TextInk,true,true);
                intro.TextAlignment=TextAlignment.Center; empty.Children.Add(intro);
                var types=TextLine("Видео, фото, GIF и HTML   ·   Пакеты miku.json и project.json",12,Muted,false,true);
                types.Margin=new Thickness(0,5,0,0); types.TextAlignment=TextAlignment.Center;
                empty.Children.Add(types); body.Children.Add(Clickable("Добавить файлы",empty,PickFiles,Card,new Thickness(3),12));
            } else {
                var local=new UniformGrid { Columns=4, Margin=new Thickness(-5,0,-5,0) };
                foreach(var item in data.Items.Skip(page*batch).Take(batch)) local.Children.Add(Tile(item.File));
                body.Children.Add(local);
            }
        }

        void PickFiles()
        {
            var dialog=new Microsoft.Win32.OpenFileDialog { Multiselect=true, Title="Добавить обои",
                Filter="Обои и проекты|*.mp4;*.wmv;*.mov;*.webm;*.mkv;*.avi;*.m4v;*.gif;*.png;*.jpg;*.jpeg;*.bmp;*.webp;*.html;*.htm;project.json;miku.json|Видео|*.mp4;*.wmv;*.mov;*.webm;*.mkv;*.avi;*.m4v|Изображения|*.gif;*.png;*.jpg;*.jpeg;*.bmp;*.webp|Сайты и проекты|*.html;*.htm;project.json;miku.json" };
            if(dialog.ShowDialog(Window.GetWindow(this))==true) Import(dialog.FileNames,false);
        }
        void PickFolder()
        {
            using(var dlg=new Forms.FolderBrowserDialog { Description="Папка проекта или коллекция обоев",ShowNewFolderButton=false })
                if(dlg.ShowDialog()==Forms.DialogResult.OK) Import(new[]{dlg.SelectedPath},false);
        }
        static IEnumerable<SceneProject> Discover(IEnumerable<string> inputs)
        {
            foreach(string path in inputs.Take(240)) {
                if(!Catalog.Local(path)) continue;
                if(Directory.Exists(path)) {
                    foreach(var item in Catalog.Scan(path)) yield return item;
                } else {
                    var file=Catalog.Open(path);
                    if(file!=null) yield return file;
                }
            }
        }
        async void Import(string[] inputs,bool workshop)
        {
            if(importing)return;
            importing=true;
            Feedback(workshop?"Ищу установленные проекты Workshop…":"Читаю обои…");
            try {
                var items=await Task.Run(()=>(workshop?Catalog.Workshop():Discover(inputs))
                    .Take(500).GroupBy(x=>x.File,Library.Same).Select(group=>new Item(group.First())).ToList());
                if(items.Count==0) { Feedback("Поддерживаемые локальные обои не найдены. Сцены .pkg и приложения не импортируются."); return; }
                tab=page=0;
                int added=0;
                Change(v=>{
                    foreach(var item in items.AsEnumerable().Reverse()) {
                        var old=v.Find(item.File);
                        if(old!=null) { item.Trusted=old.Trusted;v.Items.Remove(old); }
                        else if(v.Items.Count>=240) continue;
                        else added++;
                        art.Remove(item.File);
                        v.Items.Insert(0,item);
                    }
                });
                if(!workshop && items.Count==1 && data.Find(items[0].File)!=null) Select(items[0].File);
                else Feedback("Добавлено обоев — "+added+". "+(data.Items.Count>=240?"В коллекции максимум 240 файлов.":"Выберите карточку для показа."));
            } catch(Exception e) {Feedback("Не удалось импортировать обои. "+e.GetBaseException().Message);}
            finally { importing=false; }
        }
        bool Allow(string id)
        {
            if(Library.Presets.Contains(id))return true;
            var item=data.Find(id);
            var current=Catalog.Open(id);
            if(current==null || item==null) {Feedback("Файл недоступен. Добавьте его из новой папки.");return false;}
            if(current.Kind!=WallpaperKind.Web || item.Trusted)return true;
            return MessageBox.Show(Window.GetWindow(this),"Открыть локальную веб-страницу как обои? Она сможет выполнять JavaScript и читать ресурсы своей папки. Используйте только доверенные проекты.\n\n"+id,
                "Веб-обои",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
        }
        static void Trust(Library v,string id) { var item=v.Find(id); if(item!=null) item.Trusted=true; }
        void Select(string id)
        {
            if(!Allow(id))return;
            bool test=preview;preview=false;
            Change(v=>{
                Trust(v,id);
                v.Cancel();
                if(test) { v.Trial=id; v.TrialDevice=device; v.Until=Now+TimeSpan.TicksPerMinute; }
                else {v.Enabled=true;v.Edit(device).Select(id);}
            });
        }
    }
}
