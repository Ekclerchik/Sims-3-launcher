# sims3 launcher — что это и как работает

Один переносимый `TS3FixLauncher.exe` для The Sims 3. Установщик не нужен: патчи применяются заново при каждом нажатии «Играть».

## Требования

- Windows с .NET Framework 4.x (Win10/11 — уже встроен).
- Установленная легальная игра: Steam, розница или EA App.
- Права на запись в папку игры и в `Документы\Electronic Arts\The Sims 3`.
- Для DXVK — Vulkan-драйвер видеокарты. Если его нет, сними галочку `DXVK`.
- Для «крупного интерфейса» — PowerShell 5.1 и .NET 4.7.1+ (в Win10/11 уже есть); первая генерация пакета занимает до нескольких минут.

exe можно положить куда угодно, но **не в `Program Files`** — рядом создаются `TS3FixLauncher.ini` и папка `Backups`. Windows может ругаться на неподписанный файл: «Подробнее» → «Запустить всё равно».

## Как пользоваться

1. Запустить exe.
2. Проверить папки: **игра**, **пользователь**, **сейвы**, **бэкапы**. У каждой строки одна кнопка **«...»**: открыть папку в Проводнике; у первых двух там же пункт «выбрать...». Первые две папки находятся автоматически.
3. Нажать зелёную кнопку **«Играть»**: всё применяется само и игра сразу запускается.

Тема берётся из Windows при запуске: тёмная или светлая — как у системы (`AppsUseLightTheme`).

Окно простое: сверху короткий статус и кнопка **«лог»**, две ровные группы `папки` и `настройки`, внизу одна зелёная кнопка **«Играть»** и строка результата. Лишних кнопок и подсказок на экране нет — подробности видны по наведению курсора.

Вид обновлён без тяжёлых библиотек: группы рисуются плоскими панелями с тонкой рамкой вместо «утюга» Windows, кнопка **«Играть»** — скруглённая с подсветкой при наведении, все таблицы и сама форма двойной буферизованы (меньше мерцания). Это обычный WinForms + `System.Drawing`: ни WPF, ни картинок, ни дополнительных DLL, потребление памяти не выросло.

- **статус** — например `версия: Steam 1.67.2.024037 — всё готово`. Зелёный — версия распознана, красный — версия неизвестна, но включены патчи по сигнатурам, серый — папка игры не выбрана. Наведение показывает полный список включённых патчей по именам;
- **результат** — зелёное «патчи применены, игра запущена» или красная **ОШИБКА** с текстом проблемы. Ошибка дублируется окном Windows.

Кнопка **«лог»** открывает `TS3FixLauncher.log` в Блокноте. Если файла ещё нет, он создаётся с пометкой «лог пока пуст»; если открыть не удалось, причина пишется в строке результата. Туда попадает дата, пути, версия, полный перечень включённых патчей и всё, что лаунчер сделал за запуск. Файл перезаписывается при каждом нажатии **«Играть»** и лежит рядом с exe.

Подсказки при наведении есть у всех строк и кнопок, включая статус (там полный список патчей). Чекбокс теперь рисуется целиком своим кодом: скруглённый квадрат с чёрной галочкой, подпись — отдельная, светлая в тёмной теме. Кнопки `...` во всех строках папок имеют фиксированный размер 28×22, поэтому последняя строка не отличается от остальных.

Номер версии берётся из `Game\Bin\skuversion.txt` (если его нет — из `code_version.txt`, затем из известного таймстемпа). Версия также пишется в отчёт `--check`.

## Что лежит внутри exe

Внедрено как ресурсы, извлекается при каждом запуске:

| Ресурс | Размер | Куда кладётся |
|---|---|---|
| `Sims3SettingsSetter.asi` 1.6.3 | 1,6 МБ | `Game\Bin` |
| `wininet.dll` (Ultimate ASI Loader) | 8,8 МБ | `Game\Bin` |
| `d3d9.dll` (DXVK 3.1.1) | 7,9 МБ | `Game\Bin` |
| `ld_SmoothPatch.package` | 46 КБ | `Mods\Packages` |

