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
                if (up != null)
                {
                    if (File.Exists(Path.Combine(up, "Game", "Bin", "TS3W.exe")) ||
                        File.Exists(Path.Combine(up, "Game", "Bin", "TS3.exe"))) return up;
                    // User selected Game\Bin directly.
                    string up2 = Path.GetDirectoryName(up);
                    if (up2 != null &&
                        (File.Exists(Path.Combine(up2, "Game", "Bin", "TS3W.exe")) ||
                         File.Exists(Path.Combine(up2, "Game", "Bin", "TS3.exe")))) return up2;
                }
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
                    string guess = Path.Combine(ea, "The Sims 3");
                    if (Directory.Exists(guess)) return guess;
                    // Other games can also keep Options.ini; only use them as a fallback.
                    foreach (string d in Directory.GetDirectories(ea))
                    {
                        if (File.Exists(Path.Combine(d, "Options.ini"))) return d;
                    }
                }
            }
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string[] fallbacks = {
                Path.Combine(profile, "Documents", "Electronic Arts", "The Sims 3"),
                Path.Combine(profile, "OneDrive", "Documents", "Electronic Arts", "The Sims 3"),
                Path.Combine(profile, "OneDrive", "Документы", "Electronic Arts", "The Sims 3"),
            };
            foreach (string fallback in fallbacks)
                if (Directory.Exists(fallback)) return fallback;
            return null;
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
                case Flavor.EA_Old: return "1.69.43 (build неизвестен)";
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
                case Flavor.Retail: return "репак";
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
}
