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
    internal static class CheckMode
    {
        public static void Run()
        {
            var sb = new StringBuilder();
            var cfg = new Settings(Paths.ConfigFile);
            string game = string.IsNullOrEmpty(cfg.GamePath)
                ? Detector.FindGame()
                : (Detector.NormalizeGameRoot(cfg.GamePath) ?? cfg.GamePath);
            string user = string.IsNullOrEmpty(cfg.UserPath) ? Detector.FindUserData() : cfg.UserPath;
            sb.AppendLine("TS3FixLauncher check");
            sb.AppendLine("Game: " + (game ?? "NOT FOUND") +
                (!string.IsNullOrEmpty(cfg.GamePath) ? " (из TS3FixLauncher.ini)" : ""));
            sb.AppendLine("UserData: " + (user ?? "NOT FOUND") +
                (!string.IsNullOrEmpty(cfg.UserPath) ? " (из TS3FixLauncher.ini)" : ""));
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
            string text = sb.ToString();
            Program.PrintReport(text);
            string outFile = Path.Combine(Paths.TestsDir, "TS3Fix_check.txt");
            try { File.WriteAllText(outFile, text, new UTF8Encoding(false)); }
            catch (Exception ex)
            {
                // The report itself was already printed above; print only the error.
                Program.PrintReport("Ошибка записи отчёта в файл: " + ex.Message);
            }
        }
    }
}
