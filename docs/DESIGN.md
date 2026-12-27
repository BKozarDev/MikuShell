# MacShell: Windows 11 в стиле macOS

Своя программа (C#, WPF, .NET Framework 4.8). Ничего не скачивается и не ставится.

## Правила
- Не встраиваться в чужие процессы, не читать чужую память, не открывать процессы с правами шире PROCESS_QUERY_LIMITED_INFORMATION. На компьютере стоит Riot Vanguard.
- Клавиатурных хуков два: быстрый просмотр (только пока активен Проводник или он сам) и `WinKey` в Start.cs. Второй стоит, пока включено меню, на своём потоке, смотрит только на клавишу Windows и работает также поверх полноэкранных программ и игр (просьба пользователя 26.12): отпускание клавиши задерживается и отправляется заново через SendInput. С античитами в настоящей игре не проверено.
- Настройки меняются только через `Config.Edit`: пишут и окно настроек, и сама оболочка.
- На мониторе с полноэкранной программой Dock и полоса скрываются (`Shell.IsFullscreen`). Dock возвращается, пока там открыто меню клавиши Windows (`DockModule.Call`).
- Панель задач Windows возвращается при выходе, при падении (сторожевой процесс) и по команде `--quit`.
- Окна не забирают фокус (`Native.MakeOverlay`), не попадают в Alt+Tab. Исключения: поиск, Launchpad, обзор окон (фокус нужен для клавиатуры и возвращается назад) и окно настроек (отдельный процесс, обычная программа).
- Функции включаются и выключаются на ходу (`Features`): `Start` и `Stop` модуля зовутся много раз, каждый раз с новым объектом. Работает ли функция, говорит `Features.Active(id)`, о переменах сообщает `Features.Changed`.
- Сочетания клавиш и кнопки окон остаются как в Windows (решение пользователя).
- Анимации не работают в простое: без наведения мыши нагрузка на процессор около нуля.
- Интерфейс на русском, шрифты и цвета из `Theme`. Цвет это `Tone`, пара «тёмный, светлый» (`Theme.Duo`); при смене темы панели рисуются заново. Обзор окон и Launchpad всегда тёмные. Пиксели окон считать через `MonitorInfo.Scale`.
- То, что открывается без щелчка (угол экрана), сначала зовёт `Shell.Claim`, иначе Windows не отдаст фокус.
- C# не новее 7.3, интерфейс строится кодом, без XAML. Сборка: `build.ps1`, установка: `install.ps1`.
- Файлы пользователя только в `Log.Dir` (`%LOCALAPPDATA%\MacShell\app`), рядом с программой (`Log.Home`) ничего не пишется: её папку передают другим. У проверочных сборок в `\build\` файлы лежат рядом с ними.

## Экран
- Основной монитор 2560x1440, второй справа 1920x1080, масштаб обоих близок к 100 %. Живые обои Wallpaper Engine остаются.
- Верхняя полоса 28 px на каждом мониторе, резервирует место через `AppBar`.
- Dock снизу по центру основного монитора, резервирует место через `AppBar`.

## Модули
| Файл | Класс | Что делает |
|---|---|---|
| Core.cs, Program.cs | общие | окна, мониторы, значки, панель задач, запуск |
| Dock.cs | DockModule | Dock |
| MenuBar.cs | MenuBarModule | верхняя полоса |
| QuickLook.cs | QuickLookModule | просмотр файла по пробелу |
| tools/cursors | отдельно | курсоры `.cur`/`.ani`, установка и возврат |
| Mission.cs | MissionModule | обзор всех окон, как Mission Control |
| Minimize.cs | MinimizeModule | сворачивание окна в значок Dock |
| Corners.cs | Corners | круглые углы развёрнутых окон: живые кусочки рабочего стола поверх углов |
| Gaps.cs | GapsModule | отступы у развёрнутых окон: рабочая область чуть меньше экрана |
| Genie.cs | Genie | эффект джинна при сворачивании и возврате из Dock |
| Features.cs | Config, Features, Startup, MacCursors | настройки, включение функций, автозапуск, курсоры |
| Settings.cs | SettingsWindow, OffWindow | окно настроек, запускается как `MacShell.exe --settings` |
| Apps.cs, Launchpad.cs | AppIndex, LaunchpadModule | список программ, сетка программ |
| Spotlight.cs | SpotlightModule | поиск |
| ControlCentre.cs | ControlCentre | пункт управления |
| Notes.cs | NotesModule | прячет всплывающие уведомления Windows за край экрана, центр уведомлений |
| Banner.cs | ToastReader, BannerWindow | читает уведомление Windows через UI Automation и рисует баннер |
| Start.cs | StartModule, WinKey | меню по клавише Windows, закреплённое в `start.txt` |
| Widgets.cs, DiscordLink.cs | Island, SpotifyModule, DiscordModule | островки у Dock |
| Volume.cs | AppVolume | громкость одной программы (Spotify), как в микшере Windows |
| IslandWindow.cs | IslandWindow | окошко над островком: шапка, растягивание с памятью размера, возврат в игру; от него TelegramWindow и DiscordWindow |
| DiscordWindow.cs | DiscordFaces, DiscordWindow | серверы и каналы, голос одним нажатием, переписка на странице Discord (вход пользователя по QR в этом окошке) |
| Telegram.cs, Web.cs | TelegramModule, WebView | островок и окошко чатов (WebView2), карточки сообщений |
| Switch.cs | SwitchModule, TabKey | Alt+Tab и Win+Tab |
| Network.cs, Tray.cs | сеть, TrayModule | панель сети, значки программ в полосе |
| Night.cs | Night | ночной свет Windows |
| Sound.cs | SoundBox, SoundDevices | ползунок, выключение и выбор устройства для звука и микрофона |
| Quiet.cs | Quiet | «Не беспокоить» Windows |
| Windows.cs | WindowsModule | окна как на Mac: без подсказок прилипания и встряхивания; щелчки в Dock см. `DockModule.Front` |
| Pointer.cs | Pointer, HotCornersModule | опрос мыши 50 мс (только пока нужен), активные углы |
| Spaces.cs | Spaces, MissionStrip | рабочие столы Windows (недокументированный COM, запас: сочетания клавиш), полоса столов в обзоре |
| Stage.cs | StageModule, StageScene, DesktopIcons | Stage Manager: стопка программ слева, прячет значки стола; `icons.state` возвращает их после падения |
| Text.cs | MacLine, MacText | весь текст: SF Pro с правильным расстоянием между буквами |
