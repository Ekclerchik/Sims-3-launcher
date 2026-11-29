using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace TS3Fix
{
    internal static partial class Worker
    {
        // Cancellation is checked at every expensive boundary, not only at the
        // start of Apply. Throwing lets Task report IsCanceled instead of silently
        // continuing a backup after the window was closed.
        private static void ThrowIfCanceled(CancellationToken token, Logger log, string step)
        {
            if (!token.IsCancellationRequested) return;
            // Neutral wording: some checks run before a section, some inside it.
            log("Отменено: " + step);
            token.ThrowIfCancellationRequested();
        }

        private static string HashBytes(byte[] data)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "");
        }

        private static string HashFile(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
        }

        // Do not touch a file whose contents already match the embedded resource.
        // Rewriting it on every launch changes its mtime, which invalidates the
        // Tiny UI Fix signature even though nothing actually changed.
        private static void Extract(string resource, string dest, Logger log)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
            {
                if (s == null) throw new Exception("В exe нет ресурса " + resource);
                using (var ms = new MemoryStream())
                {
                    s.CopyTo(ms);
                    byte[] data = ms.ToArray();
                    string hash = HashBytes(data);
                    string tmp = dest + ".tmp";
                    // A previous run could have died between writing and copying.
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                    if (File.Exists(dest) && new FileInfo(dest).Length == data.Length && HashFile(dest) == hash)
                    {
                        log("  " + Path.GetFileName(dest) + " (" + data.Length + " байт, уже актуален)");
                        return;
                    }
                    try
                    {
                        File.WriteAllBytes(tmp, data);
                        File.Copy(tmp, dest, true);
                        log("  " + Path.GetFileName(dest) + " (" + data.Length + " байт)");
                    }
                    finally
                    {
                        try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                    }
                }
            }
        }

        // Disabling a component must also remove the file installed by earlier runs,
        // otherwise the old DLL keeps loading even in SafeMode.
        private static void RemoveInstalled(string path, string backupDir, string label, Logger log)
        {
            if (!File.Exists(path)) return;
            try
            {
                if (!string.IsNullOrEmpty(backupDir))
                    File.Copy(path, Path.Combine(backupDir, Path.GetFileName(path)), true);
                File.Delete(path);
                log("  " + label + ": удалён файл прошлого запуска " + Path.GetFileName(path) +
                    (string.IsNullOrEmpty(backupDir) ? "" : " (копия в бэкапе)"));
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
            if (!string.IsNullOrEmpty(backupDir))
                File.Copy(exe, Path.Combine(backupDir, Path.GetFileName(exe)), true);
            data[ch] = (byte)(data[ch] | 0x20);
            File.WriteAllBytes(exe, data);
            log("  " + Path.GetFileName(exe) + ": включён Large Address Aware (до 4 ГБ)");
            return true;
        }

        private static string PsQ(string s)
        {
            return "'" + (s ?? "").Replace("'", "''") + "'";
        }

        // Tiny UI Fix multiplies both layout and text size. On a small window a
        // big multiplier pushes buttons outside the screen ("buttons are missing").
        // Cap the requested value by the actual game resolution so the scale is
        // always appropriate for the user's monitor.
        internal static double UiScaleForScreen(Settings cfg)
        {
            int w, h;
            if (!GameResolution(cfg.UserPath, out w, out h)) return cfg.UIScale;
            double cap = Math.Min(w / 1600.0, h / 900.0);
            if (cap < 1.0) cap = 1.0;
            if (cap > 3.0) cap = 3.0;
            return Math.Round(Math.Min(cfg.UIScale, cap), 2);
        }

        private static string TinyUiSignature(Settings cfg, double scale)
        {
            var sb = new StringBuilder();
            sb.Append("v1.6.0|").Append(scale.ToString("R", CultureInfo.InvariantCulture)).Append('|');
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
                    string[] packages = Directory.GetFiles(mods, "*.package", SearchOption.AllDirectories);
                    // Directory enumeration order is not guaranteed; sort so the
                    // signature only changes when contents actually change.
                    Array.Sort(packages, StringComparer.OrdinalIgnoreCase);
                    foreach (string p in packages)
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

        private static int RunHiddenPs(string script, Logger log, CancellationToken token)
        {
            if (token.IsCancellationRequested)
            {
                log("  Tiny UI Fix: генерация отменена");
                return -1;
            }
            var psi = new ProcessStartInfo("powershell.exe");
            psi.Arguments = "-NoProfile -ExecutionPolicy Bypass -File \"" + script + "\"";
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;
            try
            {
                using (Process p = Process.Start(psi))
                // Register a callback as well as polling: WaitForExit(200) can be
                // asleep when the user closes the window, and the token must kill
                // PowerShell immediately rather than up to 200 ms later.
                using (CancellationTokenRegistration reg = token.Register(() => { try { p.Kill(); } catch { } }))
                {
                    Task<string> o = p.StandardOutput.ReadToEndAsync();
                    Task<string> e = p.StandardError.ReadToEndAsync();
                    int waited = 0;
                    while (!p.WaitForExit(200))
                    {
                        if (token.IsCancellationRequested)
                        {
                            // The registration callback above has already killed
                            // the process; killing again only adds a race here.
                            log("  Tiny UI Fix: генерация отменена");
                            break;
                        }
                        waited += 200;
                        if (waited >= 10 * 60 * 1000)
                        {
                            try { p.Kill(); } catch { }
                            log("  Tiny UI Fix: генерация дольше 10 минут, процесс остановлен");
                            break;
                        }
                    }
                    try { p.WaitForExit(5000); } catch { }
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

        private static void EnsureTinyUi(Settings cfg, Logger log, string workDir = null, CancellationToken token = default(CancellationToken))
        {
            string dir = Path.Combine(string.IsNullOrEmpty(workDir) ? Paths.WorkDir : workDir, "TinyUIFix");
            string package = Path.Combine(cfg.UserPath, "Mods", "TinyUIFix", "tiny-ui-fix.package");
            string sigFile = Path.Combine(dir, "signature.txt");

            double scale = UiScaleForScreen(cfg);
            if (cfg.TinyUI && cfg.SafeMode == 0 && scale < cfg.UIScale - 0.001)
            {
                int w, h;
                GameResolution(cfg.UserPath, out w, out h);
                log("  Tiny UI Fix: масштаб уменьшен с " + cfg.UIScale.ToString("R", CultureInfo.InvariantCulture) +
                    " до " + scale.ToString("R", CultureInfo.InvariantCulture) + " под разрешение " + w + "x" + h);
            }
            if (!cfg.TinyUI || scale <= 1.001 || cfg.SafeMode > 0)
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

            if (!cfg.LaunchAfter || token.IsCancellationRequested) return;

            Directory.CreateDirectory(dir);
            string signature = TinyUiSignature(cfg, scale);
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
                "[Console]::OutputEncoding = [System.Text.Encoding]::UTF8\r\n" +
                "$ErrorActionPreference = 'Stop'\r\n" +
                "$gen = " + PsQ(gen) + "\r\n" +
                "Expand-Archive -LiteralPath " + PsQ(zip) + " -DestinationPath $gen -Force\r\n" +
                "$dbpfDir = Join-Path $gen 'Binaries\\DBPF'\r\n" +
                "New-Item -ItemType Directory -Force -Path $dbpfDir | Out-Null\r\n" +
                "Expand-Archive -LiteralPath " + PsQ(s3pi) + " -DestinationPath $dbpfDir -Force\r\n" +
                "$cfg = @{ Nucleus = @{ UIScale = " + scale.ToString("R", CultureInfo.InvariantCulture) +
                    "; DisableRuntimeModMismatchCheck = $true } }\r\n" +
                "$order = @(" + order + ")\r\n" +
                "& (Join-Path $gen 'Use-TinyUIFixForTS3.ps1') -NonInteractive -ChangeResourceCFGToLoadTinyUIFixLast " +
                    "-InstallationPlatform Windows -OverrideSims3Path " + PsQ(cfg.GamePath) +
                    " -OverrideSims3UserDataPath " + PsQ(cfg.UserPath) +
                    " -PatchsetConfiguration $cfg -PatchsetLoadOrder $order\r\n";
            File.WriteAllText(script, ps, new UTF8Encoding(true));

            log("  Tiny UI Fix: генерация пакета, масштаб " + scale.ToString("R", CultureInfo.InvariantCulture) + " (это может занять минуту)");
            int code = RunHiddenPs(script, log, token);
            // Cancellation is not a generation failure: RunHiddenPs already
            // reported "генерация отменена". Do not add a contradictory
            // "генерация не удалась (код -1)" line on top of it.
            if (token.IsCancellationRequested) return;
            if (code != 0 || !File.Exists(package))
            {
                log("  Tiny UI Fix: генерация не удалась (код " + code + ") — игра запустится без масштаба");
                return;
            }
            File.WriteAllText(sigFile, signature, new UTF8Encoding(false));
            // The generator leaves ImageScratch-<ticks>-<pid> folders in gen\.
            // Remove them now so repeated launches do not grow the tree forever.
            try
            {
                foreach (string s in Directory.GetDirectories(gen, "ImageScratch-*"))
                    try { Directory.Delete(s, true); } catch { }
            }
            catch { }
            log("  Tiny UI Fix: пакет создан (" + new FileInfo(package).Length + " байт)");
        }
    }
}
