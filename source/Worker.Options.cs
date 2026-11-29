using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TS3Fix
{
    internal static partial class Worker
    {
        private static bool TryResolution(string text, out int w, out int h)
        {
            w = h = 0;
            if (string.IsNullOrEmpty(text)) return false;
            string[] parts = text.ToLowerInvariant().Split(new[] { 'x', ' ', ',', ';', ':', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            return parts.Length >= 2 && int.TryParse(parts[0], out w) && int.TryParse(parts[1], out h) && w >= 640 && h >= 480;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion;
            public short dmDriverVersion;
            public short dmSize;
            public short dmDriverExtra;
            public int dmFields;
            public int dmPositionX;
            public int dmPositionY;
            public int dmDisplayOrientation;
            public int dmDisplayFixedOutput;
            public short dmColor;
            public short dmDuplex;
            public short dmYResolution;
            public short dmTTOption;
            public short dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel;
            public int dmPelsWidth;
            public int dmPelsHeight;
            public int dmDisplayFlags;
            public int dmDisplayFrequency;
            public int dmICMMethod;
            public int dmICMIntent;
            public int dmMediaType;
            public int dmDitherType;
            public int dmReserved1;
            public int dmReserved2;
            public int dmPanningWidth;
            public int dmPanningHeight;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "EnumDisplaySettingsW", SetLastError = true)]
        private static extern bool EnumDisplaySettings(string deviceName, int modeNum, ref DEVMODE devMode);

        // Real refresh rate of the current display mode. Never copy it from
        // Options.ini: an old 240 there would silently break 60/144/165 Hz screens.
        internal static int CurrentRefreshRate()
        {
            try
            {
                var dm = new DEVMODE();
                dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
                string device = null;
                try { device = Screen.PrimaryScreen.DeviceName; } catch { }
                if (EnumDisplaySettings(device, -1, ref dm) && dm.dmDisplayFrequency > 0 && dm.dmDisplayFrequency <= 1000)
                    return dm.dmDisplayFrequency;
            }
            catch { }
            return 0;
        }

        // Resolution actually used by the game, after UpdateOptions has run.
        // Used to cap the Tiny UI Fix multiplier: a large scale at a small
        // resolution pushes buttons outside the window.
        internal static bool GameResolution(string userDir, out int width, out int height)
        {
            width = height = 0;
            string path = string.IsNullOrEmpty(userDir) ? "" : Path.Combine(userDir, "Options.ini");
            try
            {
                if (File.Exists(path))
                {
                    foreach (string line in File.ReadAllLines(path))
                    {
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        if (!line.Substring(0, eq).Trim().Equals("resolution", StringComparison.OrdinalIgnoreCase)) continue;
                        string[] p = line.Substring(eq + 1).Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                        int w, h;
                        if (p.Length >= 2 && int.TryParse(p[0], out w) && int.TryParse(p[1], out h) && w >= 640 && h >= 480)
                        {
                            width = w;
                            height = h;
                            return true;
                        }
                        break;
                    }
                }
            }
            catch { }
            try
            {
                Rectangle bounds = Screen.PrimaryScreen.Bounds;
                width = bounds.Width;
                height = bounds.Height;
                return width > 0 && height > 0;
            }
            catch { width = height = 0; return false; }
        }

        // DXVK's d3d9.dll intentionally presents itself to TS3 as the old
        // "Geforce GTX 580" (vendor 10de, device 1080). If Options.ini still
        // names the real GPU (10de:2482), TS3 rejects the whole saved graphics
        // configuration and falls back to DefaultResolution 1024,768 from
        // GraphicsRules.sgr. Pin lastdevice to the adapter Direct3D actually
        // reports while DXVK is installed; drop it when DXVK is off so the
        // game can re-detect the physical card.
        private const string DxvkDeviceId = "0;10de;1080;65535";

        private static void UpdateOptions(string userDir, bool borderless, string resolution, bool economy, bool dxvk, int highDetailLots, Logger log)
        {
            string path = Path.Combine(userDir, "Options.ini");
            if (!File.Exists(path))
            {
                log("  Options.ini не найден");
                return;
            }
            string[] lines = File.ReadAllLines(path);
            bool fullscreen = false;
            foreach (string line in lines)
            {
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                if (line.Substring(0, eq).Trim().Equals("fullscreen", StringComparison.OrdinalIgnoreCase))
                {
                    string raw = line.Substring(eq + 1).Trim();
                    bool parsed;
                    fullscreen = raw == "1" || (bool.TryParse(raw, out parsed) && parsed);
                    break;
                }
            }
            int detectedHz = CurrentRefreshRate();
            string refresh;
            if (detectedHz > 0 && detectedHz <= 1000)
                refresh = detectedHz.ToString(CultureInfo.InvariantCulture);
            else
            {
                refresh = "60";
                log("  не удалось получить частоту монитора через EnumDisplaySettings, используется 60 Гц");
            }

            int width, height;
            if (!TryResolution(resolution, out width, out height))
            {
                // Always write a real monitor resolution. TS3/DXVK can reject odd
                // work-area sizes like 2560x1392 and fall back to 1024x768, which
                // breaks UI hit-testing. Windowed vs fullscreen is controlled by
                // fullscreen/borderless, not by shrinking the render resolution.
                Rectangle screen = Screen.PrimaryScreen.Bounds;
                Rectangle target = screen;
                if (target.Width <= 0 || target.Height <= 0)
                {
                    Rectangle work = Screen.PrimaryScreen.WorkingArea;
                    target = work.Width > 0 && work.Height > 0 ? work : screen;
                }
                width = target.Width;
                height = target.Height;
                log("  Options.ini: разрешение под монитор " + width + "x" + height +
                    (borderless || fullscreen ? "" : " (оконный режим, fullscreen=0)"));
            }

            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                {"enabletelemetry", "0"},
                {"enableingamestore", "0"},
                {"receiveconnecttns", "0"},
                {"highdetaillots", Math.Max(1, Math.Min(8, highDetailLots)).ToString(CultureInfo.InvariantCulture)},
                {"enableobjecthiding", "1"},
                {"simwhileminimized", "0"},
                {"generalreflections", "0"},
                {"resolution", width + " " + height + " " + refresh},
            };
            if (dxvk) values["lastdevice"] = DxvkDeviceId;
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
            var list = new List<string>();
            foreach (string line in lines)
            {
                int eq = line.IndexOf('=');
                if (eq <= 0) { list.Add(line); continue; }
                string key = line.Substring(0, eq).Trim();
                // Superseded by highdetaillots + enableobjecthiding.
                if (key.Equals("maxactivelots", StringComparison.OrdinalIgnoreCase)) continue;
                // No DXVK means no virtual adapter: let the game re-detect the GPU.
                if (!dxvk && key.Equals("lastdevice", StringComparison.OrdinalIgnoreCase)) continue;
                string val;
                if (values.TryGetValue(key, out val))
                {
                    list.Add(key + " = " + val);
                    found.Add(key);
                }
                else list.Add(line);
            }
            foreach (var kv in values)
                if (!found.Contains(kv.Key)) list.Add(kv.Key + " = " + kv.Value);
            File.WriteAllLines(path, list.ToArray());
            log("  Options.ini: сетевые/телеметрия выключены" + (borderless ? ", безрамочный режим" : "") + (economy ? ", эконом-графика" : "") +
                (dxvk ? ", устройство DXVK " + DxvkDeviceId : "") +
                ", разрешение " + width + " " + height + " " + refresh + " Гц (частота из EnumDisplaySettings)");
        }
    }
}