Копии этих файлов для пересборки лежат в `resources\`.

## Структура папки

```
Sims-3 launcher/
├─ TS3FixLauncher.exe   готовый лаунчер — можно кидать только его
├─ TS3FixLauncher.ini   настройки (создаётся сам)
├─ TS3FixLauncher.log   лог последнего запуска (создаётся сам)
├─ README.md            этот файл
├─ build.bat            собрать из source\Launcher.cs и открыть лаунчер
├─ Backups\             бэкапы сейвов и изменённых файлов
├─ resources\           бинарники для пересборки exe
├─ source\              Launcher.cs, TS3FixLauncher.csproj, S3SS (patchsrc\, S3SS\)
├─ tools\               вспомогательные скрипты (python\, screens.ps1)
└─ tests\               SelfTest\, SelfTestUnknown\, отчёты --check/--selftest
```

Другу достаточно одного `TS3FixLauncher.exe`: остальные папки нужны только для разработки.

Если игра падает сразу после запуска (код `0xC0000409` в логе), добавь в `TS3FixLauncher.ini` строку `SafeMode=1` и поднимай уровень, пока не найдёшь виновника:

| Уровень | Что отключается сверх предыдущего |
|---|---|
| `1` | `.asi`, ASI-загрузчик, `S3SS.toml`, сгенерированный `tiny-ui-fix.package` |
| `2` | ещё DXVK |
| `3` | ещё `ld_SmoothPatch.package` (уже установленный пакет из `Mods\Packages` убери вручную) |
| `4` | ещё LAA, `Options.ini` и `GraphicsCards.sgr` — остаются только бэкап и запуск |

Если падает даже на `SafeMode=4`, проблема в самом репаке или железе ноута, а не в лаунчере. В лог автоматически попадают первые строки свежего `xcpt*.txt`.

### Пересборка

Из корня папки лаунчера:

```
C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe /nologo /target:winexe /out:TS3FixLauncher.exe /resource:resources\Sims3SettingsSetter.asi,TS3Fix.Sims3SettingsSetter.asi /resource:resources\wininet.dll,TS3Fix.wininet.dll /resource:resources\d3d9.dll,TS3Fix.d3d9.dll /resource:resources\ld_SmoothPatch.package,TS3Fix.ld_SmoothPatch.package /resource:resources\tiny-ui-fix-for-ts3.zip,TS3Fix.TinyUI.zip /resource:resources\s3pi.zip,TS3Fix.DBPF.zip /r:System.Windows.Forms.dll /r:System.Drawing.dll source\Launcher.cs
```

Проще всего: двойной клик по `build.bat` — он соберёт exe из `source\Launcher.cs` и сразу откроет его. С аргументами работает так же: `build.bat --check`.

### Пересборка S3SS `.asi`

Нужны Visual Studio Build Tools 2022 (C++ toolset v143), Windows 10 SDK и `vcpkg`. Исходник лежит в `C:\Users\Ekcle\AppData\Local\Temp\opencode\s3ss-full`, vcpkg — в `C:\Users\Ekcle\AppData\Local\Temp\opencode\vcpkg`. Готовый скрипт: `tools\build_s3ss.bat`. Он ставит зависимости `imgui`, `detours`, `mimalloc`, `tomlplusplus` через `x86-windows-static` и собирает `Release\Sims3SettingsSetter.asi`. После этого бинарник копируется в `resources\` и пересобирается сам лаунчер — другу по-прежнему уходит только exe.

Сейчас в `resources\` лежит **пересобранный** `.asi` 1.6.3: в `patch_system.h` снят жёсткий запрет `Unknown` в `IsVersionSupported()`, поэтому патчи с проверенными сигнатурами пробуют примениться и на незнакомой версии. В `dllmain.cpp` изменён текст предупреждения в логе. Исходный `.asi` сохранён во временной папке как `Sims3SettingsSetter.asi.old`.

### Запуск из IDE (F5)

1. Доустанови **.NET SDK** (8 или новее) с https://dotnet.microsoft.com/download. Сейчас на машине SDK нет, поэтому VS Code и ругается.
2. Открой в VS Code **папку лаунчера целиком** (`File` → `Open Folder`), затем `source\TS3FixLauncher.csproj`.
3. Нажми F5 — проект собирается **без интернета**: вместо NuGet-пакета он использует локальные сборки `C:\Windows\Microsoft.NET\Framework\v4.0.30319` через `FrameworkPathOverride`. Проверено: `dotnet build` проходит и `--check` в получившемся exe работает.
4. С аргументами можно из терминала: `dotnet run --project source\TS3FixLauncher.csproj -- --check`.

Сборка из IDE идёт в `source\bin\Debug\net48\` — это отдельный exe для отладки, он не перезаписывает рабочий `TS3FixLauncher.exe` в корне. В нём свои `TS3FixLauncher.ini` и `Backups` рядом.

### Про ошибки VS Code

`No .NET SDKs were found` / `Error while calling hostfxr function hostfxr_resolve_sdk2` / `Debugging C# files without a project is only supported for .NET 10+` — всё это до установки SDK. На сам рабочий exe не влияет: `csc.exe` из `C:\Windows\Microsoft.NET\Framework\v4.0.30319` работает без SDK.

