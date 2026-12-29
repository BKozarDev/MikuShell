# Сборка MikuShell

Нужны Windows 11 x64, PowerShell 7, Windows PowerShell 5.1, Visual Studio Build Tools с компонентами рабочего стола .NET Framework и Windows SDK. Команды выполняются из корня проекта в PowerShell 7.

```powershell
.\build.ps1
.\tools\test-miku.ps1
.\release.ps1 -FromBuild
```

Сборка не загружает пакеты. `build.ps1` находит Roslyn и Windows.winmd, генерирует исходники с именем MikuShell в `build/base/generated` и компилирует их в `build/base/MikuShell.exe`. Шаблоны в src используют исходное пространство имён MacShell, чтобы сохранить небольшую разницу при слиянии с оригиналом. Имя продукта, папка данных, системные идентификаторы, адрес обновлений и ключ в EXE принадлежат форку. Версию задаёт первая секция [истории MikuShell](miku-changes.md).

Тесты проверяют локальный канал, события, ресурсы, сохранение настроек, рендеринг страниц и обоев. Для превью передайте `-Screenshots .\build\previews` в `test-miku.ps1`. Отдельный [тест поверхностей Windows](wallpaper.md) использует скрытые окна. Для повседневного запуска распакуйте ZIP за пределами каталогов с именем `build`, поскольку там действует изоляция тестового профиля.

## Выпуск для владельца форка

1. Проверьте новые коммиты после синхронизации. Добавьте в начало `docs/miku-changes.md` раздел с увеличенным номером версии. Выполните сборку, проверки и создание ZIP. Следующие команды используют номер версии из EXE.
2. На компьютере владельца подпишите архив. Закрытый ключ в `backup/publisher/MikuShell.key.dpapi` защищён Windows DPAPI текущего пользователя. Он исключён из Git. Сохраните резервную копию вместе со средствами восстановления профиля Windows. Не публикуйте его и не добавляйте в GitHub Actions. Открытый ключ в `assets/miku-update.pub` вшивается в EXE. После смены этого ключа старые установки не примут новые обновления автоматически.

```powershell
$version = (Get-Item .\build\base\MikuShell.exe).VersionInfo.FileVersion -replace '(\.0){1,2}$', ''
$zip = ".\build\MikuShell-$version.zip"
$manifest = ".\build\MikuShell-$version.update.json"
.\tools\sign-update.ps1 -Archive $zip
.\tests\updates\run.ps1 -Manifest $manifest
```

3. Дождитесь четырёх результатов PASS. Проверяются обновление по кнопке, установка при запуске, отказ от повреждённого архива и откат после ошибки запуска. Все четыре сценария изолированы в папке сборки. После отправки проверенного коммита в main опубликуйте стабильный релиз с двумя вложениями.

```powershell
gh release create "v$version" $zip $manifest --repo BKozarDev/MikuShell --target (git rev-parse HEAD) --title "MikuShell $version" --notes (Get-Content $manifest -Raw | ConvertFrom-Json).changes
```

Подпись защищает пакет встроенного обновления. Это отдельная проверка от Authenticode для исполняемых файлов Windows.
