using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace TS3Fix
{
    internal static partial class Worker
    {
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
                if (!string.IsNullOrEmpty(backupDir))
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
            using (var shaA = SHA256.Create()) { x = shaA.ComputeHash(a); }
            using (var shaB = SHA256.Create()) { y = shaB.ComputeHash(b); }
            return BitConverter.ToString(x) == BitConverter.ToString(y);
        }

        private static int EnsureOptionalMods(Settings cfg, string backupRoot, Logger log)
        {
            string dir = Path.Combine(Paths.WorkDir, "resources", "NRaas");
            if (!Directory.Exists(dir)) return 0;
            string dest = Path.Combine(cfg.UserPath, "Mods", "Packages");
            Directory.CreateDirectory(dest);
            int installed = 0, skipped = 0;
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
                            if (!string.IsNullOrEmpty(backupRoot))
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
                            try
                            {
                                if (File.Exists(target))
                                {
                                    using (var a = entry.Open())
                                    using (var b = File.OpenRead(target))
                                        if (SameStream(a, b)) continue;
                                    if (!string.IsNullOrEmpty(backupRoot))
                                        File.Copy(target, Path.Combine(backupRoot, name), true);
                                }
                                using (var a = entry.Open())
                                using (var b = File.Create(target))
                                    a.CopyTo(b);
                                log("  " + name + ": установлен из " + Path.GetFileName(src));
                                installed++;
                            }
                            catch (Exception ex)
                            {
                                skipped++;
                                log("  пропущена запись " + name + " из " + Path.GetFileName(src) + ": " + ex.Message);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    skipped++;
                    log("  не удалось установить " + Path.GetFileName(src) + ": " + ex.Message);
                }
            }
            if (skipped > 0) log("  resources\\NRaas: пропущено файлов/записей: " + skipped);
            return installed;
        }

        // SafeMode must not keep optional mods installed by earlier runs.
        private static int RemoveInstalledOptionalMods(Settings cfg, string backupRoot, Logger log)
        {
            string dir = Path.Combine(Paths.WorkDir, "resources", "NRaas");
            if (!Directory.Exists(dir)) return 0;
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string p in Directory.GetFiles(dir, "*.package"))
                names.Add(Path.GetFileName(p));
            foreach (string p in Directory.GetFiles(dir, "*.zip"))
            {
                try
                {
                    using (var zip = ZipFile.OpenRead(p))
                        foreach (ZipArchiveEntry entry in zip.Entries)
                            if (entry.FullName.EndsWith(".package", StringComparison.OrdinalIgnoreCase))
                            {
                                string name = Path.GetFileName(entry.FullName);
                                if (name.Length > 0) names.Add(name);
                            }
                }
                catch { }
            }

            int removed = 0;
            foreach (string name in names)
            {
                string target = Path.Combine(cfg.UserPath, "Mods", "Packages", name);
                if (!File.Exists(target)) continue;
                try
                {
                    if (!string.IsNullOrEmpty(backupRoot))
                        File.Copy(target, Path.Combine(backupRoot, name), true);
                    File.Delete(target);
                    log("  " + name + ": удалён из Mods\\Packages (SafeMode)");
                    removed++;
                }
                catch (Exception ex) { log("  не удалось удалить " + name + ": " + ex.Message); }
            }
            return removed;
        }
    }
}
