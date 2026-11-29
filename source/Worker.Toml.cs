using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace TS3Fix
{
    internal static partial class Worker
    {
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
            "SplitLevelLightingFix", "UncompressedSimTexturesPatch",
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

        public static string EnabledPatches(Settings cfg, Detector.Flavor flavor)
        {
            var s = new StringBuilder();
            bool supported = flavor == Detector.Flavor.Steam || flavor == Detector.Flavor.Retail || flavor == Detector.Flavor.EA;
            if (cfg.SafeMode > 0)
            {
                s.AppendLine("SafeMode " + cfg.SafeMode + ": часть компонентов отключена");
                if (cfg.SafeMode >= 1) s.AppendLine("  S3SS и Ultimate ASI Loader: не установлены/удалены");
                if (cfg.SafeMode >= 2) s.AppendLine("  DXVK: не установлен/удалён");
                if (cfg.SafeMode >= 3) s.AppendLine("  ld_SmoothPatch.package и подмена .world: отключены");
                if (cfg.SafeMode >= 4) s.AppendLine("  LAA, Options.ini и кэши: не трогаются");
            }
            if (cfg.SafeMode > 0)
                s.AppendLine("S3SS: не используется в SafeMode");
            else if (supported)
            {
                s.AppendLine("S3SS 1.6.3 — включены 12 патчей ядра:");
                s.AppendLine("  RefPackDecompressor, Mimalloc, OversizedThreadStackFix, CPUOptimization,");
                s.AppendLine("  CreateFileRandomAccess, TimerOptimization, StartupWarningDialogFix, ExpandedCrashLogs,");
                s.AppendLine("  StoreFeaturedItemsDisablePatch, LotStreamingOptimizations, GCFinalizeThrottle, GCTryToCollect");
                s.AppendLine("SmoothPatchPrecise — включён (tickRate=480"
                    + ", frameRateLimit=" + (cfg.UnlockFps ? "0" : cfg.SmoothCamera ? "120" : "60") + ")");
                s.AppendLine("Плавный мир — " + (cfg.SmoothCamera
                    ? "включён: 480 тиков, AdaptiveWait, плавная прокрутка карты, объекты по " + cfg.ObjectsPerLot.ToString(CultureInfo.InvariantCulture) + " каждые " + cfg.LotLoadDelayMs.ToString(CultureInfo.InvariantCulture) + " мс, FPS-лимит " + (cfg.UnlockFps ? "снят" : "120") + ", исправленные .world если есть"
                    : "выключен"));
                s.AppendLine("Патчи качества — " + (cfg.Quality && !cfg.Economy
                    ? "включены: AnimationBlendPatch, BradyBunchBegone, GCStopWorld, LightingQualityPatch, SplitLevelLightingFix, UncompressedSimTexturesPatch (без сжатия текстур лотов)"
                    : "выключены"));
                s.AppendLine("ResolutionSpoofer — " + (cfg.Supersample ? "включён (1440p/4K/5K/6K)" : "выключен"));
            }
            else
            {
                s.AppendLine("S3SS 1.6.3 — версия не распознана, включены только патчи с проверенными сигнатурами:");
                s.AppendLine("  RefPackDecompressor, CreateFileRandomAccess, OversizedThreadStackFix, StartupWarningDialogFix,");
                s.AppendLine("  ExpandedCrashLogs, StoreFeaturedItemsDisablePatch, LotStreamingOptimizations, GCFinalizeThrottle, GCTryToCollect");
                s.AppendLine("Патчи качества — " + (cfg.Quality && !cfg.Economy
                    ? "включены: AnimationBlendPatch, BradyBunchBegone, GCStopWorld, SplitLevelLightingFix, UncompressedSimTexturesPatch (без сжатия текстур лотов)"
                    : "выключены"));
                s.AppendLine("SmoothPatchPrecise — включён (tickRate=480"
                    + ", frameRateLimit=" + (cfg.UnlockFps ? "0" : cfg.SmoothCamera ? "120" : "60") + ")");
                s.AppendLine("Плавный мир — " + (cfg.SmoothCamera
                    ? "включён (настройки тайминга, исправленные .world если есть)"
                    : "выключен (стоковые .world)"));
                s.AppendLine("Адресные патчи выключены: Mimalloc, CPUOptimization, LightingQualityPatch, TimerOptimization, AdaptiveWait, ResolutionSpoofer, SmoothPatchClassic");
            }
            s.AppendLine(cfg.SafeMode >= 1
                ? "Ultimate ASI Loader: не установлен/удалён (SafeMode)"
                : "Всегда: Ultimate ASI Loader (wininet.dll)" + (cfg.SafeMode >= 4 ? "" : ", Large Address Aware"));
            s.AppendLine(cfg.SafeMode >= 3
                ? "ld_SmoothPatch.package: не установлен/удалён (SafeMode)"
                : "ld_SmoothPatch.package: ставится вместе с SmoothPatchPrecise (CAS/Create-A-Style/стройка; рекомендация автора S3SS)");
            s.AppendLine("DXVK 3.1.1 — " + (cfg.Dxvk && cfg.SafeMode < 2 ? "включён (d3d9.dll)" : "выключен"));
            s.AppendLine("Tiny UI Fix 1.5.3 — " + (cfg.TinyUI && cfg.SafeMode == 0 && cfg.UIScale > 1.001
                ? "включён, масштаб " + cfg.UIScale.ToString("R", CultureInfo.InvariantCulture)
                : "выключен"));
            s.AppendLine("Без рамки — " + (cfg.Borderless ? "включено" : "выключено"));
            s.AppendLine("Эконом-графика — " + (cfg.Economy ? "включена" : "выключена"));
            s.AppendLine(cfg.SafeMode >= 4
                ? "Кэши: не трогаются (SafeMode 4)"
                : "Кэши — только если появился xcpt*.txt (копии в Backups)");
            return s.ToString();
        }

        private static void PatchBlock(StringBuilder s, string name, bool enabled)
        {
            s.AppendLine("[patches." + name + "]");
            s.AppendLine("enabled = " + (enabled ? "true" : "false"));
            s.AppendLine();
        }

        // Written once; the supported and fallback branches used to duplicate this
        // table verbatim, so a change to one setting silently missed the other.
        private static void WriteSmoothPatchPrecise(StringBuilder s, int tickRate, int frameRate)
        {
            s.AppendLine("[patches.SmoothPatchPrecise]");
            s.AppendLine("enabled = true");
            s.AppendLine("tickRateLimit = " + tickRate.ToString(CultureInfo.InvariantCulture) + ".0");
            s.AppendLine("frameRateLimit = " + frameRate.ToString(CultureInfo.InvariantCulture) + ".0");
            // -1 = match the active frame rate; a fixed 30 FPS cap here makes the
            // game choppy whenever the window briefly loses focus.
            s.AppendLine("frameRateLimitInactive = -1.0");
            s.AppendLine("\"Tick at most once per frame\" = false");
            s.AppendLine();
        }

        private static void WriteQolUi(StringBuilder s, bool dxvk)
        {
            s.AppendLine("[qol.ui]");
            s.AppendLine("toggle_key = 45");
            s.AppendLine("disable_hooks = false");
            s.AppendLine("disable_overlay = " + (dxvk ? "true" : "false").ToLowerInvariant());
            s.AppendLine("font_scale = 1.0");
            s.AppendLine();
        }

        private static void WriteQolMemoryMonitor(StringBuilder s)
        {
            s.AppendLine("[qol.memory_monitor]");
            s.AppendLine("enabled = true");
            s.AppendLine("warning_threshold = 3.5");
            s.AppendLine("warning_style = \"overlay\"");
            s.AppendLine();
        }

        private static void WriteQolBorderless(StringBuilder s, bool borderless)
        {
            s.AppendLine("[qol.borderless_window]");
            s.AppendLine("mode = \"" + (borderless ? "fullscreen" : "disabled") + "\"");
        }

        public static string Toml(bool dxvk, bool borderless, bool unlockFps, bool quality, bool supersample, bool economy, bool smoothCamera, Detector.Flavor flavor,
            bool lotVisibility = true, int objectsPerLot = 8, int lotLoadDelayMs = 8, bool lotStreamingSettings = true)
        {
            // A fixed frame rate gives even frame times; "unlimited" on a high-refresh
            // monitor makes the game present frames at an uneven pace, which reads as
            // a ragged/torn world. 120 is exactly half of 240 Hz and 480 gives four
            // simulation steps per frame. "Снять лимит FPS" overrides this when the
            // user explicitly wants uncapped frames.
            int tickRate = 480;
            int frameRate = unlockFps ? 0 : (smoothCamera ? 120 : 60);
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
                    "ExpandedCrashLogs", "StoreFeaturedItemsDisablePatch",
                    "GCFinalizeThrottle", "GCTryToCollect",
                };
                foreach (string p in core) PatchBlock(s, p, true);
                foreach (string p in QualityPatches) PatchBlock(s, p, quality && !economy);
                // Compressed lot textures save VRAM in dense worlds; keep the
                // patch available in code, but don't enable it by default.
                PatchBlock(s, "UncompressedLotTexturesPatch", false);

                // Keep the map panning responsive (no mapViewBlocker), but stop
                // lots from being dropped just because the camera turned away:
                // visibilityOverride removes the view-angle bias. The object
                // throttle still spreads work, just not 2 objects / 16 ms — that
                // made a returning lot take a second or two to rebuild. 8 / 8 is
                // the default compromise; 16 / 4 is almost an unthrottled burst
                // and brings back camera micro-stutter.
                // streamingSettings forces Throttle Lot LoD Transitions/Max Active
                // Lot Threshold; with highdetaillots already keeping neighbours
                // loaded it can stretch LOD transitions, so it is configurable.
                if (objectsPerLot < 1) objectsPerLot = 1;
                if (objectsPerLot > 64) objectsPerLot = 64;
                if (lotLoadDelayMs < 0) lotLoadDelayMs = 0;
                if (lotLoadDelayMs > 500) lotLoadDelayMs = 500;
                s.AppendLine("[patches.LotStreamingOptimizations]");
                s.AppendLine("enabled = true");
                if (smoothCamera)
                {
                    s.AppendLine("objectThrottle = true");
                    s.AppendLine("mapViewBlocker = false");
                    s.AppendLine("visibilityOverride = " + (lotVisibility ? "true" : "false"));
                    s.AppendLine("streamingSettings = " + (lotStreamingSettings ? "true" : "false"));
                    s.AppendLine("objectsPerLot = " + objectsPerLot.ToString(CultureInfo.InvariantCulture));
                    s.AppendLine("delayMs = " + lotLoadDelayMs.ToString(CultureInfo.InvariantCulture));
                    s.AppendLine("cameraSpeedThreshold = 5.0");
                }
                s.AppendLine();

                PatchBlock(s, "AdaptiveWait", smoothCamera);
                PatchBlock(s, "MirrorSettings", false);
                PatchBlock(s, "SmoothPatchClassic", false);
                PatchBlock(s, "WorldCacheSizePatch", false);
                PatchBlock(s, "ResolutionSpoofer", supersample);

                WriteSmoothPatchPrecise(s, tickRate, frameRate);
            }
            else
            {
                foreach (string p in AllPatches)
                {
                    // SmoothPatchPrecise is written once below with its full settings;
                    // declaring the table here too makes the whole TOML invalid.
                    if (p == "SmoothPatchPrecise") continue;
                    bool enabled = false;
                    if (Array.IndexOf(PatternPatches, p) >= 0)
                    {
                        enabled = Array.IndexOf(QualityPatches, p) < 0 || (quality && !economy);
                    }
                    PatchBlock(s, p, enabled);
                }

                WriteSmoothPatchPrecise(s, tickRate, frameRate);
            }

            WriteQolUi(s, dxvk);
            WriteQolMemoryMonitor(s);
            WriteQolBorderless(s, borderless);
            return s.ToString();
        }

        // S3SS writes the real result of every patch into S3SS_LOG.txt. Counting it
        // is the only reliable way to say "9 of 12 patches actually installed"
        // instead of just listing what the generated TOML asked for.
        private static string S3ssStatus(string userDir)
        {
            string p = Path.Combine(userDir, "S3SS", "S3SS_LOG.txt");
            if (!File.Exists(p)) return "S3SS_LOG.txt ещё нет — проверка появится после первого запуска игры";
            var ok = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var bad = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (string line in File.ReadLines(p))
                {
                    string tag = null;
                    foreach (Match m in Regex.Matches(line, @"\[([^\]]+)\]"))
                    {
                        string t = m.Groups[1].Value;
                        if (t != "INFO" && t != "WARN" && t != "ERROR" && t != "DEBUG") tag = t;
                    }
                    string low = line.ToLowerInvariant();
                    bool success = !low.Contains("hook installed") &&
                        (low.Contains("successfully installed") || low.Contains("installed successfully")
                         || low.Contains("installed at 0x") || Regex.IsMatch(low, @"\binstalled\s*$"));
                    if (success)
                    {
                        // S3SS logs the CPU patch result without a [Tag].
                        if (tag == null && low.Contains("cpu optimization")) tag = "CPUOptimization";
                        if (tag != null) ok.Add(tag);
                    }
                    else if (low.Contains("failed") || low.Contains("not found") || low.Contains("error"))
                        bad.Add(tag ?? "?");
                }
            }
            catch (Exception ex) { return "не удалось прочитать S3SS_LOG.txt: " + ex.Message; }
            string s = "S3SS по прошлому запуску: встало " + ok.Count + ", с ошибками " + bad.Count;
            if (bad.Count > 0) s += " (" + string.Join(", ", bad) + ")";
            if (ok.Count == 0 && bad.Count == 0)
                s += " (шаблоны результатов не распознаны — проверь S3SS_LOG.txt вручную)";
            return s;
        }
    }
}
