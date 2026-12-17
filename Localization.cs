// ============================================================================
// 睡覺模式 (SleepMode) - 多語系與個人化設定模組 (Localization & Settings)
// 版本: v1.6.0
// ============================================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SleepMode
{
    internal enum AppLanguage
    {
        ZhTw,
        EnUs
    }

    internal sealed class AppSettings
    {
        private const string RunRegPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "BenSleepMode";

        public AppLanguage Language = AppLanguage.ZhTw;
        public bool WidgetVisible = true;
        public bool WidgetTopMost = true;
        public int WidgetX = -1;
        public int WidgetY = -1;

        private static string GetSettingsFilePath()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            return Path.Combine(baseDir, "settings.ini");
        }

        private static string GetFallbackSettingsFilePath()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(Path.Combine(appData, "BenSleepMode"), "settings.ini");
        }

        public static AppSettings Load()
        {
            var s = new AppSettings();
            string primary = GetSettingsFilePath();
            string fallback = GetFallbackSettingsFilePath();
            string path = File.Exists(primary) ? primary : (File.Exists(fallback) ? fallback : null);
            if (string.IsNullOrEmpty(path))
            {
                return s;
            }

            try
            {
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                foreach (string rawLine in lines)
                {
                    if (string.IsNullOrEmpty(rawLine)) continue;
                    int eq = rawLine.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = rawLine.Substring(0, eq).Trim();
                    string v = rawLine.Substring(eq + 1).Trim();

                    if (string.Equals(k, "Language", StringComparison.OrdinalIgnoreCase))
                    {
                        s.Language = ParseLanguage(v, AppLanguage.ZhTw);
                    }
                    else if (string.Equals(k, "WidgetVisible", StringComparison.OrdinalIgnoreCase))
                    {
                        bool b;
                        if (bool.TryParse(v, out b)) s.WidgetVisible = b;
                    }
                    else if (string.Equals(k, "WidgetTopMost", StringComparison.OrdinalIgnoreCase))
                    {
                        bool b;
                        if (bool.TryParse(v, out b)) s.WidgetTopMost = b;
                    }
                    else if (string.Equals(k, "WidgetX", StringComparison.OrdinalIgnoreCase))
                    {
                        int n;
                        if (int.TryParse(v, out n)) s.WidgetX = n;
                    }
                    else if (string.Equals(k, "WidgetY", StringComparison.OrdinalIgnoreCase))
                    {
                        int n;
                        if (int.TryParse(v, out n)) s.WidgetY = n;
                    }
                }
            }
            catch
            {
            }

            return s;
        }

        public void Save()
        {
            var sb = new StringBuilder();
            sb.AppendLine("Language=" + (Language == AppLanguage.EnUs ? "en-US" : "zh-TW"));
            sb.AppendLine("WidgetVisible=" + WidgetVisible);
            sb.AppendLine("WidgetTopMost=" + WidgetTopMost);
            sb.AppendLine("WidgetX=" + WidgetX);
            sb.AppendLine("WidgetY=" + WidgetY);

            string primary = GetSettingsFilePath();
            try
            {
                File.WriteAllText(primary, sb.ToString(), new UTF8Encoding(true));
                return;
            }
            catch
            {
            }

            try
            {
                string fallback = GetFallbackSettingsFilePath();
                Directory.CreateDirectory(Path.GetDirectoryName(fallback));
                File.WriteAllText(fallback, sb.ToString(), new UTF8Encoding(true));
            }
            catch
            {
            }
        }

        public static AppLanguage ParseLanguage(string raw, AppLanguage fallback)
        {
            if (string.IsNullOrEmpty(raw)) return fallback;
            string low = raw.Trim().ToLowerInvariant();
            if (low == "en" || low == "en-us" || low == "english") return AppLanguage.EnUs;
            if (low == "zh" || low == "zh-tw" || low == "chinese") return AppLanguage.ZhTw;
            return fallback;
        }

        public static bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegPath, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(RunValueName);
                    return val != null && !string.IsNullOrEmpty(val.ToString());
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool SetAutoStartEnabled(bool enable, out string errorMsg)
        {
            errorMsg = null;
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegPath, true))
                {
                    if (key == null)
                    {
                        errorMsg = "Registry Run key not accessible.";
                        return false;
                    }

                    if (enable)
                    {
                        string cmd = string.Format("\"{0}\" --tray", Application.ExecutablePath);
                        key.SetValue(RunValueName, cmd, RegistryValueKind.String);
                    }
                    else
                    {
                        if (key.GetValue(RunValueName) != null)
                        {
                            key.DeleteValue(RunValueName, false);
                        }
                    }
                    return true;
                }
            }
            catch (Exception ex)
            {
                errorMsg = ex.Message;
                return false;
            }
        }
    }

    internal static class AppText
    {
        private static AppSettings settings;
        private static AppLanguage currentLanguage = AppLanguage.ZhTw;

        public static event EventHandler LanguageChanged;

        private static readonly Dictionary<string, string[]> Table = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            // Common & App
            { "AppTitle", new[] { "睡覺模式", "SleepMode" } },
            { "TrayTooltip", new[] { "睡覺模式（點 2 下進入睡覺模式／右鍵開啟選單）", "SleepMode (Double-click: Sleep / Right-click: Menu)" } },
            { "LangToggleShort", new[] { "EN", "中" } },
            { "LangNameZh", new[] { "繁體中文", "Traditional Chinese (繁體中文)" } },
            { "LangNameEn", new[] { "English", "English" } },
            { "ErrorTitle", new[] { "睡覺模式錯誤", "SleepMode Error" } },

            // Tray Menu
            { "MenuSleepNow", new[] { "🌙 立即進入睡覺模式（靜音 + 倒數關螢幕）", "🌙 Enter Sleep Mode (Mute + Turn Off Display)" } },
            { "MenuToggleWidget", new[] { "顯示／隱藏右下角控制小卡片", "Show / Hide Bottom-Right Widget" } },
            { "MenuPinWidget", new[] { "小卡片置頂顯示", "Pin Widget on Top" } },
            { "MenuOpenReport", new[] { "📊 喚醒／睡眠紀錄與分析報告...", "📊 Wake & Sleep History & Report..." } },
            { "MenuOpenLogs", new[] { "📂 開啟紀錄資料夾 (logs)", "📂 Open Logs Folder (logs)" } },
            { "MenuMute", new[] { "🔇 僅將系統聲音設為靜音", "🔇 Mute System Audio Only" } },
            { "MenuUnmute", new[] { "🔊 解除系統聲音靜音", "🔊 Unmute System Audio" } },
            { "MenuLanguage", new[] { "🌐 語言 / Language", "🌐 Language / 語言" } },
            { "MenuAutoStart", new[] { "開機自動常駐於右下角", "Launch at Windows Startup" } },
            { "MenuExit", new[] { "結束程式", "Exit SleepMode" } },

            // Floating Mini Widget
            { "WidgetPinTip", new[] { "切換視窗置頂 (TopMost)", "Toggle Always on Top" } },
            { "WidgetHideTip", new[] { "縮小隱藏至系統匣", "Minimize to System Tray" } },
            { "WidgetLangTip", new[] { "切換介面語言（中／英）", "Switch Language (ZH / EN)" } },
            { "WidgetGuardOn", new[] { "🛡️ 異常喚醒防護", "🛡️ Wake Guard ON" } },
            { "WidgetGuardOff", new[] { "📝 僅記錄模式", "📝 Log Only" } },
            { "WidgetAudioMuted", new[] { "🔇 已靜音", "🔇 Muted" } },
            { "WidgetAudioOn", new[] { "🔊 音效開啟", "🔊 Sound On" } },
            { "WidgetBtnSleep", new[] { "🌙 進入睡覺模式", "🌙 Sleep Now" } },
            { "WidgetBtnReport", new[] { "📊 紀錄分析", "📊 Report" } },
            { "WidgetBtnMute", new[] { "🔇 靜音", "🔇 Mute" } },
            { "WidgetBtnUnmute", new[] { "🔊 解除靜音", "🔊 Unmute" } },
            { "WidgetDragHint", new[] { "雙擊標題列可重設至右下角", "Double-click header to snap to corner" } },

            // Countdown HUD
            { "HudTitle", new[] { "🌙 睡覺模式啟動中", "🌙 Sleep Mode Starting" } },
            { "HudMutedBadge", new[] { "🔇 已靜音", "🔇 Muted" } },
            { "HudCountdownFmt", new[] { "將於 {0} 秒後關閉螢幕", "Display off in {0}s" } },
            { "HudHintInitial", new[] { "請放開滑鼠並離開，移動滑鼠將自動延長倒數", "Release mouse; movement resets countdown" } },
            { "HudHintExtended", new[] { "🖱️ 偵測到滑鼠／按鍵操作，已重新延長穩定倒數", "🖱️ Input detected, countdown extended" } },
            { "HudBtnNow", new[] { "立即關螢幕", "Turn Off Now" } },
            { "HudBtnCancel", new[] { "取消 (Esc)", "Cancel (Esc)" } },

            // Reoff Guard HUD
            { "GuardTitle", new[] { "🛡️ 偵測到疑似異常誤喚醒", "🛡️ Phantom Wake Detected" } },
            { "GuardCountdownFmt", new[] { "將於 {0} 秒後自動重新關閉螢幕", "Turning display off again in {0}s" } },
            { "GuardSubHintFmt", new[] { "{0}｜動滑鼠或按鍵即可取消", "{0} | Move mouse or press key to cancel" } },
            { "GuardBtnKeep", new[] { "保持亮屏 (取消)", "Keep Display On" } },

            // Status / Dialog messages
            { "StatusMuted", new[] { "目前預設音訊裝置狀態：已靜音", "Default audio output is currently MUTED." } },
            { "StatusUnmuted", new[] { "目前預設音訊裝置狀態：未靜音", "Default audio output is currently UNMUTED." } },
            { "StatusUnknown", new[] { "無法取得預設音訊裝置狀態。", "Unable to query default audio mute state." } },
            { "OpenFolderErr", new[] { "無法開啟紀錄資料夾：\n", "Failed to open logs folder:\n" } },
            { "AutoStartErr", new[] { "無法變更開機自動啟動設定：\n", "Failed to update Windows startup entry:\n" } },

            // Analysis Report Window
            { "RepTitle", new[] { "🌙 睡覺模式 — 喚醒／睡眠紀錄與分析報告", "🌙 SleepMode — Wake & Sleep History & Analysis Report" } },
            { "RepFilterAll", new[] { "全部紀錄", "All Events" } },
            { "RepFilterAnomaly", new[] { "僅異常與誤喚醒", "Anomalies & Phantom Wakes" } },
            { "RepFilterAutoReoff", new[] { "僅自動重關防護", "Auto Re-off Protected Only" } },
            { "RepFilterOsSleep", new[] { "Windows 系統睡眠 (S3)", "Windows System Sleep (S3)" } },
            { "RepBtnRefresh", new[] { "🔄 重新分析", "🔄 Refresh" } },
            { "RepBtnCopy", new[] { "📋 複製分析報告", "📋 Copy Report" } },
            { "RepBtnCopied", new[] { "✅ 已複製報告！", "✅ Copied!" } },
            { "RepBtnLogs", new[] { "📂 logs 資料夾", "📂 Open logs" } },
            { "RepBtnLang", new[] { "🌐 English", "🌐 繁體中文" } },
            { "RepLoading", new[] { "正在解析本機日誌與 Windows 系統睡眠紀錄...", "Analyzing SleepMode logs and Windows System power events..." } },
            { "RepKpiSessions", new[] { "關屏／睡眠總次", "Total Sessions" } },
            { "RepKpiHours", new[] { "累計待機時數", "Total Standby Time" } },
            { "RepKpiAnomalies", new[] { "異常／微抖攔截", "Anomalies / Intercepted" } },
            { "RepKpiOsSleep", new[] { "系統 S3 深睡", "OS System Sleeps (S3)" } },
            { "RepColTime", new[] { "亮屏／喚醒時間", "Wake / Event Time" } },
            { "RepColSource", new[] { "來源模式", "Source" } },
            { "RepColDuration", new[] { "持續關閉時長", "Off / Sleep Duration" } },
            { "RepColVerdict", new[] { "判定分類", "Classification" } },
            { "RepColTrigger", new[] { "觸發線索／位移", "Trigger / Displacement" } },
            { "RepColDetail", new[] { "關鍵說明", "Notes" } },
            { "RepTabReport", new[] { "📊 診斷分析報告", "📊 Diagnostic Analysis" } },
            { "RepTabRaw", new[] { "🔍 單筆現場實證詳情", "🔍 Selected Event Details" } },
            { "RepSelectHint", new[] { "請於上方列表點選任一筆紀錄，即可在此檢視該次完整的現場實證與原始 Log 紀錄。", "Select any event row above to inspect its full forensic evidence and raw log content." } }
        };

        public static void Initialize(AppSettings loadedSettings, AppLanguage? cliLanguageOverride)
        {
            settings = loadedSettings ?? new AppSettings();
            if (cliLanguageOverride.HasValue)
            {
                currentLanguage = cliLanguageOverride.Value;
            }
            else
            {
                currentLanguage = settings.Language;
            }
        }

        public static AppLanguage CurrentLanguage
        {
            get { return currentLanguage; }
        }

        public static bool IsEnglish
        {
            get { return currentLanguage == AppLanguage.EnUs; }
        }

        public static AppSettings Settings
        {
            get
            {
                if (settings == null) settings = AppSettings.Load();
                return settings;
            }
        }

        public static void SetLanguage(AppLanguage lang, bool persist)
        {
            bool changed = currentLanguage != lang;
            currentLanguage = lang;
            if (settings != null && persist)
            {
                settings.Language = lang;
                settings.Save();
            }
            if (changed)
            {
                EventHandler handler = LanguageChanged;
                if (handler != null)
                {
                    handler(null, EventArgs.Empty);
                }
            }
        }

        public static void ToggleLanguage()
        {
            SetLanguage(IsEnglish ? AppLanguage.ZhTw : AppLanguage.EnUs, true);
        }

        public static string Get(string key)
        {
            string[] pair;
            if (Table.TryGetValue(key, out pair))
            {
                return pair[IsEnglish ? 1 : 0];
            }
            return key;
        }

        public static string Format(string key, params object[] args)
        {
            return string.Format(Get(key), args);
        }
    }
}
