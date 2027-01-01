// Part of -TestHotkeys. No window, global keys or user files are needed here.
using System;
using System.Collections.Generic;
using System.Linq;

namespace DshScreenKit
{
    internal static class SettingsTests
    {
        private static void Check(bool result, string name)
        {
            if (!result) throw new InvalidOperationException("setting failed: " + name);
        }

        private static void Apply(HelperConfig target, string json)
        {
            var update = Json.ParseObject(json);
            Check(update != null, "parse test payload");
            HelperConfig.ApplyFrom(target, update);
        }

        internal static void Verify()
        {
            var cfg = new HelperConfig();
            Check(cfg.Hotkey == "Alt+A" && cfg.ScreenshotHotkey == "Alt+Q" && cfg.PinHotkey == "Alt+W"
                && cfg.PinPreviewHotkey == "Alt+E" && cfg.PinClickThroughHotkey == "" && cfg.RecordingHotkey == "Alt+R", "default shortcuts");
            Check(cfg.ToolbarTimeoutSeconds == 10 && cfg.ScreenshotStrokeWidth == 6
                && cfg.ScreenshotTextFontSize == 30, "default numbers");
            Check(cfg.PinHistoryRetention == "7d" && cfg.DefaultRecordingQuality == RecordingQuality.High,
                "retention and quality");
            Check(SettingDefaults.PinHistoryDays("1d") == 1 && SettingDefaults.PinHistoryDays("3d") == 3
                && SettingDefaults.PinHistoryDays("7d") == 7 && SettingDefaults.PinHistoryDays("1m") == 30
                && SettingDefaults.PinHistoryDays("forever") == 0 && SettingDefaults.PinHistoryDays(null) == 7,
                "retention days and fallback");
            Check(PolicyDefaults.Mode == "compatible" && PolicyDefaults.Protect, "local policy defaults");

            Apply(cfg, @"{""toolbarTimeoutSeconds"":0,""screenshotStrokeWidth"":1,""screenshotTextFontSize"":6}");
            Check(cfg.ToolbarTimeoutSeconds == 0 && cfg.ScreenshotStrokeWidth == 1
                && cfg.ScreenshotTextFontSize == 6, "inclusive minima");
            Apply(cfg, @"{""toolbarTimeoutSeconds"":3600,""screenshotStrokeWidth"":100,""screenshotTextFontSize"":300}");
            Check(cfg.ToolbarTimeoutSeconds == 3600 && cfg.ScreenshotStrokeWidth == 100
                && cfg.ScreenshotTextFontSize == 300, "inclusive maxima");
            Apply(cfg, @"{""screenshotStrokeWidth"":101}");
            Check(cfg.ScreenshotStrokeWidth == 100, "ignore oversized stroke width");
            foreach (string n in new[] { "-1", "3601", "1.5", "null", "true", @"""10""", "4294967302" })
            {
                Apply(cfg, "{\"toolbarTimeoutSeconds\":" + n + ",\"screenshotStrokeWidth\":" + n
                    + ",\"screenshotTextFontSize\":" + n + "}");
                Check(cfg.ToolbarTimeoutSeconds == 3600 && cfg.ScreenshotStrokeWidth == 100
                    && cfg.ScreenshotTextFontSize == 300, "ignore malformed numeric update " + n);
            }

            Apply(cfg, @"{""enabled"":false,""hotkey"":""  "",""pinHotkey"":""  F14  "",""targetLanguage"":""ko"",
                ""uiLanguage"":""zh-TW"",""pinHistoryRetention"":""1m"",""recordingQuality"":""original"",
                ""appearance"":""system"",""screenshotTextFontFamily"":""  Calibri  ""}");
            Check(cfg.Hotkey == "" && cfg.PinHotkey == "F14" && !cfg.HotkeyEnabled("hotkey"), "partial changes");
            Check(cfg.TargetLanguage == "ko-KR" && cfg.UiLanguage == "zh-TW", "legacy target and UI language");
            Check(cfg.HotkeyEnabled("screenshotHotkey") && !cfg.HotkeyEnabled("unknown"), "shortcut gates");
            var copy = cfg.Clone();
            Apply(copy, @"{""enabled"":true,""screenshotEnabled"":false,""hotkey"":""F24"",""targetLanguage"":null}");
            Check(copy.HotkeyEnabled("hotkey") && copy.TargetLanguage == "auto", "reset target");
            foreach (string key in new[] { "screenshotHotkey", "pinHotkey", "pinPreviewHotkey", "pinClickThroughHotkey", "recordingHotkey" })
                Check(!copy.HotkeyEnabled(key) && cfg.HotkeyEnabled(key), "independent gate " + key);
            Check(cfg.PinPreviewHotkey == "Alt+E", "legacy configuration keeps the preview default");
            Check(cfg.PinPreviewInfo == "index", "legacy configuration displays number and total");
            Check(cfg.PinPreviewCurves == SettingDefaults.DefaultPinPreviewCurves, "legacy preview timing");
            Check(cfg.PinDissolveEnabled && cfg.PinDissolveFollowSystem && cfg.PinDissolveDurationMs == 1000 &&
                cfg.PinDissolveDirection == "up" && cfg.PinDissolveSizeTenths == 12 && cfg.PinDissolveDensity == 50 &&
                cfg.PinDissolveDistance == 300 && cfg.PinDissolveWind == 80 && cfg.PinDissolvePattern == "edges" &&
                cfg.PinDissolveTearScale == 300 && cfg.PinDissolveOffsetX == 0 && cfg.PinDissolveOffsetY == 0 &&
                cfg.PinDissolveSwirl == 85 && cfg.PinDissolveFade == 0 && cfg.PinDissolveVariation == 60 &&
                cfg.PinDissolveStaggerMs == 0, "shared preview and pin particle defaults");
            Apply(copy, @"{""pinDissolveEnabled"":false,""pinDissolveFollowSystem"":false,""pinDissolveDurationMs"":1500,
                ""pinDissolveDistance"":300,""pinDissolveWind"":0,""pinDissolveSizeTenths"":5,
                ""pinDissolveTearScale"":25,""pinDissolveOffsetX"":-100,""pinDissolveOffsetY"":100,
                ""pinDissolveDirection"":""left"",""pinDissolvePattern"":""edges"",""pinDissolveStaggerMs"":200}");
            Apply(copy, @"{""pinDissolveDurationMs"":1501,""pinDissolveDistance"":19,""pinDissolveWind"":0.5,
                ""pinDissolveTearScale"":301,""pinDissolveOffsetX"":-101,""pinDissolveOffsetY"":100.5,
                ""pinDissolveSizeTenths"":61,""pinDissolveDirection"":""auto"",""pinDissolvePattern"":""invalid""}");
            Check(!copy.PinDissolveEnabled && !copy.PinDissolveFollowSystem && copy.PinDissolveDurationMs == 1500 &&
                copy.PinDissolveDistance == 300 && copy.PinDissolveWind == 0 && copy.PinDissolveSizeTenths == 5 &&
                copy.PinDissolveTearScale == 25 && copy.PinDissolveOffsetX == -100 && copy.PinDissolveOffsetY == 100 &&
                copy.PinDissolveDirection == "left" && copy.PinDissolvePattern == "edges" && copy.PinDissolveStaggerMs == 200,
                "preserve valid dissolve settings after invalid updates");
            Check(cfg.PinPreviewPressMs == 40 && !cfg.PinPreviewExpandAuto && cfg.PinPreviewExpandMs == 100,
                "default fixed durations");
            Apply(copy, @"{""pinPreviewPressMs"":80,""pinPreviewExpandMs"":233,""pinPreviewExpandAuto"":true}");
            Check(copy.PinPreviewPressMs == 80 && copy.PinPreviewExpandAuto && copy.PinPreviewExpandMs == 233,
                "explicit automatic expansion is preserved");
            Apply(copy, @"{""pinPreviewPressMs"":20,""pinPreviewExpandMs"":50,""pinPreviewExpandAuto"":false}");
            Check(copy.PinPreviewPressMs == 20 && copy.PinPreviewExpandMs == 50 && !copy.PinPreviewExpandAuto,
                "minimum manual durations");
            Apply(copy, @"{""pinPreviewPressMs"":200,""pinPreviewExpandMs"":500}");
            Check(copy.PinPreviewPressMs == 200 && copy.PinPreviewExpandMs == 500, "maximum manual durations");
            Apply(copy, @"{""pinPreviewPressMs"":19,""pinPreviewExpandMs"":49}");
            Apply(copy, @"{""pinPreviewPressMs"":201,""pinPreviewExpandMs"":501}");
            Apply(copy, @"{""pinPreviewPressMs"":81.5,""pinPreviewExpandMs"":""200""}");
            Check(copy.PinPreviewPressMs == 200 && copy.PinPreviewExpandMs == 500, "reject invalid durations");
            Apply(copy, @"{""pinPreviewCurves"":""0,1,0,1|0.45,0,1,1""}");
            Apply(copy, @"{""pinPreviewCurves"":""0,0,1,1|1.01,0,1,1""}");
            Check(copy.PinPreviewCurves == "0,1,0,1|0.45,0,1,1", "invalid curve pair keeps both valid curves");
            foreach (string mode in new[] { "none", "index", "index-time" })
            {
                Apply(copy, "{\"pinPreviewInfo\":\"" + mode + "\"}");
                Check(copy.PinPreviewInfo == mode, "preview info " + mode);
            }
            Apply(copy, @"{""pinPreviewInfo"":""unknown""}");
            Check(copy.PinPreviewInfo == "index-time", "ignore unknown preview choice");
            Apply(copy, @"{""pinPreviewHotkey"":""  Ctrl+Alt+E  ""}");
            Check(copy.PinPreviewHotkey == "Ctrl+Alt+E" && cfg.PinPreviewHotkey == "Alt+E", "remap preview only");
            Apply(copy, @"{""pinPreviewHotkey"":""  ""}");
            Check(copy.PinPreviewHotkey == "", "clear preview");
            Check(cfg.Hotkey == "" && cfg.TargetLanguage == "ko-KR" && copy.PinHotkey == "F14", "clone isolation");

            string longPath = @"D:\" + new string('a', 505);
            HelperConfig.ApplyFrom(cfg, new Dictionary<string, object> {
                { "hotkey", new string('x', 81) }, { "pinHotkey", 123 }, { "screenshotTextFontFamily", "  " },
                { "pinSaveDir", longPath }, { "recordingSaveDir", longPath }, { "recordingQuality", "bad" },
                { "appearance", "bad" }, { "pinHistoryRetention", "bad" }, { "model", "unknown" }
            });
            Check(cfg.Hotkey == "" && cfg.PinHotkey == "F14" && cfg.ScreenshotTextFontFamily == "Calibri",
                "text limits");
            Check(cfg.PinSaveDir == "" && cfg.RecordingSaveDir == longPath, "directory compatibility");
            Check(cfg.PinHistoryRetention == "1m" && cfg.Appearance == "system"
                && cfg.DefaultRecordingQuality == RecordingQuality.Original, "ignore malformed choices");
            Check(UiText.Languages.Count() == 66, "embedded catalog");
            foreach (string locale in UiText.Languages)
            {
                HelperConfig.ApplyFrom(cfg, new Dictionary<string, object> { { "uiLanguage", locale }, { "targetLanguage", locale } });
                UiText.SetLanguage(cfg.UiLanguage);
                Check(cfg.TargetLanguage == locale && UiText.Language == locale, "embedded dictionary " + locale);
                Check(PinPreviewController.Caption != "pinPreview" && UiText.T("pinPreviewEmpty") != "pinPreviewEmpty",
                    "preview text available in " + locale);
            }
            UiText.SetLanguage("auto");

            uint mods, vk;
            string error;
            Check(HotkeyManager.TryParse("control+Option+shift+cmd+pgdn", out mods, out vk, out error)
                && mods == (Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_SHIFT | Native.MOD_WIN)
                && vk == 0x22, "keyboard aliases");
            Check(HotkeyManager.TryParse("Alt+=", out mods, out vk, out error)
                && mods == Native.MOD_ALT && vk == 0xBB, "punctuation");
            for (int n = 1; n <= 24; n++)
                Check(HotkeyManager.TryParse("F" + n, out mods, out vk, out error)
                    && vk == 0x70 + n - 1 && mods == 0, "function key " + n);
            foreach (string bad in new[] { "A", "F0", "F01", "F25", "Ctrl++F2", "Alt+Shift", "Win+A+B" })
                Check(!HotkeyManager.TryParse(bad, out mods, out vk, out error), "reject " + bad);
            Console.WriteLine("PASS shared settings, 66 native dictionaries and shortcut parsing");
        }
    }
}