## Что происходит при нажатии «Играть»

1. **Поиск и диагностика.** Ищется корень игры и папка пользователя, определяется версия по таймстемпу `TS3W.exe`, выводится список DLC. Кроме стандартных путей Steam/EA проверяются реестр и папки `Games\*The Sims 3*`, включая `Games\The Sims 3 The Complete Collection\The Sims 3`.
2. **Бэкап.** В `Backups\<дата_время>` копируются `saves`, `Options.ini`, `xcpt*.txt`, `S3SS_LOG.txt`. Перед изменением копируются также `S3SS.toml`, `GraphicsCards.sgr`, `resource.cfg` и `.exe` (до LAA). Хранятся последние 5 копий.
3. **Установка бинарников.** В `Game\Bin` кладутся `.asi`, загрузчик и (по галочке) DXVK.
4. **Large Address Aware.** В PE-заголовок `TS3.exe` / `TS3W.exe` ставится бит 4 ГБ (оригинал сохраняется в бэкапе).
5. **`S3SS.toml`.** Перезаписывается каждый запуск:
   - ядро: `RefPackDecompressor`, `Mimalloc`, `OversizedThreadStackFix`, `CPUOptimization`, `CreateFileRandomAccess`, `TimerOptimization`, `StartupWarningDialogFix`, `ExpandedCrashLogs`, `StoreFeaturedItemsDisablePatch`, `LotStreamingOptimizations`, `GCFinalizeThrottle`, `GCTryToCollect`;
   - качество (галочка «детали и свет»): `AnimationBlendPatch`, `BradyBunchBegone`, `GCStopWorld`, `LightingQualityPatch`, `SplitLevelLightingFix`, `UncompressedLotTexturesPatch`, `UncompressedSimTexturesPatch`;
   - `SmoothPatchPrecise` с `frameRateLimit = 60` (или `0` при «снять лимит FPS») и `tickRateLimit = 480` (или `960` при «ровнее на 2× скорости»);
   - `ResolutionSpoofer` — только при «больше пикселей (4K)»;
   - выключены намеренно: `AdaptiveWait`, `MirrorSettings`, `SmoothPatchClassic`, `WorldCacheSizePatch`;
   - QoL: монитор памяти (порог 3,5 ГБ), безрамочный режим, шрифт 1.0; при DXVK оверлей S3SS отключается.
6. **`Options.ini`.** Отключаются телеметрия, магазин, сетевые уведомления; `maxactivelots = 1`, `simwhileminimized = 0`, `generalreflections = 0`; пишется родное разрешение монитора (переопределяется строкой `Resolution=1920x1080` в ini лаунчера); при `без рамки` — `fullscreen = 0`; при «экономная графика» — низкие текстуры, свет, эффекты, ландшафт.
7. **Видеокарта.** Если карта не распознана игрой, в `GraphicsCards.sgr` добавляется строка-алиас: NVIDIA → `GeForce GTX 580`, AMD → `Radeon HD 7970`, Intel → `Mobile SandyBridge GT2`. Оригинал файла копируется в бэкап.
8. **Smooth Patch package.** `ld_SmoothPatch.package` кладётся в `Mods\Packages`; при отсутствии создаётся `Mods\resource.cfg` с `packedfile Packages/*.package`. Ускоряет CAS, одежду и строительство.
9. **Кэши.** Удаляются **только если появился новый `xcpt*.txt`** (после вылета), с копиями в бэкап. Отметка — `TS3Fix_last_clean.txt` в папке пользователя. Плановой чистки нет: кэш ускоряет загрузку, пока моды не меняются.
10. **Отчёт.** В папке пользователя перезаписывается `TS3Fix_что_сделано.txt`.
11. **Запуск.** Если игра из Steam — `steam.exe -applaunch 47890`, иначе напрямую `TS3W.exe` / `TS3.exe` с рабочей папкой `Game\Bin` (без оболочки Windows). Если процесс выходит в первые 2 секунды, в лог пишется его код и подсказка снять галочку `DXVK`.

