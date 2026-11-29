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
    internal static class SelfTest
    {
        // Minimal structural validation: TOML forbids declaring the same table or
        // the same key twice, and every quoted value must be closed on its line.
        // The real parser check lives in tools\python\tomlcheck.py.
        private static bool TomlSyntaxOk(string text)
        {
            var tables = new HashSet<string>(StringComparer.Ordinal);
            var keys = new HashSet<string>(StringComparer.Ordinal);
            string table = "";
            string[] lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                int quotes = 0;
                for (int i = 0; i < line.Length; i++)
                {
                    if (line[i] != '"') continue;
                    if (i > 0 && line[i - 1] == '\\') continue;
                    quotes++;
                }
                if ((quotes & 1) != 0) return false;

                if (line[0] == '[' && line[line.Length - 1] == ']')
                {
                    string header = line.Substring(1, line.Length - 2).Trim();
                    if (header.StartsWith("[") || header.EndsWith("]")) continue; // [[array of tables]]
                    if (!tables.Add(header)) return false;
                    table = header;
                    keys.Clear();
                    continue;
                }

                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim();
                if (key.Length == 0) return false;
                if (!keys.Add(table + "\0" + key)) return false;
            }
            return true;
        }

        public static void Run()
        {
            var sb = new StringBuilder();
            string baseDir = Paths.TestsDir;
            string test = Path.Combine(baseDir, "SelfTest");
            try
            {
                Directory.CreateDirectory(baseDir);
                // tomlcheck.py validates these files; make sure a failed selftest
                // cannot leave stale TOMLs from a previous run looking valid.
                foreach (string stale in new[] {
                    Path.Combine(baseDir, "SelfTest", "User", "S3SS", "S3SS.toml"),
                    Path.Combine(baseDir, "SelfTestUnknown", "User", "S3SS", "S3SS.toml"),
                    Path.Combine(baseDir, "SelfTestSmooth", "User", "S3SS", "S3SS.toml") })
                    try { if (File.Exists(stale)) File.Delete(stale); } catch { }
                if (Directory.Exists(test)) Directory.Delete(test, true);
                string bin = Path.Combine(test, "Game", "Bin");
                string user = Path.Combine(test, "User");
                Directory.CreateDirectory(bin);
                Directory.CreateDirectory(user);
                File.WriteAllText(Path.Combine(user, "Options.ini"), "fullscreen = 1\n");
                string detectedGame = Detector.FindGame();
                string realBin;
                if (string.IsNullOrEmpty(detectedGame))
                {
                    // Path.Combine("", ...) would silently make a relative path.
                    realBin = "";
                    sb.AppendLine("CHECK game autodetect for exe fixture: SKIP (игра не найдена, used dummy exe)");
                }
                else realBin = Path.Combine(detectedGame, "Game", "Bin");
                foreach (string exe in new[] { "TS3.exe", "TS3W.exe" })
                {
                    string src = Path.Combine(realBin, exe);
                    if (File.Exists(src)) File.Copy(src, Path.Combine(bin, exe), true);
                    else File.WriteAllBytes(Path.Combine(bin, exe), new byte[0x1000]);
                }

                var cfg = new Settings(Path.Combine(test, "TS3FixLauncher.ini"));
                cfg.GamePath = test;
                cfg.UserPath = user;
                cfg.Dxvk = true;
                cfg.Borderless = true;
                cfg.Backup = true;
                cfg.LaunchAfter = false;
                cfg.UnlockFps = true;
                cfg.Economy = true;
                cfg.SmoothCamera = false;
                string compatIni = Path.Combine(test, "compat.ini");
                // Backwards compat has two halves: an old INI with FixedWorld=0
                // must load as SmoothCamera=false, and saving must write both keys.
                File.WriteAllText(compatIni, "FixedWorld=0\n");
                var compatOld = new Settings(compatIni);
                sb.AppendLine("CHECK FixedWorld=0 -> SmoothCamera=false: " +
                    (!compatOld.SmoothCamera ? "OK" : "FAIL"));
                compatOld.SmoothCamera = true;
                compatOld.Save();
                sb.AppendLine("CHECK Save writes FixedWorld=1: " +
                    (File.ReadAllText(compatIni).Contains("FixedWorld=1") ? "OK" : "FAIL"));
                string lotIni = Path.Combine(test, "lot.ini");
                File.WriteAllText(lotIni, "LotVisibility=0\nLotStreamingSettings=0\nObjectsPerLot=16\nLotLoadDelayMs=4\nHighDetailLots=8\n");
                var lotCfg = new Settings(lotIni);
                sb.AppendLine("CHECK LOT settings load from ini: " + (!lotCfg.LotVisibility && !lotCfg.LotStreamingSettings && lotCfg.ObjectsPerLot == 16 && lotCfg.LotLoadDelayMs == 4 && lotCfg.HighDetailLots == 8 ? "OK" : "FAIL"));
                lotCfg.Save();
                string lotSaved = File.ReadAllText(lotIni);
                sb.AppendLine("CHECK LOT settings survive Save: " + (lotSaved.Contains("LotVisibility=0") && lotSaved.Contains("LotStreamingSettings=0") && lotSaved.Contains("ObjectsPerLot=16") && lotSaved.Contains("LotLoadDelayMs=4") && lotSaved.Contains("HighDetailLots=8") ? "OK" : "FAIL"));
                Worker.Apply(cfg, s => sb.AppendLine(s), Path.Combine(test, "Backups", "run1"), test);

                string[] expected = { "Sims3SettingsSetter.asi", "wininet.dll", "d3d9.dll", "TS3.exe", "TS3W.exe" };
                foreach (string f in expected)
                    sb.AppendLine("CHECK " + f + ": " + (File.Exists(Path.Combine(bin, f)) ? "OK" : "FAIL"));
                string tomlText = File.ReadAllText(Path.Combine(user, "S3SS", "S3SS.toml"));
                sb.AppendLine("CHECK S3SS.toml syntax: " + (TomlSyntaxOk(tomlText) ? "OK" : "FAIL"));
                sb.AppendLine("CHECK S3SS.toml: " + (tomlText.Contains("frameRateLimit = 0.0") ? "OK (unlocked)" : "FAIL"));
                sb.AppendLine("CHECK Options.ini: " + (File.ReadAllText(Path.Combine(user, "Options.ini")).Contains("fullscreen = 0") ? "OK" : "FAIL"));
                sb.AppendLine("CHECK economy graphics: " + (File.ReadAllText(Path.Combine(user, "Options.ini")).Contains("texturequality = 0") ? "OK" : "FAIL"));
                sb.AppendLine("CHECK lot textures stay compressed by default: " + (!tomlText.Contains("[patches.UncompressedLotTexturesPatch]\nenabled = true") ? "OK" : "FAIL"));
                sb.AppendLine("CHECK fixed tick stays 480: " + (tomlText.Contains("tickRateLimit = 480.0") && !tomlText.Contains("960") ? "OK" : "FAIL"));
                string sgrTest = Path.Combine(bin, "GraphicsCards.sgr");
                string sgrBefore = "\tcard 0x1080 \"GeForce GTX 580\"\n";
                File.WriteAllText(sgrTest, sgrBefore, new UTF8Encoding(false));
                Worker.Apply(cfg, s => { }, Path.Combine(test, "Backups", "run1b"), test);
                sb.AppendLine("CHECK GraphicsCards.sgr untouched: " + (File.ReadAllText(sgrTest) == sgrBefore ? "OK" : "FAIL"));
                string smoothToml = Worker.Toml(false, false, false, true, false, false, true, Detector.Flavor.Steam);
                string smoothDir = Path.Combine(baseDir, "SelfTestSmooth", "User", "S3SS");
                Directory.CreateDirectory(smoothDir);
                File.WriteAllText(Path.Combine(smoothDir, "S3SS.toml"), smoothToml, new UTF8Encoding(false));
                sb.AppendLine("CHECK smooth world syntax: " + (TomlSyntaxOk(smoothToml) ? "OK" : "FAIL"));
                sb.AppendLine("CHECK smooth world fps cap: " + (smoothToml.Contains("frameRateLimit = 120.0") ? "OK" : "FAIL"));
                sb.AppendLine("CHECK UnlockFps overrides smooth cap: " + (Worker.Toml(false, false, true, false, false, false, true, Detector.Flavor.Steam).Contains("frameRateLimit = 0.0") ? "OK" : "FAIL"));
                sb.AppendLine("CHECK smooth world tick stays 480: " + (smoothToml.Contains("tickRateLimit = 480.0") && !smoothToml.Contains("960") ? "OK" : "FAIL"));
                sb.AppendLine("CHECK default tick stays 480: " + (Worker.Toml(false, false, false, false, false, false, true, Detector.Flavor.Steam).Contains("tickRateLimit = 480.0") ? "OK" : "FAIL"));
                sb.AppendLine("CHECK inactive fps unlimited: " + (smoothToml.Contains("frameRateLimitInactive = -1.0") ? "OK" : "FAIL"));
                sb.AppendLine("CHECK lot streaming defaults: " + (smoothToml.Contains("mapViewBlocker = false") && smoothToml.Contains("visibilityOverride = true") && smoothToml.Contains("streamingSettings = true") && smoothToml.Contains("cameraSpeedThreshold = 5.0") && smoothToml.Contains("objectsPerLot = 8") && smoothToml.Contains("delayMs = 8") ? "OK" : "FAIL"));
                string tunedToml = Worker.Toml(false, false, true, true, false, false, true, Detector.Flavor.Steam, false, 16, 4, false);
                sb.AppendLine("CHECK LOT settings are configurable: " + (tunedToml.Contains("visibilityOverride = false") && tunedToml.Contains("streamingSettings = false") && tunedToml.Contains("objectsPerLot = 16") && tunedToml.Contains("delayMs = 4") && TomlSyntaxOk(tunedToml) ? "OK" : "FAIL"));
                sb.AppendLine("CHECK borderless respects setting: " + (!smoothToml.Contains("mode = \"fullscreen\"") && Worker.Toml(false, true, true, true, false, false, true, Detector.Flavor.Steam).Contains("mode = \"fullscreen\"") ? "OK" : "FAIL"));
                sb.AppendLine("CHECK smooth world keeps 120 when unlock off: " + (smoothToml.Contains("frameRateLimit = 120.0") ? "OK" : "FAIL"));
                sb.AppendLine("CHECK SmoothPatch installed with S3SS precise: " + (File.Exists(Path.Combine(user, "Mods", "Packages", "ld_SmoothPatch.package")) ? "OK" : "FAIL"));


                string test2 = Path.Combine(baseDir, "SelfTestUnknown");
                string bin2 = Path.Combine(test2, "Game", "Bin");
                string user2 = Path.Combine(test2, "User");
                if (Directory.Exists(test2)) Directory.Delete(test2, true);
                Directory.CreateDirectory(bin2);
                Directory.CreateDirectory(user2);
                File.WriteAllBytes(Path.Combine(bin2, "TS3W.exe"), new byte[0x100]);
                File.WriteAllText(Path.Combine(user2, "Options.ini"), "fullscreen = 1\n");
                var cfg2 = new Settings(Path.Combine(test2, "TS3FixLauncher.ini"));
                cfg2.GamePath = test2;
                cfg2.UserPath = user2;
                cfg2.Dxvk = true;
                cfg2.Borderless = true;
                cfg2.Backup = false;
                cfg2.LaunchAfter = false;
                Worker.Apply(cfg2, s => { }, Path.Combine(test2, "Backups", "run2"), test2);
                string toml2 = File.ReadAllText(Path.Combine(user2, "S3SS", "S3SS.toml"));
                sb.AppendLine("CHECK S3SS.toml unknown syntax: " + (TomlSyntaxOk(toml2) ? "OK" : "FAIL"));
                sb.AppendLine("CHECK unknown version disables address-only patches: " + (toml2.Contains("[patches.CPUOptimization]" + Environment.NewLine + "enabled = false") ? "OK" : "FAIL"));
                sb.AppendLine("CHECK unknown version enables pattern patches: " + (toml2.Contains("[patches.RefPackDecompressor]" + Environment.NewLine + "enabled = true") ? "OK" : "FAIL"));
                string unknownHeader = Worker.EnabledPatches(cfg2, Detector.Flavor.Unknown);
                sb.AppendLine("CHECK unknown version world report: " + (!unknownHeader.Contains(".world не трогается") ? "OK" : "FAIL"));

                // SafeMode must remove files left by previous runs; cache cleanup
                // must happen once per crash, not once per launch on the same day.
                string test3 = Path.Combine(baseDir, "SelfTestDisable");
                string bin3 = Path.Combine(test3, "Game", "Bin");
                string user3 = Path.Combine(test3, "User");
                string pkg3 = Path.Combine(user3, "Mods", "Packages");
                if (Directory.Exists(test3)) Directory.Delete(test3, true);
                Directory.CreateDirectory(bin3);
                Directory.CreateDirectory(pkg3);
                foreach (string f in new[] { "Sims3SettingsSetter.asi", "wininet.dll", "d3d9.dll" })
                    File.WriteAllBytes(Path.Combine(bin3, f), new byte[] { 1, 2, 3 });
                File.WriteAllBytes(Path.Combine(pkg3, "ld_SmoothPatch.package"), new byte[] { 1, 2, 3 });
                File.WriteAllText(Path.Combine(user3, "Options.ini"), "fullscreen = 1\n");
                string s3ssDir3 = Path.Combine(user3, "S3SS");
                Directory.CreateDirectory(s3ssDir3);
                File.WriteAllText(Path.Combine(s3ssDir3, "S3SS_LOG.txt"),
                    "[INFO] [Init] CreateDevice hook installed, waiting for game device\n" +
                    "[INFO] [CPUOptimization] Installing...\n" +
                    "[INFO] CPU optimization patch installed successfully\n" +
                    "[INFO] [SmoothPatchPrecise] Successfully installed\n" +
                    "[INFO] [BrokenPatch] Failed at 0x1234\n");
                string marker = Path.Combine(user3, "TS3Fix_last_clean.txt");
                File.WriteAllText(marker, "2020-01-01", new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(user3, "xcpt_test.txt"), "test crash\n");
                string cache = Path.Combine(user3, "CASPartCache.package");
                File.WriteAllBytes(cache, new byte[] { 1, 2, 3 });

                var cfg3 = new Settings(Path.Combine(test3, "TS3FixLauncher.ini"));
                cfg3.GamePath = test3;
                cfg3.UserPath = user3;
                cfg3.Dxvk = false;
                cfg3.Borderless = false;
                cfg3.Backup = true;
                cfg3.LaunchAfter = false;
                cfg3.SafeMode = 3;
                cfg3.TinyUI = false;
                var log3 = new StringBuilder();
                Worker.Apply(cfg3, s => log3.AppendLine(s), Path.Combine(test3, "Backups", "run3"), test3);
                sb.AppendLine("CHECK S3SS_LOG real result counted: " +
                    (log3.ToString().Contains("встало 2, с ошибками 1") ? "OK" : "FAIL"));
                string safeHeader = Worker.EnabledPatches(cfg3, Detector.Flavor.Steam);
                sb.AppendLine("CHECK SafeMode header hides S3SS: " + (!safeHeader.Contains("S3SS 1.6.3 — включены") ? "OK" : "FAIL"));
                sb.AppendLine("CHECK SafeMode header reports disabled loader: " + (safeHeader.Contains("не установлен/удалён") ? "OK" : "FAIL"));

                bool staleRemoved = true;
                foreach (string f in new[] { "Sims3SettingsSetter.asi", "wininet.dll", "d3d9.dll" })
                    if (File.Exists(Path.Combine(bin3, f))) staleRemoved = false;
                sb.AppendLine("CHECK stale DLLs removed in SafeMode 3: " + (staleRemoved ? "OK" : "FAIL"));
                sb.AppendLine("CHECK stale SmoothPatch removed: " + (!File.Exists(Path.Combine(pkg3, "ld_SmoothPatch.package")) ? "OK" : "FAIL"));
                sb.AppendLine("CHECK cache cleaned once: " + (!File.Exists(cache) ? "OK" : "FAIL"));
                sb.AppendLine("CHECK clean marker has timestamp: " + (File.ReadAllText(marker).Contains("T") ? "OK" : "FAIL"));

                File.WriteAllBytes(cache, new byte[] { 1, 2, 3 });
                Worker.Apply(cfg3, s => { }, Path.Combine(test3, "Backups", "run3b"), test3);
                sb.AppendLine("CHECK cache not cleaned twice: " + (File.Exists(cache) ? "OK" : "FAIL"));

                // Without S3SS (SafeMode 2) the standalone package is used, and
                // the obsolete maxactivelots key is dropped from Options.ini.
                string test4 = Path.Combine(baseDir, "SelfTestPackage");
                string bin4 = Path.Combine(test4, "Game", "Bin");
                string user4 = Path.Combine(test4, "User");
                if (Directory.Exists(test4)) Directory.Delete(test4, true);
                Directory.CreateDirectory(bin4);
                Directory.CreateDirectory(user4);
                foreach (string exe in new[] { "TS3.exe", "TS3W.exe" })
                    File.WriteAllBytes(Path.Combine(bin4, exe), new byte[] { 1, 2, 3 });
                string worldDir4 = Path.Combine(test4, "GameData", "Shared", "NonPackaged", "Worlds");
                Directory.CreateDirectory(worldDir4);
                File.WriteAllText(Path.Combine(worldDir4, "Sunset Valley.world"), "original");
                File.WriteAllText(Path.Combine(user4, "Options.ini"), "fullscreen = 1\nmaxactivelots = 1\n");
                var cfg4 = new Settings(Path.Combine(test4, "TS3FixLauncher.ini"));
                cfg4.GamePath = test4;
                cfg4.UserPath = user4;
                cfg4.LaunchAfter = false;
                cfg4.Backup = false;
                cfg4.SafeMode = 2;
                Worker.Apply(cfg4, s => { }, Path.Combine(test4, "Backups", "run4"), test4);
                string opt4 = File.ReadAllText(Path.Combine(user4, "Options.ini"));
                sb.AppendLine("CHECK SmoothPatch installed without S3SS: " + (File.Exists(Path.Combine(user4, "Mods", "Packages", "ld_SmoothPatch.package")) ? "OK" : "FAIL"));
                sb.AppendLine("CHECK resource.cfg: " + (File.Exists(Path.Combine(user4, "Mods", "resource.cfg")) ? "OK" : "FAIL"));
                sb.AppendLine("CHECK highdetaillots: " + (opt4.Contains("highdetaillots = 6") ? "OK" : "FAIL"));
                sb.AppendLine("CHECK enableobjecthiding: " + (opt4.Contains("enableobjecthiding = 1") ? "OK" : "FAIL"));
                sb.AppendLine("CHECK maxactivelots removed: " + (!opt4.Contains("maxactivelots") ? "OK" : "FAIL"));
                string worldSrc4 = Path.Combine(Paths.WorkDir, "resources", "Worlds", "Sunset Valley.world");
                if (File.Exists(worldSrc4))
                    sb.AppendLine("CHECK fixed world applied: " + (File.ReadAllText(Path.Combine(worldDir4, "Sunset Valley.world")) == File.ReadAllText(worldSrc4) ? "OK" : "FAIL"));

                // Optional NRaas-style archive: any .package inside resources\NRaas
                // must land in Mods\Packages. The test file is removed afterwards.
                string test5 = Path.Combine(baseDir, "SelfTestOptional");
                string bin5 = Path.Combine(test5, "Game", "Bin");
                string user5 = Path.Combine(test5, "User");
                if (Directory.Exists(test5)) Directory.Delete(test5, true);
                Directory.CreateDirectory(bin5);
                Directory.CreateDirectory(user5);
                File.WriteAllBytes(Path.Combine(bin5, "TS3W.exe"), new byte[] { 1, 2, 3 });
                File.WriteAllText(Path.Combine(user5, "Options.ini"), "fullscreen = 1\n");
                string nrDir = Path.Combine(Paths.WorkDir, "resources", "NRaas");
                Directory.CreateDirectory(nrDir);
                string nrZip = Path.Combine(nrDir, "SelfTestNRaas_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".zip");
                try
                {
                    using (var z = ZipFile.Open(nrZip, ZipArchiveMode.Create))
                    using (var w = new StreamWriter(z.CreateEntry("SelfTestNRaas.package").Open()))
                        w.Write("fake package");
                    var cfg5 = new Settings(Path.Combine(test5, "TS3FixLauncher.ini"));
                    cfg5.GamePath = test5;
                    cfg5.UserPath = user5;
                    cfg5.LaunchAfter = false;
                    cfg5.Backup = false;
                    cfg5.TinyUI = false;
                    Worker.Apply(cfg5, s => { }, Path.Combine(test5, "Backups", "run5"), test5);
                    string installed5 = Path.Combine(user5, "Mods", "Packages", "SelfTestNRaas.package");
                    sb.AppendLine("CHECK optional mod from resources\\NRaas: " + (File.Exists(installed5) ? "OK" : "FAIL"));
                    cfg5.SafeMode = 1;
                    Worker.Apply(cfg5, s => { }, Path.Combine(test5, "Backups", "run5safe"), test5);
                    sb.AppendLine("CHECK optional mod removed in SafeMode 1: " + (!File.Exists(installed5) ? "OK" : "FAIL"));
                }
                finally
                {
                    try { File.Delete(nrZip); } catch { }
                    try { if (Directory.GetFileSystemEntries(nrDir).Length == 0) Directory.Delete(nrDir); } catch { }
                }

                // SafeMode 4 must not restore/replace .world files either.
                string test6 = Path.Combine(baseDir, "SelfTestSafe4");
                string bin6 = Path.Combine(test6, "Game", "Bin");
                string user6 = Path.Combine(test6, "User");
                string worldDir6 = Path.Combine(test6, "GameData", "Shared", "NonPackaged", "Worlds");
                string world6 = Path.Combine(worldDir6, "Sunset Valley.world");
                string backup6 = Path.Combine(test6, "Backups", "run6");
                if (Directory.Exists(test6)) Directory.Delete(test6, true);
                Directory.CreateDirectory(bin6);
                Directory.CreateDirectory(user6);
                Directory.CreateDirectory(worldDir6);
                Directory.CreateDirectory(backup6);
                File.WriteAllBytes(Path.Combine(bin6, "TS3W.exe"), new byte[] { 1, 2, 3 });
                File.WriteAllText(Path.Combine(user6, "Options.ini"), "fullscreen = 1\n");
                File.WriteAllText(world6, "patched");
                File.WriteAllText(Path.Combine(backup6, "Sunset Valley.world"), "original");
                var cfg6 = new Settings(Path.Combine(test6, "TS3FixLauncher.ini"));
                cfg6.GamePath = test6;
                cfg6.UserPath = user6;
                cfg6.LaunchAfter = false;
                cfg6.Backup = true;
                cfg6.TinyUI = false;
                cfg6.SmoothCamera = false;
                cfg6.SafeMode = 4;
                Worker.Apply(cfg6, s => { }, backup6, test6);
                sb.AppendLine("CHECK SafeMode 4 leaves .world untouched: " + (File.ReadAllText(world6) == "patched" ? "OK" : "FAIL"));

                // Turning SmoothCamera off must restore a stock .world from the
                // backup history, even when the current run writes a fresh empty
                // backup root.
                string test6b = Path.Combine(baseDir, "SelfTestRestoreWorld");
                string bin6b = Path.Combine(test6b, "Game", "Bin");
                string user6b = Path.Combine(test6b, "User");
                string worldDir6b = Path.Combine(test6b, "GameData", "Shared", "NonPackaged", "Worlds");
                string world6b = Path.Combine(worldDir6b, "Sunset Valley.world");
                if (Directory.Exists(test6b)) Directory.Delete(test6b, true);
                Directory.CreateDirectory(bin6b);
                Directory.CreateDirectory(user6b);
                Directory.CreateDirectory(worldDir6b);
                File.WriteAllBytes(Path.Combine(bin6b, "TS3W.exe"), new byte[] { 1, 2, 3 });
                File.WriteAllText(Path.Combine(user6b, "Options.ini"), "fullscreen = 1\n");
                string oldBackup6b = Path.Combine(test6b, "Backups", "20260101_000000");
                Directory.CreateDirectory(oldBackup6b);
                File.WriteAllText(Path.Combine(oldBackup6b, "Sunset Valley.world"), "stock");
                File.WriteAllText(world6b, "patched");
                var cfg6b = new Settings(Path.Combine(test6b, "TS3FixLauncher.ini"));
                cfg6b.GamePath = test6b;
                cfg6b.UserPath = user6b;
                cfg6b.LaunchAfter = false;
                cfg6b.Backup = true;
                cfg6b.TinyUI = false;
                cfg6b.SmoothCamera = false;
                Worker.Apply(cfg6b, s => { }, Path.Combine(test6b, "Backups", "20260102_000000"), test6b);
                sb.AppendLine("CHECK restore .world from backup history: " + (File.ReadAllText(world6b) == "stock" ? "OK" : "FAIL"));

                // An old two-field resolution must not override an explicit
                // Resolution= from TS3FixLauncher.ini, and the log must describe
                // what was really written.
                string test7 = Path.Combine(baseDir, "SelfTestResolution");
                string bin7 = Path.Combine(test7, "Game", "Bin");
                string user7 = Path.Combine(test7, "User");
                if (Directory.Exists(test7)) Directory.Delete(test7, true);
                Directory.CreateDirectory(bin7);
                Directory.CreateDirectory(user7);
                File.WriteAllBytes(Path.Combine(bin7, "TS3W.exe"), new byte[] { 1, 2, 3 });
                string optPath7 = Path.Combine(user7, "Options.ini");
                int expectedHz = Worker.CurrentRefreshRate();
                if (expectedHz <= 0 || expectedHz > 1000) expectedHz = 60;
                string expectedHzText = expectedHz.ToString(CultureInfo.InvariantCulture);
                sb.AppendLine("CHECK display refresh detected: " + expectedHzText + " Hz");
                // Deliberately put a bogus refresh in the ini: the launcher must
                // use EnumDisplaySettings instead of copying it.
                File.WriteAllText(optPath7, "resolution = 1920 1080 777\nfullscreen = 1\n");
                var cfg7 = new Settings(Path.Combine(test7, "TS3FixLauncher.ini"));
                cfg7.GamePath = test7;
                cfg7.UserPath = user7;
                cfg7.LaunchAfter = false;
                cfg7.Backup = false;
                cfg7.TinyUI = false;
                cfg7.Dxvk = true;
                cfg7.Resolution = "3840x2160";
                var log7 = new StringBuilder();
                Worker.Apply(cfg7, s => log7.AppendLine(s), Path.Combine(test7, "Backups", "run7"), test7);
                string opt7 = File.ReadAllText(optPath7);
                sb.AppendLine("CHECK explicit Resolution overrides old line: " +
                    (opt7.Contains("resolution = 3840 2160 " + expectedHzText) && !opt7.Contains("resolution = 1920 1080") ? "OK" : "FAIL"));
                sb.AppendLine("CHECK refresh comes from display, not ini: " +
                    (!opt7.Contains("1920 1080 777") && opt7.Contains("resolution = 3840 2160 " + expectedHzText) ? "OK" : "FAIL"));
                sb.AppendLine("CHECK resolution log matches file: " +
                    (log7.ToString().Contains("разрешение 3840 2160 " + expectedHzText) ? "OK" : "FAIL"));
                // DXVK reports a virtual GTX 580 to TS3. Without this device id
                // the game rejects the saved resolution and drops to 1024x768.
                sb.AppendLine("CHECK DXVK lastdevice is pinned: " +
                    (opt7.Contains("lastdevice = 0;10de;1080;65535") ? "OK" : "FAIL"));

                File.WriteAllText(optPath7, "resolution = 1920 1080\nfullscreen = 1\n");
                cfg7.Resolution = "";
                Worker.Apply(cfg7, s => { }, Path.Combine(test7, "Backups", "run7b"), test7);
                sb.AppendLine("CHECK auto resolution overrides old line: " +
                    (File.ReadAllText(optPath7).Contains("resolution = ") && !File.ReadAllText(optPath7).Contains("1920 1080") ? "OK" : "FAIL"));

                File.WriteAllText(optPath7, "resolution = 1920 1080 60\nfullscreen = 0\n");
                cfg7.Borderless = false;
                cfg7.Resolution = "";
                Worker.Apply(cfg7, s => { }, Path.Combine(test7, "Backups", "run7c"), test7);
                Rectangle monitorWindow = Screen.PrimaryScreen.Bounds;
                sb.AppendLine("CHECK windowed resolution uses monitor bounds: " +
                    (File.ReadAllText(optPath7).Contains("resolution = " + monitorWindow.Width + " " + monitorWindow.Height + " ") ? "OK" : "FAIL"));
                File.WriteAllText(optPath7, "resolution = 1920 1080 60\nfullscreen = 1\n");
                cfg7.Borderless = false;
                cfg7.Resolution = "";
                Worker.Apply(cfg7, s => { }, Path.Combine(test7, "Backups", "run7fs"), test7);
                Rectangle monitor = Screen.PrimaryScreen.Bounds;
                sb.AppendLine("CHECK fullscreen=1 uses monitor bounds: " +
                    (File.ReadAllText(optPath7).Contains("resolution = " + monitor.Width + " " + monitor.Height + " ") ? "OK" : "FAIL"));

                cfg7.Dxvk = false;
                Worker.Apply(cfg7, s => { }, Path.Combine(test7, "Backups", "run7d"), test7);
                sb.AppendLine("CHECK DXVK off drops virtual lastdevice: " +
                    (!File.ReadAllText(optPath7).Contains("lastdevice =") ? "OK" : "FAIL"));

                // Tiny UI scale must follow the monitor: 1.25 is fine at 1440p,
                // but at 1024x768 it must be capped to 1 so buttons stay clickable.
                File.WriteAllText(optPath7, "resolution = 1024 768 60\nfullscreen = 0\n");
                cfg7.UIScale = 1.25;
                sb.AppendLine("CHECK TinyUI scale capped at 1024x768: " +
                    (Worker.UiScaleForScreen(cfg7) <= 1.001 ? "OK" : "FAIL"));
                File.WriteAllText(optPath7, "resolution = 2560 1440 60\nfullscreen = 0\n");
                sb.AppendLine("CHECK TinyUI scale kept at 1440p: " +
                    (Math.Abs(Worker.UiScaleForScreen(cfg7) - 1.25) < 0.001 ? "OK" : "FAIL"));
            }
            catch (Exception ex)
            {
                sb.AppendLine("SELFTEST ERROR: " + ex);
            }
            string report = sb.ToString();
            Program.PrintReport(report);
            try { File.WriteAllText(Path.Combine(baseDir, "TS3Fix_selftest.txt"), report, new UTF8Encoding(false)); }
            catch (Exception ex)
            {
                // The report itself was already printed above; print only the error.
                Program.PrintReport("Ошибка записи отчёта в файл: " + ex.Message);
            }
            if (report.IndexOf("FAIL", StringComparison.Ordinal) >= 0 ||
                report.IndexOf("SELFTEST ERROR", StringComparison.Ordinal) >= 0)
                Environment.ExitCode = 1;
        }
    }
}
