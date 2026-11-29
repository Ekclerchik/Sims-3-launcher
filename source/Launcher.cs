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
        // --check/--selftest are useful from a terminal. A winexe has no console of
        // its own, so attach to the caller's one when there is any.
        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int processId);

        [DllImport("kernel32.dll")]
        private static extern bool FreeConsole();

        internal static void PrintReport(string text)
        {
            // Attaching to the parent console can interleave this report with its
            // prompt. That is cosmetic; don't "fix" it by freeing without reattaching.
            bool attached = false;
            try { attached = AttachConsole(-1); } catch { }
            try { Console.WriteLine(text); }
            finally { if (attached) try { FreeConsole(); } catch { } }
        }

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
}
