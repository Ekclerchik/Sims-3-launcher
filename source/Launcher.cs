using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Reflection;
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
    }

    internal static class Detector
    {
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
                byte[] d = File.ReadAllBytes(exe);
                if (d.Length < 0x40) return Flavor.Unknown;
                int pe = BitConverter.ToInt32(d, 0x3C);
                if (pe <= 0 || pe + 8 > d.Length) return Flavor.Unknown;
                uint stamp = BitConverter.ToUInt32(d, pe + 8);
                if (stamp == 0x52DEC247) return Flavor.Steam;
                if (stamp == 0x52D872DA) return Flavor.Retail;
                if (stamp == 0x6707155C) return Flavor.EA;
                if (stamp == 0x568D4BAC) return Flavor.EA_Old;
                return Flavor.Unknown;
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
                sb.AppendLine("Version: " + (Detector.VersionString(game) ?? ""));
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
                Worker.Apply(cfg, s => sb.AppendLine(s));

                string[] expected = { "Sims3SettingsSetter.asi", "wininet.dll", "d3d9.dll", "TS3.exe", "TS3W.exe" };
                foreach (string f in expected)
                    sb.AppendLine("CHECK " + f + ": " + (File.Exists(Path.Combine(bin, f)) ? "OK" : "FAIL"));
                string tomlText = File.ReadAllText(Path.Combine(user, "S3SS", "S3SS.toml"));
                sb.AppendLine("CHECK S3SS.toml: " + (tomlText.Contains("frameRateLimit = 0.0") ? "OK (unlocked)" : "FAIL"));
                sb.AppendLine("CHECK Options.ini: " + (File.ReadAllText(Path.Combine(user, "Options.ini")).Contains("fullscreen = 0") ? "OK" : "FAIL"));
                sb.AppendLine("CHECK economy graphics: " + (File.ReadAllText(Path.Combine(user, "Options.ini")).Contains("texturequality = 0") ? "OK" : "FAIL"));
                sb.AppendLine("CHECK high tick: " + (tomlText.Contains("tickRateLimit = 960.0") ? "OK" : "FAIL"));
                sb.AppendLine("CHECK SmoothPatch package: " + (File.Exists(Path.Combine(user, "Mods", "Packages", "ld_SmoothPatch.package")) ? "OK" : "FAIL"));
                sb.AppendLine("CHECK resource.cfg: " + (File.Exists(Path.Combine(user, "Mods", "resource.cfg")) ? "OK" : "FAIL"));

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
                sb.AppendLine("CHECK unknown version disables address-only patches: " + (toml2.Contains("[patches.CPUOptimization]" + Environment.NewLine + "enabled = false") ? "OK" : "FAIL"));
                sb.AppendLine("CHECK unknown version enables pattern patches: " + (toml2.Contains("[patches.RefPackDecompressor]" + Environment.NewLine + "enabled = true") ? "OK" : "FAIL"));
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
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in File.ReadAllLines(file))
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
            sb.AppendLine("UIScale=" + UIScale.ToString("R", CultureInfo.InvariantCulture));
            sb.AppendLine("SafeMode=" + SafeMode);
            sb.AppendLine("Resolution=" + Resolution);
            File.WriteAllText(file, sb.ToString(), new UTF8Encoding(false));
        }
    }

    // Lightweight drawing-only controls: no images, no WPF, no extra assemblies.
    internal class BufferedTableLayoutPanel : TableLayoutPanel
    {
        public BufferedTableLayoutPanel()
        {
            DoubleBuffered = true;
        }
    }

    internal class FlatGroupBox : GroupBox
    {
        public Color BorderColor { get; set; }

        public FlatGroupBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer, true);
            BorderColor = Color.Gray;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            using (Pen p = new Pen(BorderColor))
                g.DrawRectangle(p, 0, 14, ClientSize.Width - 1, ClientSize.Height - 15);
            TextRenderer.DrawText(g, Text, Font, new Point(8, 2), ForeColor, TextFormatFlags.NoPadding);
        }
    }

    internal class RoundedButton : Button
    {
        private bool hover;
        public Color BorderColor { get; set; }
        public Color HoverBackColor { get; set; }

        public RoundedButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer, true);
            FlatStyle = FlatStyle.Flat;
            BorderColor = Color.Transparent;
            HoverBackColor = Color.Empty;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            int radius = Math.Min(10, Math.Min(r.Width, r.Height) / 2);
            Color fill = hover && HoverBackColor != Color.Empty ? HoverBackColor : BackColor;
            using (GraphicsPath path = RoundedRect(r, radius))
            using (SolidBrush brush = new SolidBrush(fill))
            using (Pen pen = new Pen(BorderColor))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        internal static GraphicsPath RoundedRect(Rectangle r, int radius)
        {
            GraphicsPath p = new GraphicsPath();
            int d = radius * 2;
            p.AddArc(r.Left, r.Top, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    internal class TickBox : Control
    {
        private bool value;

        public bool Checked
        {
            get { return value; }
            set
            {
                if (this.value == value) return;
                this.value = value;
                Invalidate();
            }
        }

        public TickBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
            Size = new Size(16, 16);
        }

        protected override void OnClick(EventArgs e)
        {
            Checked = !Checked;
            base.OnClick(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space) Checked = !Checked;
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Rectangle r = new Rectangle(1, 1, 14, 14);
            using (GraphicsPath path = RoundedButton.RoundedRect(r, 3))
            using (SolidBrush fill = new SolidBrush(Color.White))
            using (Pen pen = new Pen(Color.FromArgb(140, 140, 145)))
            {
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
            }

            if (Checked)
            {
                using (Pen pen = new Pen(Color.FromArgb(20, 20, 20), 2F))
                {
                    pen.LineJoin = LineJoin.Round;
                    g.DrawLines(pen, new[]
                    {
                        new Point(4, 8),
                        new Point(7, 11),
                        new Point(12, 5)
                    });
                }
            }
        }
    }

    internal class MainForm : Form
    {
        private readonly Settings cfg;
        private TextBox tbGame, tbUser, tbSaves, tbBackups;
        private TickBox cbDxvk, cbBorderless, cbBackup, cbUnlockFps, cbQuality, cbSupersample, cbEconomy, cbHighTick, cbTinyUI;
        private RoundedButton btnPlay;
        private Button btnLog;
        private Label lblStatus, lblMessage;
        private readonly StringBuilder runLog = new StringBuilder();
        private ToolTip tip;
        private bool darkTheme;
        private Color cText, cPanel, cButton, cBorder, cInput, cOk, cBad, cMuted, cPlay, cPlayBorder;

        public MainForm()
        {
            cfg = new Settings(Paths.ConfigFile);
            if (string.IsNullOrEmpty(cfg.GamePath)) cfg.GamePath = Detector.FindGame() ?? "";
            if (string.IsNullOrEmpty(cfg.UserPath)) cfg.UserPath = Detector.FindUserData() ?? "";
            Text = "sims3 launcher";
            Size = new Size(600, 485);
            MinimumSize = Size;
            StartPosition = FormStartPosition.CenterScreen;
            DoubleBuffered = true;
            BackColor = SystemColors.Control;
            ForeColor = Color.Black;
            Font = new Font("Segoe UI", 9F);
            darkTheme = IsDarkWindows();
            BuildUi();
            ApplyTheme();
            UpdateStatus();
        }

        private void BuildUi()
        {
            tip = new ToolTip { AutoPopDelay = 9000, InitialDelay = 400, ReshowDelay = 200 };

            var root = new BufferedTableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4,
                BackColor = Color.Transparent, Padding = new Padding(14, 12, 14, 12)
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 140));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 169));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(root);

            var top = new BufferedTableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
                BackColor = Color.Transparent, Margin = new Padding(0, 0, 0, 6)
            };
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 52));
            lblStatus = new Label
            {
                Dock = DockStyle.Fill, AutoSize = false,
                Font = new Font("Segoe UI", 10F), TextAlign = ContentAlignment.MiddleLeft
            };
            top.Controls.Add(lblStatus, 0, 0);
            btnLog = new Button
            {
                Text = "лог", Dock = DockStyle.Fill, Margin = new Padding(4, 2, 0, 2),
                FlatStyle = FlatStyle.Flat
            };
            btnLog.Click += (s, e) => OpenLog();
            tip.SetToolTip(btnLog, "лог последнего запуска");
            top.Controls.Add(btnLog, 1, 0);
            root.Controls.Add(top, 0, 0);

            var folders = new FlatGroupBox
            {
                Text = "папки", Dock = DockStyle.Fill,
                Padding = new Padding(8, 5, 8, 5), Margin = new Padding(0)
            };
            var ft = new BufferedTableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 4,
                BackColor = Color.Transparent
            };
            ft.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
            ft.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            ft.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 34));
            for (int i = 0; i < 4; i++) ft.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));

            tbGame = new TextBox { Text = cfg.GamePath };
            tbUser = new TextBox { Text = cfg.UserPath };
            tbSaves = new TextBox { ReadOnly = true };
            tbBackups = new TextBox { ReadOnly = true };
            FolderRow(ft, 0, "игра", tbGame, true, "папка с Game\\Bin и DLC");
            FolderRow(ft, 1, "пользователь", tbUser, true, "папка с saves и Options.ini");
            FolderRow(ft, 2, "сейвы", tbSaves, false, "копии сейвов перед запуском");
            FolderRow(ft, 3, "бэкапы", tbBackups, false, "копии сейвов и меняемых файлов");
            RefreshPathBoxes();
            folders.Controls.Add(ft);
            root.Controls.Add(folders, 0, 1);

            var settings = new FlatGroupBox
            {
                Text = "настройки", Dock = DockStyle.Fill,
                Padding = new Padding(8, 5, 8, 5), Margin = new Padding(0, 6, 0, 6)
            };
            var st = new BufferedTableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 5,
                BackColor = Color.Transparent
            };
            st.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            st.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            for (int i = 0; i < 5; i++) st.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));

            CheckRow(st, 0, 0, "DXVK (Vulkan)", cfg.Dxvk, "DX9 в Vulkan; сними, если игра не стартует или идут артефакты", out cbDxvk);
            CheckRow(st, 1, 0, "без рамки", cfg.Borderless, "игра на весь экран без рамки", out cbBorderless);
            CheckRow(st, 0, 1, "бэкап сейвов", cfg.Backup, "копировать сейвы перед запуском; хранится 5 последних копий", out cbBackup);
            CheckRow(st, 1, 1, "снять лимит FPS", cfg.UnlockFps, "убрать лимит 60 FPS; тикрейт остаётся 480", out cbUnlockFps);
            CheckRow(st, 0, 2, "детали и свет", cfg.Quality, "текстуры, свет, тени, анимации. Разрешение не меняется", out cbQuality);
            CheckRow(st, 1, 2, "больше пикселей (4K)", cfg.Supersample, "добавляет 1440p/4K/5K/6K. Для настоящего 4K — Resolution=3840x2160 в ini; интерфейс станет мелким", out cbSupersample);
            CheckRow(st, 0, 3, "экономная графика", cfg.Economy, "минимум текстур и света; перебивает «детали и свет»", out cbEconomy);
            CheckRow(st, 1, 3, "ровнее на 2× скорости", cfg.HighTick, "тикрейт 960 вместо 480 — меньше фризов при ускорении времени", out cbHighTick);
            CheckRow(st, 0, 4, "крупный интерфейс", cfg.TinyUI, "Tiny UI Fix: масштаб UIScale из TS3FixLauncher.ini (по умолчанию 1.25; 1 — без масштаба)", out cbTinyUI);
            settings.Controls.Add(st);
            root.Controls.Add(settings, 0, 2);

            var bottom = new BufferedTableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Color.Transparent
            };
            bottom.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            bottom.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
            btnPlay = new RoundedButton
            {
                Text = "Играть", Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(45, 135, 90),
                ForeColor = Color.White, Font = new Font("Segoe UI", 11F, FontStyle.Bold),
                Margin = new Padding(0)
            };
            btnPlay.BorderColor = Color.FromArgb(80, 190, 130);
            tip.SetToolTip(btnPlay, "применить настройки и запустить игру");
            btnPlay.Click += (s, e) => Run();
            bottom.Controls.Add(btnPlay, 0, 0);
            lblMessage = new Label
            {
                Dock = DockStyle.Fill, AutoSize = false,
                TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0)
            };
            bottom.Controls.Add(lblMessage, 0, 1);
            root.Controls.Add(bottom, 0, 3);
        }

        private void FolderRow(TableLayoutPanel table, int row, string name, TextBox box, bool selectable, string hint)
        {
            table.Controls.Add(new Label
            {
                Text = name, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft
            }, 0, row);

            box.Dock = DockStyle.Fill;
            box.Margin = new Padding(2, 2, 4, 2);
            tip.SetToolTip(box, hint);
            table.Controls.Add(box, 1, row);

            var menu = new ContextMenuStrip();
            menu.Items.Add("открыть", null, (s, e) => OpenFolder(box.Text.Trim()));
            if (selectable)
                menu.Items.Add("выбрать...", null, (s, e) => Browse(box, row == 0));
            var btn = new Button
            {
                Text = "...", ContextMenuStrip = menu,
                Font = new Font("Segoe UI", 9F),
                Size = new Size(28, 22),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Margin = new Padding(4, 2, 0, 2),
                FlatStyle = FlatStyle.Flat
            };
            btn.Click += (s, e) => menu.Show(btn, new Point(0, btn.Height));
            tip.SetToolTip(btn, selectable ? "открыть или выбрать папку" : "открыть папку");
            table.Controls.Add(btn, 2, row);
        }

        private void CheckRow(TableLayoutPanel table, int col, int row, string name, bool def, string hint, out TickBox box)
        {
            var cell = new BufferedTableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
                Margin = new Padding(2, 1, 2, 1)
            };
            cell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 18F));
            cell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            cell.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            box = new TickBox
            {
                Checked = def,
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                Margin = new Padding(0, 4, 2, 0)
            };

            var label = new Label
            {
                Text = name, Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0)
            };

            cell.Controls.Add(box, 0, 0);
            cell.Controls.Add(label, 1, 0);
            tip.SetToolTip(box, hint);
            tip.SetToolTip(label, hint);
            table.Controls.Add(cell, col, row);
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
                cText = Color.FromArgb(230, 230, 230);
                cPanel = Color.FromArgb(45, 45, 48);
                cButton = Color.FromArgb(60, 60, 64);
                cBorder = Color.FromArgb(90, 90, 96);
                cInput = Color.FromArgb(32, 32, 34);
                cOk = Color.FromArgb(111, 208, 140);
                cBad = Color.FromArgb(255, 138, 128);
                cMuted = Color.FromArgb(176, 176, 176);
                cPlay = Color.FromArgb(45, 135, 90);
                cPlayBorder = Color.FromArgb(80, 190, 130);
            }
            else
            {
                cText = Color.Black;
                cPanel = SystemColors.Control;
                cButton = SystemColors.Control;
                cBorder = SystemColors.ControlDark;
                cInput = SystemColors.Window;
                cOk = Color.FromArgb(45, 135, 90);
                cBad = Color.FromArgb(190, 70, 60);
                cMuted = Color.Gray;
                cPlay = Color.FromArgb(45, 135, 90);
                cPlayBorder = Color.FromArgb(80, 190, 130);
            }

            BackColor = cPanel;
            ForeColor = cText;
            ApplyThemeTo(Controls);
            btnPlay.BackColor = cPlay;
            btnPlay.ForeColor = Color.White;
            btnPlay.BorderColor = cPlayBorder;
            btnPlay.HoverBackColor = Color.FromArgb(55, 155, 100);
            lblStatus.ForeColor = cMuted;
            lblMessage.ForeColor = cMuted;
        }

        private void ApplyThemeTo(Control.ControlCollection controls)
        {
            foreach (Control c in controls)
            {
                if (c != btnPlay)
                {
                    if (c is FlatGroupBox)
                    {
                        c.BackColor = cPanel;
                        c.ForeColor = cText;
                        ((FlatGroupBox)c).BorderColor = cBorder;
                    }
                    else if (c is GroupBox || c is Label || c is TableLayoutPanel)
                    {
                        c.BackColor = cPanel;
                        c.ForeColor = cText;
                    }
                    else if (c is TextBox)
                    {
                        c.BackColor = darkTheme ? cInput : SystemColors.Window;
                        c.ForeColor = darkTheme ? cText : SystemColors.WindowText;
                    }
                    else if (c is Button)
                    {
                        Button b = (Button)c;
                        b.BackColor = darkTheme ? cButton : SystemColors.Control;
                        b.ForeColor = darkTheme ? cText : Color.Black;
                        b.FlatAppearance.BorderColor = cBorder;
                    }
                    else if (c is TickBox)
                    {
                        // Drawn entirely by TickBox.OnPaint; only the surrounding
                        // background needs to follow the theme.
                        c.BackColor = cPanel;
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
                lblStatus.Text = "папка игры не выбрана";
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
                lblStatus.Text = "версия: " + name + " — всё готово";
                lblStatus.ForeColor = cOk;
            }
            else
            {
                lblStatus.Text = "версия: " + name + " — патчи по сигнатурам";
                lblStatus.ForeColor = cBad;
            }
            if (tip != null) tip.SetToolTip(lblStatus, Worker.EnabledPatches(cfg, flavor));
        }

        private void Browse(TextBox tb, bool game)
        {
            var d = new FolderBrowserDialog { Description = game ? "папка игры" : "папка пользователя" };
            if (!string.IsNullOrEmpty(tb.Text)) d.SelectedPath = tb.Text;
            if (d.ShowDialog(this) == DialogResult.OK)
            {
                tb.Text = game ? (Detector.NormalizeGameRoot(d.SelectedPath) ?? d.SelectedPath) : d.SelectedPath;
                cfg.GamePath = tbGame.Text.Trim();
                cfg.UserPath = tbUser.Text.Trim();
                cfg.Save();
                RefreshPathBoxes();
                UpdateStatus();
                lblMessage.Text = "";
                lblMessage.ForeColor = cMuted;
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
                    File.WriteAllText(path, runLog.Length == 0 ? "лог пока пуст — нажми «Играть»\r\n" : runLog.ToString(), new UTF8Encoding(false));

                Process.Start(new ProcessStartInfo
                {
                    FileName = "notepad.exe",
                    Arguments = "\"" + path + "\"",
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                lblMessage.ForeColor = cBad;
                lblMessage.Text = "не удалось открыть лог: " + ex.Message;
            }
        }

        private void Run()
        {
            cfg.GamePath = tbGame.Text.Trim();
            cfg.UserPath = tbUser.Text.Trim();
            RefreshPathBoxes();
            cfg.Dxvk = cbDxvk.Checked;
            cfg.Borderless = cbBorderless.Checked;
            cfg.Backup = cbBackup.Checked;
            cfg.LaunchAfter = true;
            cfg.UnlockFps = cbUnlockFps.Checked;
            cfg.Quality = cbQuality.Checked;
            cfg.Supersample = cbSupersample.Checked;
            cfg.Economy = cbEconomy.Checked;
            cfg.HighTick = cbHighTick.Checked;
            cfg.TinyUI = cbTinyUI.Checked;
            cfg.Save();

            btnPlay.Enabled = false;
            lblMessage.ForeColor = cMuted;
            lblMessage.Text = "применяю...";
            runLog.Length = 0;
            Log("=== " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ===");
            Log("Игра: " + cfg.GamePath);
            Log("Пользователь: " + cfg.UserPath);
            Log("Версия: " + Detector.VersionString(cfg.GamePath));
            Log(Worker.EnabledPatches(cfg, Detector.GetFlavor(cfg.GamePath)));
            try
            {
                Worker.Apply(cfg, Log);
                lblMessage.ForeColor = cOk;
                lblMessage.Text = "патчи применены, игра запущена — жди окно до минуты";
            }
            catch (Exception ex)
            {
                Log("ОШИБКА: " + ex.Message);
                lblMessage.ForeColor = cBad;
                lblMessage.Text = "ОШИБКА: " + ex.Message;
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
                {"maxactivelots", "1"},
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
            for (int i = 0; i < lines.Length; i++)
            {
                int eq = lines[i].IndexOf('=');
                if (eq <= 0) continue;
                string key = lines[i].Substring(0, eq).Trim();
                string val;
                if (values.TryGetValue(key, out val))
                {
                    lines[i] = key + " = " + val;
                    found.Add(key);
                }
            }
            var list = new List<string>(lines);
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

        public static string EnabledSummary(Settings cfg, Detector.Flavor flavor)
        {
            bool supported = flavor == Detector.Flavor.Steam || flavor == Detector.Flavor.Retail || flavor == Detector.Flavor.EA;
            string parts = supported ? "S3SS 1.6.3 + SmoothPatch" : "S3SS по сигнатурам";
            if (cfg.Dxvk) parts += " + DXVK";
            parts += " + LAA";
            if (cfg.Quality && !cfg.Economy) parts += " + качество";
            if (supported && cfg.Supersample) parts += " + 4K";
            if (cfg.HighTick) parts += " + тик 960";
            return parts;
        }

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
                s.AppendLine("SmoothPatchPrecise — включён (tickRate=" + (cfg.HighTick ? "960" : "480") + ", frameRateLimit=" + (cfg.UnlockFps ? "0" : "60") + ")");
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
                s.AppendLine("SmoothPatchPrecise — включён (tickRate=" + (cfg.HighTick ? "960" : "480") + ", frameRateLimit=" + (cfg.UnlockFps ? "0" : "60") + ")");
                s.AppendLine("Адресные патчи выключены: Mimalloc, CPUOptimization, LightingQualityPatch, TimerOptimization, AdaptiveWait, ResolutionSpoofer, SmoothPatchClassic");
            }
            s.AppendLine("Всегда: Ultimate ASI Loader (wininet.dll), Large Address Aware, ld_SmoothPatch.package (CAS/одежда/строительство)");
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

        private static string Toml(bool dxvk, bool borderless, bool unlockFps, bool quality, bool supersample, bool economy, bool highTick, Detector.Flavor flavor)
        {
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
                    "ExpandedCrashLogs", "StoreFeaturedItemsDisablePatch", "LotStreamingOptimizations",
                    "GCFinalizeThrottle", "GCTryToCollect",
                };
                foreach (string p in core) PatchBlock(s, p, true);
                foreach (string p in QualityPatches) PatchBlock(s, p, quality && !economy);

                PatchBlock(s, "AdaptiveWait", false);
                PatchBlock(s, "MirrorSettings", false);
                PatchBlock(s, "SmoothPatchClassic", false);
                PatchBlock(s, "WorldCacheSizePatch", false);
                PatchBlock(s, "ResolutionSpoofer", supersample);

                s.AppendLine("[patches.SmoothPatchPrecise]");
                s.AppendLine("enabled = true");
                s.AppendLine("tickRateLimit = " + (highTick ? "960.0" : "480.0"));
                s.AppendLine("frameRateLimit = " + (unlockFps ? "0.0" : "60.0"));
                s.AppendLine("frameRateLimitInactive = 30.0");
                s.AppendLine("\"Tick at most once per frame\" = false");
                s.AppendLine();
            }
            else
            {
                foreach (string p in AllPatches)
                {
                    bool enabled = false;
                    if (Array.IndexOf(PatternPatches, p) >= 0)
                    {
                        enabled = p == "SmoothPatchPrecise" || Array.IndexOf(QualityPatches, p) < 0 || (quality && !economy);
                    }
                    PatchBlock(s, p, enabled);
                }

                s.AppendLine("[patches.SmoothPatchPrecise]");
                s.AppendLine("enabled = true");
                s.AppendLine("tickRateLimit = " + (highTick ? "960.0" : "480.0"));
                s.AppendLine("frameRateLimit = " + (unlockFps ? "0.0" : "60.0"));
                s.AppendLine("frameRateLimitInactive = 30.0");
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

        private static bool NeedCacheClean(string userDir)
        {
            DateTime last = DateTime.MinValue;
            try
            {
                DateTime parsed;
                if (DateTime.TryParseExact(File.ReadAllText(CleanMarker(userDir)).Trim(), "yyyy-MM-dd",
                        CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed)) last = parsed;
            }
            catch { }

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
            log("Версия: " + flavor);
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
                log("  SafeMode: S3SS и ASI-загрузчик не устанавливаются");
            else
            {
                Extract("TS3Fix.Sims3SettingsSetter.asi", Path.Combine(gameBin, "Sims3SettingsSetter.asi"), log);
                Extract("TS3Fix.wininet.dll", Path.Combine(gameBin, "wininet.dll"), log);
            }
            if (cfg.Dxvk && cfg.SafeMode < 2)
                Extract("TS3Fix.d3d9.dll", Path.Combine(gameBin, "d3d9.dll"), log);
            else
                log("  DXVK не ставится (галочка или SafeMode >= 2)");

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
                File.WriteAllText(toml, Toml(cfg.Dxvk, cfg.Borderless, cfg.UnlockFps, cfg.Quality, cfg.Supersample, cfg.Economy, cfg.HighTick, flavor), new UTF8Encoding(false));
                log("Настройки S3SS записаны (патчи включены при каждом запуске)");
            }

            if (cfg.SafeMode >= 4)
                log("SafeMode 4: Options.ini и GraphicsCards.sgr не трогаются");
            else
            {
                UpdateOptions(user, cfg.Borderless, cfg.Resolution, cfg.Economy, log);
                EnsureGpuEntry(gameBin, user, backupRoot, log);
            }
            if (cfg.SafeMode >= 3)
                log("SafeMode: ld_SmoothPatch.package не ставится (если уже есть в Mods\\Packages — убери его вручную)");
            else
            {
                log("Пакет Smooth Patch:");
                EnsureSmoothPatchPackage(user, backupRoot, log);
            }

            bool cleaned = NeedCacheClean(user);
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
                File.WriteAllText(CleanMarker(user), DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), new UTF8Encoding(false));
                log("Кэшей удалено: " + n + " (копии в бэкапе)");
            }

            EnsureTinyUi(cfg, log);

            string readme = Path.Combine(user, "TS3Fix_что_сделано.txt");
            File.WriteAllText(readme,
                "Лаунчер TS3Fix применил:\n" +
                "- версия игры: " + flavor + "\n" +
                "- Sims3SettingsSetter 1.6.3 (" + (flavor == Detector.Flavor.Steam || flavor == Detector.Flavor.Retail || flavor == Detector.Flavor.EA ? "патчи включены" : "патчи отключены: версия не поддерживается") + ")\n" +
                "- Ultimate ASI Loader (wininet.dll)\n" +
                (cfg.Dxvk ? "- DXVK 3.1.1 (DX9 -> Vulkan)\n" : "") +
                "- Large Address Aware для TS3.exe / TS3W.exe\n" +
                "- разрешение монитора в Options.ini (переопределение: Resolution=1920x1080 в TS3FixLauncher.ini)\n" +
                "- запись видеокарты в GraphicsCards.sgr (копия в бэкапе)\n" +
                (cfg.Quality && !cfg.Economy ? "- патчи качества: текстуры, свет, анимации\n" : "") +
                (cfg.Supersample ? "- ResolutionSpoofer: суперсэмплинг 1440p/4K/5K/6K (нужен Tiny UI Fix для размера интерфейса)\n" : "") +
                (cfg.TinyUI && cfg.SafeMode == 0 && cfg.UIScale > 1.001
                    ? "- Tiny UI Fix 1.5.3: масштаб интерфейса " + cfg.UIScale.ToString("R", CultureInfo.InvariantCulture) + " (Mods\\TinyUIFix\\tiny-ui-fix.package)\n"
                    : "") +
                (cfg.Economy ? "- эконом-графика в Options.ini (слабый ноут)\n" : "") +
                (cfg.HighTick ? "- тикрейт 960 вместо 480 (при 2х скорости)\n" : "") +
                "- ld_SmoothPatch.package в Mods\\Packages (CAS, одежда, строительство)\n" +
                "- настройки S3SS в " + toml + "\n" +
                (cleaned ? "- кэши очищены автоматически (копии в бэкапе)\n" : "") +
                "- бэкап в " + backupRoot + " (сейвы, Options.ini, логи вылетов; хранятся последние 5 копий)\n" +
                "Источники: github.com/sims3fiend/Sims3SettingsSetter, github.com/ThirteenAG/Ultimate-ASI-Loader, github.com/doitsujin/dxvk\n",
                new UTF8Encoding(false));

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
