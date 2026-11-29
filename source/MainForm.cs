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
    // Layout is done by TableLayoutPanel/Dock; only buttons paint their own
    // rounded shape, so text and focus remain intact.
    internal class MainForm : Form
    {
        private readonly Settings cfg;
        private TextBox tbGame, tbUser, tbSaves, tbBackups;
        private Button cbDxvk, cbBorderless, cbBackup, cbUnlockFps, cbQuality, cbSupersample, cbEconomy, cbTinyUI, cbSmoothWorld;
        private SoftButton btnPlay, btnLog;
        private PictureBox picGem;
        private Label lblTitle, lblStatus;
        private static Image infoIcon;
        private readonly StringBuilder runLog = new StringBuilder();
        private ToolTip tip;
        private System.Windows.Forms.Timer detectTimer;
        private CancellationTokenSource runCts;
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
            // Keep the old startup focus: without this the first focusable textbox
            // ("Игра") is selected as soon as the form opens.
            ActiveControl = btnLog;
            ApplyTheme();
            // Detector.FindGame() walks drives and registry keys; don't run it on
            // every keystroke. Wait for a pause or for the field to lose focus.
            detectTimer = new System.Windows.Forms.Timer { Interval = 400 };
            detectTimer.Tick += (s, e) => { detectTimer.Stop(); UpdateStatus(); };
            tbGame.TextChanged += (s, e) => { detectTimer.Stop(); detectTimer.Start(); };
            tbGame.Leave += (s, e) => { detectTimer.Stop(); UpdateStatus(); };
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
                           cbSupersample, cbEconomy, cbTinyUI, cbSmoothWorld };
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
            ToggleRow(st, 1, 1, "Снять лимит FPS", cfg.UnlockFps, "Убирает упор в 60 кадров.", out cbUnlockFps);
            ToggleRow(st, 0, 2, "Детали и свет", cfg.Quality, "Включает патчи S3SS для текстур, света и анимаций. Разрешение экрана не трогает", out cbQuality);
            ToggleRow(st, 1, 2, "Больше разрешение", cfg.Supersample, "Добавляет больше разрешений в настройки графики. Для настоящего 4K задай Resolution=3840x2160 в TS3FixLauncher.ini", out cbSupersample);
            ToggleRow(st, 0, 3, "Экономная графика", cfg.Economy, "Минимум текстур и света для слабого ноутбука. Перебивает «Детали и свет»", out cbEconomy);
            // (1, 3) left empty on purpose - that is the old hole.
            ToggleRow(st, 0, 4, "Крупный интерфейс", cfg.TinyUI, "Увеличивает меню и шрифты через Tiny UI Fix. Размер задаётся строкой UIScale в TS3FixLauncher.ini", out cbTinyUI);
            ToggleRow(st, 1, 4, "Плавный мир", cfg.SmoothCamera, "Плавнее камера и карта: AdaptiveWait, более быстрая догрузка лотов и исправленные .world из папки resources\\Worlds (Sunset Valley, IslaParadiso), если они там есть. Оригиналы хранятся в бэкапе. При включённом «Снять лимит FPS» лимит кадров не фиксируется", out cbSmoothWorld);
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
                Margin = new Padding(0, 0, 0, 4), UseVisualStyleBackColor = false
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
                case Detector.Flavor.Retail: return "репак";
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
                // The programmatic TextChanged already queued the 400 ms detector;
                // cancel it here so Browse causes exactly one UpdateStatus().
                if (detectTimer != null) detectTimer.Stop();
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

        // Worker.Apply now runs on a background thread. BeginInvoke keeps all
        // StringBuilder access on the UI thread and preserves log ordering.
        private void MarshalLog(string s)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                if (InvokeRequired)
                    BeginInvoke(new Action(() => { if (!IsDisposed) Log(s); }));
                else Log(s);
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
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

            runCts = new CancellationTokenSource();
            CancellationToken token = runCts.Token;
            Task.Run(() => Worker.Apply(cfg, MarshalLog, token), token).ContinueWith(t =>
            {
                // BeginInvoke after every queued log line, so FlushLog sees them all.
                // The check and the call are not atomic: the form can be disposed
                // in between, and BeginInvoke then throws InvalidOperationException.
                try
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke(new Action(() => FinishRun(t)));
                }
                catch (ObjectDisposedException) { }
                catch (InvalidOperationException) { }
            }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }

        private void FinishRun(Task task)
        {
            if (IsDisposed) return;
            if (task.IsFaulted)
            {
                Exception ex = task.Exception != null ? task.Exception.GetBaseException() : new Exception("неизвестная ошибка");
                Log("ОШИБКА: " + ex.Message);
                MessageBox.Show(this, "Не удалось применить патчи:\n" + ex.Message, "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            else if (task.IsCanceled)
                Log("Применение отменено");

            btnPlay.Enabled = true;
            if (runCts != null) { runCts.Dispose(); runCts = null; }
            FlushLog();
            UpdateStatus();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                // FinishRun cannot BeginInvoke onto a disposed form, so this is the
                // last chance to keep whatever the worker already logged on disk.
                // Do it before Cancel(): lines queued after cancellation are lost
                // anyway, and we don't want to race the worker while writing.
                FlushLog();
                if (runCts != null)
                {
                    try { runCts.Cancel(); } catch { }
                    runCts.Dispose();
                    runCts = null;
                }
                if (detectTimer != null) { detectTimer.Dispose(); detectTimer = null; }
            }
            base.Dispose(disposing);
        }
    }
}
