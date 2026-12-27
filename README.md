# MacShell

Windows 11 в стиле macOS: Dock, верхняя полоса, пункт управления, поиск, Launchpad, обзор окон, меню по клавише Windows, уведомления, курсоры и виджеты Spotify, Telegram и Discord. Каждую функцию можно выключить.

Своя программа на C# (WPF, .NET Framework 4.8), один файл без установки. Проверялась на одном компьютере, при масштабе экрана 100 %.

- Готовая программа: раздел Releases. Как пользоваться: [docs/friend.txt](docs/friend.txt)
- Что менялось: [CHANGELOG.md](CHANGELOG.md)
- Техническое задание: [docs/TZ.md](docs/TZ.md), устройство и правила: [docs/DESIGN.md](docs/DESIGN.md)

## Папки

| Где | Что |
|---|---|
| `E:\MacShell\Program` | готовая программа, её можно передать |
| `E:\MacShell\Project` | этот проект |
| `%LOCALAPPDATA%\MacShell\app` | настройки, входы, журнал пользователя |
| `src`, `cursors`, `tools` | код, курсоры, их генератор |
| `tests` | проверки на экране, рассчитаны на этот компьютер |
| `build`, `backup` | сборки и прежние версии, в git не попадают |

## Новая версия

1. Номер в `src/Settings.cs` (`AssemblyVersion`) и запись в `CHANGELOG.md`.
2. `build.ps1` собирает в `build\base` (нужны Visual Studio Build Tools 2022 и Windows SDK 22621).
3. `install.ps1` сохраняет прежнюю версию, ставит новую в `Program` и запускает.
4. `release.ps1` делает архив для Releases.