## Поддерживаемые версии

| Издание | Таймстемп |
|---|---|
| Steam 1.67.2.024037 | `0x52DEC247` |
| Розница 1.67.2.024002 | `0x52D872DA` |
| EA App 1.69.47.024017 | `0x6707155C` |

EA App 1.69.43 (`0x568D4BAC`) и неизвестные `.exe` переводятся в **режим патчей по сигнатурам**: включаются только 16 патчей, у которых в исходнике есть проверенный `.pattern` с валидацией байтов. Адресные патчи (`Mimalloc`, `CPUOptimization`, `LightingQualityPatch`, `TimerOptimization`, `AdaptiveWait`, `ResolutionSpoofer`, `SmoothPatchClassic`) остаются выключенными. DXVK, LAA, без рамки, бэкапы и `ld_SmoothPatch.package` работают как обычно. Изменённые/пиратские `.exe` не поддерживаются.

## Галочки

- `DXVK (Vulkan)` — слой, который переводит вызовы DirectX 9 игры в Vulkan. Это не мод и не изменение игры: просто другой «мост» к видеокарте. Часто даёт меньше просадок и более ровный фреймтайм на современных картах; требует поддержки Vulkan. Если игра не стартует или появляются артефакты — сними галочку.
- `без рамки` — игра на весь экран без рамки.
- `бэкап сейвов` — копировать сейвы и меняемые файлы, хранится 5 последних копий.
- `снять лимит FPS` — убрать лимит 60 FPS, тикрейт остаётся 480.
- `детали и свет` — **качество, а не размер**: несжатые текстуры, свет, тени, плавные анимации. Разрешение экрана не меняется; чуть тяжелее.
- `больше пикселей (4K)` — **размер, а не детали**: добавляет 1440p/4K/5K/6K. Картинка резче, но нагрузка больше. Для реального 4K задай `Resolution=3840x2160` в `TS3FixLauncher.ini`; **без Tiny UI Fix интерфейс станет мелким**.
- `экономная графика` — минимум текстур, света, эффектов и ландшафта; перебивает «детали и свет».
- `ровнее на 2× скорости` — **не 2K и не разрешение**: игра обновляет мир 960 раз в секунду вместо 480, поэтому реже фризит при ускорении времени ×2.
- `крупный интерфейс` — встроенный Tiny UI Fix 1.5.3: при первом запуске лаунчер сам создаст `Mods\TinyUIFix\tiny-ui-fix.package` под твою версию игры и активные моды. Масштаб задаётся строкой `UIScale=1.25` в `TS3FixLauncher.ini` (от 1 до 3); при `UIScale=1` галочка фактически выключена. Пакет пересоздаётся, только если изменились игра, масштаб или моды. При выключенной галочке пакет удаляется.

Галочки «запустить игру» больше нет: кнопка **«Играть»** всегда применяет настройки и запускает игру.

## Командная строка

- `TS3FixLauncher.exe --check` → `tests\TS3Fix_check.txt`: пути, версия, DLC, наличие файлов.
- `TS3FixLauncher.exe --selftest` → `tests\TS3Fix_selftest.txt`: проверка применения на временных папках.

Оба режима ничего не меняют в реальной игре.

## Чего в exe нет

- NRaas Overwatch / ErrorTrap (официальный источник отдаёт 403; можно добавить, если прислать `.package`).
- `WorldCacheSizePatch`, `MirrorSettings`, `AdaptiveWait` — сознательно выключены.
- Любой поддержки пиратских/изменённых `.exe`.
- Записи в AppData — лаунчер работает только рядом с собой, в папке игры и в папке пользователя.

## Источники

- github.com/sims3fiend/Sims3SettingsSetter
- github.com/ThirteenAG/Ultimate-ASI-Loader
- github.com/doitsujin/dxvk
- modthesims.info/d/658759 (Smooth Patch .package)
- github.com/just-harry/tiny-ui-fix-for-ts3 (BSL-1.0)
- sourceforge.net/projects/s3pi (S3PI,	for генерации `.package`)
