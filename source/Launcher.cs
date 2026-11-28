using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TS3Fix
{
    internal static class Paths
    {
        private static string workDir;

        public static string WorkDir
        {
            get
            {
                if (workDir == null)
                {
                    workDir = AppDomain.CurrentDomain.BaseDirectory;
                    Directory.CreateDirectory(workDir);
                }
                return workDir;
            }
        }

        public static string ConfigFile { get { return Path.Combine(WorkDir, "TS3FixLauncher.ini"); } }

        public static string TestsDir
        {
            get
            {
                string dir = Path.Combine(WorkDir, "tests");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string LogFile { get { return Path.Combine(WorkDir, "TS3FixLauncher.log"); } }

        public static string BackupDir { get { return Path.Combine(WorkDir, "Backups"); } }

        public static string BackupRoot(string stamp) { return Path.Combine(WorkDir, "Backups", stamp); }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                if (args.Length > 0 && string.Equals(args[0], "--check", StringComparison.OrdinalIgnoreCase))
                {
                    CheckMode.Run();
                    return;
                }
                if (args.Length > 0 && string.Equals(args[0], "--selftest", StringComparison.OrdinalIgnoreCase))
                {
                    SelfTest.Run();
                    return;
                }
                Application.Run(new MainForm());
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(Paths.LogFile, "Критическая ошибка лаунчера:\r\n" + ex, new UTF8Encoding(false)); }
                catch { }
                MessageBox.Show("Критическая ошибка лаунчера:\n" + ex.Message,
                    "TS3FixLauncher", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    internal static class Detector
    {
        private static bool ReadFull(FileStream fs, byte[] buffer)
        {
            int read = 0;
            while (read < buffer.Length)
            {
                int n = fs.Read(buffer, read, buffer.Length - read);
                if (n == 0) return false;
                read += n;
            }
            return true;
        }

        public static string FindGame()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string[] manual = {
                baseDir,
                Path.Combine(baseDir, "The Sims 3"),
                Path.Combine(baseDir, "SteamLibrary", "steamapps", "common", "The Sims 3"),
                Path.Combine(baseDir, "Game"),
            };
            foreach (string p in manual)
            {
                string root = NormalizeGameRoot(p);
                if (root != null) return root;
            }

            RegistryKey[] roots = { Registry.CurrentUser, Registry.LocalMachine };
            string[] subs = {
                "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall",
                "SOFTWARE\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Uninstall",
            };
            foreach (RegistryKey r in roots)
            {
                foreach (string s in subs)
                {
                    try
                    {
                        using (RegistryKey parent = r.OpenSubKey(s))
                        {
                            if (parent == null) continue;
                            foreach (string name in parent.GetSubKeyNames())
                            {
                                try
                                {
                                    using (RegistryKey k = parent.OpenSubKey(name))
                                    {
                                        if (k == null) continue;
                                        string dn = k.GetValue("DisplayName") as string;
                                        string loc = k.GetValue("InstallLocation") as string;
                                        if (string.IsNullOrEmpty(loc)) continue;
                                        if (!string.IsNullOrEmpty(dn) && dn.IndexOf("The Sims 3", StringComparison.OrdinalIgnoreCase) >= 0)
                                        {
                                            string root = NormalizeGameRoot(loc);
                                            if (root != null) return root;
                                        }
                                        if (name.IndexOf("47890", StringComparison.OrdinalIgnoreCase) >= 0)
                                        {
                                            string root = NormalizeGameRoot(loc);
                                            if (root != null) return root;
                                        }
                                    }
                                }
                                catch { }
                            }
                        }
                    }
                    catch { }
                }
            }

            string[] rel = {
                "SteamLibrary\\steamapps\\common\\The Sims 3",
                "Program Files (x86)\\Steam\\steamapps\\common\\The Sims 3",
                "Program Files\\Steam\\steamapps\\common\\The Sims 3",
                "Steam\\steamapps\\common\\The Sims 3",
                "Games\\The Sims 3",
                "Games\\The Sims 3 The Complete Collection\\The Sims 3",
                "Games\\The Sims 3 The Complete Collection",
            };
            foreach (string drive in Environment.GetLogicalDrives())
            {
                foreach (string r in rel)
                {
                    string root = NormalizeGameRoot(Path.Combine(drive, r));
                    if (root != null) return root;
                }

                // Repacks often live in a custom folder like
                // Games\The Sims 3 The Complete Collection\The Sims 3.
                try
                {
                    string games = Path.Combine(drive, "Games");
                    if (!Directory.Exists(games)) continue;
                    foreach (string d in Directory.GetDirectories(games))
                    {
                        if (d.IndexOf("The Sims 3", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        string root = NormalizeGameRoot(d);
                        if (root != null) return root;
                        foreach (string sub in Directory.GetDirectories(d))
                        {
                            if (sub.IndexOf("The Sims 3", StringComparison.OrdinalIgnoreCase) < 0) continue;
                            root = NormalizeGameRoot(sub);
                            if (root != null) return root;
                        }
                    }
                }
                catch { }
            }
            return null;
        }

        public static string NormalizeGameRoot(string p)
        {
            if (string.IsNullOrEmpty(p)) return null;
            try
            {
                p = Path.GetFullPath(p.Trim());
                if (File.Exists(Path.Combine(p, "Game", "Bin", "TS3W.exe"))) return p;
                if (File.Exists(Path.Combine(p, "Game", "Bin", "TS3.exe"))) return p;
                string up = Path.GetDirectoryName(p);
                if (up != null && File.Exists(Path.Combine(up, "Game", "Bin", "TS3W.exe"))) return up;
            }
            catch { }
            return null;
        }

        public static string FindUserData()
        {
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (!string.IsNullOrEmpty(docs))
            {
                string ea = Path.Combine(docs, "Electronic Arts");
                if (Directory.Exists(ea))
                {
                    string[] dirs = Directory.GetDirectories(ea);
                    foreach (string d in dirs)
                    {
                        if (File.Exists(Path.Combine(d, "Options.ini"))) return d;
                    }
                    string guess = Path.Combine(ea, "The Sims 3");
                    if (Directory.Exists(guess)) return guess;
                }
            }
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string fallback = Path.Combine(profile, "Documents", "Electronic Arts", "The Sims 3");
            return Directory.Exists(fallback) ? fallback : null;
        }

        private static readonly Dictionary<string, string> PackNames = new Dictionary<string, string>
        {
            {"EP1","World Adventures"}, {"EP2","Ambitions"}, {"EP3","Late Night"}, {"EP4","Generations"},
            {"EP5","Pets"}, {"EP6","Showtime"}, {"EP7","Supernatural"}, {"EP8","Seasons"},
            {"EP9","University Life"}, {"EP10","Island Paradise"}, {"EP11","Into The Future"},
            {"SP1","Spooky Stuff"}, {"SP2","Outdoor Living Stuff"}, {"SP3","Town Life Stuff"},
            {"SP4","Master Suite Stuff"}, {"SP5","Sweet Treats"}, {"SP6","Diesel Stuff"},
            {"SP7","70s 80s & 90s Stuff"}, {"SP8","Movie Stuff"},
        };

        public static string ListPacks(string gameRoot)
        {
            if (string.IsNullOrEmpty(gameRoot) || !Directory.Exists(gameRoot)) return "";
            var result = new List<string>();
            foreach (string d in Directory.GetDirectories(gameRoot))
            {
                string n = Path.GetFileName(d);
                if (Regex.IsMatch(n, "^(EP|SP)[0-9]+$", RegexOptions.IgnoreCase))
                {
                    string name;
                    string key = n.ToUpperInvariant();
                    if (!PackNames.TryGetValue(key, out name)) name = "?"
                        ;
                    result.Add(n + " - " + name);
                }
            }
            result.Sort(StringComparer.OrdinalIgnoreCase);
            return result.Count == 0 ? "(не найдено)" : string.Join(", ", result.ToArray());
        }

        public enum Flavor { Steam, Retail, EA, EA_Old, Unknown }

        public static Flavor GetFlavor(string gameRoot)
        {
            if (string.IsNullOrEmpty(gameRoot)) return Flavor.Unknown;
            string exe = Path.Combine(gameRoot, "Game", "Bin", "TS3W.exe");
            if (!File.Exists(exe)) exe = Path.Combine(gameRoot, "Game", "Bin", "TS3.exe");
            if (!File.Exists(exe)) return Flavor.Unknown;
            try
            {
                // Read only the DOS/PE headers instead of the whole 14 MB exe:
                // UpdateStatus() calls this several times per keystroke.
                using (var fs = new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    byte[] dos = new byte[0x40];
                    if (!ReadFull(fs, dos)) return Flavor.Unknown;
                    int pe = BitConverter.ToInt32(dos, 0x3C);
                    if (pe <= 0 || pe > fs.Length - 24) return Flavor.Unknown;
                    byte[] nt = new byte[24];
                    fs.Position = pe;
                    if (!ReadFull(fs, nt)) return Flavor.Unknown;
                    uint stamp = BitConverter.ToUInt32(nt, 8);
                    if (stamp == 0x52DEC247) return Flavor.Steam;
                    if (stamp == 0x52D872DA) return Flavor.Retail;
                    if (stamp == 0x6707155C) return Flavor.EA;
                    if (stamp == 0x568D4BAC) return Flavor.EA_Old;
                    return Flavor.Unknown;
                }
            }
            catch { return Flavor.Unknown; }
        }

        public static string VersionString(string gameRoot)
        {
            if (string.IsNullOrEmpty(gameRoot)) return "";
            string file = Path.Combine(gameRoot, "Game", "Bin", "skuversion.txt");
            try
            {
                if (File.Exists(file))
                {
                    foreach (string line in File.ReadAllLines(file))
                    {
                        int p = line.IndexOf('=');
                        if (p >= 0 && line.Substring(0, p).Trim().Equals("GameVersion", StringComparison.OrdinalIgnoreCase))
                        {
                            string v = line.Substring(p + 1).Trim();
                            if (v.Length > 0) return v;
                        }
                    }
                }
            }
            catch { }

            file = Path.Combine(gameRoot, "Game", "Bin", "code_version.txt");
            try
            {
                if (File.Exists(file))
                {
                    string s = File.ReadAllText(file);
                    string key = "Version:";
                    int p = s.IndexOf(key, StringComparison.OrdinalIgnoreCase);
                    if (p >= 0)
                    {
                        p += key.Length;
                        int e = s.IndexOfAny(new[] { '\r', '\n' }, p);
                        string v = s.Substring(p, e < 0 ? s.Length - p : e - p).Trim();
                        if (v.Length > 0) return v;
                    }
                }
            }
            catch { }

            switch (GetFlavor(gameRoot))
            {
                case Flavor.Steam: return "1.67.2.024037";
                case Flavor.Retail: return "1.67.2.024002";
                case Flavor.EA: return "1.69.47.024017";
                case Flavor.EA_Old: return "1.69.43";
                default: return "";
            }
        }

        // skuversion.txt can disagree with the exe timestamp on Complete Edition
        // repacks. S3SS patches by the timestamp, so both values belong in the log.
        public static string VersionDetail(string gameRoot)
        {
            string file = Path.Combine(gameRoot, "Game", "Bin", "skuversion.txt");
            string sku = "";
            try
            {
                if (File.Exists(file))
                    foreach (string line in File.ReadAllLines(file))
                    {
                        int p = line.IndexOf('=');
                        if (p >= 0 && line.Substring(0, p).Trim().Equals("GameVersion", StringComparison.OrdinalIgnoreCase))
                        {
                            sku = line.Substring(p + 1).Trim();
                            break;
                        }
                    }
            }
            catch { }
            string exe = VersionString(gameRoot);
            string s = FlavorNameFor(GetFlavor(gameRoot)) + (exe.Length > 0 ? " " + exe : "");
            if (sku.Length > 0 && !string.Equals(sku, exe, StringComparison.OrdinalIgnoreCase))
                s += "; skuversion.txt = " + sku + " (патчи по таймстемпу .exe)";
            return s;
        }

        private static string FlavorNameFor(Flavor flavor)
        {
            switch (flavor)
            {
                case Flavor.Steam: return "Steam";
                case Flavor.Retail: return "розница";
                case Flavor.EA: return "EA App";
                case Flavor.EA_Old: return "EA App (старая версия)";
                default: return "неизвестная сборка";
            }
        }

        public static bool IsSteamCopy(string gameRoot)
        {
            return !string.IsNullOrEmpty(gameRoot) && gameRoot.IndexOf("steamapps", StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }

    internal static class CheckMode
    {
        public static void Run()
        {
            var sb = new StringBuilder();
            string game = Detector.FindGame();
            string user = Detector.FindUserData();
            sb.AppendLine("TS3FixLauncher check");
            sb.AppendLine("Game: " + (game ?? "NOT FOUND"));
            sb.AppendLine("UserData: " + (user ?? "NOT FOUND"));
            if (game != null)
            {
                sb.AppendLine("Packs: " + Detector.ListPacks(game));
                sb.AppendLine("Flavor: " + Detector.GetFlavor(game) + (Detector.IsSteamCopy(game) ? " (steam path)" : ""));
                sb.AppendLine("Version: " + Detector.VersionDetail(game));
                string bin = Path.Combine(game, "Game", "Bin");
                foreach (string f in new[] { "TS3.exe", "TS3W.exe", "Sims3SettingsSetter.asi", "wininet.dll", "d3d9.dll" })
                    sb.AppendLine(f + ": " + (File.Exists(Path.Combine(bin, f)) ? "yes" : "no"));
            }
            if (user != null)
            {
                sb.AppendLine("Saves: " + (Directory.Exists(Path.Combine(user, "saves")) ? "yes" : "no"));
                sb.AppendLine("Options.ini: " + (File.Exists(Path.Combine(user, "Options.ini")) ? "yes" : "no"));
                sb.AppendLine("SmoothPatch package: " + (File.Exists(Path.Combine(user, "Mods", "Packages", "ld_SmoothPatch.package")) ? "yes" : "no"));
            }
            string outFile = Path.Combine(Paths.TestsDir, "TS3Fix_check.txt");
            File.WriteAllText(outFile, sb.ToString(), new UTF8Encoding(false));
        }
    }

    internal static class SelfTest
    {
        // Minimal structural validation: TOML forbids declaring the same table twice.
        // String-only checks in this self-test previously missed exactly that bug.
        private static bool TomlSyntaxOk(string text)
        {
            var tables = new HashSet<string>(StringComparer.Ordinal);
            string[] lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length < 2 || line[0] != '[' || line[line.Length - 1] != ']') continue;
                string header = line.Substring(1, line.Length - 2).Trim();
                if (header.StartsWith("[") || header.EndsWith("]")) continue; // [[array of tables]]
                if (!tables.Add(header)) return false;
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
                if (Directory.Exists(test)) Directory.Delete(test, true);
                string bin = Path.Combine(test, "Game", "Bin");
                string user = Path.Combine(test, "User");
                Directory.CreateDirectory(bin);
                Directory.CreateDirectory(user);
                File.WriteAllText(Path.Combine(user, "Options.ini"), "fullscreen = 1\n");
                string realBin = Path.Combine(Detector.FindGame() ?? "", "Game", "Bin");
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
                cfg.HighTick = true;
                cfg.SmoothCamera = false;
                Worker.Apply(cfg, s => sb.AppendLine(s));

                string[] expected = { "Sims3SettingsSetter.asi", "wininet.dll", "d3d9.dll", "TS3.exe", "TS3W.exe" };
                foreach (string f in expected)
                    sb.AppendLine("CHECK " + f + ": " + (File.Exists(Path.Combine(bin, f)) ? "OK" : "FAIL"));
                string tomlText = File.ReadAllText(Path.Combine(user, "S3SS", "S3SS.toml"));
                sb.AppendLine("CHECK S3SS.toml syntax: " + (TomlSyntaxOk(tomlText) ? "OK" : "FAIL"));
                sb.AppendLine("CHECK S3SS.toml: " + (tomlText.Contains("frameRateLimit = 0.0") ? "OK (unlocked)" : "FAIL"));
                sb.AppendLine("CHECK Options.ini: " + (File.ReadAllText(Path.Combine(user, "Options.ini")).Contains("fullscreen = 0") ? "OK" : "FAIL"));
                sb.AppendLine("CHECK economy graphics: " + (File.ReadAllText(Path.Combine(user, "Options.ini")).Contains("texturequality = 0") ? "OK" : "FAIL"));
                sb.AppendLine("CHECK high tick: " + (tomlText.Contains("tickRateLimit = 960.0") ? "OK" : "FAIL"));
                string smoothToml = Worker.Toml(false, false, true, true, false, false, true, true, Detector.Flavor.Steam);
                sb.AppendLine("CHECK smooth world syntax: " + (TomlSyntaxOk(smoothToml) ? "OK" : "FAIL"));
                sb.AppendLine("CHECK smooth world fps cap: " + (smoothToml.Contains("frameRateLimit = 120.0") ? "OK" : "FAIL"));
                sb.AppendLine("CHECK 2x tick works with smooth world: " + (smoothToml.Contains("tickRateLimit = 960.0") ? "OK" : "FAIL"));
                sb.AppendLine("CHECK default tick stays 480: " + (Worker.Toml(false, false, false, false, false, false, false, true, Detector.Flavor.Steam).Contains("tickRateLimit = 480.0") ? "OK" : "FAIL"));
                sb.AppendLine("CHECK inactive fps unlimited: " + (smoothToml.Contains("frameRateLimitInactive = -1.0") ? "OK" : "FAIL"));
                sb.AppendLine("CHECK faster lot loading: " + (smoothToml.Contains("objectsPerLot = 16") && smoothToml.Contains("delayMs = 4") ? "OK" : "FAIL"));
                sb.AppendLine("CHECK smooth world disables fps unlock: " + (!smoothToml.Contains("frameRateLimit = 0.0") ? "OK" : "FAIL"));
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
                Worker.Apply(cfg2, s => { });
                string toml2 = File.ReadAllText(Path.Combine(user2, "S3SS", "S3SS.toml"));
                sb.AppendLine("CHECK S3SS.toml unknown syntax: " + (TomlSyntaxOk(toml2) ? "OK" : "FAIL"));
                sb.AppendLine("CHECK unknown version disables address-only patches: " + (toml2.Contains("[patches.CPUOptimization]" + Environment.NewLine + "enabled = false") ? "OK" : "FAIL"));
                sb.AppendLine("CHECK unknown version enables pattern patches: " + (toml2.Contains("[patches.RefPackDecompressor]" + Environment.NewLine + "enabled = true") ? "OK" : "FAIL"));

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
                Worker.Apply(cfg3, s => log3.AppendLine(s));
                sb.AppendLine("CHECK S3SS_LOG real result counted: " +
                    (log3.ToString().Contains("встало 2, с ошибками 1") ? "OK" : "FAIL"));

                bool staleRemoved = true;
                foreach (string f in new[] { "Sims3SettingsSetter.asi", "wininet.dll", "d3d9.dll" })
                    if (File.Exists(Path.Combine(bin3, f))) staleRemoved = false;
                sb.AppendLine("CHECK stale DLLs removed in SafeMode 3: " + (staleRemoved ? "OK" : "FAIL"));
                sb.AppendLine("CHECK stale SmoothPatch removed: " + (!File.Exists(Path.Combine(pkg3, "ld_SmoothPatch.package")) ? "OK" : "FAIL"));
                sb.AppendLine("CHECK cache cleaned once: " + (!File.Exists(cache) ? "OK" : "FAIL"));
                sb.AppendLine("CHECK clean marker has timestamp: " + (File.ReadAllText(marker).Contains("T") ? "OK" : "FAIL"));

                File.WriteAllBytes(cache, new byte[] { 1, 2, 3 });
                Worker.Apply(cfg3, s => { });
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
                Worker.Apply(cfg4, s => { });
                string opt4 = File.ReadAllText(Path.Combine(user4, "Options.ini"));
                sb.AppendLine("CHECK SmoothPatch installed without S3SS: " + (File.Exists(Path.Combine(user4, "Mods", "Packages", "ld_SmoothPatch.package")) ? "OK" : "FAIL"));
                sb.AppendLine("CHECK resource.cfg: " + (File.Exists(Path.Combine(user4, "Mods", "resource.cfg")) ? "OK" : "FAIL"));
                sb.AppendLine("CHECK highdetaillots: " + (opt4.Contains("highdetaillots = 1") ? "OK" : "FAIL"));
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
                string nrZip = Path.Combine(nrDir, "SelfTestNRaas.zip");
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
                    Worker.Apply(cfg5, s => { });
                    string installed5 = Path.Combine(user5, "Mods", "Packages", "SelfTestNRaas.package");
                    sb.AppendLine("CHECK optional mod from resources\\NRaas: " + (File.Exists(installed5) ? "OK" : "FAIL"));
                }
                finally
                {
                    try { File.Delete(nrZip); } catch { }
                    try { if (Directory.GetFileSystemEntries(nrDir).Length == 0) Directory.Delete(nrDir); } catch { }
                }
            }
            catch (Exception ex)
            {
                sb.AppendLine("SELFTEST ERROR: " + ex);
            }
            File.WriteAllText(Path.Combine(baseDir, "TS3Fix_selftest.txt"), sb.ToString(), new UTF8Encoding(false));
        }
    }

    internal class Settings
    {
        public string GamePath = "";
        public string UserPath = "";
        public bool Dxvk = true;
        public bool Borderless = true;
        public bool Backup = true;
        public bool LaunchAfter = true;
        public bool UnlockFps = false;
        public bool Quality = true;
        public bool Supersample = false;
        public bool Economy = false;
        public bool HighTick = false;
        public bool TinyUI = true;
        public bool SmoothCamera = true;
        public double UIScale = 1.25;
        public int SafeMode = 0;
        public string Resolution = "";
        private string file;

        public Settings(string path)
        {
            file = path;
            Load();
        }

        private static string Get(Dictionary<string, string> d, string k, string def)
        {
            string v;
            return d.TryGetValue(k, out v) ? v : def;
        }

        public void Load()
        {
            if (!File.Exists(file)) return;
            string[] lines;
            try { lines = File.ReadAllLines(file); }
            catch { return; } // заблокированный/битый ini — используем значения по умолчанию
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in lines)
            {
                int i = line.IndexOf('=');
                if (i <= 0 || line.TrimStart().StartsWith("#")) continue;
                d[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
            }
            GamePath = Get(d, "GamePath", GamePath);
            UserPath = Get(d, "UserPath", UserPath);
            Dxvk = Get(d, "Dxvk", "1") == "1";
            Borderless = Get(d, "Borderless", "1") == "1";
            Backup = Get(d, "Backup", "1") == "1";
            LaunchAfter = Get(d, "LaunchAfter", "1") == "1";
            UnlockFps = Get(d, "UnlockFps", "0") == "1";
            Quality = Get(d, "Quality", "1") == "1";
            Supersample = Get(d, "Supersample", "0") == "1";
            Economy = Get(d, "Economy", "0") == "1";
            HighTick = Get(d, "HighTick", "0") == "1";
            TinyUI = Get(d, "TinyUI", "1") == "1";
            SmoothCamera = Get(d, "SmoothCamera", Get(d, "FixedWorld", "1")) == "1";
            double scale;
            UIScale = double.TryParse(Get(d, "UIScale", "1.25"), NumberStyles.Float, CultureInfo.InvariantCulture, out scale) ? scale : 1.25;
            if (UIScale < 1.0) UIScale = 1.0;
            if (UIScale > 3.0) UIScale = 3.0;
            int safe;
            SafeMode = int.TryParse(Get(d, "SafeMode", "0"), out safe) ? safe : 0;
            if (SafeMode < 0) SafeMode = 0;
            if (SafeMode > 4) SafeMode = 4;
            Resolution = Get(d, "Resolution", "");
        }

        public void Save()
        {
            var sb = new StringBuilder();
            sb.AppendLine("# TS3FixLauncher settings");
            sb.AppendLine("GamePath=" + GamePath);
            sb.AppendLine("UserPath=" + UserPath);
            sb.AppendLine("Dxvk=" + (Dxvk ? "1" : "0"));
            sb.AppendLine("Borderless=" + (Borderless ? "1" : "0"));
            sb.AppendLine("Backup=" + (Backup ? "1" : "0"));
            sb.AppendLine("LaunchAfter=" + (LaunchAfter ? "1" : "0"));
            sb.AppendLine("UnlockFps=" + (UnlockFps ? "1" : "0"));
            sb.AppendLine("Quality=" + (Quality ? "1" : "0"));
            sb.AppendLine("Supersample=" + (Supersample ? "1" : "0"));
            sb.AppendLine("Economy=" + (Economy ? "1" : "0"));
            sb.AppendLine("HighTick=" + (HighTick ? "1" : "0"));
            sb.AppendLine("TinyUI=" + (TinyUI ? "1" : "0"));
            sb.AppendLine("SmoothCamera=" + (SmoothCamera ? "1" : "0"));
            sb.AppendLine("UIScale=" + UIScale.ToString("R", CultureInfo.InvariantCulture));
            sb.AppendLine("SafeMode=" + SafeMode);
            sb.AppendLine("Resolution=" + Resolution);
            File.WriteAllText(file, sb.ToString(), new UTF8Encoding(false));
        }
    }

    // Smooth anti-aliased rounded corners (like border-radius in CSS).
    // A clipped Region gives jagged edges; drawing the path ourselves keeps
    // corners clean at any DPI. Text stays sharp via TextRenderer.
    internal static class RoundedUi
    {
        public static GraphicsPath Path(Rectangle bounds, int radius)
        {
            int d = Math.Max(2, Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height)));
            var path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal class SoftButton : Button
    {
        public Color BorderColor { get; set; }
        public Color HoverBackColor { get; set; }
        public Color PressedBackColor { get; set; }
        public int CornerRadius { get; set; }
        public Image InfoImage { get; set; }

        private bool hover;
        private bool pressed;

        public SoftButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer, true);
            FlatStyle = FlatStyle.Flat;
            CornerRadius = 10;
            BorderColor = Color.FromArgb(216, 221, 228);
            HoverBackColor = Color.Empty;
            PressedBackColor = Color.Empty;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            hover = true; Invalidate(); base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hover = false; pressed = false; Invalidate(); base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) pressed = true;
            Invalidate(); base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            pressed = false; Invalidate(); base.OnMouseUp(e);
        }

        private static Color Shift(Color c, int delta)
        {
            return Color.FromArgb(Math.Max(0, Math.Min(255, c.R + delta)),
                                  Math.Max(0, Math.Min(255, c.G + delta)),
                                  Math.Max(0, Math.Min(255, c.B + delta)));
        }

        // Without this the double-buffered corners stay black: the buffer is
        // never erased outside the rounded path. Painting the parent colour
        // first makes the anti-aliased edge blend into the card, not into black.
        private Color ParentBackColor()
        {
            Control p = Parent;
            while (p != null)
            {
                if (p.BackColor != Color.Transparent) return p.BackColor;
                p = p.Parent;
            }
            return Color.FromArgb(30, 33, 38);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (SolidBrush bg = new SolidBrush(ParentBackColor()))
                g.FillRectangle(bg, ClientRectangle);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color fill = Enabled ? BackColor : Shift(BackColor, 18);
            if (Enabled && hover)
            {
                if (HoverBackColor != Color.Empty) fill = HoverBackColor;
                else fill = (fill.R + fill.G + fill.B > 360) ? Shift(fill, -12) : Shift(fill, 10);
            }
            if (Enabled && pressed)
            {
                if (PressedBackColor != Color.Empty) fill = PressedBackColor;
                else fill = Shift(fill, -18);
            }

            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = RoundedUi.Path(r, CornerRadius))
            using (SolidBrush brush = new SolidBrush(fill))
            {
                g.FillPath(brush, path);
                using (Pen pen = new Pen(Enabled ? BorderColor : Shift(BorderColor, 14)))
                    g.DrawPath(pen, path);
            }

            Rectangle tr = new Rectangle(Padding.Left, Padding.Top,
                Math.Max(1, Width - Padding.Left - Padding.Right),
                Math.Max(1, Height - Padding.Top - Padding.Bottom));

            if (InfoImage != null)
            {
                int s = Math.Max(12, Math.Min(18, Height - 8));
                Rectangle ir = new Rectangle(Width - s - 8, (Height - s) / 2, s, s);
                // Default GDI+ interpolation makes a 192px icon look noisy when
                // squeezed into 18px. Bicubic downsampling keeps it clean.
                InterpolationMode oldInterp = g.InterpolationMode;
                PixelOffsetMode oldOffset = g.PixelOffsetMode;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(InfoImage, ir, 0, 0, InfoImage.Width, InfoImage.Height, GraphicsUnit.Pixel);
                g.InterpolationMode = oldInterp;
                g.PixelOffsetMode = oldOffset;
                tr.Width = Math.Max(1, tr.Width - (s + 12));
            }

            TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
            if ((TextAlign & (ContentAlignment.MiddleLeft | ContentAlignment.TopLeft | ContentAlignment.BottomLeft)) != 0)
                flags |= TextFormatFlags.Left;
            else
                flags |= TextFormatFlags.HorizontalCenter;
            Color text = Enabled ? ForeColor : Color.FromArgb(150, 150, 156);
            TextRenderer.DrawText(g, Text, Font, tr, text, flags);

            if (Enabled && Focused)
            {
                Rectangle fr = new Rectangle(3, 3, Width - 7, Height - 7);
                if (fr.Width > 2 && fr.Height > 2)
                    using (GraphicsPath fp = RoundedUi.Path(fr, Math.Max(2, CornerRadius - 3)))
                    using (Pen p = new Pen(text) { DashStyle = DashStyle.Dot })
                        g.DrawPath(p, fp);
            }
        }
    }

    // Layout is done by TableLayoutPanel/Dock; only buttons paint their own
    // rounded shape, so text and focus remain intact.
    internal class MainForm : Form
    {
        private readonly Settings cfg;
        private TextBox tbGame, tbUser, tbSaves, tbBackups;
        private Button cbDxvk, cbBorderless, cbBackup, cbUnlockFps, cbQuality, cbSupersample, cbEconomy, cbHighTick, cbTinyUI, cbSmoothWorld;
        private SoftButton btnPlay, btnLog;
        private PictureBox picGem;
        private Label lblTitle, lblStatus;
        private static Image infoIcon;
        private readonly StringBuilder runLog = new StringBuilder();
        private ToolTip tip;
        private bool darkTheme;
        private Color cText, cBg, cCard, cBorder, cInput, cMuted, cAccent, cBad, cOff;

        public MainForm()
        {
            cfg = new Settings(Paths.ConfigFile);
            if (string.IsNullOrEmpty(cfg.GamePath)) cfg.GamePath = Detector.FindGame() ?? "";
            if (string.IsNullOrEmpty(cfg.UserPath)) cfg.UserPath = Detector.FindUserData() ?? "";
            Text = "TS3Fix · The Sims 3";
            Icon appIcon = LoadAppIcon(256);
            if (appIcon != null) Icon = appIcon;
            if (infoIcon == null) infoIcon = LoadInfoIcon();
            Size = new Size(720, 640);
            MinimumSize = Size;
            StartPosition = FormStartPosition.CenterScreen;
            DoubleBuffered = true;
            Font = new Font("Segoe UI", 9F);
            darkTheme = IsDarkWindows();
            BuildUi();
            ApplyTheme();
            UpdateStatus();
        }

        private static Icon LoadAppIcon(int size = 128)
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("TS3Fix.AppIcon"))
                    if (s != null) return new Icon(s, size, size);
            }
            catch { }
            return null;
        }

        private static Image LoadGemImage()
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("TS3Fix.AppIcon"))
                {
                    if (s == null) return null;
                    using (Icon ico = new Icon(s, 256, 256))
                        return ico.ToBitmap();
                }
            }
            catch { return null; }
        }

        private static Image LoadInfoIcon()
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("TS3Fix.Info"))
                {
                    if (s == null) return null;
                    var ms = new MemoryStream();
                    s.CopyTo(ms);
                    ms.Position = 0;
                    return Image.FromStream(ms);
                }
            }
            catch { return null; }
        }

        private Button[] AllToggles()
        {
            return new[] { cbDxvk, cbBorderless, cbBackup, cbUnlockFps, cbQuality,
                           cbSupersample, cbEconomy, cbHighTick, cbTinyUI, cbSmoothWorld };
        }

        private void BuildUi()
        {
            tip = new ToolTip { AutoPopDelay = 9000, InitialDelay = 400, ReshowDelay = 200 };

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4,
                BackColor = Color.Transparent, Padding = new Padding(20, 18, 20, 18)
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 90));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 170));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 236));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(root);

            // Brand row: crystal, title, live version, log.
            var head = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1,
                BackColor = Color.Transparent, Margin = new Padding(0, 0, 0, 10)
            };
            head.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));
            head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            head.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76));
            head.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            picGem = new PictureBox
            {
                Image = LoadGemImage(), SizeMode = PictureBoxSizeMode.Zoom,
                Dock = DockStyle.Fill, Margin = new Padding(0)
            };
            head.Controls.Add(picGem, 0, 0);

            var titles = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
                BackColor = Color.Transparent, Margin = new Padding(0)
            };
            titles.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            titles.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            titles.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            lblTitle = new Label
            {
                Text = "TS3Fix", Dock = DockStyle.Fill, AutoSize = false,
                Font = new Font("Segoe UI", 17F, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0)
            };
            lblStatus = new Label
            {
                Dock = DockStyle.Fill, AutoSize = false,
                Font = new Font("Segoe UI", 9F), TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(0)
            };
            titles.Controls.Add(lblTitle, 0, 0);
            titles.Controls.Add(lblStatus, 0, 1);
            head.Controls.Add(titles, 1, 0);

            btnLog = new SoftButton
            {
                Text = "Лог", Dock = DockStyle.Fill, FlatStyle = FlatStyle.Flat,
                CornerRadius = 8, Margin = new Padding(10, 20, 0, 20), UseVisualStyleBackColor = false
            };
            btnLog.Click += (s, e) => OpenLog();
            tip.SetToolTip(btnLog, "Лог последнего запуска: что изменил лаунчер и что нашёл в игре");
            head.Controls.Add(btnLog, 2, 0);
            root.Controls.Add(head, 0, 0);

            // Paths card.
            var paths = Card(root, 1, "Папки");
            var ft = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 4,
                BackColor = Color.Transparent
            };
            ft.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 116));
            ft.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            ft.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 34));
            for (int i = 0; i < 4; i++) ft.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));

            tbGame = new TextBox { Text = cfg.GamePath };
            tbUser = new TextBox { Text = cfg.UserPath };
            tbSaves = new TextBox { ReadOnly = true };
            tbBackups = new TextBox { ReadOnly = true };
            FolderRow(ft, 0, "Игра", tbGame, true, "Папка с Game\\Bin и DLC. Меняй, если игра не нашлась сама");
            FolderRow(ft, 1, "Пользователь", tbUser, true, "Папка с saves и Options.ini. Там лежат твои сохранения");
            FolderRow(ft, 2, "Сейвы", tbSaves, false, "Копии сохранений перед запуском. Восстановить можно из бэкапа");
            FolderRow(ft, 3, "Бэкапы", tbBackups, false, "Копии сохранений и файлов, которые меняет лаунчер. Хранятся 5 последних");
            RefreshPathBoxes();
            paths.Controls.Add(ft);

            // Options card: flat toggle chips, standard buttons with text state.
            var options = Card(root, 2, "Настройки");
            var st = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 5,
                BackColor = Color.Transparent
            };
            st.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            st.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            for (int i = 0; i < 5; i++) st.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));

            ToggleRow(st, 0, 0, "DXVK (Vulkan)", cfg.Dxvk, "Переводит графику DX9 в Vulkan. Выключи, если игра не запускается или видны артефакты", out cbDxvk);
            ToggleRow(st, 1, 0, "Без рамки", cfg.Borderless, "Игра на весь экран без рамки окна", out cbBorderless);
            ToggleRow(st, 0, 1, "Бэкап сейвов", cfg.Backup, "Перед запуском копирует сохранения. Хранятся 5 последних копий", out cbBackup);
            ToggleRow(st, 1, 1, "Снять лимит FPS", cfg.UnlockFps, "Убирает упор в 60 кадров. Скорость самой игры не меняется", out cbUnlockFps);
            ToggleRow(st, 0, 2, "Детали и свет", cfg.Quality, "Включает патчи S3SS для текстур, света и анимаций. Разрешение экрана не трогает", out cbQuality);
            ToggleRow(st, 1, 2, "Больше пикселей (4K)", cfg.Supersample, "Добавляет режимы 1440p/4K/5K/6K в меню игры. Для настоящего 4K задай Resolution=3840x2160 в TS3FixLauncher.ini — интерфейс станет мельче", out cbSupersample);
            ToggleRow(st, 0, 3, "Экономная графика", cfg.Economy, "Минимум текстур и света для слабого ноутбука. Перебивает «Детали и свет»", out cbEconomy);
            ToggleRow(st, 1, 3, "Ровнее на 2× скорости", cfg.HighTick, "Обновляет мир чаще: 960 раз в секунду вместо 480. Меньше фризов на ускорении ×2. Работает и вместе с «Плавным миром»: 960 тиков ровно делятся на 120 кадров", out cbHighTick);
            ToggleRow(st, 0, 4, "Крупный интерфейс", cfg.TinyUI, "Увеличивает меню и шрифты через Tiny UI Fix. Размер задаётся строкой UIScale в TS3FixLauncher.ini", out cbTinyUI);
            ToggleRow(st, 1, 4, "Плавный мир", cfg.SmoothCamera, "Всё сразу: ровные 120 кадров, быстрая загрузка лотов и исправленные .world из папки resources\\Worlds (Sunset Valley, IslaParadiso), если они там есть. Оригиналы хранятся в бэкапе. Перебивает только «Снять лимит FPS»", out cbSmoothWorld);
            options.Controls.Add(st);

            // Launch row.
            var footer = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 1,
                BackColor = Color.Transparent
            };
            footer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            btnPlay = new SoftButton
            {
                Text = "Играть", Dock = DockStyle.Fill, FlatStyle = FlatStyle.Flat,
                CornerRadius = 16, Font = new Font("Segoe UI", 12F, FontStyle.Bold),
                Margin = new Padding(0, 0, 0, 8), UseVisualStyleBackColor = false
            };
            tip.SetToolTip(btnPlay, "Применить настройки и запустить игру");
            btnPlay.Click += (s, e) => Run();
            footer.Controls.Add(btnPlay, 0, 0);
            root.Controls.Add(footer, 0, 3);
        }

        private Panel Card(TableLayoutPanel parent, int row, string title)
        {
            var card = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
                Padding = new Padding(14, 6, 14, 10), Margin = new Padding(0),
                BackColor = Color.Transparent
            };
            card.Tag = "card";
            card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var head = new Label
            {
                Text = title.ToUpperInvariant(), Dock = DockStyle.Fill, AutoSize = false,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0)
            };
            head.Tag = "section";
            card.Controls.Add(head, 0, 0);

            var content = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Margin = new Padding(0) };
            content.Tag = "content";
            card.Controls.Add(content, 0, 1);
            parent.Controls.Add(card, 0, row);
            return content;
        }

        private void FolderRow(TableLayoutPanel table, int row, string name, TextBox box, bool selectable, string hint)
        {
            table.Controls.Add(new Label
            {
                Text = name, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(0)
            }, 0, row);

            box.Dock = DockStyle.Fill;
            box.Margin = new Padding(2, 3, 6, 3);
            tip.SetToolTip(box, hint);
            table.Controls.Add(box, 1, row);

            var menu = new ContextMenuStrip();
            menu.Items.Add("Открыть", null, (s, e) => OpenFolder(box.Text.Trim()));
            if (selectable)
                menu.Items.Add("Выбрать...", null, (s, e) => Browse(box, row == 0));
            var btn = new SoftButton
            {
                Text = "...", ContextMenuStrip = menu, FlatStyle = FlatStyle.Flat,
                CornerRadius = 8, Font = new Font("Segoe UI", 9F), Size = new Size(32, 24),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Margin = new Padding(6, 3, 0, 3), UseVisualStyleBackColor = false
            };
            btn.Click += (s, e) => menu.Show(btn, new Point(0, btn.Height));
            tip.SetToolTip(btn, selectable ? "Открыть папку в проводнике или выбрать другую" : "Открыть папку в проводнике");
            table.Controls.Add(btn, 2, row);
        }

        private void ToggleRow(TableLayoutPanel table, int col, int row, string name, bool def, string hint, out Button box)
        {
            box = new SoftButton
            {
                Name = name, Tag = def, Dock = DockStyle.Fill, FlatStyle = FlatStyle.Flat,
                CornerRadius = 12, Font = new Font("Segoe UI", 9F), TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(12, 0, 8, 0), Margin = new Padding(6, 4, 6, 4),
                UseVisualStyleBackColor = false
            };
            SoftButton soft = box as SoftButton;
            if (soft != null) soft.InfoImage = infoIcon;
            Button toggle = box;
            toggle.Click += (s, e) => { toggle.Tag = !IsOn(toggle); StyleToggle(toggle); };
            tip.SetToolTip(toggle, hint);
            table.Controls.Add(box, col, row);
        }

        private static bool IsOn(Button b)
        {
            return b != null && b.Tag is bool && (bool)b.Tag;
        }

        private void StyleToggle(Button b)
        {
            b.Text = (IsOn(b) ? "● " : "○ ") + b.Name;
            b.BackColor = IsOn(b) ? cAccent : cOff;
            b.ForeColor = IsOn(b) ? Color.White : cText;
            SoftButton sb = b as SoftButton;
            if (sb != null)
            {
                sb.BorderColor = IsOn(b) ? cAccent : cBorder;
                sb.HoverBackColor = Color.Empty;
                sb.PressedBackColor = Color.Empty;
            }
        }

        private static bool IsDarkWindows()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize"))
                {
                    object v = k == null ? null : k.GetValue("AppsUseLightTheme");
                    if (v == null && k != null) v = k.GetValue("SystemUsesLightTheme");
                    return v != null && Convert.ToInt32(v) == 0;
                }
            }
            catch { return false; }
        }

        private void ApplyTheme()
        {
            if (darkTheme)
            {
                cText = Color.FromArgb(235, 238, 242);
                cBg = Color.FromArgb(30, 33, 38);
                cCard = Color.FromArgb(40, 44, 50);
                cBorder = Color.FromArgb(72, 78, 86);
                cInput = Color.FromArgb(50, 54, 60);
                cMuted = Color.FromArgb(158, 166, 176);
                cAccent = Color.FromArgb(86, 184, 120);
                cBad = Color.FromArgb(240, 120, 108);
                cOff = Color.FromArgb(52, 56, 62);
            }
            else
            {
                cText = Color.FromArgb(28, 32, 38);
                cBg = Color.FromArgb(242, 244, 247);
                cCard = Color.White;
                cBorder = Color.FromArgb(215, 220, 228);
                cInput = Color.White;
                cMuted = Color.FromArgb(112, 120, 130);
                cAccent = Color.FromArgb(45, 135, 90);
                cBad = Color.FromArgb(185, 70, 60);
                cOff = Color.FromArgb(236, 239, 243);
            }

            BackColor = cBg;
            ApplyThemeTo(Controls);
            foreach (Button b in AllToggles()) StyleToggle(b);
            btnPlay.BackColor = cAccent;
            btnPlay.ForeColor = Color.White;
            btnPlay.BorderColor = cAccent;
            btnPlay.HoverBackColor = Color.FromArgb(55, 155, 100);
            btnPlay.PressedBackColor = Color.FromArgb(38, 115, 75);
            lblTitle.ForeColor = cText;
            lblStatus.ForeColor = cMuted;
        }

        private void ApplyThemeTo(Control.ControlCollection controls)
        {
            foreach (Control c in controls)
            {
                if (c.Tag as string == "card") c.BackColor = cCard;
                else if (c.Tag as string == "content") c.BackColor = cCard;
                else if (c is Panel) c.BackColor = cBg;
                else if (c is TableLayoutPanel) c.BackColor = Color.Transparent;
                else if (c is Label)
                {
                    c.BackColor = Color.Transparent;
                    c.ForeColor = c.Tag as string == "section" ? cAccent : cText;
                }
                else if (c is TextBox)
                {
                    c.BackColor = cInput;
                    c.ForeColor = cText;
                }
                else if (c is Button && c != btnPlay)
                {
                    Button b = (Button)c;
                    if (Array.IndexOf(AllToggles(), b) < 0)
                    {
                        b.BackColor = cOff;
                        b.ForeColor = cText;
                        SoftButton sb = b as SoftButton;
                        if (sb != null) sb.BorderColor = cBorder;
                    }
                }
                if (c.Controls.Count > 0) ApplyThemeTo(c.Controls);
            }
        }

        private void RefreshPathBoxes()
        {
            if (tbSaves != null) tbSaves.Text = string.IsNullOrEmpty(tbUser.Text) ? "" : Path.Combine(tbUser.Text.Trim(), "saves");
            if (tbBackups != null) tbBackups.Text = Paths.BackupDir;
        }

        private static string FlavorName(Detector.Flavor flavor)
        {
            switch (flavor)
            {
                case Detector.Flavor.Steam: return "Steam";
                case Detector.Flavor.Retail: return "розница";
                case Detector.Flavor.EA: return "EA App";
                case Detector.Flavor.EA_Old: return "EA App (старая версия)";
                default: return "не распознана";
            }
        }

        private void UpdateStatus()
        {
            if (lblStatus == null) return;
            string game = tbGame == null ? "" : tbGame.Text.Trim();
            if (string.IsNullOrEmpty(game))
            {
                lblStatus.Text = "Папка игры не выбрана";
                lblStatus.ForeColor = cMuted;
                return;
            }

            Detector.Flavor flavor = Detector.GetFlavor(game);
            string name = FlavorName(flavor);
            string ver = Detector.VersionString(game);
            if (!string.IsNullOrEmpty(ver)) name += " " + ver;
            bool supported = flavor == Detector.Flavor.Steam || flavor == Detector.Flavor.Retail || flavor == Detector.Flavor.EA;
            if (supported)
            {
                lblStatus.Text = "Версия: " + name;
                lblStatus.ForeColor = cMuted;
            }
            else
            {
                lblStatus.Text = "Версия: " + name + " — патчи по сигнатурам";
                lblStatus.ForeColor = cBad;
            }
            if (tip != null) tip.SetToolTip(lblStatus, Worker.EnabledPatches(cfg, flavor));
        }

        private void Browse(TextBox tb, bool game)
        {
            var d = new FolderBrowserDialog { Description = game ? "Папка игры" : "Папка пользователя" };
            if (!string.IsNullOrEmpty(tb.Text)) d.SelectedPath = tb.Text;
            if (d.ShowDialog(this) == DialogResult.OK)
            {
                tb.Text = game ? (Detector.NormalizeGameRoot(d.SelectedPath) ?? d.SelectedPath) : d.SelectedPath;
                cfg.GamePath = tbGame.Text.Trim();
                cfg.UserPath = tbUser.Text.Trim();
                cfg.Save();
                RefreshPathBoxes();
                UpdateStatus();
            }
        }

        private static void OpenFolder(string p)
        {
            try
            {
                if (!string.IsNullOrEmpty(p) && Directory.Exists(p)) Process.Start("explorer.exe", "\"" + p + "\"");
            }
            catch { }
        }

        private void Log(string s)
        {
            runLog.AppendLine(s);
        }

        private void FlushLog()
        {
            try { File.WriteAllText(Paths.LogFile, runLog.ToString(), new UTF8Encoding(false)); }
            catch { }
        }

        private void OpenLog()
        {
            string path = Paths.LogFile;
            try
            {
                if (!File.Exists(path))
                    File.WriteAllText(path, runLog.Length == 0 ? "Лог пока пуст — нажми «Играть»\r\n" : runLog.ToString(), new UTF8Encoding(false));

                Process.Start(new ProcessStartInfo
                {
                    FileName = "notepad.exe",
                    Arguments = "\"" + path + "\"",
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Не удалось открыть лог:\n" + ex.Message, "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void Run()
        {
            cfg.GamePath = tbGame.Text.Trim();
            cfg.UserPath = tbUser.Text.Trim();
            RefreshPathBoxes();
            cfg.Dxvk = IsOn(cbDxvk);
            cfg.Borderless = IsOn(cbBorderless);
            cfg.Backup = IsOn(cbBackup);
            cfg.LaunchAfter = true;
            cfg.UnlockFps = IsOn(cbUnlockFps);
            cfg.Quality = IsOn(cbQuality);
            cfg.Supersample = IsOn(cbSupersample);
            cfg.Economy = IsOn(cbEconomy);
            cfg.HighTick = IsOn(cbHighTick);
            cfg.TinyUI = IsOn(cbTinyUI);
            cfg.SmoothCamera = IsOn(cbSmoothWorld);
            cfg.Save();

            btnPlay.Enabled = false;
            runLog.Length = 0;
            Log("=== " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ===");
            Log("Игра: " + cfg.GamePath);
            Log("Пользователь: " + cfg.UserPath);
            Log("Версия: " + Detector.VersionString(cfg.GamePath));
            Log(Worker.EnabledPatches(cfg, Detector.GetFlavor(cfg.GamePath)));
            try
            {
                Worker.Apply(cfg, Log);
            }
            catch (Exception ex)
            {
                Log("ОШИБКА: " + ex.Message);
                MessageBox.Show(this, "Не удалось применить патчи:\n" + ex.Message, "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                btnPlay.Enabled = true;
                FlushLog();
                UpdateStatus();
            }
        }
    }

    internal static class Worker
    {
        public delegate void Logger(string s);

        private static void Extract(string resource, string dest, Logger log)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
            {
                if (s == null) throw new Exception("В exe нет ресурса " + resource);
                string tmp = dest + ".tmp";
                using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write))
                {
                    s.CopyTo(f);
                }
                File.Copy(tmp, dest, true);
                File.Delete(tmp);
                log("  " + Path.GetFileName(dest) + " (" + new FileInfo(dest).Length + " байт)");
            }
        }

        // Disabling a component must also remove the file installed by earlier runs,
        // otherwise the old DLL keeps loading even in SafeMode.
        private static void RemoveInstalled(string path, string backupDir, string label, Logger log)
        {
            if (!File.Exists(path)) return;
            try
            {
                File.Copy(path, Path.Combine(backupDir, Path.GetFileName(path)), true);
                File.Delete(path);
                log("  " + label + ": удалён файл прошлого запуска " + Path.GetFileName(path) + " (копия в бэкапе)");
            }
            catch (Exception ex)
            {
                log("  " + label + ": не удалось удалить " + Path.GetFileName(path) + ": " + ex.Message);
            }
        }

        private static bool EnsureLaa(string exe, string backupDir, Logger log)
        {
            if (!File.Exists(exe))
            {
                log("  " + Path.GetFileName(exe) + " не найден, пропуск");
                return false;
            }
            byte[] data = File.ReadAllBytes(exe);
            if (data.Length < 0x40) return false;
            int pe = BitConverter.ToInt32(data, 0x3C);
            if (pe <= 0 || pe + 24 > data.Length)
            {
                log("  " + Path.GetFileName(exe) + ": не PE-файл");
                return false;
            }
            int ch = pe + 4 + 18;
            ushort flags = BitConverter.ToUInt16(data, ch);
            if ((flags & 0x20) != 0)
            {
                log("  " + Path.GetFileName(exe) + ": 4 ГБ уже включён");
                return false;
            }
            File.Copy(exe, Path.Combine(backupDir, Path.GetFileName(exe)), true);
            data[ch] = (byte)(data[ch] | 0x20);
            File.WriteAllBytes(exe, data);
            log("  " + Path.GetFileName(exe) + ": включён Large Address Aware (до 4 ГБ)");
            return true;
        }

        private static void CopyDir(string src, string dst)
        {
            if (!Directory.Exists(src)) return;
            Directory.CreateDirectory(dst);
            foreach (string f in Directory.GetFiles(src))
                File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
            foreach (string d in Directory.GetDirectories(src))
                CopyDir(d, Path.Combine(dst, Path.GetFileName(d)));
        }

        private static void PruneBackups(int keep)
        {
            string root = Path.Combine(Paths.WorkDir, "Backups");
            if (!Directory.Exists(root)) return;
            var dirs = new List<DirectoryInfo>();
            foreach (string d in Directory.GetDirectories(root))
            {
                string name = Path.GetFileName(d);
                if (Regex.IsMatch(name, @"^\d{8}_\d{6}$")) dirs.Add(new DirectoryInfo(d));
            }
            dirs.Sort((a, b) => string.CompareOrdinal(b.Name, a.Name));
            for (int i = keep; i < dirs.Count; i++)
                try { dirs[i].Delete(true); } catch { }
        }

        private static void CollectCrashLogs(string userDir, string backupDir, Logger log)
        {
            var files = new List<string>();
            try { files.AddRange(Directory.GetFiles(userDir, "xcpt*.txt")); } catch { }
            string s3ssLog = Path.Combine(userDir, "S3SS", "S3SS_LOG.txt");
            if (File.Exists(s3ssLog)) files.Add(s3ssLog);
            if (files.Count == 0) return;
            string crashDir = Path.Combine(backupDir, "crash");
            Directory.CreateDirectory(crashDir);
            foreach (string f in files)
                try { File.Copy(f, Path.Combine(crashDir, Path.GetFileName(f)), true); } catch { }
            log("  логи вылетов скопированы: " + files.Count);
        }

        private static void LogLastCrash(string userDir, Logger log)
        {
            try
            {
                string[] files = Directory.GetFiles(userDir, "xcpt*.txt");
                if (files.Length == 0) return;
                string newest = files[0];
                DateTime last = File.GetLastWriteTime(newest);
                foreach (string f in files)
                {
                    DateTime t = File.GetLastWriteTime(f);
                    if (t > last) { last = t; newest = f; }
                }
                if (last < DateTime.Now.AddMinutes(-5)) return;
                string[] lines = File.ReadAllLines(newest);
                log("Последний xcpt (" + Path.GetFileName(newest) + "):");
                int n = Math.Min(lines.Length, 30);
                for (int i = 0; i < n; i++) log("  " + lines[i]);
            }
            catch { }
        }

        private static string NormalizeId(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Trim().TrimStart('0', 'x', 'X');
            uint v;
            return uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v) ? v.ToString("x") : "";
        }

        private static void EnsureGpuEntry(string gameBin, string userDir, string backupDir, Logger log)
        {
            string options = Path.Combine(userDir, "Options.ini");
            string sgr = Path.Combine(gameBin, "GraphicsCards.sgr");
            if (!File.Exists(options) || !File.Exists(sgr)) return;

            string vendor = "", device = "";
            foreach (string line in File.ReadAllLines(options))
            {
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                if (!line.Substring(0, eq).Trim().Equals("lastdevice", StringComparison.OrdinalIgnoreCase)) continue;
                string[] p = line.Substring(eq + 1).Trim().Split(';');
                if (p.Length >= 3) { vendor = NormalizeId(p[1]); device = NormalizeId(p[2]); }
                break;
            }
            if (string.IsNullOrEmpty(vendor) || string.IsNullOrEmpty(device)) return;

            string alias;
            if (vendor == "10de") alias = "GeForce GTX 580";
            else if (vendor == "1002") alias = "Radeon HD 7970";
            else if (vendor == "8086") alias = "Mobile SandyBridge GT2";
            else return;

            string[] lines = File.ReadAllLines(sgr);
            int vendorLine = -1;
            for (int i = 0; i < lines.Length; i++)
            {
                string t = lines[i].Trim();
                if (!t.StartsWith("vendor ", StringComparison.OrdinalIgnoreCase)) continue;
                foreach (string tk in t.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
                    if (NormalizeId(tk) == vendor) { vendorLine = i; break; }
                if (vendorLine >= 0) break;
            }
            if (vendorLine < 0) return;

            for (int i = vendorLine + 1; i < lines.Length; i++)
            {
                string t = lines[i].Trim();
                if (t.StartsWith("vendor ", StringComparison.OrdinalIgnoreCase) || t.Equals("end", StringComparison.OrdinalIgnoreCase)) break;
                if (!t.StartsWith("card ", StringComparison.OrdinalIgnoreCase)) continue;
                string[] tok = t.Substring(5).Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (tok.Length > 0 && NormalizeId(tok[0]) == device) return;
            }

            var list = new List<string>(lines);
            list.Insert(vendorLine + 1, "\tcard 0x" + device + " \"" + alias + "\"");
            File.Copy(sgr, Path.Combine(backupDir, "GraphicsCards.sgr"), true);
            File.WriteAllLines(sgr, list.ToArray());
            log("  GraphicsCards.sgr: видеокарта 0x" + device + " -> " + alias);
        }

        private static void EnsureSmoothPatchPackage(string userDir, string backupDir, Logger log)
        {
            string mods = Path.Combine(userDir, "Mods");
            string packages = Path.Combine(mods, "Packages");
            Directory.CreateDirectory(packages);
            string dest = Path.Combine(packages, "ld_SmoothPatch.package");
            Extract("TS3Fix.ld_SmoothPatch.package", dest, log);

            string cfgPath = Path.Combine(mods, "resource.cfg");
            string line = "packedfile Packages/*.package";
            if (File.Exists(cfgPath))
            {
                string text = File.ReadAllText(cfgPath);
                if (text.IndexOf("Packages", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    text.IndexOf("*.package", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    log("  resource.cfg: уже настроен");
                    return;
                }
                File.Copy(cfgPath, Path.Combine(backupDir, "resource.cfg"), true);
                File.AppendAllText(cfgPath, "\r\n" + line + "\r\n", new UTF8Encoding(false));
                log("  resource.cfg: добавлен " + line);
            }
            else
            {
                File.WriteAllText(cfgPath,
                    "priority 500\r\n" + line + "\r\npackedfile Packages/*/*.package\r\n",
                    new UTF8Encoding(false));
                log("  resource.cfg: создан");
            }
        }

        // NRaas (Overwatch / ErrorTrap) cannot be downloaded from nraas.net by the
        // launcher: the site gates downloads behind Cloudflare. If the user drops
        // the zips into resources\NRaas, install their .package files automatically.
        private static bool SameStream(Stream a, Stream b)
        {
            byte[] x, y;
            using (var sha = SHA256.Create()) { x = sha.ComputeHash(a); y = sha.ComputeHash(b); }
            return BitConverter.ToString(x) == BitConverter.ToString(y);
        }

        private static int EnsureOptionalMods(Settings cfg, string backupRoot, Logger log)
        {
            string dir = Path.Combine(Paths.WorkDir, "resources", "NRaas");
            if (!Directory.Exists(dir)) return 0;
            string dest = Path.Combine(cfg.UserPath, "Mods", "Packages");
            Directory.CreateDirectory(dest);
            int installed = 0;
            var sources = new List<string>(Directory.GetFiles(dir, "*.zip"));
            sources.AddRange(Directory.GetFiles(dir, "*.package"));
            foreach (string src in sources)
            {
                try
                {
                    if (src.EndsWith(".package", StringComparison.OrdinalIgnoreCase))
                    {
                        string name = Path.GetFileName(src);
                        string target = Path.Combine(dest, name);
                        if (File.Exists(target))
                        {
                            using (var a = File.OpenRead(src))
                            using (var b = File.OpenRead(target))
                                if (SameStream(a, b)) continue;
                            File.Copy(target, Path.Combine(backupRoot, name), true);
                        }
                        File.Copy(src, target, true);
                        log("  " + name + ": установлен из resources\\NRaas");
                        installed++;
                        continue;
                    }
                    using (var zip = ZipFile.OpenRead(src))
                    {
                        foreach (ZipArchiveEntry entry in zip.Entries)
                        {
                            if (!entry.FullName.EndsWith(".package", StringComparison.OrdinalIgnoreCase)) continue;
                            string name = Path.GetFileName(entry.FullName);
                            if (name.Length == 0) continue;
                            string target = Path.Combine(dest, name);
                            if (File.Exists(target))
                            {
                                using (var a = entry.Open())
                                using (var b = File.OpenRead(target))
                                    if (SameStream(a, b)) continue;
                                File.Copy(target, Path.Combine(backupRoot, name), true);
                            }
                            using (var a = entry.Open())
                            using (var b = File.Create(target))
                                a.CopyTo(b);
                            log("  " + name + ": установлен из " + Path.GetFileName(src));
                            installed++;
                        }
                    }
                }
                catch (Exception ex) { log("  не удалось установить " + Path.GetFileName(src) + ": " + ex.Message); }
            }
            return installed;
        }

        // ellacharmed's fixed worlds are optional: the user drops the patched
        // .world into resources\Worlds next to the launcher. The original is
        // always copied into the run's Backups folder before replacing it.
        // [0] is the real file name in the game; the rest are accepted names
        // for the file the user drops into resources\Worlds.
        private static readonly string[][] FixedWorlds = {
            new[] { "Sunset Valley.world" },
            new[] { "IslaParadiso.world", "Isla Paradiso.world" }
        };

        // Sunset Valley lives in the base game; Island Paradise keeps its world
        // in EP10\GameData\Shared\NonPackaged\Worlds.
        private static string[] WorldDirs(string game)
        {
            var dirs = new List<string>();
            string main = Path.Combine(game, "GameData", "Shared", "NonPackaged", "Worlds");
            if (Directory.Exists(main)) dirs.Add(main);
            try
            {
                foreach (string d in Directory.GetDirectories(game))
                {
                    if (!Path.GetFileName(d).StartsWith("EP", StringComparison.OrdinalIgnoreCase)) continue;
                    string p = Path.Combine(d, "GameData", "Shared", "NonPackaged", "Worlds");
                    if (Directory.Exists(p) && !dirs.Contains(p)) dirs.Add(p);
                }
            }
            catch { }
            return dirs.ToArray();
        }

        private static string BackupWorldName(string game, string dir, string name)
        {
            if (string.Equals(dir, Path.Combine(game, "GameData", "Shared", "NonPackaged", "Worlds"), StringComparison.OrdinalIgnoreCase))
                return name;
            string rel = dir.StartsWith(game, StringComparison.OrdinalIgnoreCase)
                ? dir.Substring(game.Length).TrimStart('\\').Replace('\\', '_') : Path.GetFileName(dir);
            return string.IsNullOrEmpty(rel) ? name : rel + "_" + name;
        }

        private static string FindFixedWorld(string[] names)
        {
            string[] dirs = {
                Path.Combine(Paths.WorkDir, "resources", "Worlds"),
                Path.Combine(Paths.WorkDir, "Worlds"),
                Path.Combine(Paths.WorkDir, "resources")
            };
            foreach (string dir in dirs)
                foreach (string name in names)
                {
                    string p = Path.Combine(dir, name);
                    if (File.Exists(p)) return p;
                }
            return null;
        }

        private static string Sha256(string file)
        {
            using (var stream = File.OpenRead(file))
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
        }

        private static bool EnsureFixedWorlds(string game, string backupDir, Logger log)
        {
            string[] worlds = WorldDirs(game);
            if (worlds.Length == 0) return false;

            bool applied = false, found = false;
            foreach (string[] world in FixedWorlds)
            {
                string src = FindFixedWorld(world);
                if (src == null) continue;
                found = true;
                foreach (string dir in worlds)
                {
                    string dest = Path.Combine(dir, world[0]);
                    if (!File.Exists(dest)) continue;
                    if (Sha256(src) == Sha256(dest))
                    {
                        log("  " + world[0] + ": уже исправленный");
                        continue;
                    }
                    string backupName = BackupWorldName(game, dir, world[0]);
                    File.Copy(dest, Path.Combine(backupDir, backupName), true);
                    File.Copy(src, dest, true);
                    log("  " + world[0] + ": заменён на исправленный (оригинал в бэкапе)");
                    applied = true;
                }
            }
            if (!found) log("  исправленный .world не найден в resources\\Worlds — подмена пропущена");
            return applied;
        }

        // When the toggle is turned off, put the stock world back from the
        // newest backup that contains it. The launcher only ever backs up the
        // file it replaces, so the copy there is the original.
        private static bool RestoreFixedWorlds(string game, Logger log)
        {
            string[] worlds = WorldDirs(game);
            string root = Paths.BackupDir;
            if (worlds.Length == 0 || !Directory.Exists(root)) return false;

            string[] dirs = Directory.GetDirectories(root);
            Array.Sort(dirs, StringComparer.OrdinalIgnoreCase);
            bool restored = false;
            foreach (string[] world in FixedWorlds)
                foreach (string dir in worlds)
                {
                    string dest = Path.Combine(dir, world[0]);
                    if (!File.Exists(dest)) continue;
                    string backupName = BackupWorldName(game, dir, world[0]);
                    for (int i = dirs.Length - 1; i >= 0; i--)
                    {
                        string orig = Path.Combine(dirs[i], backupName);
                        if (!File.Exists(orig)) continue;
                        if (Sha256(orig) == Sha256(dest)) break;
                        File.Copy(orig, dest, true);
                        log("  " + world[0] + ": возвращён оригинал из бэкапа");
                        restored = true;
                        break;
                    }
                }
            return restored;
        }

        private static string PsQ(string s)
        {
            return "'" + (s ?? "").Replace("'", "''") + "'";
        }

        private static string TinyUiSignature(Settings cfg)
        {
            var sb = new StringBuilder();
            sb.Append("v1.5.3|").Append(cfg.UIScale.ToString("R", CultureInfo.InvariantCulture)).Append('|');
            string exe = Path.Combine(cfg.GamePath, "Game", "Bin", "TS3W.exe");
            if (!File.Exists(exe)) exe = Path.Combine(cfg.GamePath, "Game", "Bin", "TS3.exe");
            if (File.Exists(exe))
            {
                FileInfo f = new FileInfo(exe);
                sb.Append(f.Length).Append(':').Append(f.LastWriteTimeUtc.Ticks);
            }
            sb.Append('|').Append(cfg.UserPath).Append('|');
            try
            {
                string mods = Path.Combine(cfg.UserPath, "Mods");
                if (Directory.Exists(mods))
                {
                    string generated = Path.Combine(mods, "TinyUIFix", "tiny-ui-fix.package");
                    foreach (string p in Directory.GetFiles(mods, "*.package", SearchOption.AllDirectories))
                    {
                        if (string.Equals(p, generated, StringComparison.OrdinalIgnoreCase)) continue;
                        FileInfo f = new FileInfo(p);
                        sb.Append(p.Substring(mods.Length)).Append(':').Append(f.Length)
                          .Append(':').Append(f.LastWriteTimeUtc.Ticks).Append(';');
                    }
                }
            }
            catch { }
            return sb.ToString();
        }

        private static int RunHiddenPs(string script, Logger log)
        {
            var psi = new ProcessStartInfo("powershell.exe");
            psi.Arguments = "-NoProfile -ExecutionPolicy Bypass -File \"" + script + "\"";
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.Default;
            psi.StandardErrorEncoding = Encoding.Default;
            try
            {
                using (Process p = Process.Start(psi))
                {
                    System.Threading.Tasks.Task<string> o = p.StandardOutput.ReadToEndAsync();
                    System.Threading.Tasks.Task<string> e = p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(10 * 60 * 1000))
                    {
                        p.Kill();
                        log("  Tiny UI Fix: генерация дольше 10 минут, процесс остановлен");
                    }
                    string all = (o.Result ?? "") + (e.Result ?? "");
                    string[] lines = all.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int i = Math.Max(0, lines.Length - 12); i < lines.Length; i++)
                    {
                        string t = lines[i].Trim();
                        if (t.Length > 0) log("    " + t);
                    }
                    return p.HasExited ? p.ExitCode : -1;
                }
            }
            catch (Exception ex)
            {
                log("  Tiny UI Fix: не удалось запустить PowerShell: " + ex.Message);
                return -1;
            }
        }

        private static void EnsureTinyUi(Settings cfg, Logger log)
        {
            string dir = Path.Combine(Paths.WorkDir, "TinyUIFix");
            string package = Path.Combine(cfg.UserPath, "Mods", "TinyUIFix", "tiny-ui-fix.package");
            string sigFile = Path.Combine(dir, "signature.txt");

            if (!cfg.TinyUI || cfg.UIScale <= 1.001 || cfg.SafeMode > 0)
            {
                try
                {
                    if (File.Exists(package))
                    {
                        File.Delete(package);
                        log("  Tiny UI Fix: пакет удалён (масштаб выключен)");
                    }
                    if (File.Exists(sigFile)) File.Delete(sigFile);
                }
                catch (Exception ex)
                {
                    log("  Tiny UI Fix: не удалось удалить пакет: " + ex.Message);
                }
                return;
            }

            if (!cfg.LaunchAfter) return;

            Directory.CreateDirectory(dir);
            string signature = TinyUiSignature(cfg);
            if (File.Exists(package) && File.Exists(sigFile) &&
                File.ReadAllText(sigFile, new UTF8Encoding(false)) == signature)
            {
                log("  Tiny UI Fix: пакет актуален, генерация пропущена");
                return;
            }

            string zip = Path.Combine(dir, "generator.zip");
            string s3pi = Path.Combine(dir, "s3pi.zip");
            Extract("TS3Fix.TinyUI.zip", zip, log);
            Extract("TS3Fix.DBPF.zip", s3pi, log);

            string gen = Path.Combine(dir, "gen");
            string script = Path.Combine(dir, "run.ps1");
            string order = "'Nucleus', 'VanillaCoreCompatibilityPatch'";
            try
            {
                string modsDir = Path.Combine(cfg.UserPath, "Mods");
                if (Directory.GetFiles(modsDir, "NRaas_*.package", SearchOption.AllDirectories).Length > 0)
                    order += ", 'CompatibilityPatchesForNRaasMods'";
            }
            catch { }
            if (File.Exists(Path.Combine(cfg.UserPath, "Mods", "Packages", "ld_SmoothPatch.package")))
                order += ", 'CompatibilityPatchForSmoothPatch'";

            string ps =
                "$ErrorActionPreference = 'Stop'\r\n" +
                "$gen = " + PsQ(gen) + "\r\n" +
                "Expand-Archive -LiteralPath " + PsQ(zip) + " -DestinationPath $gen -Force\r\n" +
                "$dbpfDir = Join-Path $gen 'Binaries\\DBPF'\r\n" +
                "New-Item -ItemType Directory -Force -Path $dbpfDir | Out-Null\r\n" +
                "Expand-Archive -LiteralPath " + PsQ(s3pi) + " -DestinationPath $dbpfDir -Force\r\n" +
                "$cfg = @{ Nucleus = @{ UIScale = " + cfg.UIScale.ToString("R", CultureInfo.InvariantCulture) +
                    "; DisableRuntimeModMismatchCheck = $true } }\r\n" +
                "$order = @(" + order + ")\r\n" +
                "& (Join-Path $gen 'Use-TinyUIFixForTS3.ps1') -NonInteractive -ChangeResourceCFGToLoadTinyUIFixLast " +
                    "-InstallationPlatform Windows -OverrideSims3Path " + PsQ(cfg.GamePath) +
                    " -OverrideSims3UserDataPath " + PsQ(cfg.UserPath) +
                    " -PatchsetConfiguration $cfg -PatchsetLoadOrder $order\r\n";
            File.WriteAllText(script, ps, new UTF8Encoding(true));

            log("  Tiny UI Fix: генерация пакета, масштаб " + cfg.UIScale.ToString("R", CultureInfo.InvariantCulture) + " (это может занять минуту)");
            int code = RunHiddenPs(script, log);
            if (code != 0 || !File.Exists(package))
            {
                log("  Tiny UI Fix: генерация не удалась (код " + code + ") — игра запустится без масштаба");
                return;
            }
            File.WriteAllText(sigFile, signature, new UTF8Encoding(false));
            log("  Tiny UI Fix: пакет создан (" + new FileInfo(package).Length + " байт)");
        }

        private static bool TryResolution(string text, out int w, out int h)
        {
            w = h = 0;
            if (string.IsNullOrEmpty(text)) return false;
            string[] parts = text.ToLowerInvariant().Split(new[] { 'x', ' ', ',', ';', ':', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            return parts.Length >= 2 && int.TryParse(parts[0], out w) && int.TryParse(parts[1], out h) && w >= 640 && h >= 480;
        }

        private static void UpdateOptions(string userDir, bool borderless, string resolution, bool economy, Logger log)
        {
            string path = Path.Combine(userDir, "Options.ini");
            if (!File.Exists(path))
            {
                log("  Options.ini не найден");
                return;
            }
            string[] lines = File.ReadAllLines(path);
            string refresh = "60";
            foreach (string line in lines)
            {
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                if (line.Substring(0, eq).Trim().Equals("resolution", StringComparison.OrdinalIgnoreCase))
                {
                    string[] p = line.Substring(eq + 1).Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    int r;
                    if (p.Length >= 3 && int.TryParse(p[2], out r) && r > 0) refresh = p[2];
                }
            }

            int width, height;
            if (!TryResolution(resolution, out width, out height))
            {
                Rectangle bounds = Screen.PrimaryScreen.Bounds;
                width = bounds.Width;
                height = bounds.Height;
            }

            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                {"enabletelemetry", "0"},
                {"enableingamestore", "0"},
                {"receiveconnecttns", "0"},
                {"highdetaillots", "1"},
                {"enableobjecthiding", "1"},
                {"simwhileminimized", "0"},
                {"generalreflections", "0"},
                {"resolution", width + " " + height + " " + refresh},
            };
            if (borderless) values["fullscreen"] = "0";
            if (economy)
            {
                values["texturequality"] = "0";
                values["lightingquality"] = "0";
                values["simquality"] = "0";
                values["visualeffects"] = "0";
                values["terrainquality"] = "0";
                values["advancedrendering"] = "0";
            }

            var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var list = new List<string>();
            foreach (string line in lines)
            {
                int eq = line.IndexOf('=');
                if (eq <= 0) { list.Add(line); continue; }
                string key = line.Substring(0, eq).Trim();
                // Superseded by highdetaillots + enableobjecthiding.
                if (key.Equals("maxactivelots", StringComparison.OrdinalIgnoreCase)) continue;
                string val;
                if (values.TryGetValue(key, out val))
                {
                    list.Add(key + " = " + val);
                    found.Add(key);
                }
                else list.Add(line);
            }
            foreach (var kv in values)
                if (!found.Contains(kv.Key)) list.Add(kv.Key + " = " + kv.Value);
            File.WriteAllLines(path, list.ToArray());
            log("  Options.ini: сетевые/телеметрия выключены" + (borderless ? ", безрамочный режим" : "") + (economy ? ", эконом-графика" : "") + ", разрешение " + width + "x" + height);
        }

        private static readonly string[] AllPatches = {
            "AdaptiveWait", "BradyBunchBegone", "CreateFileRandomAccess", "AnimationBlendPatch",
            "GCFinalizeThrottle", "ExpandedCrashLogs", "GCStopWorld", "GCTryToCollect",
            "LightingQualityPatch", "LotStreamingOptimizations", "Mimalloc", "MirrorSettings",
            "StoreFeaturedItemsDisablePatch", "OversizedThreadStackFix", "RefPackDecompressor",
            "ResolutionSpoofer", "SmoothPatchClassic", "SmoothPatchPrecise", "SplitLevelLightingFix",
            "StartupWarningDialogFix", "TimerOptimization", "UncompressedLotTexturesPatch",
            "UncompressedSimTexturesPatch", "WorldCacheSizePatch", "CPUOptimization", "TemplatePatch",
        };

        private static readonly string[] QualityPatches = {
            "AnimationBlendPatch", "BradyBunchBegone", "GCStopWorld", "LightingQualityPatch",
            "SplitLevelLightingFix", "UncompressedLotTexturesPatch", "UncompressedSimTexturesPatch",
        };

        // Only patches whose source contains a byte-pattern fallback. Safe to try on an
        // unrecognized game build; address-only patches stay disabled there.
        private static readonly string[] PatternPatches = {
            "RefPackDecompressor", "CreateFileRandomAccess", "OversizedThreadStackFix",
            "StartupWarningDialogFix", "ExpandedCrashLogs", "StoreFeaturedItemsDisablePatch",
            "LotStreamingOptimizations", "GCFinalizeThrottle", "GCTryToCollect",
            "AnimationBlendPatch", "BradyBunchBegone", "GCStopWorld", "SplitLevelLightingFix",
            "UncompressedLotTexturesPatch", "UncompressedSimTexturesPatch", "SmoothPatchPrecise",
        };

        public static string EnabledPatches(Settings cfg, Detector.Flavor flavor)
        {
            var s = new StringBuilder();
            bool supported = flavor == Detector.Flavor.Steam || flavor == Detector.Flavor.Retail || flavor == Detector.Flavor.EA;
            if (supported)
            {
                s.AppendLine("S3SS 1.6.3 — включены 12 патчей ядра:");
                s.AppendLine("  RefPackDecompressor, Mimalloc, OversizedThreadStackFix, CPUOptimization,");
                s.AppendLine("  CreateFileRandomAccess, TimerOptimization, StartupWarningDialogFix, ExpandedCrashLogs,");
                s.AppendLine("  StoreFeaturedItemsDisablePatch, LotStreamingOptimizations, GCFinalizeThrottle, GCTryToCollect");
                s.AppendLine("SmoothPatchPrecise — включён (tickRate=" + (cfg.HighTick ? "960" : "480")
                    + ", frameRateLimit=" + (cfg.SmoothCamera ? "120" : cfg.UnlockFps ? "0" : "60") + ")");
                s.AppendLine("Плавный мир — " + (cfg.SmoothCamera
                    ? "включён: ровные 120 FPS, " + (cfg.HighTick ? "960" : "480") + " тиков, AdaptiveWait, быстрая загрузка лотов, исправленные .world если есть"
                    : "выключен"));
                s.AppendLine("Патчи качества — " + (cfg.Quality && !cfg.Economy
                    ? "включены: AnimationBlendPatch, BradyBunchBegone, GCStopWorld, LightingQualityPatch, SplitLevelLightingFix, UncompressedLotTexturesPatch, UncompressedSimTexturesPatch"
                    : "выключены"));
                s.AppendLine("ResolutionSpoofer — " + (cfg.Supersample ? "включён (1440p/4K/5K/6K)" : "выключен"));
            }
            else
            {
                s.AppendLine("S3SS 1.6.3 — версия не распознана, включены только патчи с проверенными сигнатурами:");
                s.AppendLine("  RefPackDecompressor, CreateFileRandomAccess, OversizedThreadStackFix, StartupWarningDialogFix,");
                s.AppendLine("  ExpandedCrashLogs, StoreFeaturedItemsDisablePatch, LotStreamingOptimizations, GCFinalizeThrottle, GCTryToCollect");
                s.AppendLine("Патчи качества — " + (cfg.Quality && !cfg.Economy
                    ? "включены: AnimationBlendPatch, BradyBunchBegone, GCStopWorld, SplitLevelLightingFix, UncompressedLotTexturesPatch, UncompressedSimTexturesPatch"
                    : "выключены"));
                s.AppendLine("SmoothPatchPrecise — включён (tickRate=" + (cfg.HighTick ? "960" : "480")
                    + ", frameRateLimit=" + (cfg.SmoothCamera ? "120" : cfg.UnlockFps ? "0" : "60") + ")");
                s.AppendLine("Плавный мир — " + (cfg.SmoothCamera ? "включён (настройки тайминга, .world не трогается)" : "выключен"));
                s.AppendLine("Адресные патчи выключены: Mimalloc, CPUOptimization, LightingQualityPatch, TimerOptimization, AdaptiveWait, ResolutionSpoofer, SmoothPatchClassic");
            }
            s.AppendLine("Всегда: Ultimate ASI Loader (wininet.dll), Large Address Aware");
            s.AppendLine("ld_SmoothPatch.package: ставится вместе с SmoothPatchPrecise (CAS/Create-A-Style/стройка; рекомендация автора S3SS)");
            s.AppendLine("DXVK 3.1.1 — " + (cfg.Dxvk ? "включён (d3d9.dll)" : "выключен"));
            s.AppendLine("Tiny UI Fix 1.5.3 — " + (cfg.TinyUI && cfg.SafeMode == 0 && cfg.UIScale > 1.001
                ? "включён, масштаб " + cfg.UIScale.ToString("R", CultureInfo.InvariantCulture)
                : "выключен"));
            s.AppendLine("Без рамки — " + (cfg.Borderless ? "включено" : "выключено"));
            s.AppendLine("Эконом-графика — " + (cfg.Economy ? "включена" : "выключена"));
            s.AppendLine("Кэши — только если появился xcpt*.txt (копии в Backups)");
            return s.ToString();
        }

        private static void PatchBlock(StringBuilder s, string name, bool enabled)
        {
            s.AppendLine("[patches." + name + "]");
            s.AppendLine("enabled = " + (enabled ? "true" : "false"));
            s.AppendLine();
        }

        public static string Toml(bool dxvk, bool borderless, bool unlockFps, bool quality, bool supersample, bool economy, bool highTick, bool smoothCamera, Detector.Flavor flavor)
        {
            // A fixed frame rate gives even frame times; "unlimited" on a high-refresh
            // monitor makes the game present frames at an uneven pace, which reads as
            // a ragged/torn world. 120 is exactly half of 240 Hz; both 480 and 960
            // TPS divide evenly into it, so the 2x-speed option can stay effective.
            int tickRate = highTick ? 960 : 480;
            int frameRate = smoothCamera ? 120 : (unlockFps ? 0 : 60);
            var s = new StringBuilder();
            s.AppendLine("# Generated by TS3FixLauncher - не редактировать вручную");
            s.AppendLine("[meta]");
            s.AppendLine("version = 1");
            s.AppendLine();

            bool supported = flavor == Detector.Flavor.Steam || flavor == Detector.Flavor.Retail || flavor == Detector.Flavor.EA;
            if (supported)
            {
                string[] core = {
                    "RefPackDecompressor", "Mimalloc", "OversizedThreadStackFix", "CPUOptimization",
                    "CreateFileRandomAccess", "TimerOptimization", "StartupWarningDialogFix",
                    "ExpandedCrashLogs", "StoreFeaturedItemsDisablePatch",
                    "GCFinalizeThrottle", "GCTryToCollect",
                };
                foreach (string p in core) PatchBlock(s, p, true);
                foreach (string p in QualityPatches) PatchBlock(s, p, quality && !economy);

                // Faster lot rebuilds: the default 2 objects / 16 ms leaves objects
                // popping in while the camera moves, which looks like a torn world.
                s.AppendLine("[patches.LotStreamingOptimizations]");
                s.AppendLine("enabled = true");
                if (smoothCamera)
                {
                    s.AppendLine("objectThrottle = true");
                    s.AppendLine("mapViewBlocker = true");
                    s.AppendLine("visibilityOverride = true");
                    s.AppendLine("streamingSettings = true");
                    s.AppendLine("objectsPerLot = 16");
                    s.AppendLine("delayMs = 4");
                    s.AppendLine("cameraSpeedThreshold = 10.0");
                }
                s.AppendLine();

                PatchBlock(s, "AdaptiveWait", smoothCamera);
                PatchBlock(s, "MirrorSettings", false);
                PatchBlock(s, "SmoothPatchClassic", false);
                PatchBlock(s, "WorldCacheSizePatch", false);
                PatchBlock(s, "ResolutionSpoofer", supersample);

                s.AppendLine("[patches.SmoothPatchPrecise]");
                s.AppendLine("enabled = true");
                s.AppendLine("tickRateLimit = " + tickRate.ToString(CultureInfo.InvariantCulture) + ".0");
                s.AppendLine("frameRateLimit = " + frameRate.ToString(CultureInfo.InvariantCulture) + ".0");
                // -1 = match the active frame rate; a fixed 30 FPS cap here makes the
                // game choppy whenever the window briefly loses focus.
                s.AppendLine("frameRateLimitInactive = -1.0");
                s.AppendLine("\"Tick at most once per frame\" = false");
                s.AppendLine();
            }
            else
            {
                foreach (string p in AllPatches)
                {
                    // SmoothPatchPrecise is written once below with its full settings;
                    // declaring the table here too makes the whole TOML invalid.
                    if (p == "SmoothPatchPrecise") continue;
                    bool enabled = false;
                    if (Array.IndexOf(PatternPatches, p) >= 0)
                    {
                        enabled = Array.IndexOf(QualityPatches, p) < 0 || (quality && !economy);
                    }
                    PatchBlock(s, p, enabled);
                }

                s.AppendLine("[patches.SmoothPatchPrecise]");
                s.AppendLine("enabled = true");
                s.AppendLine("tickRateLimit = " + tickRate.ToString(CultureInfo.InvariantCulture) + ".0");
                s.AppendLine("frameRateLimit = " + frameRate.ToString(CultureInfo.InvariantCulture) + ".0");
                // -1 = match the active frame rate; a fixed 30 FPS cap here makes the
                // game choppy whenever the window briefly loses focus.
                s.AppendLine("frameRateLimitInactive = -1.0");
                s.AppendLine("\"Tick at most once per frame\" = false");
                s.AppendLine();
            }

            s.AppendLine("[qol.ui]");
            s.AppendLine("toggle_key = 45");
            s.AppendLine("disable_hooks = false");
            s.AppendLine("disable_overlay = " + (dxvk ? "true" : "false").ToLowerInvariant());
            s.AppendLine("font_scale = 1.0");
            s.AppendLine();
            s.AppendLine("[qol.memory_monitor]");
            s.AppendLine("enabled = true");
            s.AppendLine("warning_threshold = 3.5");
            s.AppendLine("warning_style = \"overlay\"");
            s.AppendLine();
            s.AppendLine("[qol.borderless_window]");
            s.AppendLine("mode = \"" + (borderless ? "fullscreen" : "disabled") + "\"");
            return s.ToString();
        }

        private static string CleanMarker(string userDir) { return Path.Combine(userDir, "TS3Fix_last_clean.txt"); }

        // S3SS writes the real result of every patch into S3SS_LOG.txt. Counting it
        // is the only reliable way to say "9 of 12 patches actually installed"
        // instead of just listing what the generated TOML asked for.
        private static string S3ssStatus(string userDir)
        {
            string p = Path.Combine(userDir, "S3SS", "S3SS_LOG.txt");
            if (!File.Exists(p)) return "S3SS_LOG.txt ещё нет — проверка появится после первого запуска игры";
            var ok = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var bad = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (string line in File.ReadLines(p))
                {
                    string tag = null;
                    foreach (Match m in Regex.Matches(line, @"\[([^\]]+)\]"))
                    {
                        string t = m.Groups[1].Value;
                        if (t != "INFO" && t != "WARN" && t != "ERROR" && t != "DEBUG") tag = t;
                    }
                    string low = line.ToLowerInvariant();
                    bool success = !low.Contains("hook installed") &&
                        (low.Contains("successfully installed") || low.Contains("installed successfully")
                         || low.Contains("installed at 0x") || Regex.IsMatch(low, @"\binstalled\s*$"));
                    if (success)
                    {
                        // The CPU patch logs its result without a [Tag] on that line.
                        if (tag == null && low.Contains("cpu optimization")) tag = "CPUOptimization";
                        if (tag != null) ok.Add(tag);
                    }
                    else if (low.Contains("failed") || low.Contains("not found") || low.Contains("error"))
                        bad.Add(tag ?? "?");
                }
            }
            catch (Exception ex) { return "не удалось прочитать S3SS_LOG.txt: " + ex.Message; }
            string s = "S3SS по прошлому запуску: встало " + ok.Count + ", с ошибками " + bad.Count;
            if (bad.Count > 0) s += " (" + string.Join(", ", bad) + ")";
            return s;
        }

        private static bool NeedCacheClean(string userDir)
        {
            string raw = "";
            try { raw = File.ReadAllText(CleanMarker(userDir)).Trim(); }
            catch { }

            DateTime last = DateTime.MinValue;
            DateTime parsed;
            // Old markers stored only yyyy-MM-dd (midnight), which caused the caches
            // to be wiped on every launch on the same day after a crash.
            if (DateTime.TryParseExact(raw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed))
                last = parsed;
            else if (DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out parsed))
                last = parsed;

            try
            {
                foreach (string f in Directory.GetFiles(userDir, "xcpt*.txt"))
                    if (File.GetLastWriteTime(f) > last) return true;
            }
            catch { }
            return false;
        }

        public static void Apply(Settings cfg, Logger log)
        {
            string game = cfg.GamePath;
            string user = cfg.UserPath;
            if (string.IsNullOrEmpty(game) || !Directory.Exists(Path.Combine(game, "Game", "Bin")))
                throw new Exception("Папка игры не найдена или неверная: " + game);
            if (string.IsNullOrEmpty(user) || !Directory.Exists(user))
                throw new Exception("Папка пользователя не найдена: " + user);

            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string backupRoot = Paths.BackupRoot(stamp);
            string gameBin = Path.Combine(game, "Game", "Bin");
            Detector.Flavor flavor = Detector.GetFlavor(game);

            log("Игра: " + game);
            log("Пользователь: " + user);
            log("Версия: " + Detector.VersionDetail(game));
            log("DLC: " + Detector.ListPacks(game));

            Directory.CreateDirectory(backupRoot);
            PruneBackups(5);

            if (cfg.Backup)
            {
                string saves = Path.Combine(user, "saves");
                if (Directory.Exists(saves))
                {
                    CopyDir(saves, Path.Combine(backupRoot, "saves"));
                    log("Бэкап сейвов создан: " + Path.Combine(backupRoot, "saves"));
                }
                else log("Папка saves не найдена, бэкап пропущен");
                if (File.Exists(Path.Combine(user, "Options.ini")))
                    File.Copy(Path.Combine(user, "Options.ini"), Path.Combine(backupRoot, "Options.ini"), true);
                CollectCrashLogs(user, backupRoot, log);
            }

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

            log("Память (4 ГБ):");
            if (cfg.SafeMode >= 4)
                log("  SafeMode 4: LAA не трогается");
            else
            {
                EnsureLaa(Path.Combine(gameBin, "TS3.exe"), backupRoot, log);
                EnsureLaa(Path.Combine(gameBin, "TS3W.exe"), backupRoot, log);
            }

            string s3ssDir = Path.Combine(user, "S3SS");
            Directory.CreateDirectory(s3ssDir);
            string toml = Path.Combine(s3ssDir, "S3SS.toml");
            if (cfg.SafeMode >= 1)
                log("SafeMode: S3SS.toml не меняется");
            else
            {
                if (File.Exists(toml)) File.Copy(toml, Path.Combine(backupRoot, "S3SS.toml"), true);
                File.WriteAllText(toml, Toml(cfg.Dxvk, cfg.Borderless, cfg.UnlockFps, cfg.Quality, cfg.Supersample, cfg.Economy, cfg.HighTick, cfg.SmoothCamera, flavor), new UTF8Encoding(false));
                log("Настройки S3SS записаны (патчи включены при каждом запуске)");
            }

            if (cfg.SafeMode >= 4)
                log("SafeMode 4: Options.ini и GraphicsCards.sgr не трогаются");
            else
            {
                UpdateOptions(user, cfg.Borderless, cfg.Resolution, cfg.Economy, log);
                EnsureGpuEntry(gameBin, user, backupRoot, log);
            }
            // Upstream S3SS explicitly recommends keeping the original Smooth Patch
            // package: the ASI handles frame/tick pacing, while the package fixes
            // CAS clothes loading, Create-A-Style and Build/Buy catalogue lag.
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

            bool worldFixed = false;
            if (!cfg.SmoothCamera)
            {
                if (RestoreFixedWorlds(game, log)) log("Плавный мир выключен — возвращён стоковый .world");
            }
            else if (cfg.SafeMode < 3)
                worldFixed = EnsureFixedWorlds(game, backupRoot, log);
            else log("SafeMode: файлы .world не меняются");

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
                        File.Copy(p, Path.Combine(backupRoot, c), true);
                        File.Delete(p);
                        n++;
                    }
                    File.WriteAllText(CleanMarker(user), DateTime.Now.ToString("O", CultureInfo.InvariantCulture), new UTF8Encoding(false));
                    log("Кэшей удалено: " + n + " (копии в бэкапе)");
                }
            }

            EnsureTinyUi(cfg, log);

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
            if (cfg.SafeMode < 4) report.AppendLine("- Options.ini и GraphicsCards.sgr: настройки применены (копии в бэкапе)");
            else report.AppendLine("- Options.ini и GraphicsCards.sgr: не трогались");
            if (cfg.SafeMode < 1 && cfg.Quality && !cfg.Economy) report.AppendLine("- патчи качества: текстуры, свет, анимации");
            if (cfg.SafeMode < 1 && cfg.Supersample) report.AppendLine("- ResolutionSpoofer: суперсэмплинг 1440p/4K/5K/6K (нужен Tiny UI Fix для размера интерфейса)");
            if (cfg.TinyUI && cfg.SafeMode == 0 && cfg.UIScale > 1.001)
                report.AppendLine("- Tiny UI Fix 1.5.3: масштаб интерфейса " + cfg.UIScale.ToString("R", CultureInfo.InvariantCulture) + " (Mods\\TinyUIFix\\tiny-ui-fix.package)");
            if (cfg.Economy && cfg.SafeMode < 4) report.AppendLine("- эконом-графика в Options.ini (слабый ноут)");
            if (cfg.SmoothCamera && cfg.SafeMode < 1)
                report.AppendLine("- плавный мир: 120 FPS, " + (cfg.HighTick ? "960" : "480") + " тиков, AdaptiveWait, лоты грузятся по 16 объектов за 4 мс" + (worldFixed ? ", исправленные .world" : ""));
            else if (cfg.HighTick && cfg.SafeMode < 1) report.AppendLine("- тикрейт 960 вместо 480 (при 2х скорости)");
            if (smoothPatchInstalled) report.AppendLine("- ld_SmoothPatch.package в Mods\\Packages (CAS, одежда, стройка; ставится и вместе с S3SS — рекомендация автора S3SS)");
            else report.AppendLine("- ld_SmoothPatch.package: не установлен/удалён (SafeMode)");
            if (nraas > 0) report.AppendLine("- NRaas: пакетов из resources\\NRaas установлено " + nraas + " (Overwatch/ErrorTrap)");
            if (worldFixed) report.AppendLine("- исправленные .world: Sunset Valley / IslaParadiso (оригиналы в бэкапе)");
            else if (!cfg.SmoothCamera) report.AppendLine("- .world: «Плавный мир» выключен, стоковые файлы возвращены из бэкапа");
            if (cfg.SafeMode < 1) report.AppendLine("- настройки S3SS в " + toml + "; " + s3ss);
            else report.AppendLine("- S3SS.toml: не изменялся");
            if (cleaned) report.AppendLine("- кэши очищены автоматически (копии в бэкапе)");
            if (cfg.Backup) report.AppendLine("- бэкап в " + backupRoot + " (сейвы, Options.ini, логи вылетов; хранятся последние 5 копий)");
            else report.AppendLine("- бэкап сейвов выключен в настройках");
            report.AppendLine("Источники: github.com/sims3fiend/Sims3SettingsSetter, github.com/ThirteenAG/Ultimate-ASI-Loader, github.com/doitsujin/dxvk");
            File.WriteAllText(readme, report.ToString(), new UTF8Encoding(false));

            log("Готово.");

            if (cfg.LaunchAfter)
            {
                string steamExe = null;
                try
                {
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey("SOFTWARE\\Valve\\Steam"))
                    {
                        string p = k != null ? k.GetValue("SteamPath") as string : null;
                        if (!string.IsNullOrEmpty(p))
                        {
                            string c = Path.Combine(p, "steam.exe");
                            if (File.Exists(c)) steamExe = c;
                        }
                    }
                }
                catch { }
                if (string.IsNullOrEmpty(steamExe))
                {
                    string[] cand = { "C:\\Program Files (x86)\\Steam\\steam.exe", "C:\\Program Files\\Steam\\steam.exe" };
                    foreach (string c in cand) if (File.Exists(c)) { steamExe = c; break; }
                }

                if (Detector.IsSteamCopy(game) && !string.IsNullOrEmpty(steamExe))
                {
                    log("Запуск через Steam (app 47890)...");
                    try { Process.Start(steamExe, "-applaunch 47890"); }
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
                                LogLastCrash(user, log);
                                log("Если окно не появилось — подними SafeMode в TS3FixLauncher.ini: 1 без S3SS/ASI, 2 ещё без DXVK, 3 ещё без пакета, 4 только запуск.");
                            }
                            else if (p.MainWindowHandle == IntPtr.Zero)
                                log("Окно игры ещё не появилось — для Sims 3 это нормально, подожди до минуты.");
                            else
                                log("Окно игры появилось, PID " + p.Id);
                        }
                    }
                    catch (Exception ex)
                    {
                        log("Не удалось запустить игру: " + ex.Message);
                        throw;
                    }
                }
            }
        }
    }
}
