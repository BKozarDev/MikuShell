# MacShell: Windows 11 в стиле macOS

Своя программа (C#, WPF, .NET Framework 4.8). Ничего не скачивается и не ставится.

## Правила
- Не встраиваться в чужие процессы, не читать чужую память, не открывать процессы с правами шире PROCESS_QUERY_LIMITED_INFORMATION. На компьютере стоит Riot Vanguard.
- Клавиатурных хуков два: быстрый просмотр (только пока активен Проводник или он сам) и `WinKey` в Start.cs. Второй стоит, пока включено меню, на своём потоке, смотрит только на клавишу Windows и работает также поверх полноэкранных программ и игр (просьба пользователя 26.12): отпускание клавиши задерживается и отправляется заново через SendInput. С античитами в настоящей игре не проверено.
- Настройки меняются только через `Config.Edit`: пишут и окно настроек, и сама оболочка.
- На мониторе с полноэкранной программой Dock и полоса скрываются (`Shell.IsFullscreen`). При открытом Launchpad на том же мониторе возвращается Dock (`DockModule.Call`) и по настройке `barOnWin` верхняя полоса. `MenuBarModule.OwnsInput` учитывает её меню, захват мыши, поиск и уведомления. Временный показ сохраняет рабочую область.
- Панель задач Windows возвращается при выходе, при падении (сторожевой процесс) и по команде `--quit`.
- Окна не забирают фокус (`Native.MakeOverlay`), не попадают в Alt+Tab. Исключения: поиск, Launchpad, обзор окон (фокус нужен для клавиатуры и возвращается назад) и окно настроек (отдельный процесс, обычная программа).
- Функции включаются и выключаются на ходу (`Features`): `Start` и `Stop` модуля зовутся много раз, каждый раз с новым объектом. Работает ли функция, говорит `Features.Active(id)`, о переменах сообщает `Features.Changed`.
- Сочетания клавиш и кнопки окон остаются как в Windows (решение пользователя).
- Dock подписывается на CompositionTarget.Rendering на время движения. Когда движение закончилось, Dock скрыт или перекрыт полноэкранным окном, подписка снимается.
- Движение Dock рассчитывается по прошедшему времени. При развороте сохраняется скорость. Для всплывающих панелей и переключателей используются короткие анимации WPF. При отключённых анимациях интерфейса Windows или высокой контрастности новые переходы сразу выставляют конечные значения.
- Launchpad при нажатии фиксирует текущее положение страниц. Для отрисовки и определения значка под курсором используется одна кривая. В фоне подготавливаются только соседи. Во время перетаскивания кэш сохраняет обе видимые страницы.
- Подготовка соседней страницы идёт на отдельном STA-потоке с собственным буфером пикселей. В работе не более одного задания. Графическое устройство и объекты композитора остаются в потоке интерфейса. Перед выводом проверяются актуальность страницы, её содержимое и состояние ввода. Скрытие Launchpad завершает работу фонового потока.
- При повторном использовании строки поиска старый результат отвязывается до привязки нового. Фоновая миниатюра обновляет только свою строку. Попадание в строку до и после нажатия должно относиться к одному результату.
- У меню приложений одна точка входа `StartModule.Toggle`. Страница, вкладка, поиск и открытая папка переносятся при смене размера. Первый запуск после 1.2.1 учитывает старые настройки `pad` и `start`. Переноса или перезаписи `start.txt` нет.
- Пока виден Dock, включённые виджеты Discord, Telegram, Spotify и Яндекс Музыки вместе проверяют процессы своего сеанса Windows в фоне. Проверка после изменения набора программ отложена на 850 мс. Резервная проверка идёт раз в 12 с. Ошибка проверки сохраняет последнее известное состояние. При нехватке места виджет продолжает получать состояние и может вернуться в компактном виде.
- Интерфейс на русском, шрифты и цвета из `Theme`. Цвет это `Tone`, пара «тёмный, светлый» (`Theme.Duo`); при смене темы панели рисуются заново. У обзора окон тёмный фон. Оба размера Launchpad учитывают тему. Пиксели окон считать через `MonitorInfo.Scale`.
- То, что открывается без щелчка (угол экрана), сначала зовёт `Shell.Claim`, иначе Windows не отдаст фокус.
- C# не новее 7.3, интерфейс строится кодом, без XAML. Сборка: `build.ps1`, установка: `install.ps1`.
- Данные пользователя и кэш обновлений хранятся в `Log.Dir` (`%LOCALAPPDATA%\MacShell\app`). В `Log.Home` установщик обновления временно создаёт рабочую копию EXE и резервные файлы. У проверочных сборок в `\build\` файлы лежат рядом с ними.

## Экран
- Основной монитор 2560x1440, второй справа 1920x1080, масштаб обоих близок к 100 %. Живые обои Wallpaper Engine остаются.
- Верхняя полоса 28 px на каждом мониторе, резервирует место через `AppBar`.
- Dock снизу по центру основного монитора, резервирует место через `AppBar`.
- При включённых отступах окно оставляет до Dock 8 px при масштабе 100 %. На дополнительном мониторе эти 8 px отсчитываются от края экрана. Высота прозрачного окна для анимаций и подписей в расчёт не входит.
- Если при скрытой панели Windows два замера подряд показывают лишнюю полосу, MacShell проверяет режим автоскрытия у Explorer. Восстановление действует, пока Dock управляет панелью Windows. При её временном показе и при выходе устаревшие ответы игнорируются. Сохранённая исходная настройка Windows остаётся прежней.

## Модули
| Файл | Класс | Что делает |
|---|---|---|
| Core.cs, Program.cs | общие | окна, мониторы, значки, панель задач, запуск |
| Motion.cs | Motion | переходы панелей, нажатия, подсветка, движение Dock |
| Core.cs | Shell, AppBar | Окно без рамки размером с монитор выравнивается только в фокусе и только при точном совпадении смещения с зарезервированными краями MacShell. После переноса проверяем геометрию заново. |
| Dock.cs, DockScreens.cs | DockModule | Один обход окон и один список закреплений. На каждом экране отдельные AppBar, масштаб и анимации. Виртуальные экраны (`CcNative.VirtualScreens`: адаптер не видеокарта, а программный драйвер) пропускаются, если такой сам не основной. Плееры и чаты стоят у основной панели, с функцией `widgetsAll` у каждой. |
| ShelfWindow.cs, ShelfBrowser.cs, ShelfCards.cs, ShelfEdit.cs | ShelfWindow | Геймпад и пейзаж входят в каждый Dock. Окно привязано к экрану вызова. Файловые наблюдатели и таймеры действуют только в открытом окне. |
| ShelfFiles.cs, ShelfArt.cs | ShelfCatalog | Данные и настройки коллекции, фоновые превью. В сетке только видимые строки и по одной с каждого края. Кэш до 64 элементов и 28 МиБ декодированных пикселей. |
| SteamFiles.cs, GameLibrary.cs | GameLibrary | Локальные манифесты, ярлыки, реестр и папки. Формат [Steam AppInfo](https://github.com/xPaw/SteamAppInfo) версий 39–42 и [протокол Epic](https://dev.epicgames.com/docs/epic-games-store/protocol-activation). |
| WallpaperEngine.cs | WallpaperEngine | Обои из локальных проектов. Команда [openWallpaper](https://help.wallpaperengine.io/en/functionality/cli.html) с индексом активного дисплея. Перед применением повторно сверяются расположение и состав экранов. |
| DesktopLayout.cs, QuickLook.cs | DesktopLayout, LookSelection | При смене рабочих областей сверяем позиции значков через IFolderView. При смене мониторов, размера значков, режима или окна Проводника и при автоупорядочивании пропускаем восстановление. Шаг сетки может измениться сам, поэтому проверяем [режим и размер значков](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-ifolderview2-getviewmodeandiconsize). |
| MenuBar.cs | MenuBarModule | верхняя полоса |
| QuickLook.cs | QuickLookModule | просмотр файла по пробелу |
| tools/cursors | отдельно | курсоры `.cur`/`.ani`, установка и возврат |
| Mission.cs | MissionModule | обзор всех окон, как Mission Control |
| Minimize.cs | MinimizeModule | сворачивание окна в значок Dock |
| Corners.cs | Corners | круглые углы развёрнутых окон: живые кусочки рабочего стола поверх углов |
| Gaps.cs | GapsModule | отступы у развёрнутых окон: рабочая область чуть меньше экрана |
| Genie.cs | Genie | эффект джинна при сворачивании и возврате из Dock |
| Features.cs | Config, Features, Startup, MacCursors | настройки, включение функций, автозапуск, курсоры |
| Settings.cs, SettingsUpdates.cs | SettingsWindow, OffWindow | обычные настройки `--settings` и вкладка «Обновления» `--updates` |
| UpdateRelease.cs, UpdateService.cs | UpdateClient, UpdateStore, UpdateService | [проверка GitHub Releases](UPDATES.md), подпись, кэш и уведомление |
| UpdateInstaller.cs | UpdateInstaller, StagedUpdate | замена файлов, подтверждение запуска и откат |
| Apps.cs, Launchpad.cs | AppIndex, PadStage, PadArt | список программ, компоновка и отрисовка сетки |
| Spotlight.cs | SpotlightModule | поиск |
| SpotRows.cs | SpotRows | общие строки результатов Spotlight и меню по клавише Windows |
| ControlCentre.cs | ControlCentre | пункт управления |
| Notes.cs | NotesModule | прячет всплывающие уведомления Windows за край экрана, центр уведомлений |
| Banner.cs | ToastReader, BannerWindow | читает уведомление Windows через UI Automation и рисует баннер |
| Start.cs | StartModule, WinKey, StartPins | сочетания клавиш и закреплённые программы в `start.txt` |
| Launcher.cs, LauncherBrowse.cs | StartWindow | оба режима Launchpad, поиск, вкладки, папки и действия |
| Widgets.cs, WidgetClients.cs, WidgetArt.cs | Island, IslandPlate, WidgetClients, WidgetArt, PlayerModule, SpotifyModule, YandexModule, DiscordModule | островки у Dock и проверка запущенных программ. У островка одно подключение к своей программе и `IslandPlate` возле каждой панели, окошко одно и открывается над той плашкой, на которую нажали |
| DevicePower.cs, PeripheralHid.cs, PowerView.cs | DevicePower, BluetoothPower, PeripheralHid, PowerView | один опрос для всех мониторов, индикация и список заряда |
| MonitorCapture.cs, SnippingTool.cs | MonitorCapture, SnippingTool | два RegisterHotKey, выбор экрана, UI Automation только для «Ножниц» |
| SpotifyWindow.cs, SpotifyLibrary.cs | SpotifyWindow, SpotifyBrowser, SpotifyDesktop, SpotifyPage | интерфейс над Dock, команды и чтение загруженной медиатеки через UI Automation |
| Volume.cs | AppVolume | громкость одной программы (Spotify или Яндекс Музыки), как в микшере Windows |
| IslandWindow.cs | IslandWindow | окошко над островком: шапка, растягивание с памятью размера, возврат в игру; от него TelegramWindow, DiscordWindow и SpotifyWindow |
| DiscordWindow.cs, DiscordRows.cs | DiscordWindow | серверы, каналы, участники и переписка через страницу Discord |
| DiscordLink.cs, DiscordVoice.cs, DiscordFaces.cs | DiscordLink, DiscordMember, DiscordFaces | локальное соединение, события голоса и загрузка аватарок в память |
| ChatLabel.cs, EmojiRaster.cs | ChatLabel, EmojiCache, EmojiRaster | подписи каналов и участников, цветные эмодзи через DirectWrite и Direct2D |
| Telegram.cs, Web.cs | TelegramModule, WebView | островок и окошко чатов (WebView2), карточки сообщений |
| Switch.cs | SwitchModule, TabKey | Alt+Tab и Win+Tab |
| Network.cs, Tray.cs | сеть, TrayModule | панель сети, значки программ в полосе |
| Night.cs | Night | ночной свет Windows |
| Sound.cs | SoundBox, SoundDevices | ползунок, выключение и выбор устройства для звука и микрофона |
| Quiet.cs | Quiet | «Не беспокоить» Windows |
| Windows.cs | WindowsModule | окна как на Mac: без подсказок прилипания и встряхивания; щелчки в Dock см. `DockModule.Front` |
| Pointer.cs | Pointer, HotCornersModule | опрос мыши 50 мс (только пока нужен), активные углы |
| Spaces.cs | Spaces, MissionStrip | рабочие столы Windows (недокументированный COM, запас: сочетания клавиш), полоса столов в обзоре |
| Stage.cs | StageModule, StageScene, DesktopIcons | Stage Manager показывает стопку программ слева. Восстановление по `icons.state` нужно только после сбоя версий до 1.6. |
| Text.cs | MacLine, MacText | весь текст: SF Pro с правильным расстоянием между буквами |
