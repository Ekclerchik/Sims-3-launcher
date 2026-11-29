# TS3FixLauncher

Портативный лаунчер для The Sims 3: один `TS3FixLauncher.exe`

## Старт

1. Запустить exe, проверить папки **игра / пользователь** 
2. Нажать **«Играть»**.
3. **«Лог»** в шапке открывает `TS3FixLauncher.log`: что лаунчер изменил и нашёл за запуск.

Версия берётся из `skuversion.txt` → `code_version.txt` → таймстемпа `TS3W.exe`. 

**Поддерживаются**:
- Steam 1.67.2.024037 
- репак 1.67.2.024002
- EA App 1.69.47.024017.

![Интерфейс лаунчера](images/intreface.png)

## Галочки

- **Плавный мир** (вкл) — 480 тиков, `AdaptiveWait`, карта без блокировки, быстрая догрузка лотов, лимит 120 FPS, исправленные `.world` из `resources\Worlds`, `highdetaillots` из ini.
- **Снять лимит FPS** — приоритетнее «Плавного мира»: `frameRateLimit = 0`. Иначе 120 при «Плавном мире», 60 без него; неактивное окно без лимита.
- **Детали и свет** — патчи качества (свет, тени, анимации, текстуры симов). Разрешение не трогает.
- **Больше разрешение** — только добавляет разрешения в настройки графики (1440p/4K/5K/6K); для 4K задай `Resolution=3840x2160` в ini и включи Tiny UI.
- **Экономная графика** — минимум текстур, света, эффектов, ландшафта; перебивает «Детали и свет».
- **Крупный интерфейс** — Tiny UI Fix 1.5.3, масштаб `UIScale=1.25` (1–3) в ini.
- **DXVK** — DX9 → Vulkan;

Скрытые настройки в `TS3FixLauncher.ini`: `LotVisibility / LotStreamingSettings / ObjectsPerLot / LotLoadDelayMs / HighDetailLots = 1 / 1 / 8 / 8 / 6`. Диапазоны: 1–64, 0–500 мс, 1–8.

## Что делается при «Играть»

- Бэкап в `Backups\<дата>` (сейвы, `Options.ini`, логи вылетов, меняемые файлы); хранятся 5 последних.
- В `Game\Bin`: S3SS `.asi`, ASI-загрузчик, DXVK; на `TS3.exe`/`TS3W.exe` ставится LAA (4 ГБ).
- `S3SS.toml`: 12 патчей ядра, патчи качества, `SmoothPatchPrecise` , `LotStreamingOptimizations` (`mapViewBlocker=false`, `visibilityOverride`, `streamingSettings`, `objectsPerLot`, `delayMs`, `cameraSpeedThreshold=5.0`), `ResolutionSpoofer` только с «Больше разрешение». Выключены `MirrorSettings`, `SmoothPatchClassic`, `WorldCacheSizePatch`, `UncompressedLotTexturesPatch`.
- `Options.ini`: телеметрия/магазин/сеть выключены; `highdetaillots` из ini и `enableobjecthiding=1` вместо `maxactivelots`; разрешение и частота монитора из `EnumDisplaySettings`; без рамки → `fullscreen=0`. `GraphicsCards.sgr` не трогается. С DXVK `lastdevice=0;10de;1080;65535`, без DXVK ключ удаляется.
- `ld_SmoothPatch.package` ставится всегда (CAS, Create-A-Style, стройка); из `resources\NRaas` ставятся `.package` из архивов Overwatch/ErrorTrap, если они там есть.
- Патченные `.world` из `resources\Worlds` (Sunset Valley; Isla Paradiso только с EP10): оригинал в бэкап, возврат по истории бэкапов при выключении галочки.
- Кэши чистятся только после нового `xcpt*.txt`; в лог попадает реальный результат из `S3SS_LOG.txt`.

Внутри exe как ресурсы: `Sims3SettingsSetter.asi` 1.6.3, `wininet.dll` (Ultimate ASI Loader), `d3d9.dll` (DXVK 3.1.1), `ld_SmoothPatch.package`. Копии — в `resources\`. Наш `.asi` **пересобран**: снят запрет `Unknown` в `IsVersionSupported()`, поэтому патчи с проверенными сигнатурами пробуют работать и на незнакомой версии игры; текст предупреждения в логе тоже наш.

## Если падает

В `TS3FixLauncher.ini`: `SafeMode=1..4` — последовательно отключает S3SS/ASI+TinyUI, DXVK, SmoothPatch+`.world`, LAA+`Options.ini`+кэши.

## Сборка и проверки

- `build.bat /nolaunch` — собрать корневой exe из `source\*.cs` (`csc.exe` .NET Framework 4.0.30319, без интернета). `build.bat --check` — с аргументом.
- F5 из VS Code: нужен .NET SDK 8+, сборка идёт без NuGet в `source\bin\Debug\net48\`.
- `TS3FixLauncher.exe --check` → `tests\TS3Fix_check.txt`: пути, версия, DLC, файлы.
- `TS3FixLauncher.exe --selftest` → `tests\TS3Fix_selftest.txt`: проверки TOML, FPS/тиков, LOD, `highdetaillots`, `lastdevice`, разрешения, `.world`, SafeMode и кэшей.
