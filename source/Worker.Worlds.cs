using System;
using System.Collections.Generic;
using System.IO;

namespace TS3Fix
{
    internal static partial class Worker
    {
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
                    if (HashFile(src) == HashFile(dest))
                    {
                        log("  " + world[0] + ": уже исправленный");
                        continue;
                    }
                    string backupName = BackupWorldName(game, dir, world[0]);
                    if (!string.IsNullOrEmpty(backupDir))
                        File.Copy(dest, Path.Combine(backupDir, backupName), true);
                    File.Copy(src, dest, true);
                    log("  " + world[0] + ": заменён на исправленный" +
                        (string.IsNullOrEmpty(backupDir) ? "" : " (оригинал в бэкапе)"));
                    applied = true;
                }
            }
            if (!found) log("  исправленный .world не найден в resources\\Worlds — подмена пропущена");
            return applied;
        }

        // When the toggle is turned off, put the stock world back from the
        // newest backup that contains it. The launcher only ever backs up the
        // file it replaces, so the copy there is the original.
        private static bool RestoreFixedWorlds(string game, string backupsRoot, Logger log)
        {
            string[] worlds = WorldDirs(game);
            // Never fall back to the real Backups when backups are disabled:
            // RestoreFixedWorlds must only use the backup root chosen for this run.
            if (worlds.Length == 0 || string.IsNullOrEmpty(backupsRoot) || !Directory.Exists(backupsRoot)) return false;
            string root = backupsRoot;

            // Search the run root first, then newest backup run folders. When
            // backupsRoot is the Backups container, its children are run folders.
            // When it is a run folder, siblings in the same container are runs.
            var candidates = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action<string> add = p => { if (!string.IsNullOrEmpty(p) && seen.Add(p)) candidates.Add(p); };
            add(root);
            try
            {
                string[] children = Directory.GetDirectories(root);
                Array.Sort(children, StringComparer.OrdinalIgnoreCase);
                for (int i = children.Length - 1; i >= 0; i--) add(children[i]);
            }
            catch { }
            try
            {
                string parent = Path.GetDirectoryName(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent))
                {
                    string[] siblings = Directory.GetDirectories(parent);
                    Array.Sort(siblings, StringComparer.OrdinalIgnoreCase);
                    for (int i = siblings.Length - 1; i >= 0; i--) add(siblings[i]);
                }
            }
            catch { }
            string[] dirs = candidates.ToArray();
            bool restored = false;
            foreach (string[] world in FixedWorlds)
                foreach (string dir in worlds)
                {
                    string dest = Path.Combine(dir, world[0]);
                    if (!File.Exists(dest)) continue;
                    string backupName = BackupWorldName(game, dir, world[0]);
                    for (int i = 0; i < dirs.Length; i++)
                    {
                        string orig = Path.Combine(dirs[i], backupName);
                        if (!File.Exists(orig)) continue;
                        if (HashFile(orig) == HashFile(dest)) break;
                        File.Copy(orig, dest, true);
                        log("  " + world[0] + ": возвращён оригинал из бэкапа");
                        restored = true;
                        break;
                    }
                }
            return restored;
        }
    }
}
