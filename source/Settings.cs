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
        public bool TinyUI = true;
        public bool SmoothCamera = true;
        // Lot LOD streaming: keep lots loaded regardless of camera angle and
        // build more objects per window so a returning lot is not missing for
        // a second or two. Tunable from TS3FixLauncher.ini.
        public bool LotVisibility = true;
        public bool LotStreamingSettings = true;
        public int ObjectsPerLot = 8;
        public int LotLoadDelayMs = 8;
        public int HighDetailLots = 6;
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
            // Old HighTick=1 is intentionally ignored: 960 ticks per second
            // made world scrolling jerkier than the fixed 480 used now.
            TinyUI = Get(d, "TinyUI", "1") == "1";
            SmoothCamera = Get(d, "SmoothCamera", Get(d, "FixedWorld", "1")) == "1";
            LotVisibility = Get(d, "LotVisibility", "1") == "1";
            LotStreamingSettings = Get(d, "LotStreamingSettings", "1") == "1";
            int objects;
            ObjectsPerLot = int.TryParse(Get(d, "ObjectsPerLot", "8"), out objects) ? objects : 8;
            if (ObjectsPerLot < 1) ObjectsPerLot = 1;
            if (ObjectsPerLot > 64) ObjectsPerLot = 64;
            int delay;
            LotLoadDelayMs = int.TryParse(Get(d, "LotLoadDelayMs", "8"), out delay) ? delay : 8;
            if (LotLoadDelayMs < 0) LotLoadDelayMs = 0;
            if (LotLoadDelayMs > 500) LotLoadDelayMs = 500;
            int hdl;
            HighDetailLots = int.TryParse(Get(d, "HighDetailLots", "6"), out hdl) ? hdl : 6;
            if (HighDetailLots < 1) HighDetailLots = 1;
            if (HighDetailLots > 8) HighDetailLots = 8;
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
            sb.AppendLine("TinyUI=" + (TinyUI ? "1" : "0"));
            sb.AppendLine("SmoothCamera=" + (SmoothCamera ? "1" : "0"));
            // Keep the old key in sync so downgrading the launcher keeps the setting.
            sb.AppendLine("FixedWorld=" + (SmoothCamera ? "1" : "0"));
            sb.AppendLine("LotVisibility=" + (LotVisibility ? "1" : "0"));
            sb.AppendLine("LotStreamingSettings=" + (LotStreamingSettings ? "1" : "0"));
            sb.AppendLine("ObjectsPerLot=" + ObjectsPerLot.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("LotLoadDelayMs=" + LotLoadDelayMs.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("HighDetailLots=" + HighDetailLots.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("UIScale=" + UIScale.ToString("R", CultureInfo.InvariantCulture));
            sb.AppendLine("SafeMode=" + SafeMode);
            sb.AppendLine("Resolution=" + Resolution);
            File.WriteAllText(file, sb.ToString(), new UTF8Encoding(false));
        }
    }
}
