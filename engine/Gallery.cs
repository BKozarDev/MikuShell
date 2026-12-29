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
        readonly DispatcherTimer audioSave = new DispatcherTimer(DispatcherPriority.Background) { Interval=TimeSpan.FromMilliseconds(330) };
        readonly Dictionary<string,int> audible = new Dictionary<string,int>(Library.Same);
        Slider soundLevel;
        string audioTarget;
        int audioValue;
        Library data;
        Display[] displays;
        string device, lastId, lastPreviews, pendingMode;
        bool preview, duringTrial, importing;
        int tab, page, ticks;
        DateTime stamp;
        TextBlock countdown;
        Slot Slot { get { return data.Get(device); } }
        static long Now { get { return DateTime.UtcNow.Ticks; } }
        string Current { get { return data.Trying(device,Now) ? data.Trial : Slot.At(Now); } }
        Display SelectedDisplay { get { return displays.FirstOrDefault(x=>x.Device==device); } }

        internal GalleryPage(Store store, bool light)
        {
            this.store = store; this.light = light;
            data=store.Load(); stamp=File.GetLastWriteTimeUtc(store.PathName);
            if(data.Items.Any(i=>i.Miku)) tab=MikuTab;
            displays=Desktop.Displays();
            var list=new StackPanel();
            list.Children.Add(Header());
            feedback=TextLine("",12,Accent,false,true);
            status=TextLine("",12,light ? ColorOf(0xA9234D) : Pink,false,true);
            foreach (var t in new[]{feedback,status}) {
                t.Margin=new Thickness(1,8,1,0); t.Visibility=Visibility.Collapsed; list.Children.Add(t);
            }
            list.Children.Add(body);
            BuildColumns(list);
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
            audioSave.Tick += delegate { FlushVolume(); };
            IsVisibleChanged += delegate { if(IsVisible) { update.Start(); Poll(null,null); } else { update.Stop(); FlushFrame(); FlushVolume(); } };
            Unloaded += delegate { update.Stop(); FlushFrame(); FlushVolume(); };
            Paint();
        }
        FrameworkElement Header()
        {
            var hero = new Border { Height=102, CornerRadius=new CornerRadius(16), Padding=new Thickness(18,0,0,0),
                Background=new ImageBrush(Desktop.Preview("Portrait",1400,514)){Stretch=Stretch.UniformToFill} };
            var copy = new StackPanel { VerticalAlignment=VerticalAlignment.Center, HorizontalAlignment=HorizontalAlignment.Left };
            var tag=Row();
            tag.Children.Add(new Border { Width=3,Height=11,Background=Pink,Margin=new Thickness(0,0,7,0) });
            tag.Children.Add(TextLine("MIKU   /   02",11,Mint,true));
            copy.Children.Add(tag);
            var title=TextLine("Обои",24,Brushes.White,true);
            title.Margin=new Thickness(-1,0,0,5); copy.Children.Add(title);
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
        // The renderer observes library.json in a separate process. Throttle
        // writes without rebuilding the slider or interrupting a preview.
        void SetVolume(string target,int value)
        {
            audioTarget=target;
            audioValue=value;
            if(!audioSave.IsEnabled)audioSave.Start();
        }
        void FlushVolume()
        {
            audioSave.Stop();
            if(audioTarget==null)return;
            string target=audioTarget;
            audioTarget=null;
            if(data.Get(target).Volume==audioValue)return;
            try {
                bool changed=stamp!=File.GetLastWriteTimeUtc(store.PathName);
                data=store.Change(v=>v.Edit(target).Volume=audioValue);
                // Still repaint any unrelated changes made by another gallery
                // once the user releases the thumb.
                stamp=changed?DateTime.MinValue:File.GetLastWriteTimeUtc(store.PathName);
            } catch(Exception) {
                stamp=DateTime.MinValue;
                Feedback("Не удалось сохранить громкость обоев.");
            }
        }
        void Poll(object sender,EventArgs args)
        {
            if (!IsVisible || soundLevel?.IsMouseCaptured==true || inspector.IsMouseCaptureWithin) return;
            try {
                DateTime time=File.GetLastWriteTimeUtc(store.PathName);
                bool refresh=stamp!=time;
                if(refresh) { data=store.Load(); stamp=time; }
                if(++ticks%3==0) {
                    var next=Desktop.Displays();
                    if(!next.Select(Describe).SequenceEqual(displays.Select(Describe))) { displays=next; refresh=true; }
                }
                if(refresh)pendingMode=null;
                if(refresh || lastId!=Current || duringTrial!=data.Trying(device,Now) || lastPreviews!=Previews()) Paint();
                if(countdown!=null) countdown.Text="Примерка   ·   " + Remaining() + " с";
                var issue=File.Exists(store.Status) ? Store.Read(store.Status) : "";
                status.Text=issue; status.Visibility=string.IsNullOrEmpty(issue) ? Visibility.Collapsed : Visibility.Visible;
            } catch (IOException) {} catch (Exception) { Feedback("Не удалось прочитать настройки обоев."); }
        }
        static string Describe(Display d) { return d.Device+" "+d.Left+" "+d.Top+" "+d.Width+"×"+d.Height+" "+d.Primary; }
        int Number(Display screen)
        {
            const string prefix=@"\\.\DISPLAY";
            int n;
            if(screen?.Device!=null && screen.Device.StartsWith(prefix,StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(screen.Device.Substring(prefix.Length),out n) && n>0) return n;
            return Array.IndexOf(displays,screen)+1;
        }
        string ShownOn(Display screen,long now)
        {
            if(!data.Enabled)return "Off";
            string key=data.Mode=="Separate"?screen.Device:data.Mode=="Span"?"+":"*";
            return data.Trying(key,now)?data.Trial:data.Get(key).At(now);
        }
        string Previews()
        {
            long now=Now;
            return string.Join("|",displays.Select(x=>ShownOn(x,now)));
        }
        void ChooseScreen(Display screen)
        {
            FlushFrame();
            FlushVolume();
            preview=false;pendingMode=null;
            if(data.Mode!="Separate") {
                data=store.Change(v=>v.Separate(displays.Select(x=>x.Device)));
                stamp=File.GetLastWriteTimeUtc(store.PathName);
            }
            device=screen.Device;
            Feedback("");Paint();
        }
        void Share(string mode,bool confirmed)
        {
            preview=false;pendingMode=null;
            if(mode==data.Mode) { Paint();return; }
            if(!confirmed && data.Mode=="Separate" && data.DifferentWallpapers(displays.Select(x=>x.Device),Now)) {
                pendingMode=mode;Paint();return;
            }
            Change(v=>v.Share(mode,device));
        }
        int Remaining() { return (int)Math.Max(0,Math.Ceiling((data.Until-Now)/(double)TimeSpan.TicksPerSecond)); }
        void Change(Action<Library> mutate)
        {
            FlushFrame();
            FlushVolume();
            pendingMode=null;
            data=store.Change(mutate); stamp=File.GetLastWriteTimeUtc(store.PathName);
            Feedback(""); Paint();
        }
        void Alter(Action<Slot> mutate)
        {
            Change(v=>{ v.Cancel(); mutate(v.Edit(device)); });
        }
        void Paint()
        {
            FlushFrame();FlushVolume();soundLevel=null;
            body.Children.Clear(); countdown=null;
            if(data.Mode=="Separate") {
                if(!displays.Any(x=>x.Device==device))
                    device=(displays.FirstOrDefault(x=>x.Primary) ?? displays.FirstOrDefault())?.Device ?? "*";
            } else device=data.Mode=="Span"?"+":"*";
            duringTrial=data.Trying(device,Now); lastId=Current;lastPreviews=Previews();
            var menu=new DockPanel { Margin=new Thickness(0,10,0,6) };
            End(menu,ButtonFor(data.Enabled?"Выключить":"Включить",()=>Change(v=>{v.Enabled=!v.Enabled;preview=false;v.Cancel();}), !data.Enabled,"\uE7E8"));
            int[] order={0,MikuTab,1,2};
            var tabs=Options(new[]{"Коллекция","Мику","Плейлист","Экраны и звук"},Array.IndexOf(order,tab),
                n=>{tab=order[n];page=0;preview=false;pendingMode=null;Paint();});
            tabs.HorizontalAlignment=HorizontalAlignment.Left; menu.Children.Add(tabs); body.Children.Add(menu);
            if(!data.Enabled) {
                var off=TextLine("Сейчас виден фон Windows. Кнопка «Включить» вернёт прежние обои. Если выбрать новые обои для одного экрана, на остальных вернутся прежние.",12,Muted,false,true);
                off.Margin=new Thickness(1,5,0,8); body.Children.Add(off);
            }
            MonitorStrip();
            PaintInspector();
            if(duringTrial) {
                var test=new DockPanel();
                End(test,ButtonFor("Оставить",()=>Change(v=>{if(v.Trying(device,Now)) v.Edit(device).Select(v.Trial); v.Cancel();}),true));
                End(test,ButtonFor("Вернуть",()=>Change(v=>v.Cancel())));
                countdown=TextLine("Примерка   ·   "+Remaining()+" с",14,Accent,true);
                test.Children.Add(countdown); body.Children.Add(Block(test,3));
            }
            if(tab==2) { Settings(); return; }
            var now=new DockPanel { Margin=new Thickness(1,6,0,8) };
            if((tab==0 || tab==MikuTab) && data.Enabled) End(now,ButtonFor(preview?"Отменить":"Примерить",()=>{pendingMode=null;preview=!preview;Paint();},preview,"\uE890"));
            if(Slot.Minutes>0 && !duringTrial) End(now,Symbol("Следующие обои","\uE893",()=>Alter(s=>s.Next(Now))));
            var active=data.Find(lastId);
            bool still=lastId=="Portrait" || lastId=="Off" || active?.Still==true;
            if(data.Enabled && !duringTrial && (!still || Slot.Minutes>0))
                End(now,ButtonFor(Slot.Paused?"Продолжить":"Пауза",()=>Alter(s=>s.Pause(Now)),false,Slot.Paused?"\uE768":"\uE769"));
            if(data.Enabled && !duringTrial && lastId!="Off" && !inspectorOpen)
                End(now,ButtonFor("Настроить",AdjustWallpaper,false,"\uE7A8"));
            var label=new StackPanel { VerticalAlignment=VerticalAlignment.Center };
            label.Children.Add(TextLine(data.Title(lastId),16,TextInk,true));
            string hint=data.Mode=="Mirror"?"Одинаковые обои на всех экранах":data.Mode=="Span"?"Одна картина на все экраны":"Экран "+Number(SelectedDisplay);
            if(Slot.Minutes>0) hint+="   ·   каждые "+Slot.Minutes+" мин";
            if(Slot.Paused && !duringTrial) hint+="   ·   на паузе";
            if(preview) hint="Выберите карточку для примерки на 60 с";
            label.Children.Add(TextLine(hint,12,Accent)); now.Children.Add(label); body.Children.Add(now);
            if(active?.Kind=="Video" && active.Audible!=false && inspector.Visibility!=Visibility.Visible)
                body.Children.Add(VolumeControl(false));
            if(tab==1) Playlist();
            else if(tab==MikuTab) MikuCollection();
            else Collection();
        }

        void Settings()
        {
            if(lastId!="Off" && !duringTrial) {
                string id=lastId, mode=Slot.FrameFor(id).Mode;
                Setting("Размер","Для выбранных обоев",Options(new[]{"Заполнить","Вписать","Растянуть"},mode=="Fill"?0:mode=="Fit"?1:2,
                    i=>Alter(s=>s.Frames[id]=new Framing { Mode=new[]{"Fill","Fit","Stretch"}[i] })));
                Setting("Кадрирование","Ширина, высота и положение",ButtonFor("Подогнать",AdjustWallpaper,false,"\uE7A8"));
            }
            int[] fps={12,20,30,60};
            Setting("Кадров в секунду","Для сцен и веб-обоев",Options(fps.Select(x=>x.ToString()).ToArray(),Array.IndexOf(fps,Slot.Fps),
                i=>Alter(s=>s.Fps=fps[i])));
            Setting("Громкость обоев","Для видео со звуковой дорожкой",VolumeControl(true));
            Setting("Пауза под окнами","На любом экране, закрытом игрой или развёрнутым окном",Options(new[]{"Нет","Да"},data.PauseCovered?1:0,
                i=>Change(v=>v.PauseCovered=i==1)));
            Setting("Пауза при экономии заряда","На всех экранах",Options(new[]{"Нет","Да"},data.PauseBattery?1:0,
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
            string action=preview?"Нажмите на картинку для примерки.":"Нажмите на картинку, чтобы поставить обои.";
            var tip=TextLine(action+"  «+» добавляет обои в плейлист.",12,Muted,false,true);
            tip.Margin=new Thickness(1,0,0,7);body.Children.Add(tip);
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
            bool miku=tab==MikuTab && !workshop;
            importing=true;
            Feedback(workshop?"Ищу установленные проекты Workshop…":"Читаю обои…");
            try {
                var items=await Task.Run(()=>(workshop?Catalog.Workshop():Discover(inputs))
                    .Take(500).GroupBy(x=>x.File,Library.Same).Select(group=>{
                        var item=new Item(group.First()) { Miku=miku };
                        if(item.Kind=="Video")item.Audio=MediaInfo.Audio(item.File);
                        return item;
                    }).ToList());
                if(items.Count==0) { Feedback("Поддерживаемые локальные обои не найдены. Сцены .pkg и приложения не импортируются."); return; }
                tab=miku?MikuTab:0; page=0;
                if(miku)mikuFilter=0;
                int added=0;
                Change(v=>{
                    foreach(var item in items.AsEnumerable().Reverse()) {
                        var old=v.Find(item.File);
                        if(old!=null) {
                            item.Trusted=old.Trusted; item.Miku|=old.Miku;
                            item.Ambience=old.Ambience;item.Resolution=old.Resolution;
                            if(old.Miku) {
                                item.Audio=old.Audio??item.Audio;
                                item.Title=old.Title; item.Preview=old.Preview??item.Preview;
                            }
                            v.Items.Remove(old);
                        }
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
            inspectorOpen=true;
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
