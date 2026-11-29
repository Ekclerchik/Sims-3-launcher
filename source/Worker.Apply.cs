using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TS3Fix
{
    internal static partial class Worker
    {
        public delegate void Logger(string s);

        public static void Apply(Settings cfg, Logger log)
        {
            Apply(cfg, log, CancellationToken.None);
        }

        public static void Apply(Settings cfg, Logger log, CancellationToken token)
        {
            Apply(cfg, log, null, null, token);
        }

        // backupRootOverride/workDirOverride are used by --selftest so it cannot
        // touch the real Backups or TinyUIFix signature.
        public static void Apply(Settings cfg, Logger log, string backupRootOverride, string workDirOverride = null, CancellationToken token = default(CancellationToken))
        {
            ThrowIfCanceled(token, log, "старт");
            // The GUI can save Game\Bin as GamePath; accept it everywhere.
            string game = Detector.NormalizeGameRoot(cfg.GamePath) ?? cfg.GamePath;
            string user = cfg.UserPath;
            if (string.IsNullOrEmpty(game) || !Directory.Exists(Path.Combine(game, "Game", "Bin")))
                throw new Exception("Папка игры не найдена или неверная: " + game);
            if (string.IsNullOrEmpty(user) || !Directory.Exists(user))
                throw new Exception("Папка пользователя не найдена: " + user);

            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string backupRoot = backupRootOverride ?? (cfg.Backup ? Paths.BackupRoot(stamp) : null);
            bool realBackup = backupRootOverride == null;
            string gameBin = Path.Combine(game, "Game", "Bin");
            Detector.Flavor flavor = Detector.GetFlavor(game);

            log("Игра: " + game);
            log("Пользователь: " + user);
            log("Версия: " + Detector.VersionDetail(game));
            log("DLC: " + Detector.ListPacks(game));

            ThrowIfCanceled(token, log, "бэкап");
            if (!string.IsNullOrEmpty(backupRoot))
            {
                Directory.CreateDirectory(backupRoot);
                if (realBackup) PruneBackups(Paths.BackupDir, 5);

                string saves = Path.Combine(user, "saves");
                if (Directory.Exists(saves))
                {
                    CopyDir(saves, Path.Combine(backupRoot, "saves"), token, log);
                    log("Бэкап сейвов создан: " + Path.Combine(backupRoot, "saves"));
                }
                else log("Папка saves не найдена, бэкап пропущен");
                ThrowIfCanceled(token, log, "бэкап Options.ini и логов");
                if (File.Exists(Path.Combine(user, "Options.ini")))
                    File.Copy(Path.Combine(user, "Options.ini"), Path.Combine(backupRoot, "Options.ini"), true);
                CollectCrashLogs(user, backupRoot, log);
            }
            else log("Бэкап сейвов выключен в настройках");

            // Show the last real crash once, before the cache cleanup marker moves.
            ThrowIfCanceled(token, log, "сбор логов вылетов");
            LogLastCrash(user, log);

            if (cfg.SafeMode > 0) log("SafeMode уровень " + cfg.SafeMode);

            log("Установка патчей в Game\\Bin:");
            if (cfg.SafeMode >= 1)
            {
                log("  SafeMode: S3SS и ASI-загрузчик не устанавливаются");
                RemoveInstalled(Path.Combine(gameBin, "Sims3SettingsSetter.asi"), backupRoot, "S3SS", log);
                RemoveInstalled(Path.Combine(gameBin, "wininet.dll"), backupRoot, "ASI-загрузчик", log);
            }
            else
            {
                Extract("TS3Fix.Sims3SettingsSetter.asi", Path.Combine(gameBin, "Sims3SettingsSetter.asi"), log);
                Extract("TS3Fix.wininet.dll", Path.Combine(gameBin, "wininet.dll"), log);
            }
            if (cfg.Dxvk && cfg.SafeMode < 2)
                Extract("TS3Fix.d3d9.dll", Path.Combine(gameBin, "d3d9.dll"), log);
            else
            {
                log("  DXVK не ставится (галочка или SafeMode >= 2)");
                RemoveInstalled(Path.Combine(gameBin, "d3d9.dll"), backupRoot, "DXVK", log);
            }

            ThrowIfCanceled(token, log, "установка компонентов в Game\\Bin");
            log("Память (4 ГБ):");
            if (cfg.SafeMode >= 4)
                log("  SafeMode 4: LAA не трогается");
            else
            {
                EnsureLaa(Path.Combine(gameBin, "TS3.exe"), backupRoot, log);
                EnsureLaa(Path.Combine(gameBin, "TS3W.exe"), backupRoot, log);
            }

            ThrowIfCanceled(token, log, "проверка Large Address Aware");
            string s3ssDir = Path.Combine(user, "S3SS");
            Directory.CreateDirectory(s3ssDir);
            string toml = Path.Combine(s3ssDir, "S3SS.toml");
            if (cfg.SafeMode >= 1)
                log("SafeMode: S3SS.toml не меняется");
            else
            {
                if (File.Exists(toml) && !string.IsNullOrEmpty(backupRoot))
                    File.Copy(toml, Path.Combine(backupRoot, "S3SS.toml"), true);
                File.WriteAllText(toml, Toml(cfg.Dxvk, cfg.Borderless, cfg.UnlockFps, cfg.Quality, cfg.Supersample, cfg.Economy, cfg.SmoothCamera, flavor,
                    cfg.LotVisibility, cfg.ObjectsPerLot, cfg.LotLoadDelayMs, cfg.LotStreamingSettings), new UTF8Encoding(false));
                log("Настройки S3SS записаны (патчи включены при каждом запуске)");
            }

            if (cfg.SafeMode >= 4)
                log("SafeMode 4: Options.ini не трогается");
            else
            {
                // DXVK is only installed with this combination; pass the same
                // condition so lastdevice never points at the virtual adapter
                // when d3d9.dll has been removed by SafeMode or the checkbox.
                UpdateOptions(user, cfg.Borderless, cfg.Resolution, cfg.Economy, cfg.Dxvk && cfg.SafeMode < 2, cfg.HighDetailLots, log);
                // GraphicsCards.sgr is deliberately left alone. Adding a card with a
                // generic alias ("GeForce GTX 580") duplicates an existing alias; the
                // game then resolves it to the old device ID, reports driver 65535 and
                // falls back to DefaultResolution 1024,768 on exit.
            }
            // Upstream S3SS explicitly recommends keeping the original Smooth Patch
            // package: the ASI handles frame/tick pacing, while the package fixes
            // CAS clothes loading, Create-A-Style and Build/Buy catalogue lag.
            ThrowIfCanceled(token, log, "настройки Options.ini и S3SS.toml");
            bool smoothPatchInstalled = false;
            if (cfg.SafeMode >= 3)
            {
                log("SafeMode: ld_SmoothPatch.package не ставится");
                RemoveInstalled(Path.Combine(user, "Mods", "Packages", "ld_SmoothPatch.package"), backupRoot, "Smooth Patch", log);
            }
            else
            {
                log("Пакет Smooth Patch (CAS, одежда, стройка):");
                EnsureSmoothPatchPackage(user, backupRoot, log);
                smoothPatchInstalled = true;
            }

            int nraas = cfg.SafeMode < 1 ? EnsureOptionalMods(cfg, backupRoot, log) : 0;
            int nraasRemoved = cfg.SafeMode >= 1 ? RemoveInstalledOptionalMods(cfg, backupRoot, log) : 0;

            ThrowIfCanceled(token, log, "установка модов");
            bool worldFixed = false;
            // Restores must search the backup history, not just the run root
            // created above. If the user disabled backups for this run, pass
            // the main Backups dir so a stock world from an earlier run can
            // still be found.
            string restoreRoot = string.IsNullOrEmpty(backupRoot) ? Paths.BackupDir : backupRoot;
            if (cfg.SafeMode >= 4)
                log("SafeMode 4: файлы .world не трогаются");
            else if (!cfg.SmoothCamera)
            {
                if (RestoreFixedWorlds(game, restoreRoot, log)) log("Плавный мир выключен — возвращён стоковый .world");
            }
            else if (cfg.SafeMode < 3)
                worldFixed = EnsureFixedWorlds(game, backupRoot, log);
            else if (RestoreFixedWorlds(game, restoreRoot, log))
                log("SafeMode 3: возвращены стоковые .world");
            else log("SafeMode: исправленные .world не ставились");

            ThrowIfCanceled(token, log, "подмена .world");
            bool cleaned = false;
            if (cfg.SafeMode >= 4)
                log("SafeMode 4: кэши не трогаются");
            else
            {
                cleaned = NeedCacheClean(user);
                if (cleaned)
                {
                    string[] caches = { "CASPartCache.package", "compositorCache.package", "scriptCache.package", "simCompositorCache.package", "socialCache.package" };
                    int n = 0;
                    foreach (string c in caches)
                    {
                        string p = Path.Combine(user, c);
                        if (!File.Exists(p)) continue;
                        if (!string.IsNullOrEmpty(backupRoot))
                            File.Copy(p, Path.Combine(backupRoot, c), true);
                        File.Delete(p);
                        n++;
                    }
                    File.WriteAllText(CleanMarker(user), DateTime.Now.ToString("O", CultureInfo.InvariantCulture), new UTF8Encoding(false));
                    log("Кэшей удалено: " + n + (string.IsNullOrEmpty(backupRoot) ? "" : " (копии в бэкапе)"));
                }
            }

            ThrowIfCanceled(token, log, "очистка кэшей");
            EnsureTinyUi(cfg, log, workDirOverride, token);
            ThrowIfCanceled(token, log, "Tiny UI Fix");

            string s3ss = S3ssStatus(user);
            log(s3ss);

            string readme = Path.Combine(user, "TS3Fix_что_сделано.txt");
            bool supported = flavor == Detector.Flavor.Steam || flavor == Detector.Flavor.Retail || flavor == Detector.Flavor.EA;
            var report = new StringBuilder();
            report.AppendLine("Лаунчер TS3Fix применил:");
            report.AppendLine("- версия игры: " + Detector.VersionDetail(game));
            report.AppendLine("- режим: SafeMode " + cfg.SafeMode + (cfg.SafeMode == 0 ? " (все компоненты)" : " (часть компонентов отключена)"));
            if (cfg.SafeMode >= 1)
                report.AppendLine("- S3SS и Ultimate ASI Loader: не установлены/удалены");
            else
                report.AppendLine("- Sims3SettingsSetter 1.6.3 (" + (supported ? "патчи включены" : "только патчи по сигнатурам") + ") и Ultimate ASI Loader (wininet.dll)");
            if (cfg.Dxvk && cfg.SafeMode < 2) report.AppendLine("- DXVK 3.1.1 (DX9 -> Vulkan)");
            else report.AppendLine("- DXVK: не установлен/удалён");
            if (cfg.SafeMode < 4) report.AppendLine("- Large Address Aware проверен для TS3.exe / TS3W.exe");
            else report.AppendLine("- Large Address Aware: не трогался");
            if (cfg.SafeMode < 4) report.AppendLine("- Options.ini: настройки применены" +
                (string.IsNullOrEmpty(backupRoot) ? "" : " (копия в бэкапе)") + "; GraphicsCards.sgr не трогается");
            else report.AppendLine("- Options.ini и GraphicsCards.sgr: не трогались");
            if (cfg.SafeMode < 1 && cfg.Quality && !cfg.Economy) report.AppendLine("- патчи качества: текстуры, свет, анимации");
            if (cfg.SafeMode < 1 && cfg.Supersample) report.AppendLine("- ResolutionSpoofer: суперсэмплинг 1440p/4K/5K/6K (нужен Tiny UI Fix для размера интерфейса)");
            double reportScale = Worker.UiScaleForScreen(cfg);
            if (cfg.TinyUI && cfg.SafeMode == 0 && reportScale > 1.001)
            {
                report.AppendLine("- Tiny UI Fix 1.5.3: масштаб интерфейса " + reportScale.ToString("R", CultureInfo.InvariantCulture) +
                    (reportScale < cfg.UIScale - 0.001 ? " (ограничен разрешением экрана, запрошено " + cfg.UIScale.ToString("R", CultureInfo.InvariantCulture) + ")" : "") +
                    " (Mods\\TinyUIFix\\tiny-ui-fix.package)");
            }
            if (cfg.Economy && cfg.SafeMode < 4) report.AppendLine("- эконом-графика в Options.ini (слабый ноут)");
            if (cfg.SmoothCamera && cfg.SafeMode < 1)
                report.AppendLine("- плавный мир: " + (cfg.UnlockFps ? "без лимита FPS" : "120 FPS") + ", 480 тиков, AdaptiveWait, лоты грузятся по " + cfg.ObjectsPerLot.ToString(CultureInfo.InvariantCulture) + " объекта каждые " + cfg.LotLoadDelayMs.ToString(CultureInfo.InvariantCulture) + " мс" + (worldFixed ? ", исправленные .world" : ""));
            if (smoothPatchInstalled) report.AppendLine("- ld_SmoothPatch.package в Mods\\Packages (CAS, одежда, стройка; ставится и вместе с S3SS — рекомендация автора S3SS)");
            else report.AppendLine("- ld_SmoothPatch.package: не установлен/удалён (SafeMode)");
            if (nraas > 0) report.AppendLine("- NRaas: пакетов из resources\\NRaas установлено " + nraas + " (Overwatch/ErrorTrap)");
            if (nraasRemoved > 0) report.AppendLine("- NRaas: пакетов удалено из Mods\\Packages (SafeMode): " + nraasRemoved);
            if (worldFixed) report.AppendLine("- исправленные .world: Sunset Valley / IslaParadiso" +
                (string.IsNullOrEmpty(backupRoot) ? "" : " (оригиналы в бэкапе)"));
            else if (!cfg.SmoothCamera && cfg.SafeMode < 4)
                report.AppendLine("- .world: «Плавный мир» выключен, поиск стокового файла выполнен по истории бэкапов");
            if (cfg.SafeMode < 1) report.AppendLine("- настройки S3SS в " + toml + "; " + s3ss);
            else report.AppendLine("- S3SS.toml: не изменялся");
            if (cleaned) report.AppendLine("- кэши очищены автоматически" +
                (string.IsNullOrEmpty(backupRoot) ? "" : " (копии в бэкапе)"));
            if (cfg.Backup) report.AppendLine("- бэкап в " + backupRoot + " (сейвы, Options.ini, логи вылетов; хранятся последние 5 копий)");
            else report.AppendLine("- бэкап сейвов выключен в настройках");
            report.AppendLine("Источники: github.com/sims3fiend/Sims3SettingsSetter, github.com/ThirteenAG/Ultimate-ASI-Loader, github.com/doitsujin/dxvk");
            File.WriteAllText(readme, report.ToString(), new UTF8Encoding(false));

            log("Настройки применены.");

            if (cfg.LaunchAfter)
            {
                ThrowIfCanceled(token, log, "запуск игры");
                string steamExe = null;
                RegistryKey[] steamRoots = { Registry.CurrentUser, Registry.LocalMachine };
                string[] steamSubs = { "SOFTWARE\\Valve\\Steam", "SOFTWARE\\WOW6432Node\\Valve\\Steam" };
                foreach (RegistryKey r in steamRoots)
                {
                    foreach (string sub in steamSubs)
                    {
                        try
                        {
                            using (RegistryKey k = r.OpenSubKey(sub))
                            {
                                string p = k != null ? k.GetValue("SteamPath") as string : null;
                                if (!string.IsNullOrEmpty(p))
                                {
                                    string c = Path.Combine(p, "steam.exe");
                                    if (File.Exists(c)) { steamExe = c; break; }
                                }
                            }
                        }
                        catch { }
                    }
                    if (!string.IsNullOrEmpty(steamExe)) break;
                }
                if (string.IsNullOrEmpty(steamExe))
                {
                    // Steam can live on any drive. Walk up from <steam>\steamapps\common\The Sims 3.
                    string p = game;
                    while (!string.IsNullOrEmpty(p))
                    {
                        string c = Path.Combine(p, "steam.exe");
                        if (File.Exists(c)) { steamExe = c; break; }
                        string parent = Path.GetDirectoryName(p);
                        if (string.Equals(parent, p, StringComparison.OrdinalIgnoreCase)) break;
                        p = parent;
                    }
                }
                if (string.IsNullOrEmpty(steamExe))
                {
                    string[] cand = { "C:\\Program Files (x86)\\Steam\\steam.exe", "C:\\Program Files\\Steam\\steam.exe" };
                    foreach (string c in cand) if (File.Exists(c)) { steamExe = c; break; }
                }

                if (Detector.IsSteamCopy(game) && !string.IsNullOrEmpty(steamExe))
                {
                    log("Запуск через Steam (app 47890)...");
                    try
                    {
                        Process sp = Process.Start(steamExe, "-applaunch 47890");
                        if (sp != null && sp.WaitForExit(5000))
                            log("Steam завершился за 5 секунд (код " + sp.ExitCode + "). Если игра не открылась, проверь Steam и авторизацию.");
                    }
                    catch (Exception ex) { log("Не удалось запустить Steam: " + ex.Message); throw; }
                }
                else
                {
                    string exe = Path.Combine(gameBin, "TS3W.exe");
                    if (!File.Exists(exe)) exe = Path.Combine(gameBin, "TS3.exe");
                    log("Запуск " + exe);
                    try
                    {
                        var si = new ProcessStartInfo(exe);
                        si.WorkingDirectory = gameBin;
                        si.UseShellExecute = false;
                        Process p = Process.Start(si);
                        if (p != null)
                        {
                            log("Процесс игры PID " + p.Id);
                            bool exited = false;
                            for (int i = 0; i < 16; i++)
                            {
                                p.WaitForExit(500);
                                if (p.HasExited) { exited = true; break; }
                                if (p.MainWindowHandle != IntPtr.Zero) break;
                            }
                            if (exited)
                            {
                                log("Игра завершилась за несколько секунд (код " + p.ExitCode + ").");
                                log("Если окно не появилось — подними SafeMode в TS3FixLauncher.ini: 1 без S3SS/ASI, 2 ещё без DXVK, 3 ещё без пакета, 4 только запуск.");
                            }
                            else if (p.MainWindowHandle == IntPtr.Zero)
                                log("Окно игры ещё не появилось — для Sims 3 это нормально, подожди до минуты.");
                            else
                                log("Окно игры появилось, PID " + p.Id);
                        }
                    }
                    catch (Win32Exception ex)
                    {
                        if (ex.NativeErrorCode == 740)
                        {
                            // UseShellExecute=false cannot trigger the UAC prompt.
                            // Throw so FinishRun shows a dialog; a silent return would
                            // just re-enable the button with no visible feedback.
                            throw new Exception("Игра требует прав администратора. Запусти TS3FixLauncher от имени администратора.");
                        }
                        log("Не удалось запустить игру: " + ex.Message);
                        throw;
                    }
                    catch (Exception ex)
                    {
                        log("Не удалось запустить игру: " + ex.Message);
                        throw;
                    }
                }
            }
            log("Готово.");
        }
    }
}
