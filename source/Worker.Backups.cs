using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace TS3Fix
{
    internal static partial class Worker
    {
        private static void CopyDir(string src, string dst, CancellationToken token, Logger log, int depth = 0)
        {
            if (!Directory.Exists(src)) return;
            // A junction inside saves\ can point back at its parent. On .NET
            // Framework StackOverflowException is uncatchable, so bound recursion.
            if (depth > 16)
            {
                log("  бэкап: вложенность > 16, пропуск " + src);
                return;
            }
            ThrowIfCanceled(token, log, "бэкап сейвов");
            Directory.CreateDirectory(dst);
            foreach (string f in Directory.GetFiles(src))
            {
                ThrowIfCanceled(token, log, "бэкап сейвов");
                File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
            }
            foreach (string d in Directory.GetDirectories(src))
                CopyDir(d, Path.Combine(dst, Path.GetFileName(d)), token, log, depth + 1);
        }

        private static void PruneBackups(string root, int keep)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return;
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
            if (string.IsNullOrEmpty(backupDir)) return;
            string[] crashes = new string[0];
            try { crashes = Directory.GetFiles(userDir, "xcpt*.txt"); } catch { }
            if (crashes.Length > 0)
            {
                string crashDir = Path.Combine(backupDir, "crash");
                Directory.CreateDirectory(crashDir);
                foreach (string f in crashes)
                    try { File.Copy(f, Path.Combine(crashDir, Path.GetFileName(f)), true); } catch { }
                log("  логи вылетов скопированы: " + crashes.Length);
            }
            string s3ssLog = Path.Combine(userDir, "S3SS", "S3SS_LOG.txt");
            if (File.Exists(s3ssLog))
            {
                try
                {
                    File.Copy(s3ssLog, Path.Combine(backupDir, "S3SS_LOG.txt"), true);
                    log("  S3SS_LOG.txt скопирован в бэкап");
                }
                catch { }
            }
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
                // Only report a crash that happened after the last cache cleanup:
                // older xcpt files have already been shown on previous launches.
                if (last <= CleanMarkerTime(userDir)) return;
                string[] lines = File.ReadAllLines(newest);
                log("Последний xcpt (" + Path.GetFileName(newest) + "):");
                int n = Math.Min(lines.Length, 30);
                for (int i = 0; i < n; i++) log("  " + lines[i]);
            }
            catch { }
        }

        private static string CleanMarker(string userDir) { return Path.Combine(userDir, "TS3Fix_last_clean.txt"); }

        private static DateTime CleanMarkerTime(string userDir)
        {
            string raw = "";
            try { raw = File.ReadAllText(CleanMarker(userDir)).Trim(); }
            catch { }

            DateTime parsed;
            // Old markers stored only yyyy-MM-dd (midnight), which caused the caches
            // to be wiped on every launch on the same day after a crash.
            if (DateTime.TryParseExact(raw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed))
                return parsed;
            if (DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out parsed))
                return parsed;
            return DateTime.MinValue;
        }

        private static bool NeedCacheClean(string userDir)
        {
            DateTime last = CleanMarkerTime(userDir);
            try
            {
                foreach (string f in Directory.GetFiles(userDir, "xcpt*.txt"))
                    if (File.GetLastWriteTime(f) > last) return true;
            }
            catch { }
            return false;
        }
    }
}
