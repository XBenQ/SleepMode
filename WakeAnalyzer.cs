// ============================================================================
// 睡覺模式 (SleepMode) - 喚醒／睡眠日誌解析與分析報告引擎
// 版本: v1.6.0
// ============================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace SleepMode
{
    internal enum WakeCategory
    {
        HumanOperation,
        MouseJitterAutoReoff,
        MouseJitterUnprotected,
        ZeroDeltaAutoReoff,
        ZeroDeltaHidWake,
        MinorBumpAutoReoff,
        MinorBumpUnprotected,
        ZeroHidAutoReoff,
        ZeroHidWake,
        GuardCancelledByUser,
        AutoReoffAborted,
        LimitStopped,
        TimeoutError,
        OsSystemSleep
    }

    internal enum WakeRecordSource
    {
        SleepModeLog,
        WindowsSystemSleep
    }

    internal sealed class SleepWakeRecord
    {
        public WakeRecordSource Source;
        public WakeCategory Category;
        public DateTime EventTime;
        public DateTime? StartTime;
        public double DurationSec;
        public bool HasDisplacement;
        public int DeltaX;
        public int DeltaY;
        public int ManhattanDelta;
        public bool ZeroHidAtT0;
        public string PressedKeys = "無";
        public string ReoffGuardNote;
        public string HidVerdictLine;
        public string ForegroundAtT0;
        public string TriggerSummary = string.Empty;
        public string SourceCallerOrWakeSource = string.Empty;
        public bool IsReclaimedFromAutoReoff;
        public bool IsSuspectedEchoCancel;
        public bool HasModernStandbyEvent;
        public readonly List<string> NewProcessNames = new List<string>();
        public string RawText = string.Empty;
    }

    internal sealed class WakeAnalysisSummary
    {
        public string LogDirectory;
        public int LookbackDays;
        public int LogFileCount;
        public DateTime? EarliestTime;
        public DateTime? LatestTime;

        public int SleepModeSessions;
        public int OsSystemSleepCount;
        public int HumanWakeCount;
        public int JitterAutoReoffCount;
        public int JitterUnprotectedCount;
        public int ZeroDeltaAutoReoffCount;
        public int ZeroDeltaWakeCount;
        public int MinorBumpAutoReoffCount;
        public int MinorBumpUnprotectedCount;
        public int ZeroHidAutoReoffCount;
        public int ZeroHidWakeCount;
        public int GuardCancelledCount;
        public int SuspectedEchoCancelCount;
        public int AutoReoffAbortedCount;
        public int TimeoutCount;
        public int LimitStoppedCount;
        public int ModernStandbyHintCount;

        public double TotalSleepModeOffSec;
        public double MaxSleepModeOffSec;
        public double TotalReclaimedStandbySec;
        public double TotalOsSleepSec;

        public readonly List<SleepWakeRecord> AllRecords = new List<SleepWakeRecord>();
        public readonly Dictionary<string, int> NotableAppCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public string OsEventQueryError;

        public int TotalAnomaliesAndIntercepts
        {
            get
            {
                return TotalAutoReoffProtected +
                       JitterUnprotectedCount +
                       ZeroDeltaWakeCount +
                       MinorBumpUnprotectedCount +
                       ZeroHidWakeCount +
                       AutoReoffAbortedCount +
                       TimeoutCount +
                       LimitStoppedCount;
            }
        }

        public int TotalAutoReoffProtected
        {
            get { return JitterAutoReoffCount + ZeroDeltaAutoReoffCount + MinorBumpAutoReoffCount + ZeroHidAutoReoffCount; }
        }
    }

    internal static class WakeReportAnalyzer
    {
        private static readonly Regex HeaderTimeRegex = new Regex(
            @"^\[睡覺模式 喚醒現場實證\]\s+(\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2}(?:\.\d{3})?)",
            RegexOptions.Compiled);

        private static readonly Regex OffStartRegex = new Regex(
            @"^關屏起點\s*:\s*(\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2}(?:\.\d{3})?)\s*\(持續關閉\s*([\d.]+)\s*秒\)",
            RegexOptions.Compiled);

        private static readonly Regex T0LineRegex = new Regex(
            @"LastInputTick=\d+\s*\((有變動|未變動)\)\s*\|\s*Cursor=\((-?\d+),\s*(-?\d+)\)\s*位移=\((-?\d+),\s*(-?\d+)\)\s*\|\s*按下按鍵=(.+)$",
            RegexOptions.Compiled);

        private static readonly Regex T2LineRegex = new Regex(
            @"最後輸入距此時\s*([\d.]+)s\)\s*\|\s*Cursor=\((-?\d+),\s*(-?\d+)\)",
            RegexOptions.Compiled);

        private static readonly Regex ProcLineRegex = new Regex(
            @"^\s*-\s*\[PID\s+\d+\]\s+([^\s|]+)",
            RegexOptions.Compiled);

        private static readonly Regex TimeoutLineRegex = new Regex(
            @"^\[(\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2}(?:\.\d{3})?)\]\s+\[TIMEOUT\]\s+(.+)$",
            RegexOptions.Compiled);

        private static readonly Regex AbortedLineRegex = new Regex(
            @"^\[(\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2}(?:\.\d{3})?)\]\s+\[AUTO_RE_OFF_ABORTED\]\s+(.+)$",
            RegexOptions.Compiled);

        private static readonly HashSet<string> NoiseProcessNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "svchost", "conhost", "RuntimeBroker", "backgroundTaskHost",
            "SearchProtocolHost", "SearchFilterHost", "WmiPrvSE", "dllhost", "sppsvc"
        };

        public static WakeAnalysisSummary Analyze(string logDirectory, int osLookbackDays)
        {
            var summary = new WakeAnalysisSummary
            {
                LogDirectory = logDirectory,
                LookbackDays = osLookbackDays
            };

            ParseSleepModeLogs(logDirectory, summary);
            QueryWindowsSystemSleepEvents(osLookbackDays, summary);
            ComputeStatistics(summary);

            // 新到舊排序，便於使用者瀏覽最近發生狀況
            summary.AllRecords.Sort(delegate(SleepWakeRecord a, SleepWakeRecord b)
            {
                return b.EventTime.CompareTo(a.EventTime);
            });

            return summary;
        }

        private static void ParseSleepModeLogs(string logDirectory, WakeAnalysisSummary summary)
        {
            if (string.IsNullOrEmpty(logDirectory) || !Directory.Exists(logDirectory))
            {
                return;
            }

            string[] files = Directory.GetFiles(logDirectory, "wake-events-*.log");
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            summary.LogFileCount = files.Length;

            foreach (string file in files)
            {
                string[] lines;
                try
                {
                    lines = File.ReadAllLines(file, Encoding.UTF8);
                }
                catch
                {
                    continue;
                }

                bool inBlock = false;
                var blockLines = new List<string>();
                SleepWakeRecord lastBlockRec = null;

                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i] ?? string.Empty;
                    if (line.StartsWith("========================================================================", StringComparison.Ordinal))
                    {
                        if (!inBlock)
                        {
                            inBlock = true;
                            blockLines.Clear();
                            blockLines.Add(line);
                        }
                        else
                        {
                            blockLines.Add(line);
                            SleepWakeRecord rec = ParseReportBlock(blockLines);
                            if (rec != null)
                            {
                                summary.AllRecords.Add(rec);
                                lastBlockRec = rec;
                            }
                            inBlock = false;
                            blockLines.Clear();
                        }
                        continue;
                    }

                    if (inBlock)
                    {
                        blockLines.Add(line);
                    }
                    else
                    {
                        string trimmedStandalone = line.Trim();
                        Match am = AbortedLineRegex.Match(trimmedStandalone);
                        if (am.Success)
                        {
                            DateTime adt;
                            if (TryParseTimestamp(am.Groups[1].Value, out adt) &&
                                lastBlockRec != null &&
                                (adt - lastBlockRec.EventTime).TotalSeconds >= -5 &&
                                (adt - lastBlockRec.EventTime).TotalSeconds <= 60)
                            {
                                lastBlockRec.Category = WakeCategory.AutoReoffAborted;
                                lastBlockRec.ReoffGuardNote = (lastBlockRec.ReoffGuardNote ?? string.Empty) +
                                    " [ABORTED: " + am.Groups[2].Value.Trim() + "]";
                                lastBlockRec.RawText = lastBlockRec.RawText + Environment.NewLine + line;
                            }
                            continue;
                        }

                        Match tm = TimeoutLineRegex.Match(trimmedStandalone);
                        if (tm.Success)
                        {
                            DateTime dt;
                            if (TryParseTimestamp(tm.Groups[1].Value, out dt))
                            {
                                summary.AllRecords.Add(new SleepWakeRecord
                                {
                                    Source = WakeRecordSource.SleepModeLog,
                                    Category = WakeCategory.TimeoutError,
                                    EventTime = dt,
                                    TriggerSummary = "TIMEOUT",
                                    RawText = line
                                });
                            }
                        }
                    }
                }
            }
        }

        private static SleepWakeRecord ParseReportBlock(List<string> lines)
        {
            var rec = new SleepWakeRecord
            {
                Source = WakeRecordSource.SleepModeLog,
                RawText = string.Join(Environment.NewLine, lines.ToArray())
            };

            bool foundHeader = false;
            int t0CurX = 0;
            int t0CurY = 0;
            bool hasT0Cur = false;
            int t2CurX = 0;
            int t2CurY = 0;
            bool hasT2Cur = false;
            double t2LastInputAge = -1;
            bool inProcessSection = false;

            foreach (string raw in lines)
            {
                string trimmed = (raw ?? string.Empty).Trim();

                if (!foundHeader)
                {
                    Match hm = HeaderTimeRegex.Match(trimmed);
                    if (hm.Success)
                    {
                        DateTime wt;
                        if (TryParseTimestamp(hm.Groups[1].Value, out wt))
                        {
                            rec.EventTime = wt;
                            foundHeader = true;
                        }
                    }
                    continue;
                }

                if (trimmed.StartsWith("關屏起點", StringComparison.Ordinal))
                {
                    Match om = OffStartRegex.Match(trimmed);
                    if (om.Success)
                    {
                        DateTime ot;
                        if (TryParseTimestamp(om.Groups[1].Value, out ot))
                        {
                            rec.StartTime = ot;
                        }
                        double sec;
                        if (double.TryParse(om.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out sec))
                        {
                            rec.DurationSec = sec;
                        }
                    }
                    continue;
                }

                if (trimmed.StartsWith("微抖守護", StringComparison.Ordinal))
                {
                    int colon = trimmed.IndexOf(':');
                    if (colon >= 0 && colon + 1 < trimmed.Length)
                    {
                        rec.ReoffGuardNote = trimmed.Substring(colon + 1).Trim();
                    }
                    continue;
                }

                if (trimmed.StartsWith("實證判定", StringComparison.Ordinal))
                {
                    int colon = trimmed.IndexOf(':');
                    rec.HidVerdictLine = (colon >= 0 && colon + 1 < trimmed.Length)
                        ? trimmed.Substring(colon + 1).Trim()
                        : trimmed;
                    if (rec.HidVerdictLine.IndexOf("無任何", StringComparison.Ordinal) >= 0)
                    {
                        rec.ZeroHidAtT0 = true;
                    }
                    continue;
                }

                if (trimmed.StartsWith("亮屏瞬間(t0)", StringComparison.Ordinal))
                {
                    Match m0 = T0LineRegex.Match(trimmed);
                    if (m0.Success)
                    {
                        rec.HasDisplacement = true;
                        int.TryParse(m0.Groups[2].Value, out t0CurX);
                        int.TryParse(m0.Groups[3].Value, out t0CurY);
                        hasT0Cur = true;
                        int.TryParse(m0.Groups[4].Value, out rec.DeltaX);
                        int.TryParse(m0.Groups[5].Value, out rec.DeltaY);
                        rec.ManhattanDelta = Math.Abs(rec.DeltaX) + Math.Abs(rec.DeltaY);
                        rec.PressedKeys = m0.Groups[6].Value.Trim();
                    }
                    continue;
                }

                if (trimmed.StartsWith("亮屏+2秒(t2)", StringComparison.Ordinal))
                {
                    Match m2 = T2LineRegex.Match(trimmed);
                    if (m2.Success)
                    {
                        double.TryParse(m2.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out t2LastInputAge);
                        int.TryParse(m2.Groups[2].Value, out t2CurX);
                        int.TryParse(m2.Groups[3].Value, out t2CurY);
                        hasT2Cur = true;
                    }
                    continue;
                }

                if (trimmed.StartsWith("亮屏前景(t0)", StringComparison.Ordinal))
                {
                    int colon = trimmed.IndexOf(':');
                    if (colon >= 0 && colon + 1 < trimmed.Length)
                    {
                        rec.ForegroundAtT0 = trimmed.Substring(colon + 1).Trim();
                    }
                    continue;
                }

                if (trimmed.StartsWith("[3.", StringComparison.Ordinal))
                {
                    inProcessSection = true;
                    continue;
                }
                if (trimmed.StartsWith("[4.", StringComparison.Ordinal) || trimmed.StartsWith("[1.", StringComparison.Ordinal) || trimmed.StartsWith("[2.", StringComparison.Ordinal))
                {
                    inProcessSection = false;
                    continue;
                }

                if (inProcessSection)
                {
                    Match pm = ProcLineRegex.Match(raw);
                    if (pm.Success)
                    {
                        string procName = pm.Groups[1].Value.Trim();
                        if (!string.IsNullOrEmpty(procName) && !rec.NewProcessNames.Contains(procName))
                        {
                            rec.NewProcessNames.Add(procName);
                        }
                    }
                }
            }

            if (!foundHeader)
            {
                return null;
            }

            if (rec.RawText.IndexOf("[AUTO_RE_OFF_ARM", StringComparison.Ordinal) >= 0)
            {
                rec.IsReclaimedFromAutoReoff = true;
            }
            if (rec.RawText.IndexOf("Kernel-Power (507)", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                rec.HasModernStandbyEvent = true;
            }

            // 分類判定
            bool noKeyPressed = string.IsNullOrEmpty(rec.PressedKeys) || rec.PressedKeys == "無";
            int t0ToT2Move = (hasT0Cur && hasT2Cur)
                ? (Math.Abs(t2CurX - t0CurX) + Math.Abs(t2CurY - t0CurY))
                : 0;
            bool staticAfterWake = (!hasT0Cur || !hasT2Cur || t0ToT2Move <= 2) && t2LastInputAge >= 1.5;

            if (!string.IsNullOrEmpty(rec.ReoffGuardNote))
            {
                if (rec.ReoffGuardNote.IndexOf("已自動重新關閉螢幕", StringComparison.Ordinal) >= 0 ||
                    rec.ReoffGuardNote.IndexOf("已立即執行自動重新關閉螢幕", StringComparison.Ordinal) >= 0)
                {
                    if (rec.ZeroHidAtT0)
                    {
                        rec.Category = WakeCategory.ZeroHidAutoReoff;
                    }
                    else if (rec.ReoffGuardNote.IndexOf("零位移", StringComparison.Ordinal) >= 0 ||
                             (rec.HasDisplacement && rec.ManhattanDelta == 0))
                    {
                        rec.Category = WakeCategory.ZeroDeltaAutoReoff;
                    }
                    else if (rec.ReoffGuardNote.IndexOf("輕微碰觸", StringComparison.Ordinal) >= 0 ||
                             (rec.HasDisplacement && rec.ManhattanDelta > 10))
                    {
                        rec.Category = WakeCategory.MinorBumpAutoReoff;
                    }
                    else
                    {
                        rec.Category = WakeCategory.MouseJitterAutoReoff;
                    }
                }
                else if (rec.ReoffGuardNote.IndexOf("已達安全上限", StringComparison.Ordinal) >= 0)
                {
                    rec.Category = WakeCategory.LimitStopped;
                }
                else if (rec.ReoffGuardNote.IndexOf("已取消", StringComparison.Ordinal) >= 0)
                {
                    rec.Category = WakeCategory.GuardCancelledByUser;
                    if (staticAfterWake && noKeyPressed &&
                        (rec.ReoffGuardNote.IndexOf("0.0s", StringComparison.Ordinal) >= 0 ||
                         rec.ReoffGuardNote.IndexOf("0.1s", StringComparison.Ordinal) >= 0 ||
                         rec.ReoffGuardNote.IndexOf("0.2s", StringComparison.Ordinal) >= 0 ||
                         rec.ReoffGuardNote.IndexOf("0.3s", StringComparison.Ordinal) >= 0))
                    {
                        rec.IsSuspectedEchoCancel = true;
                    }
                }
                else
                {
                    rec.Category = WakeCategory.HumanOperation;
                }
            }
            else if (rec.ZeroHidAtT0 && noKeyPressed)
            {
                rec.Category = WakeCategory.ZeroHidWake;
            }
            else if (rec.HasDisplacement && rec.ManhattanDelta == 0 && noKeyPressed && staticAfterWake)
            {
                rec.Category = WakeCategory.ZeroDeltaHidWake;
            }
            else if (rec.HasDisplacement && rec.ManhattanDelta >= 1 && rec.ManhattanDelta <= 10 && noKeyPressed && staticAfterWake)
            {
                rec.Category = WakeCategory.MouseJitterUnprotected;
            }
            else if (rec.HasDisplacement && rec.ManhattanDelta > 10 && rec.ManhattanDelta <= 50 && noKeyPressed && staticAfterWake)
            {
                rec.Category = WakeCategory.MinorBumpUnprotected;
            }
            else
            {
                rec.Category = WakeCategory.HumanOperation;
            }

            if (rec.ZeroHidAtT0)
            {
                rec.TriggerSummary = "0 HID";
            }
            else if (rec.HasDisplacement)
            {
                rec.TriggerSummary = string.Format("({0}, {1}) px ({2} px)", rec.DeltaX, rec.DeltaY, rec.ManhattanDelta);
            }
            else
            {
                rec.TriggerSummary = noKeyPressed ? "HID" : rec.PressedKeys;
            }

            return rec;
        }

        private static void QueryWindowsSystemSleepEvents(int lookbackDays, WakeAnalysisSummary summary)
        {
            long windowMs = Math.Max(1, lookbackDays) * 86400L * 1000L;
            string xpath = string.Format(
                "*[System[((EventID=1 and Provider[@Name='Microsoft-Windows-Power-Troubleshooter']) or (EventID=187 and Provider[@Name='Microsoft-Windows-Kernel-Power'])) and TimeCreated[timediff(@SystemTime) <= {0}]]]",
                windowMs);

            var callers187 = new List<KeyValuePair<DateTime, string>>();
            var powerTroubleshooters = new List<EventRecord>();

            try
            {
                var query = new EventLogQuery("System", PathType.LogName, xpath);
                using (var reader = new EventLogReader(query))
                {
                    EventRecord rec;
                    while ((rec = reader.ReadEvent()) != null)
                    {
                        using (rec)
                        {
                            if (rec.Id == 187 && rec.TimeCreated.HasValue)
                            {
                                string caller = WakeForensics.ExtractXmlDataValue(rec, "ApiCallerName");
                                if (!string.IsNullOrEmpty(caller) && caller != "?")
                                {
                                    caller = Path.GetFileName(caller);
                                }
                                callers187.Add(new KeyValuePair<DateTime, string>(rec.TimeCreated.Value.ToLocalTime(), caller));
                            }
                            else if (rec.Id == 1 && string.Equals(rec.ProviderName, "Microsoft-Windows-Power-Troubleshooter", StringComparison.OrdinalIgnoreCase))
                            {
                                DateTime sleepTime;
                                DateTime wakeTime;
                                string sleepStr = WakeForensics.ExtractXmlDataValue(rec, "SleepTime");
                                string wakeStr = WakeForensics.ExtractXmlDataValue(rec, "WakeTime");
                                string srcType = WakeForensics.ExtractXmlDataValue(rec, "WakeSourceType");
                                string srcText = WakeForensics.ExtractXmlDataValue(rec, "WakeSourceText");
                                string desc = WakeForensics.SafeFormatDescription(rec);

                                if (!TryParseIsoUtcToLocal(wakeStr, out wakeTime))
                                {
                                    wakeTime = rec.TimeCreated.HasValue ? rec.TimeCreated.Value.ToLocalTime() : DateTime.Now;
                                }
                                DateTime? sleepOpt = null;
                                if (TryParseIsoUtcToLocal(sleepStr, out sleepTime))
                                {
                                    sleepOpt = sleepTime;
                                }

                                string callerName = "";
                                if (sleepOpt.HasValue)
                                {
                                    foreach (KeyValuePair<DateTime, string> c in callers187)
                                    {
                                        double diff = (sleepOpt.Value - c.Key).TotalSeconds;
                                        if (diff >= -10 && diff <= 30)
                                        {
                                            callerName = c.Value;
                                        }
                                    }
                                }

                                double wallSec = (sleepOpt.HasValue && wakeTime > sleepOpt.Value)
                                    ? (wakeTime - sleepOpt.Value).TotalSeconds
                                    : 0.0;

                                string wakeSourceLabel = ResolveWakeSourceLabel(srcType, srcText, desc);
                                string rawInfo = string.Format(
                                    "[Windows System S3 Sleep / Wake]{0}SleepTime : {1}{0}WakeTime  : {2}{0}Duration  : {3:0.0}s{0}Caller187 : {4}{0}WakeSource: {5}{0}Detail    : {6}",
                                    Environment.NewLine,
                                    sleepOpt.HasValue ? sleepOpt.Value.ToString("yyyy-MM-dd HH:mm:ss") : "?",
                                    wakeTime.ToString("yyyy-MM-dd HH:mm:ss"),
                                    wallSec,
                                    string.IsNullOrEmpty(callerName) ? "(System/Unknown)" : callerName,
                                    wakeSourceLabel,
                                    desc);

                                summary.AllRecords.Add(new SleepWakeRecord
                                {
                                    Source = WakeRecordSource.WindowsSystemSleep,
                                    Category = WakeCategory.OsSystemSleep,
                                    StartTime = sleepOpt,
                                    EventTime = wakeTime,
                                    DurationSec = wallSec,
                                    TriggerSummary = wakeSourceLabel,
                                    SourceCallerOrWakeSource = callerName,
                                    RawText = rawInfo
                                });
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                summary.OsEventQueryError = ex.Message;
            }
        }

        private static string ResolveWakeSourceLabel(string srcType, string srcText, string desc)
        {
            if (!string.IsNullOrEmpty(srcText) && srcText != "?")
            {
                return srcText;
            }
            if (srcType == "1") return "Power Button (開機鍵)";
            if (srcType == "4") return "Wake Timer (排程計時器)";
            if (srcType == "5") return "Device (周邊裝置)";
            if (!string.IsNullOrEmpty(desc))
            {
                int idx = desc.IndexOf("Wake Source:", StringComparison.OrdinalIgnoreCase);
                if (idx >= 0) return desc.Substring(idx).Trim();
                idx = desc.IndexOf("喚醒來源:", StringComparison.OrdinalIgnoreCase);
                if (idx >= 0) return desc.Substring(idx).Trim();
            }
            return "Type=" + srcType;
        }

        private static void ComputeStatistics(WakeAnalysisSummary s)
        {
            // 按時間正序走一遍，依 [AUTO_RE_OFF_ARM] 實證精準計算「自動重關後實際多省下的時間」與總計
            var chrono = new List<SleepWakeRecord>(s.AllRecords);
            chrono.Sort(delegate(SleepWakeRecord a, SleepWakeRecord b)
            {
                return a.EventTime.CompareTo(b.EventTime);
            });

            foreach (SleepWakeRecord r in chrono)
            {
                if (!s.EarliestTime.HasValue || r.EventTime < s.EarliestTime.Value) s.EarliestTime = r.EventTime;
                if (!s.LatestTime.HasValue || r.EventTime > s.LatestTime.Value) s.LatestTime = r.EventTime;

                if (r.Source == WakeRecordSource.WindowsSystemSleep)
                {
                    s.OsSystemSleepCount++;
                    s.TotalOsSleepSec += r.DurationSec;
                    continue;
                }

                s.SleepModeSessions++;
                s.TotalSleepModeOffSec += r.DurationSec;
                if (r.DurationSec > s.MaxSleepModeOffSec) s.MaxSleepModeOffSec = r.DurationSec;

                if (r.IsReclaimedFromAutoReoff)
                {
                    s.TotalReclaimedStandbySec += r.DurationSec;
                }
                if (r.HasModernStandbyEvent)
                {
                    s.ModernStandbyHintCount++;
                }

                switch (r.Category)
                {
                    case WakeCategory.HumanOperation:
                        s.HumanWakeCount++;
                        break;
                    case WakeCategory.GuardCancelledByUser:
                        s.GuardCancelledCount++;
                        if (r.IsSuspectedEchoCancel) s.SuspectedEchoCancelCount++;
                        break;
                    case WakeCategory.MouseJitterAutoReoff:
                        s.JitterAutoReoffCount++;
                        break;
                    case WakeCategory.ZeroDeltaAutoReoff:
                        s.ZeroDeltaAutoReoffCount++;
                        break;
                    case WakeCategory.MinorBumpAutoReoff:
                        s.MinorBumpAutoReoffCount++;
                        break;
                    case WakeCategory.ZeroHidAutoReoff:
                        s.ZeroHidAutoReoffCount++;
                        break;
                    case WakeCategory.MouseJitterUnprotected:
                        s.JitterUnprotectedCount++;
                        break;
                    case WakeCategory.ZeroDeltaHidWake:
                        s.ZeroDeltaWakeCount++;
                        break;
                    case WakeCategory.MinorBumpUnprotected:
                        s.MinorBumpUnprotectedCount++;
                        break;
                    case WakeCategory.ZeroHidWake:
                        s.ZeroHidWakeCount++;
                        break;
                    case WakeCategory.AutoReoffAborted:
                        s.AutoReoffAbortedCount++;
                        break;
                    case WakeCategory.LimitStopped:
                        s.LimitStoppedCount++;
                        break;
                    case WakeCategory.TimeoutError:
                        s.TimeoutCount++;
                        break;
                }

                foreach (string proc in r.NewProcessNames)
                {
                    if (NoiseProcessNames.Contains(proc)) continue;
                    int cur;
                    s.NotableAppCounts.TryGetValue(proc, out cur);
                    s.NotableAppCounts[proc] = cur + 1;
                }
            }
        }

        public static string GetCategoryDisplayName(WakeCategory cat, bool isEnglish)
        {
            switch (cat)
            {
                case WakeCategory.HumanOperation:
                    return isEnglish ? "Normal (User Input)" : "正常 (人為操作)";
                case WakeCategory.MouseJitterAutoReoff:
                    return isEnglish ? "Mouse Jitter -> Auto Re-off" : "滑鼠微抖 -> 已自動重關";
                case WakeCategory.MouseJitterUnprotected:
                    return isEnglish ? "Anomaly (Mouse Micro-Jitter)" : "異常 (滑鼠微抖誤喚)";
                case WakeCategory.ZeroDeltaAutoReoff:
                    return isEnglish ? "0px HID Pulse -> Auto Re-off" : "零位移脈衝 -> 已自動重關";
                case WakeCategory.ZeroDeltaHidWake:
                    return isEnglish ? "Anomaly (0px HID Phantom Wake)" : "異常 (零位移 HID 脈衝誤喚)";
                case WakeCategory.MinorBumpAutoReoff:
                    return isEnglish ? "Minor Bump -> Auto Re-off" : "輕微碰觸 -> 已自動重關";
                case WakeCategory.MinorBumpUnprotected:
                    return isEnglish ? "Anomaly (Minor Desk/Mouse Bump)" : "異常 (輕微碰觸誤喚)";
                case WakeCategory.ZeroHidAutoReoff:
                    return isEnglish ? "No-HID Wake -> Auto Re-off" : "無輸入亮屏 -> 已自動重關";
                case WakeCategory.ZeroHidWake:
                    return isEnglish ? "Anomaly (No-HID Software Wake)" : "異常 (無鍵鼠軟體喚醒)";
                case WakeCategory.GuardCancelledByUser:
                    return isEnglish ? "Guard Cancelled (User/Echo)" : "守護取消 (操作或初期脈衝)";
                case WakeCategory.AutoReoffAborted:
                    return isEnglish ? "Anomaly (Auto Re-off Aborted)" : "異常 (自動重關遭延遲中斷)";
                case WakeCategory.LimitStopped:
                    return isEnglish ? "Guard Limit Reached" : "達防護上限停止";
                case WakeCategory.TimeoutError:
                    return isEnglish ? "OFF Timeout" : "未捕捉關屏 (Timeout)";
                case WakeCategory.OsSystemSleep:
                    return isEnglish ? "Windows System Sleep (S3)" : "Windows 系統睡眠 (S3)";
                default:
                    return cat.ToString();
            }
        }

        public static string FormatDuration(double totalSeconds, bool isEnglish)
        {
            if (totalSeconds <= 0) return isEnglish ? "0s" : "0 秒";
            if (totalSeconds < 60) return string.Format(isEnglish ? "{0:0.0}s" : "{0:0.0} 秒", totalSeconds);
            TimeSpan ts = TimeSpan.FromSeconds(totalSeconds);
            int totalHours = (int)ts.TotalHours;
            if (totalHours > 0)
            {
                return isEnglish
                    ? string.Format("{0}h {1}m", totalHours, ts.Minutes)
                    : string.Format("{0} 小時 {1} 分", totalHours, ts.Minutes);
            }
            return isEnglish
                ? string.Format("{0}m {1}s", ts.Minutes, ts.Seconds)
                : string.Format("{0} 分 {1} 秒", ts.Minutes, ts.Seconds);
        }

        public static string BuildAnalysisText(WakeAnalysisSummary s, bool isEnglish)
        {
            var sb = new StringBuilder();
            double avgOffSec = s.SleepModeSessions > 0 ? (s.TotalSleepModeOffSec / s.SleepModeSessions) : 0;

            if (isEnglish)
            {
                sb.AppendLine("=== SleepMode & System Power Diagnostic Report ===");
                sb.AppendLine(string.Format("Data Source: {0} log file(s) in {1} | Windows System log (last {2} days)",
                    s.LogFileCount, s.LogDirectory, s.LookbackDays));
                if (s.EarliestTime.HasValue && s.LatestTime.HasValue)
                {
                    sb.AppendLine(string.Format("Coverage   : {0:yyyy-MM-dd HH:mm} ~ {1:yyyy-MM-dd HH:mm}", s.EarliestTime.Value, s.LatestTime.Value));
                }
                sb.AppendLine();

                sb.AppendLine("[1. Overall Statistics]");
                sb.AppendLine(string.Format("  - SleepMode display-off cycles : {0} (Total off time: {1}, Avg: {2}, Longest: {3})",
                    s.SleepModeSessions,
                    FormatDuration(s.TotalSleepModeOffSec, true),
                    FormatDuration(avgOffSec, true),
                    FormatDuration(s.MaxSleepModeOffSec, true)));
                sb.AppendLine(string.Format("  - Normal user wakeups          : {0} (incl. {1} guard cancellations; {2} suspected early HID echo)",
                    s.HumanWakeCount + s.GuardCancelledCount, s.GuardCancelledCount, s.SuspectedEchoCancelCount));
                sb.AppendLine(string.Format("  - Phantom wakes intercepted    : {0} auto re-off ({1} jitter, {2} 0px HID, {3} minor bump, {4} zero-HID), saving +{5} standby",
                    s.TotalAutoReoffProtected, s.JitterAutoReoffCount, s.ZeroDeltaAutoReoffCount, s.MinorBumpAutoReoffCount, s.ZeroHidAutoReoffCount,
                    FormatDuration(s.TotalReclaimedStandbySec, true)));
                sb.AppendLine(string.Format("  - Unprotected / aborted issues : {0} jitter, {1} 0px HID pulse, {2} minor bump, {3} zero-HID, {4} aborted, {5} timeout, {6} limit stop",
                    s.JitterUnprotectedCount, s.ZeroDeltaWakeCount, s.MinorBumpUnprotectedCount, s.ZeroHidWakeCount, s.AutoReoffAbortedCount, s.TimeoutCount, s.LimitStoppedCount));
                sb.AppendLine(string.Format("  - Windows System Sleep (S3)    : {0} event(s) (Total: {1})",
                    s.OsSystemSleepCount, FormatDuration(s.TotalOsSleepSec, true)));
            }
            else
            {
                sb.AppendLine("=== 睡覺模式與系統電源綜合診斷分析報告 ===");
                sb.AppendLine(string.Format("分析資料來源：{0} 份 Log（{1}）＋ 近 {2} 天 Windows System 系統休眠紀錄",
                    s.LogFileCount, s.LogDirectory, s.LookbackDays));
                if (s.EarliestTime.HasValue && s.LatestTime.HasValue)
                {
                    sb.AppendLine(string.Format("紀錄涵蓋區間：{0:yyyy-MM-dd HH:mm} ～ {1:yyyy-MM-dd HH:mm}", s.EarliestTime.Value, s.LatestTime.Value));
                }
                sb.AppendLine();

                sb.AppendLine("[一、整體數據總覽]");
                sb.AppendLine(string.Format("  • 睡覺模式關螢幕總次數：{0} 次（累計關閉 {1}，平均每次 {2}，最長單次 {3}）",
                    s.SleepModeSessions,
                    FormatDuration(s.TotalSleepModeOffSec, false),
                    FormatDuration(avgOffSec, false),
                    FormatDuration(s.MaxSleepModeOffSec, false)));
                sb.AppendLine(string.Format("  • 人為正常使用喚醒　　：{0} 次（含 {1} 次守護取消，其中 {2} 次疑似亮屏初期殘留脈衝）",
                    s.HumanWakeCount + s.GuardCancelledCount, s.GuardCancelledCount, s.SuspectedEchoCancelCount));
                sb.AppendLine(string.Format("  • 自動守護成功攔截重關：{0} 次（微抖 {1}、零位移 {2}、輕碰 {3}、無輸入 {4}），精準保住 +{5} 待機",
                    s.TotalAutoReoffProtected, s.JitterAutoReoffCount, s.ZeroDeltaAutoReoffCount, s.MinorBumpAutoReoffCount, s.ZeroHidAutoReoffCount,
                    FormatDuration(s.TotalReclaimedStandbySec, false)));
                sb.AppendLine(string.Format("  • 歷史／未攔截異常紀錄：微抖 {0}、零位移脈衝 {1}、輕碰 {2}、無輸入 {3}、重關中斷 {4}、超時 {5}、達上限 {6}",
                    s.JitterUnprotectedCount, s.ZeroDeltaWakeCount, s.MinorBumpUnprotectedCount, s.ZeroHidWakeCount, s.AutoReoffAbortedCount, s.TimeoutCount, s.LimitStoppedCount));
                sb.AppendLine(string.Format("  • Windows 系統睡眠 (S3)：{0} 次（累計 {1}）",
                    s.OsSystemSleepCount, FormatDuration(s.TotalOsSleepSec, false)));
            }

            sb.AppendLine();
            sb.AppendLine(isEnglish ? "[2. Anomalies & Auto Re-off Highlights]" : "[二、異常亮屏與自動守護攔截明細]");
            int highlightCount = 0;
            foreach (SleepWakeRecord r in s.AllRecords)
            {
                if (r.Category == WakeCategory.HumanOperation || r.Category == WakeCategory.OsSystemSleep)
                {
                    continue;
                }
                highlightCount++;
                sb.AppendLine(string.Format("  - {0:yyyy-MM-dd HH:mm:ss} | {1} | {2} | {3}",
                    r.EventTime,
                    GetCategoryDisplayName(r.Category, isEnglish),
                    FormatDuration(r.DurationSec, isEnglish),
                    r.TriggerSummary));
            }
            if (highlightCount == 0)
            {
                sb.AppendLine(isEnglish ? "  (No anomalies or phantom wakes detected.)" : "  （目前紀錄中沒有發生任何異常誤喚或微抖問題。）");
            }

            sb.AppendLine();
            sb.AppendLine(isEnglish ? "[3. Windows System Sleep (S3) History]" : "[三、Windows 系統深睡 (S3) 紀錄]");
            int osCount = 0;
            foreach (SleepWakeRecord r in s.AllRecords)
            {
                if (r.Source != WakeRecordSource.WindowsSystemSleep) continue;
                osCount++;
                sb.AppendLine(string.Format("  - {0} -> {1:MM-dd HH:mm:ss} ({2}) | Caller={3} | Wake={4}",
                    r.StartTime.HasValue ? r.StartTime.Value.ToString("MM-dd HH:mm:ss") : "?",
                    r.EventTime,
                    FormatDuration(r.DurationSec, isEnglish),
                    string.IsNullOrEmpty(r.SourceCallerOrWakeSource) ? "-" : r.SourceCallerOrWakeSource,
                    r.TriggerSummary));
            }
            if (osCount == 0)
            {
                sb.AppendLine(isEnglish
                    ? (string.IsNullOrEmpty(s.OsEventQueryError) ? "  (No S3 system sleep events in lookback window.)" : ("  (Unable to read System log: " + s.OsEventQueryError + ")"))
                    : (string.IsNullOrEmpty(s.OsEventQueryError) ? "  （近期待機期間內沒有進入過 Windows 系統級 S3 睡眠。）" : ("  （無法讀取 System 日誌：" + s.OsEventQueryError + "）")));
            }

            sb.AppendLine();
            sb.AppendLine(isEnglish ? "[4. Background Processes Observed During Standby]" : "[四、待機期間最常伴隨啟動之背景行程統計]");
            if (s.NotableAppCounts.Count == 0)
            {
                sb.AppendLine(isEnglish ? "  (No notable new background processes recorded.)" : "  （無明顯新增背景應用程式紀錄。）");
            }
            else
            {
                var sortedProcs = new List<KeyValuePair<string, int>>(s.NotableAppCounts);
                sortedProcs.Sort(delegate(KeyValuePair<string, int> a, KeyValuePair<string, int> b)
                {
                    return b.Value.CompareTo(a.Value);
                });
                int shown = 0;
                foreach (KeyValuePair<string, int> kv in sortedProcs)
                {
                    if (shown >= 8) break;
                    sb.AppendLine(string.Format(isEnglish ? "  - {0}: appeared in {1} session(s)" : "  - {0}：出現於 {1} 次待機報告中", kv.Key, kv.Value));
                    shown++;
                }
            }

            sb.AppendLine();
            sb.AppendLine(isEnglish ? "[5. Diagnostic Verdict & Recommendations]" : "[五、綜合診斷與具體建議]");
            AppendRecommendations(s, isEnglish, sb);

            return sb.ToString();
        }

        private static void AppendRecommendations(WakeAnalysisSummary s, bool isEnglish, StringBuilder sb)
        {
            if (s.SleepModeSessions == 0 && s.OsSystemSleepCount == 0)
            {
                sb.AppendLine(isEnglish
                    ? "  - No sleep/wake history yet. Trigger SleepMode once to start collecting real evidence."
                    : "  • 目前尚無歷史紀錄，待實際進入一次「睡覺模式」並醒來後，此處會自動產生分析結果。");
                return;
            }

            int totalJitter = s.JitterAutoReoffCount + s.JitterUnprotectedCount + s.AutoReoffAbortedCount + s.GuardCancelledCount;
            if (totalJitter > 0)
            {
                sb.AppendLine(isEnglish
                    ? string.Format("  - Detected {0} sub-10px optical mouse micro-jitter event(s). Auto Re-off Guard automatically turns the display off again; lowering mouse sleep DPI (e.g., 400 DPI) or checking cable tension further reduces 1px drift.", totalJitter)
                    : string.Format("  • 紀錄中共發生 {0} 次極小位移（1~10 px）滑鼠感測微抖；自動重關守護已可於 3 秒無人操作後零延遲熄回螢幕。建議睡前調低滑鼠 DPI 或確認滑鼠線無拉扯，進一步減少 1 px 飄移。", totalJitter));
            }
            else
            {
                sb.AppendLine(isEnglish
                    ? "  - Zero optical mouse micro-jitter anomalies found in recorded sessions."
                    : "  • 目前歷史紀錄中未見明顯的滑鼠微抖誤觸，感測器與待機環境相當穩定。");
            }

            if (s.ZeroDeltaWakeCount + s.ZeroDeltaAutoReoffCount > 0)
            {
                sb.AppendLine(isEnglish
                    ? string.Format("  - Detected {0} zero-displacement (0, 0) px HID pulse phantom wake(s) with no held keys and no follow-up input. v1.6.0 now guards 0px HID wakes with a 4s confirmation window (auto-cancels immediately if you wake with a keyboard key and move/type).", s.ZeroDeltaWakeCount + s.ZeroDeltaAutoReoffCount)
                    : string.Format("  • 偵測到 {0} 次「游標零位移 (0, 0) px 且無按鍵、亮屏後完全無後續操作」的 HID 脈衝誤喚（常見於無線滑鼠休眠訊號或感測器 +1/-1 抵銷）。v1.6.0 已納入 4 秒複核自動重關防護，若為正常按鍵喚醒只要隨即操作即可自動取消。", s.ZeroDeltaWakeCount + s.ZeroDeltaAutoReoffCount));
            }

            if (s.MinorBumpUnprotectedCount + s.MinorBumpAutoReoffCount > 0)
            {
                sb.AppendLine(isEnglish
                    ? string.Format("  - Detected {0} minor desk/mouse bump wake(s) (11~50 px) followed by zero user input. v1.6.0 guards minor bumps with a 5s confirmation window (--reoff-bump to tune or --no-bump-reoff to disable).", s.MinorBumpUnprotectedCount + s.MinorBumpAutoReoffCount)
                    : string.Format("  • 偵測到 {0} 次 11~50 px 輕微碰觸亮屏後無人操作。v1.6.0 新增 5 秒複核輕碰守護（可用 --reoff-bump 調整門檻或 --no-bump-reoff 關閉）。", s.MinorBumpUnprotectedCount + s.MinorBumpAutoReoffCount));
            }

            if (s.SuspectedEchoCancelCount > 0 || s.AutoReoffAbortedCount > 0)
            {
                sb.AppendLine(isEnglish
                    ? string.Format("  - Historical guard interruptions: {0} early (<0.3s) zero-delta HID echo cancel(s) and {1} delayed EventLog abort(s). Both are resolved in v1.6.0 via 350ms echo grace and zero-latency monitor-off before background EventLog queries.", s.SuspectedEchoCancelCount, s.AutoReoffAbortedCount)
                    : string.Format("  • 歷史紀錄曾發生 {0} 次亮屏 0.1~0.3 秒內殘留脈衝誤取消、{1} 次因 EventLog 查詢延遲導致自動重關中斷；v1.6.0 已加入初期 350ms 殘留脈衝寬限與「先關螢幕、背景寫日誌」零延遲架構加以根治。", s.SuspectedEchoCancelCount, s.AutoReoffAbortedCount));
            }

            if (s.ModernStandbyHintCount > 0)
            {
                sb.AppendLine(isEnglish
                    ? string.Format("  - Observed {0} session(s) with Windows Modern Standby (Kernel-Power 507) events (typical on synced laptop logs). Zero-latency re-off prevents WNP reconnect bursts from delaying monitor-off.", s.ModernStandbyHintCount)
                    : string.Format("  • 偵測到 {0} 筆紀錄含 Modern Standby (Kernel-Power 507) 事件（常見於雲端同步之筆電紀錄）；v1.6.0 零延遲重關與 WNP 傳輸層心跳過濾可避免聯網待機通知洪流干擾。", s.ModernStandbyHintCount));
            }

            if (s.ZeroHidWakeCount + s.ZeroHidAutoReoffCount > 0)
            {
                sb.AppendLine(isEnglish
                    ? "  - Detected wakeups with ZERO keyboard/mouse HID input. Check Section [4] of the corresponding detail record for any Foreground window or PushNotification/Scheduled task firing right before t0."
                    : "  • 偵測到曾有「完全無鍵鼠 HID 輸入」卻點亮螢幕的軟體／系統事件，建議切換至「單筆現場實證詳情」檢查該筆的亮屏前景視窗與 `-15s ~ +2s` 事件。");
            }

            if (s.OsSystemSleepCount > 0)
            {
                sb.AppendLine(isEnglish
                    ? string.Format("  - Detected {0} Windows S3 System Sleep event(s). In S3 deep sleep, USB mice without WakeEnable or BIOS S3 USB power cannot wake the PC (requiring the physical Power Button) and Windows locks the session. Use SleepMode for monitor-only sleep without S3 lock.", s.OsSystemSleepCount)
                    : string.Format("  • 偵測到電腦近期曾進入 {0} 次 Windows 系統級 S3 深睡（可能誤點開始功能表「睡眠」）。S3 深睡後會強制跳登入鎖定且經常無法靠 USB 鍵鼠喚醒（需按機殼開機鍵）；夜間待機請直接使用本程式關螢幕即可避免此狀況。", s.OsSystemSleepCount));
            }
        }

        private static bool TryParseTimestamp(string raw, out DateTime result)
        {
            string[] formats = new[] { "yyyy-MM-dd HH:mm:ss.fff", "yyyy-MM-dd HH:mm:ss" };
            return DateTime.TryParseExact(raw.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out result);
        }

        private static bool TryParseIsoUtcToLocal(string raw, out DateTime localTime)
        {
            localTime = DateTime.MinValue;
            if (string.IsNullOrEmpty(raw) || raw == "?") return false;
            if (DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out localTime))
            {
                localTime = localTime.ToLocalTime();
                return true;
            }
            return false;
        }
    }
}
