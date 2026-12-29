using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace MikuEngine
{
    internal sealed partial class GalleryPage
    {
        const int MikuTab=3;
        int mikuFilter;
        static readonly string[] Filters={"Все","Живые","Статика","Со звуком","Без звука"};

        static bool Matches(Item item,int filter)
        {
            if(!item.Miku)return false;
            switch(filter) {
                case 1:return !item.Still;
                case 2:return item.Still;
                case 3:return item.Audible==true;
                case 4:return item.Audible==false;
                default:return true;
            }
        }

        void MikuCollection()
        {
            const int batch=12;
            var items=data.Items.Where(i=>Matches(i,mikuFilter)).ToList();
            var bar=new DockPanel { Margin=new Thickness(1,6,0,6) };
            int pages=Math.Max(1,(items.Count+batch-1)/batch);
            page=Math.Max(0,Math.Min(page,pages-1));
            if(pages>1) {
                End(bar,Symbol("Следующая страница","\uE76C",()=>{page=(page+1)%pages;Paint();}));
                End(bar,TextLine((page+1)+" / "+pages,12,Muted));
                End(bar,Symbol("Предыдущая страница","\uE76B",()=>{page=(page+pages-1)%pages;Paint();}));
            }
            bar.Children.Add(TextLine("Хацунэ Мику   ·   "+items.Count,16,TextInk,true));
            body.Children.Add(bar);
            var options=Options(Filters,mikuFilter,i=>{mikuFilter=i;page=0;Paint();});
            options.HorizontalAlignment=HorizontalAlignment.Left;
            options.Margin=new Thickness(0,0,0,9);
            body.Children.Add(options);
            if(items.Count==0) {
                var hint=TextLine(mikuFilter==0
                    ? "Добавьте обои на этой вкладке или нажмите правой кнопкой на карточку в общей коллекции."
                    : "Таких обоев пока нет. Попробуйте другой фильтр.",13,Muted,false,true);
                body.Children.Add(Block(hint));return;
            }
            var grid=new UniformGrid { Columns=3,Margin=new Thickness(-5,0,-5,0) };
            foreach(var item in items.Skip(page*batch).Take(batch))grid.Children.Add(Tile(item.File));
            body.Children.Add(grid);
            body.Children.Add(TextLine("«+» добавляет обои в плейлист. Правый клик меняет состав коллекции Мику.",12,Muted,false,true));
        }

        void MikuMenu(Button button,Item item)
        {
            string file=item.File;
            bool add=!item.Miku;
            var command=new MenuItem { Header=add?"Добавить в «Мику»":"Убрать из «Мику»" };
            command.Click+=delegate {
                try {
                    bool? audio=add && item.Kind=="Video" ? item.Audio??MediaInfo.Audio(file) : item.Audio;
                    Change(v=>{
                        var entry=v.Find(file);
                        if(entry!=null) { entry.Miku=add; entry.Audio=audio; }
                    });
                    Feedback(add?"Добавлено в «Мику».":"Обои остались в общей коллекции.");
                } catch { Feedback("Не удалось изменить коллекцию Мику."); }
            };
            button.ContextMenu=new ContextMenu();
            button.ContextMenu.Items.Add(command);
        }

        static string MediaLabel(Item item)
        {
            string type=item.Still?"Статика":item.Audible==true?item.Atmosphere??"Со звуком":
                item.Audible==false?"Без звука":"Живые";
            return string.IsNullOrEmpty(item.Resolution)?type:type+"  ·  "+item.Resolution;
        }
    }
}
