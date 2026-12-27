# MacShell

Оболочка для Windows 11 x64 в стиле macOS. В ней есть Dock, Launchpad по клавише Win, верхняя полоса с зарядом устройств, поиск Spotlight и виджеты Spotify, Telegram и Discord. Каждую функцию можно отключить в настройках.

**[Скачать последнюю версию](https://github.com/fallenqwe/MacShell/releases/latest)** · [Как пользоваться](docs/friend.txt) · [Что нового](CHANGELOG.md) · [Лицензия MIT](LICENSE)

Распакуйте архив `MacShell-*.zip` и запустите `MacShell.exe`. Повторный запуск открывает настройки. Отдельный установщик не нужен.

<p>
  <img src="docs/images/launchpad.png" width="52%" alt="Компактный Launchpad с поиском, программами и закреплениями">
  <img src="docs/images/spotify.png" width="38%" alt="Выбор трека в мини-плеере Spotify">
</p>

На иллюстрациях показаны тестовое меню и вымышленная медиатека.

## Автор и лицензия

Автор MacShell — [fallenqwe](https://github.com/fallenqwe). [Лицензия MIT](LICENSE) разрешает использовать, изменять и распространять программу, в том числе в коммерческих проектах. В копиях и существенных частях программы сохраняйте уведомление об авторстве и текст разрешения. В готовой сборке они находятся в `LICENSE.txt` и внутри EXE.

`Copyright (c) 2026 fallenqwe (https://github.com/fallenqwe/MacShell)`

## Возможности и проверки

- [Верхняя полоса, «Ножницы», медиатека и заряд устройств в 1.4](docs/SCREEN-1.4.md)
- [Launchpad и виджеты в 1.3, проверка и замеры](docs/LAUNCHER-1.3.md)
- [Анимации и отзывчивость в 1.2, результаты замеров](docs/MOTION-1.2.md)
- [Ревью и сравнение производительности 1.0 и 1.1](docs/REVIEW-1.1.md)
- [Техническое задание](docs/TZ.md) и [устройство проекта](docs/DESIGN.md)

## Быстрые действия

| Действие | Как открыть |
|---|---|
| Launchpad вместе с верхней полосой | Win или первая кнопка Dock |
| Spotlight | Лупа на верхней полосе |
| Снимок монитора в «Ножницах» | Win+Shift+X |
| Начать или закончить запись с системным звуком | Win+Shift+Z |
| Медиатека Spotify | Нажатие на обложку или название виджета |
| Заряд устройств | Нажатие на проценты в верхней полосе |

По умолчанию команды «Ножниц» используют экран под указателем. Для выбора по активному окну откройте «Программы и окна» в настройках. Показ полосы поверх игры и видимость отдельных индикаторов заряда настраиваются в разделе «Верхняя полоса».

## Папки

| Где | Что |
|---|---|
| `E:\MacShell\Program` | готовая программа, её можно передать |
| `E:\MacShell\Project` | этот проект |
| `%LOCALAPPDATA%\MacShell\app` | настройки, входы, журнал пользователя |
| `src`, `cursors`, `tools` | код, курсоры, их генератор |
| `tests` | проверки на экране, рассчитаны на этот компьютер |
| `build`, `backup` | сборки и прежние версии, в git не попадают |

## Сборка и выпуски

Используются C#, WPF и .NET Framework 4.8. Для сборки нужны Visual Studio Build Tools 2022 и Windows SDK 10.0.22621.0. Команды запускаются в PowerShell из корня проекта.

```powershell
.\tests\perf\run.ps1 -ChecksOnly
.\build.ps1
.\release.ps1 -FromBuild
```

Эти команды проверяют интерфейс и собирают ZIP в `build` без перезапуска рабочей оболочки. Для локального обновления есть `install.ps1`. Он сохраняет предыдущую версию, обновляет соседнюю папку `Program` и запускает программу. Вызов `release.ps1` без параметров упаковывает установленную сборку.

При выпуске новой версии синхронизируйте `AssemblyVersion` в [Settings.cs](src/Settings.cs), [манифест](src/app.manifest), [список изменений](CHANGELOG.md) и [памятку](docs/friend.txt). После проверок отправьте изменения в `main`. Создайте [выпуск GitHub](https://github.com/fallenqwe/MacShell/releases) с тегом `v<версия>` на проверенном коммите. Приложите `MacShell-<версия>.zip`, опубликуйте SHA-256 из `release.ps1` и сверьте его со скачанным архивом.

## Проверки интерфейса

Из корня проекта в PowerShell. Проверочная сборка работает в `build\perf`, использует тестовые настройки и не заменяет запущенную оболочку.

```powershell
.\tests\perf\run.ps1 -ChecksOnly
.\tests\perf\run.ps1 -Pictures
.\tests\perf\run.ps1 -Previous -Pictures
.\tests\perf\run.ps1 -Baseline -Pictures
.\build\perf\MacShell.exe launcher pictures
.\build\perf\MacShell.exe launcher gpu
.\build\perf\MacShell.exe chats pictures
.\build\perf\MacShell.exe spotify pictures
.\build\perf\MacShell.exe spotify-uia
.\build\perf\MacShell.exe bar-above
.\build\perf\MacShell.exe emoji
.\build\perf\MacShell.exe interactions
.\build\perf\MacShell.exe raster
.\build\perf\MacShell.exe transitions
.\build\perf\MacShell.exe compositor
.\build\perf\MacShell.exe padstress
.\build\perf\MacShell.exe stress
.\build\perf\MacShell.exe stress long
.\build\perf\MacShell.exe pulse
.\build\perf\MacShell.exe clients
.\build\perf\MacShell.exe pointer
```

`-Pictures` сохраняет PNG и порядок результатов тестового поиска рядом с проверочной сборкой. `-Previous` использует локальную копию исходников 1.1 в `build\review-1.1\src`. Этот каталог не входит в Git. `-Baseline` берёт исходники 1.0 из коммита `c6f4873` в `build\review-1.0`.

`launcher pictures` проверяет оба размера меню, темы, закрепления и поиск. Для `launcher gpu` нужна обычная сессия Windows. Он проверяет в том числе 20 быстрых смен направления анимации. `chats pictures` создаёт снимки виджетов и списка каналов с вымышленными именами и картинками без сети. `emoji` проверяет цветные символы. Дополнительный режим `avatar pictures` с доступом в интернет загружает стандартный публичный аватар Discord и проверяет повторное использование одной картинки в трёх местах.

Отдельная команда `build\perf\MacShell.exe focus` проверяет передачу фокуса на пустых окнах двух процессов. Её стоит запускать в паузе работы за компьютером. На пару секунд фокус уходит в тестовые окна за краем экрана.

`interactions` проверяет поиск, реакцию Dock, ползунок и жесты. `raster` сравнивает каждый пиксель Launchpad после обычной и фоновой отрисовки при четырёх масштабах.

`transitions` проверяет анимации WPF, `compositor` проверяет поверхности Launchpad и подложку Dock. `padstress` выполняет 60 перелистываний на тестовой сетке 3840×2160. Для этих трёх режимов, `pulse`, `clients` и `pointer` нужна обычная оконная сессия Windows.

В режиме `stress` тест 60 раз проходит по всем восьми разделам настроек, в режиме `stress long` делает 200 проходов. Замеры после десятого прохода служат точкой отсчёта.

Для работающей версии используйте `.\tests\perf\idle.ps1 -Samples 3`. Скрипт измеряет нагрузку основного процесса за три минуты. Для оценки простоя берите строки с `NoInput = True`. За 100 % принято одно логическое ядро. Команда `.\tests\perf\idle.ps1 -Seconds 10 -Samples 12` делит две минуты на короткие интервалы, чтобы отдельно оценить паузы между действиями.
