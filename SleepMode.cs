// ============================================================================
// 睡覺模式 (SleepMode)
// 版本: v1.6.0
// 日期: 2026-12-05
// 功能: 預設常駐右下角系統匣並顯示極簡懸浮控制小卡片（支援雙擊圖示進入睡覺模式、中／英文
//       即時切換、內建喚醒／睡眠紀錄分析報告視窗），並搭載多層次異常喚醒防護（微抖 1~10px、
//       零位移 HID 脈衝 0px、輕微碰觸 11~50px、無輸入亮屏自動重關、亮屏初期 350ms 殘留脈衝
//       防誤取消、零延遲優先重關與繁中 WNP 心跳雜訊過濾）。
// 支援參數:
//   (無參數)                常駐於右下角系統匣並顯示極簡懸浮控制小卡片
//   --sleep                 直接執行單次「靜音 + 5 秒倒數關螢幕 + 喚醒監聽」後結束
//   --tray                  常駐系統匣模式（可搭配 --no-widget 僅保留圖示不顯示小卡片）
//   --no-widget             在常駐模式下隱藏桌面右下角小卡片，僅保留系統匣圖示
//   --report                直接開啟「喚醒／睡眠紀錄與分析報告」視窗
//   --lang <zh|en>          指定介面語言（zh=繁體中文，en=English）
//   --delay <ms>            設定關螢幕前的穩定延遲毫秒數（預設 5000；設為 0 可立即關閉）
//   --no-ui                 不顯示倒數或自動重關提醒視窗，改於背景靜默判斷
//   --no-wake-log           關閉螢幕後不留駐背景記錄喚醒現場與守護
//   --no-auto-reoff         停用所有異常喚醒自動重關螢幕守護（僅記錄喚醒實證 Log）
//   --no-zero-delta-reoff   停用「零位移 (0,0) px HID 脈衝」自動重關防護
//   --no-bump-reoff         停用「輕微碰觸（11~50 px）」自動重關防護
//   --reoff-delay <ms>      設定疑似誤喚後的觀察複核時間毫秒數（預設 3000，範圍 500~30000）
//   --reoff-jitter <px>     設定微抖守護的游標位移上限像素（預設 10，範圍 1~100）
//   --reoff-bump <px>       設定輕微碰觸守護的游標位移上限像素（預設 50，0=停用，範圍 0~200）
//   --log-dir <d>           指定喚醒紀錄 Log 輸出資料夾（預設為程式同層 logs\ 資料夾）
//   --test-wake-log         檢測喚醒實證、異常防護、殘留脈衝寬限與日誌分析器（不關螢幕）
//   --mute-only             僅將系統聲音設為靜音（不關閉螢幕）
//   --unmute                解除系統聲音靜音
//   --status                查詢目前預設音訊裝置靜音狀態
//   --dry-run               測試模式：檢查參數與演練流程，不實際關閉螢幕或進入常駐
//   --help                  顯示使用說明
// ============================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("睡覺模式")]
[assembly: AssemblyDescription("一鍵靜音關螢幕、右下角控制小卡片、多語系切換與喚醒／睡眠分析報告")]
[assembly: AssemblyProduct("睡覺模式")]
[assembly: AssemblyVersion("1.6.0.0")]
[assembly: AssemblyFileVersion("1.6.0.0")]

namespace SleepMode
{
    internal static class NativeMethods
    {
        public const int ATTACH_PARENT_PROCESS = -1;
        public const int WS_EX_NOACTIVATE = 0x08000000;

        public const uint WM_SYSCOMMAND = 0x0112;
        public const int SC_MONITORPOWER = 0xF170;
        public const int MONITOR_OFF = 2;

        public const int WM_POWERBROADCAST = 0x0218;
        public const int PBT_APMSUSPEND = 0x0004;
        public const int PBT_APMRESUMESUSPEND = 0x0007;
        public const int PBT_APMPOWERSTATUSCHANGE = 0x000A;
        public const int PBT_APMRESUMEAUTOMATIC = 0x0012;
        public const int PBT_POWERSETTINGCHANGE = 0x8013;
        public const int DEVICE_NOTIFY_WINDOW_HANDLE = 0x00000000;

        public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        public static readonly Guid GUID_CONSOLE_DISPLAY_STATE = new Guid("6fe69556-704a-47a0-8f24-c28d936fda47");
        public static readonly Guid GUID_SESSION_DISPLAY_STATUS = new Guid("2b84c20e-ad23-4ddf-93db-05ffbd7efca5");

        public const int VK_LBUTTON = 0x01;
        public const int VK_RBUTTON = 0x02;
        public const int VK_MBUTTON = 0x04;
        public const int VK_RETURN = 0x0D;
        public const int VK_SPACE = 0x20;

        [StructLayout(LayoutKind.Sequential)]
        public struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct POWERBROADCAST_SETTING
        {
            public Guid PowerSetting;
            public uint DataLength;
            public byte Data;
        }

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr RegisterPowerSettingNotification(IntPtr hRecipient, ref Guid PowerSettingGuid, int Flags);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool UnregisterPowerSettingNotification(IntPtr Handle);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(uint dwDesiredAccess, [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle, uint dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool QueryFullProcessImageName(IntPtr hProcess, int dwFlags, StringBuilder lpExeName, ref int lpdwSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool AttachConsole(int dwProcessId);

        public static uint GetLastInputTickCount()
        {
            var info = new LASTINPUTINFO
            {
                cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO))
            };
            return GetLastInputInfo(ref info) ? info.dwTime : 0;
        }

        public static uint GetTickCount32()
        {
            return unchecked((uint)Environment.TickCount);
        }
    }

    internal static class AudioController
    {
        private const int ERender = 0;
        private const uint DeviceStateActive = 0x00000001;
        private const uint ClsCtxAll = 23; // INPROC_SERVER | INPROC_HANDLER | LOCAL_SERVER | REMOTE_SERVER

        private enum ERole
        {
            Console = 0,
            Multimedia = 1,
            Communications = 2
        }

        [ComImport]
        [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorComObject
        {
        }

        [ComImport]
        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig]
            int EnumAudioEndpoints(int dataFlow, uint dwStateMask, out IMMDeviceCollection ppDevices);

            [PreserveSig]
            int GetDefaultAudioEndpoint(int dataFlow, ERole role, out IMMDevice ppEndpoint);

            [PreserveSig]
            int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice ppDevice);

            [PreserveSig]
            int RegisterEndpointNotificationCallback(IntPtr pClient);

            [PreserveSig]
            int UnregisterEndpointNotificationCallback(IntPtr pClient);
        }

        [ComImport]
        [Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceCollection
        {
            [PreserveSig]
            int GetCount(out uint pcDevices);

            [PreserveSig]
            int Item(uint nDevice, out IMMDevice ppDevice);
        }

        [ComImport]
        [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig]
            int Activate(
                ref Guid iid,
                uint dwClsCtx,
                IntPtr pActivationParams,
                [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);

            [PreserveSig]
            int OpenPropertyStore(uint stgmAccess, out IntPtr ppProperties);

            [PreserveSig]
            int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);

            [PreserveSig]
            int GetState(out uint pdwState);
        }

        [ComImport]
        [Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioEndpointVolume
        {
            [PreserveSig] int RegisterControlChangeNotify(IntPtr pNotify);
            [PreserveSig] int UnregisterControlChangeNotify(IntPtr pNotify);
            [PreserveSig] int GetChannelCount(out uint pnChannelCount);
            [PreserveSig] int SetMasterVolumeLevel(float fLevelDB, IntPtr pguidEventContext);
            [PreserveSig] int SetMasterVolumeLevelScalar(float fLevel, IntPtr pguidEventContext);
            [PreserveSig] int GetMasterVolumeLevel(out float pfLevelDB);
            [PreserveSig] int GetMasterVolumeLevelScalar(out float pfLevel);
            [PreserveSig] int SetChannelVolumeLevel(uint nChannel, float fLevelDB, IntPtr pguidEventContext);
            [PreserveSig] int SetChannelVolumeLevelScalar(uint nChannel, float fLevel, IntPtr pguidEventContext);
            [PreserveSig] int GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);
            [PreserveSig] int GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);

            [PreserveSig]
            int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, IntPtr pguidEventContext);

            [PreserveSig]
            int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
        }

        internal struct MuteSummary
        {
            public int TotalEndpoints;
            public int SucceededEndpoints;
        }

        public static MuteSummary SetSystemMute(bool mute)
        {
            var summary = new MuteSummary();
            IMMDeviceEnumerator enumerator = null;
            IMMDeviceCollection collection = null;
            var handledIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumeratorComObject());

                if (enumerator.EnumAudioEndpoints(ERender, DeviceStateActive, out collection) >= 0 && collection != null)
                {
                    uint count;
                    if (collection.GetCount(out count) >= 0)
                    {
                        for (uint i = 0; i < count; i++)
                        {
                            IMMDevice device = null;
                            try
                            {
                                if (collection.Item(i, out device) >= 0 && device != null)
                                {
                                    ProcessEndpointMute(device, mute, handledIds, ref summary);
                                }
                            }
                            finally
                            {
                                ReleaseCom(device);
                            }
                        }
                    }
                }

                // 確保預設輸出裝置 (Multimedia / Console / Communications) 也納入靜音設定
                foreach (ERole role in new[] { ERole.Multimedia, ERole.Console, ERole.Communications })
                {
                    IMMDevice defaultDevice = null;
                    try
                    {
                        if (enumerator.GetDefaultAudioEndpoint(ERender, role, out defaultDevice) >= 0 && defaultDevice != null)
                        {
                            ProcessEndpointMute(defaultDevice, mute, handledIds, ref summary);
                        }
                    }
                    finally
                    {
                        ReleaseCom(defaultDevice);
                    }
                }
            }
            catch
            {
                // 若環境無音訊裝置或音效服務停用，仍允許後續關閉螢幕執行
            }
            finally
            {
                ReleaseCom(collection);
                ReleaseCom(enumerator);
            }

            return summary;
        }

        public static bool TryGetDefaultMuteState(out bool isMuted)
        {
            isMuted = false;
            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            IAudioEndpointVolume endpointVolume = null;

            try
            {
                enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumeratorComObject());
                if (enumerator.GetDefaultAudioEndpoint(ERender, ERole.Multimedia, out device) < 0 || device == null)
                {
                    ReleaseCom(device);
                    device = null;
                    if (enumerator.GetDefaultAudioEndpoint(ERender, ERole.Console, out device) < 0 || device == null)
                    {
                        return false;
                    }
                }

                Guid iid = typeof(IAudioEndpointVolume).GUID;
                object activated;
                if (device.Activate(ref iid, ClsCtxAll, IntPtr.Zero, out activated) < 0 || activated == null)
                {
                    return false;
                }

                endpointVolume = (IAudioEndpointVolume)activated;
                return endpointVolume.GetMute(out isMuted) >= 0;
            }
            catch
            {
                return false;
            }
            finally
            {
                ReleaseCom(endpointVolume);
                ReleaseCom(device);
                ReleaseCom(enumerator);
            }
        }

        private static void ProcessEndpointMute(
            IMMDevice device,
            bool mute,
            HashSet<string> handledIds,
            ref MuteSummary summary)
        {
            string deviceId = null;
            try
            {
                device.GetId(out deviceId);
            }
            catch
            {
                deviceId = null;
            }

            if (!string.IsNullOrEmpty(deviceId) && !handledIds.Add(deviceId))
            {
                return;
            }

            summary.TotalEndpoints++;
            if (TryMuteDevice(device, mute))
            {
                summary.SucceededEndpoints++;
            }
        }

        private static bool TryMuteDevice(IMMDevice device, bool mute)
        {
            IAudioEndpointVolume endpointVolume = null;
            try
            {
                Guid iid = typeof(IAudioEndpointVolume).GUID;
                object activated;
                if (device.Activate(ref iid, ClsCtxAll, IntPtr.Zero, out activated) < 0 || activated == null)
                {
                    return false;
                }

                endpointVolume = (IAudioEndpointVolume)activated;
                return endpointVolume.SetMute(mute, IntPtr.Zero) >= 0;
            }
            catch
            {
                return false;
            }
            finally
            {
                ReleaseCom(endpointVolume);
            }
        }

        private static void ReleaseCom(object comObject)
        {
            if (comObject != null && Marshal.IsComObject(comObject))
            {
                try
                {
                    Marshal.FinalReleaseComObject(comObject);
                }
                catch
                {
                }
            }
        }
    }

    internal sealed class InputStabilityTracker
    {
        private const int InitialGraceMs = 350;
        private const int CursorJitterThresholdPx = 6;

        private readonly int requiredQuietMs;
        private readonly Stopwatch totalWatch = Stopwatch.StartNew();
        private readonly Stopwatch quietWatch = Stopwatch.StartNew();

        private Point anchorCursor;
        private Point lastCursor;
        private uint lastInputTick;
        private bool graceCompleted;
        private bool movementDetected;

        public InputStabilityTracker(int requiredQuietMs)
        {
            this.requiredQuietMs = Math.Max(0, requiredQuietMs);
            anchorCursor = Cursor.Position;
            lastCursor = anchorCursor;
            lastInputTick = NativeMethods.GetLastInputTickCount();
        }

        public bool MovementResetTriggered
        {
            get { return movementDetected; }
        }

        public int RemainingMs
        {
            get
            {
                int rem = requiredQuietMs - (int)quietWatch.ElapsedMilliseconds;
                return rem > 0 ? rem : 0;
            }
        }

        /// <summary>
        /// 更新滑鼠游標與輸入狀態；在初期寬限期後若偵測到實質滑鼠位移或按鍵輸入，將重置靜止倒數。
        /// </summary>
        /// <returns>是否已達所需靜止延遲時間</returns>
        public bool UpdateAndCheckReady()
        {
            Point currentCursor = Cursor.Position;
            uint currentInputTick = NativeMethods.GetLastInputTickCount();
            bool anyKeyDown = DisplayController.IsAnyTrackedInputDown();

            if (!graceCompleted)
            {
                if (totalWatch.ElapsedMilliseconds < InitialGraceMs)
                {
                    anchorCursor = currentCursor;
                    lastCursor = currentCursor;
                    lastInputTick = currentInputTick;
                    return false;
                }
                graceCompleted = true;
            }

            int anchorDelta = Math.Abs(currentCursor.X - anchorCursor.X) + Math.Abs(currentCursor.Y - anchorCursor.Y);
            int stepDelta = Math.Abs(currentCursor.X - lastCursor.X) + Math.Abs(currentCursor.Y - lastCursor.Y);
            bool inputTickChanged = currentInputTick != lastInputTick;

            lastCursor = currentCursor;
            lastInputTick = currentInputTick;

            // 忽略高 DPI 滑鼠 <= 6px 的極細微桌面震動，但對實質移動、點擊、滾輪或鍵盤輸入重新起算延遲
            bool significantMouseMove = anchorDelta > CursorJitterThresholdPx;
            bool nonJitterInput = inputTickChanged && stepDelta == 0;

            if (significantMouseMove || nonJitterInput || anyKeyDown)
            {
                anchorCursor = currentCursor;
                quietWatch.Restart();
                movementDetected = true;
                return false;
            }

            return quietWatch.ElapsedMilliseconds >= requiredQuietMs;
        }
    }

    internal sealed class SleepDispatchForm : Form
    {
        public SleepDispatchForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(0, 0);
            Size = new Size(1, 1);
            Opacity = 0.0;
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }
    }

    internal enum SleepCountdownOutcome
    {
        ProceedToSleep,
        ImmediateSleep,
        Cancelled
    }

    internal sealed class SleepCountdownForm : Form
    {
        private readonly InputStabilityTracker tracker;
        private readonly System.Windows.Forms.Timer pollTimer;
        private readonly Label statusLabel;
        private readonly Label hintLabel;
        private int lastDisplayedSeconds = -1;
        private bool lastMovementState;

        public SleepCountdownOutcome Outcome { get; private set; }

        public SleepCountdownForm(int delayMs)
        {
            Outcome = SleepCountdownOutcome.Cancelled;
            tracker = new InputStabilityTracker(delayMs);

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            ClientSize = new Size(340, 134);
            BackColor = Color.FromArgb(18, 24, 42);
            DoubleBuffered = true;
            KeyPreview = true;

            Rectangle workArea = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(workArea.Right - Width - 16, workArea.Bottom - Height - 16);

            var titleLabel = new Label
            {
                Text = AppText.Get("HudTitle"),
                Font = new Font("Microsoft JhengHei UI", 10.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(248, 250, 252),
                Location = new Point(16, 12),
                Size = new Size(210, 24)
            };

            var muteBadge = new Label
            {
                Text = AppText.Get("HudMutedBadge"),
                Font = new Font("Microsoft JhengHei UI", 8.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(74, 222, 128),
                TextAlign = ContentAlignment.MiddleRight,
                Location = new Point(226, 14),
                Size = new Size(98, 20)
            };

            statusLabel = new Label
            {
                Font = new Font("Microsoft JhengHei UI", 11.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(147, 197, 253),
                Location = new Point(16, 42),
                Size = new Size(308, 26)
            };

            hintLabel = new Label
            {
                Text = AppText.Get("HudHintInitial"),
                Font = new Font("Microsoft JhengHei UI", 8.5f),
                ForeColor = Color.FromArgb(148, 163, 184),
                Location = new Point(16, 71),
                Size = new Size(308, 20)
            };

            var nowButton = CreateActionButton(AppText.Get("HudBtnNow"), new Point(134, 96), new Size(106, 28), Color.FromArgb(45, 58, 96));
            nowButton.Click += (s, e) =>
            {
                Outcome = SleepCountdownOutcome.ImmediateSleep;
                pollTimer.Stop();
                Close();
            };

            var cancelButton = CreateActionButton(AppText.Get("HudBtnCancel"), new Point(248, 96), new Size(76, 28), Color.FromArgb(30, 41, 59));
            cancelButton.Click += (s, e) =>
            {
                Outcome = SleepCountdownOutcome.Cancelled;
                pollTimer.Stop();
                Close();
            };
            CancelButton = cancelButton;

            Controls.Add(titleLabel);
            Controls.Add(muteBadge);
            Controls.Add(statusLabel);
            Controls.Add(hintLabel);
            Controls.Add(nowButton);
            Controls.Add(cancelButton);

            pollTimer = new System.Windows.Forms.Timer { Interval = 50 };
            pollTimer.Tick += OnPollTick;

            UpdateLabels();
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            pollTimer.Start();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var borderPen = new Pen(Color.FromArgb(59, 77, 128), 1f))
            {
                e.Graphics.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && pollTimer != null)
            {
                pollTimer.Stop();
                pollTimer.Dispose();
            }
            base.Dispose(disposing);
        }

        private void OnPollTick(object sender, EventArgs e)
        {
            if (tracker.UpdateAndCheckReady())
            {
                Outcome = SleepCountdownOutcome.ProceedToSleep;
                pollTimer.Stop();
                Hide();
                Application.DoEvents();
                Close();
                return;
            }

            UpdateLabels();
        }

        private void UpdateLabels()
        {
            int sec = Math.Max(1, (int)Math.Ceiling(tracker.RemainingMs / 1000.0));
            if (sec != lastDisplayedSeconds)
            {
                lastDisplayedSeconds = sec;
                statusLabel.Text = AppText.Format("HudCountdownFmt", sec);
            }

            if (tracker.MovementResetTriggered && !lastMovementState)
            {
                lastMovementState = true;
                hintLabel.Text = AppText.Get("HudHintExtended");
                hintLabel.ForeColor = Color.FromArgb(251, 191, 36);
            }
        }

        internal static Button CreateActionButton(string text, Point location, Size size, Color backColor)
        {
            var btn = new Button
            {
                Text = text,
                Location = location,
                Size = size,
                FlatStyle = FlatStyle.Flat,
                BackColor = backColor,
                ForeColor = Color.FromArgb(226, 232, 240),
                Font = new Font("Microsoft JhengHei UI", 8.5f),
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderColor = Color.FromArgb(71, 85, 105);
            btn.FlatAppearance.BorderSize = 1;
            return btn;
        }
    }

    internal static class DisplayController
    {
        private static readonly int[] InputKeysToWait = new[]
        {
            NativeMethods.VK_LBUTTON,
            NativeMethods.VK_RBUTTON,
            NativeMethods.VK_MBUTTON,
            NativeMethods.VK_RETURN,
            NativeMethods.VK_SPACE
        };

        public static bool IsAnyTrackedInputDown()
        {
            foreach (int vKey in InputKeysToWait)
            {
                if ((NativeMethods.GetAsyncKeyState(vKey) & 0x8000) != 0)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 等待按鍵釋放並穩定延遲，避免放開按鍵當下立刻喚醒螢幕。
        /// </summary>
        public static void WaitForInputReleaseAndSettle(int settleDelayMs, int maxReleaseWaitMs = 1500)
        {
            int elapsed = 0;
            const int pollStepMs = 25;

            while (elapsed < maxReleaseWaitMs && IsAnyTrackedInputDown())
            {
                Thread.Sleep(pollStepMs);
                elapsed += pollStepMs;
            }

            if (settleDelayMs > 0)
            {
                Thread.Sleep(settleDelayMs);
            }
        }

        /// <summary>
        /// 無視窗模式：於背景執行靜止延遲判斷（偵測到滑鼠實質移動時自動延後）。
        /// </summary>
        public static void WaitSilentlyForStability(int delayMs)
        {
            if (delayMs <= 0)
            {
                WaitForInputReleaseAndSettle(500);
                return;
            }

            var tracker = new InputStabilityTracker(delayMs);
            while (!tracker.UpdateAndCheckReady())
            {
                Thread.Sleep(50);
            }
            WaitForInputReleaseAndSettle(200);
        }

        public static void TurnOffMonitors(Action beforeSendPowerOff = null)
        {
            // 先讓桌面合成與任何已隱藏視窗完成重繪，再送出關螢幕命令
            PumpMessageWait(200);

            if (beforeSendPowerOff != null)
            {
                beforeSendPowerOff();
            }

            using (var dispatchForm = new SleepDispatchForm())
            {
                dispatchForm.Show();
                Application.DoEvents();

                NativeMethods.SendMessage(
                    dispatchForm.Handle,
                    NativeMethods.WM_SYSCOMMAND,
                    (IntPtr)NativeMethods.SC_MONITORPOWER,
                    (IntPtr)NativeMethods.MONITOR_OFF);

                // 以短間隔泵送訊息取代單次死睡，確保背景監聽視窗可立即捕捉 OFF / 秒亮事件
                PumpMessageWait(250);
            }
        }

        private static void PumpMessageWait(int totalMs)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < totalMs)
            {
                Application.DoEvents();
                int remaining = totalMs - (int)sw.ElapsedMilliseconds;
                if (remaining <= 0)
                {
                    break;
                }
                Thread.Sleep(Math.Min(20, remaining));
            }
            Application.DoEvents();
        }
    }

    internal static class WakeForensics
    {
        public sealed class InputSnapshot
        {
            public DateTime Timestamp;
            public uint TickNow;
            public uint LastInputTick;
            public Point CursorPos;
            public int DeltaX;
            public int DeltaY;
            public int ManhattanDelta;
            public uint MsSinceLastInput;
            public bool InputChangedSinceBaseline;
            public string PressedKeys;
        }

        public sealed class WindowBrief
        {
            public IntPtr Handle;
            public int ProcessId;
            public string ProcessName;
            public string ExecutablePath;
            public string ClassName;
            public string Title;
        }

        public sealed class ProcessEntry
        {
            public int ProcessId;
            public string ProcessName;
            public DateTime? StartTime;
            public string ExecutablePath;
        }

        public sealed class EventQueryResult
        {
            public readonly List<string> Lines = new List<string>();
            public int SuppressedWnpPingCount;
            public int SuppressedStoreNoiseCount;
            public int SuppressedAppModelCount;
            public int InaccessibleChannelCount;
        }

        private static readonly string[] MonitoredChannels = new[]
        {
            "Microsoft-Windows-Audio/Operational",
            "Microsoft-Windows-PushNotification-Platform/Operational",
            "Microsoft-Windows-Store/Operational",
            "Microsoft-Windows-TaskScheduler/Maintenance",
            "Microsoft-Windows-Diagnosis-Scheduled/Operational",
            "Microsoft-Windows-Diagnosis-Scripted/Operational",
            "Microsoft-Windows-BackgroundTaskInfrastructure/Operational",
            "Microsoft-Client-Licensing-Platform/Admin",
            "Microsoft-Windows-UniversalTelemetryClient/Operational",
            "Microsoft-Windows-PowerShell/Operational",
            "Application",
            "System"
        };

        private static readonly KeyValuePair<int, string>[] NamedVirtualKeys = new[]
        {
            new KeyValuePair<int, string>(0x01, "LButton"),
            new KeyValuePair<int, string>(0x02, "RButton"),
            new KeyValuePair<int, string>(0x04, "MButton"),
            new KeyValuePair<int, string>(0x05, "XButton1"),
            new KeyValuePair<int, string>(0x06, "XButton2"),
            new KeyValuePair<int, string>(0x08, "Backspace"),
            new KeyValuePair<int, string>(0x09, "Tab"),
            new KeyValuePair<int, string>(0x0D, "Enter"),
            new KeyValuePair<int, string>(0x1B, "Esc"),
            new KeyValuePair<int, string>(0x20, "Space"),
            new KeyValuePair<int, string>(0x21, "PageUp"),
            new KeyValuePair<int, string>(0x22, "PageDown"),
            new KeyValuePair<int, string>(0x23, "End"),
            new KeyValuePair<int, string>(0x24, "Home"),
            new KeyValuePair<int, string>(0x25, "Left"),
            new KeyValuePair<int, string>(0x26, "Up"),
            new KeyValuePair<int, string>(0x27, "Right"),
            new KeyValuePair<int, string>(0x28, "Down"),
            new KeyValuePair<int, string>(0x2C, "PrintScreen"),
            new KeyValuePair<int, string>(0x2D, "Insert"),
            new KeyValuePair<int, string>(0x2E, "Delete"),
            new KeyValuePair<int, string>(0x5B, "LWin"),
            new KeyValuePair<int, string>(0x5C, "RWin"),
            new KeyValuePair<int, string>(0xA0, "LShift"),
            new KeyValuePair<int, string>(0xA1, "RShift"),
            new KeyValuePair<int, string>(0xA2, "LCtrl"),
            new KeyValuePair<int, string>(0xA3, "RCtrl"),
            new KeyValuePair<int, string>(0xA4, "LAlt"),
            new KeyValuePair<int, string>(0xA5, "RAlt")
        };

        public static string ResolveLogDirectory(string customLogDir)
        {
            if (!string.IsNullOrEmpty(customLogDir) && customLogDir.Trim().Length > 0)
            {
                return Path.GetFullPath(customLogDir.Trim());
            }
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs");
        }

        public static string GetMonthlyLogFilePath(string logDir, DateTime timestamp)
        {
            return Path.Combine(logDir, string.Format("wake-events-{0:yyyy-MM}.log", timestamp));
        }

        private static readonly object LogSync = new object();

        public static bool AppendLog(string logDir, DateTime timestamp, string content, out string errorMessage)
        {
            errorMessage = null;
            lock (LogSync)
            {
                try
                {
                    Directory.CreateDirectory(logDir);
                    string filePath = GetMonthlyLogFilePath(logDir, timestamp);
                    for (int attempt = 0; attempt < 4; attempt++)
                    {
                        try
                        {
                            using (var fs = new FileStream(filePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
                            {
                                if (fs.Length == 0)
                                {
                                    byte[] preamble = Encoding.UTF8.GetPreamble();
                                    fs.Write(preamble, 0, preamble.Length);
                                }
                                using (var writer = new StreamWriter(fs, new UTF8Encoding(false)))
                                {
                                    writer.Write(content);
                                }
                            }
                            return true;
                        }
                        catch (IOException)
                        {
                            if (attempt == 3)
                            {
                                throw;
                            }
                            Thread.Sleep(60);
                        }
                    }
                    return true;
                }
                catch (Exception ex)
                {
                    errorMessage = ex.Message;
                    return false;
                }
            }
        }

        public static InputSnapshot CaptureInputSnapshot(Point baselineCursor, uint baselineInputTick, bool scanPressedKeys)
        {
            var snap = new InputSnapshot();
            snap.Timestamp = DateTime.Now;
            snap.TickNow = NativeMethods.GetTickCount32();
            snap.LastInputTick = NativeMethods.GetLastInputTickCount();
            snap.CursorPos = Cursor.Position;
            snap.DeltaX = snap.CursorPos.X - baselineCursor.X;
            snap.DeltaY = snap.CursorPos.Y - baselineCursor.Y;
            snap.ManhattanDelta = Math.Abs(snap.DeltaX) + Math.Abs(snap.DeltaY);
            snap.MsSinceLastInput = unchecked(snap.TickNow - snap.LastInputTick);
            snap.InputChangedSinceBaseline = baselineInputTick != 0 && snap.LastInputTick != baselineInputTick;
            snap.PressedKeys = scanPressedKeys ? FormatPressedKeys() : string.Empty;
            return snap;
        }

        public static bool IsAnyInputKeyDown()
        {
            return ScanPressedKeys(true).Count > 0;
        }

        private static string FormatPressedKeys()
        {
            List<string> pressed = ScanPressedKeys(false);
            return pressed.Count > 0 ? string.Join(", ", pressed.ToArray()) : "無";
        }

        private static List<string> ScanPressedKeys(bool stopAtFirst)
        {
            var pressed = new List<string>();
            foreach (KeyValuePair<int, string> item in NamedVirtualKeys)
            {
                if ((NativeMethods.GetAsyncKeyState(item.Key) & 0x8000) != 0)
                {
                    pressed.Add(item.Value);
                    if (stopAtFirst) return pressed;
                }
            }
            for (int vk = 0x30; vk <= 0x39; vk++)
            {
                if ((NativeMethods.GetAsyncKeyState(vk) & 0x8000) != 0)
                {
                    pressed.Add(((char)vk).ToString());
                    if (stopAtFirst) return pressed;
                }
            }
            for (int vk = 0x41; vk <= 0x5A; vk++)
            {
                if ((NativeMethods.GetAsyncKeyState(vk) & 0x8000) != 0)
                {
                    pressed.Add(((char)vk).ToString());
                    if (stopAtFirst) return pressed;
                }
            }
            for (int vk = 0x70; vk <= 0x7B; vk++)
            {
                if ((NativeMethods.GetAsyncKeyState(vk) & 0x8000) != 0)
                {
                    pressed.Add("F" + (vk - 0x6F));
                    if (stopAtFirst) return pressed;
                }
            }
            return pressed;
        }

        public static WindowBrief CaptureForegroundWindow()
        {
            IntPtr hWnd = NativeMethods.GetForegroundWindow();
            return DescribeWindow(hWnd);
        }

        public static List<WindowBrief> CaptureVisibleWindows(int maxCount)
        {
            var result = new List<WindowBrief>();
            NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                if (result.Count >= maxCount)
                {
                    return false;
                }
                if (!NativeMethods.IsWindowVisible(hWnd))
                {
                    return true;
                }
                if (NativeMethods.GetWindowTextLength(hWnd) <= 0)
                {
                    return true;
                }

                WindowBrief info = DescribeWindow(hWnd);
                if (info != null && !string.IsNullOrEmpty(info.Title))
                {
                    result.Add(info);
                }
                return true;
            }, IntPtr.Zero);
            return result;
        }

        private static WindowBrief DescribeWindow(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero)
            {
                return null;
            }

            var brief = new WindowBrief { Handle = hWnd };
            var titleBuf = new StringBuilder(512);
            NativeMethods.GetWindowText(hWnd, titleBuf, titleBuf.Capacity);
            brief.Title = SanitizeSingleLine(titleBuf.ToString(), 120);

            var classBuf = new StringBuilder(256);
            NativeMethods.GetClassName(hWnd, classBuf, classBuf.Capacity);
            brief.ClassName = SanitizeSingleLine(classBuf.ToString(), 80);

            uint pid;
            NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
            brief.ProcessId = unchecked((int)pid);
            brief.ProcessName = TryGetProcessName(brief.ProcessId);
            brief.ExecutablePath = TryGetProcessExecutablePath(brief.ProcessId);
            return brief;
        }

        public static string FormatWindowBrief(WindowBrief w)
        {
            if (w == null)
            {
                return "(無前景視窗)";
            }

            string exe = !string.IsNullOrEmpty(w.ExecutablePath) ? w.ExecutablePath : w.ProcessName;
            return string.Format(
                "[PID {0}] {1} | 標題=\"{2}\" | 類別={3}",
                w.ProcessId,
                string.IsNullOrEmpty(exe) ? "(unknown)" : exe,
                string.IsNullOrEmpty(w.Title) ? "" : w.Title,
                string.IsNullOrEmpty(w.ClassName) ? "" : w.ClassName);
        }

        public static Dictionary<int, string> CaptureProcessIdNameMap()
        {
            var map = new Dictionary<int, string>();
            Process[] procs = null;
            try
            {
                procs = Process.GetProcesses();
                foreach (Process p in procs)
                {
                    try
                    {
                        map[p.Id] = p.ProcessName;
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }
            finally
            {
                if (procs != null)
                {
                    foreach (Process p in procs)
                    {
                        try { p.Dispose(); } catch { }
                    }
                }
            }
            return map;
        }

        public static List<ProcessEntry> FindNewProcesses(Dictionary<int, string> baselineMap, DateTime earliestStartTime, int selfPid)
        {
            var found = new List<ProcessEntry>();
            Process[] procs = null;
            try
            {
                procs = Process.GetProcesses();
                foreach (Process p in procs)
                {
                    try
                    {
                        if (p.Id == selfPid || p.Id <= 4)
                        {
                            continue;
                        }

                        bool isNewPid = baselineMap == null || !baselineMap.ContainsKey(p.Id);
                        DateTime? startTime = TryGetProcessStartTime(p);
                        bool startedRecently = startTime.HasValue && startTime.Value >= earliestStartTime;

                        if (!isNewPid && !startedRecently)
                        {
                            continue;
                        }

                        found.Add(new ProcessEntry
                        {
                            ProcessId = p.Id,
                            ProcessName = p.ProcessName,
                            StartTime = startTime,
                            ExecutablePath = TryGetProcessExecutablePath(p.Id)
                        });
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }
            finally
            {
                if (procs != null)
                {
                    foreach (Process p in procs)
                    {
                        try { p.Dispose(); } catch { }
                    }
                }
            }

            found.Sort(delegate(ProcessEntry a, ProcessEntry b)
            {
                if (a.StartTime.HasValue && b.StartTime.HasValue)
                {
                    return DateTime.Compare(a.StartTime.Value, b.StartTime.Value);
                }
                return string.CompareOrdinal(a.ProcessName, b.ProcessName);
            });
            return found;
        }

        private static string TryGetProcessName(int pid)
        {
            if (pid <= 0)
            {
                return string.Empty;
            }
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    return p.ProcessName;
                }
            }
            catch
            {
                return string.Empty;
            }
        }

        private static DateTime? TryGetProcessStartTime(Process p)
        {
            try
            {
                return p.StartTime;
            }
            catch
            {
                return null;
            }
        }

        private static string TryGetProcessExecutablePath(int pid)
        {
            if (pid <= 4)
            {
                return null;
            }

            IntPtr hProc = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, unchecked((uint)pid));
            if (hProc == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                var sb = new StringBuilder(512);
                int size = sb.Capacity;
                if (NativeMethods.QueryFullProcessImageName(hProc, 0, sb, ref size))
                {
                    return sb.ToString();
                }
                return null;
            }
            catch
            {
                return null;
            }
            finally
            {
                NativeMethods.CloseHandle(hProc);
            }
        }

        public static EventQueryResult QueryRecentSystemEvents(DateTime anchorWakeTime, DateTime windowStart, DateTime windowEnd)
        {
            var result = new EventQueryResult();
            int lookbackFromNowMs = (int)Math.Ceiling((DateTime.Now - windowStart).TotalMilliseconds) + 3000;
            if (lookbackFromNowMs < 20000)
            {
                lookbackFromNowMs = 20000;
            }
            if (lookbackFromNowMs > 120000)
            {
                lookbackFromNowMs = 120000;
            }

            string xpath = string.Format("*[System[TimeCreated[timediff(@SystemTime) <= {0}]]]", lookbackFromNowMs);
            var collected = new List<KeyValuePair<DateTime, string>>();
            var dedupBuckets = new HashSet<string>(StringComparer.Ordinal);

            foreach (string channel in MonitoredChannels)
            {
                try
                {
                    var query = new EventLogQuery(channel, PathType.LogName, xpath);
                    using (var reader = new EventLogReader(query))
                    {
                        EventRecord rec;
                        while ((rec = reader.ReadEvent()) != null)
                        {
                            using (rec)
                            {
                                if (!rec.TimeCreated.HasValue)
                                {
                                    continue;
                                }

                                DateTime evTime = rec.TimeCreated.Value.Kind == DateTimeKind.Utc
                                    ? rec.TimeCreated.Value.ToLocalTime()
                                    : rec.TimeCreated.Value;

                                if (evTime < windowStart || evTime > windowEnd)
                                {
                                    continue;
                                }

                                string line;
                                if (!TryFormatRelevantEvent(channel, rec, evTime, anchorWakeTime, dedupBuckets, result, out line))
                                {
                                    continue;
                                }

                                collected.Add(new KeyValuePair<DateTime, string>(evTime, line));
                            }
                        }
                    }
                }
                catch
                {
                    result.InaccessibleChannelCount++;
                }
            }

            collected.Sort(delegate(KeyValuePair<DateTime, string> a, KeyValuePair<DateTime, string> b)
            {
                return DateTime.Compare(a.Key, b.Key);
            });

            foreach (KeyValuePair<DateTime, string> item in collected)
            {
                result.Lines.Add(item.Value);
            }

            return result;
        }

        private static bool TryFormatRelevantEvent(
            string channel,
            EventRecord rec,
            DateTime evTime,
            DateTime anchorWakeTime,
            HashSet<string> dedupBuckets,
            EventQueryResult stats,
            out string formattedLine)
        {
            formattedLine = null;
            string desc = SafeFormatDescription(rec);

            if (channel == "Microsoft-Windows-Audio/Operational")
            {
                if (rec.Id == 179)
                {
                    string displayOn = ExtractXmlDataValue(rec, "SessionDisplayOn");
                    string sid = ExtractXmlDataValue(rec, "SessionId");
                    desc = string.Format("Received session display notification (SessionId={0}, SessionDisplayOn={1})", sid, displayOn);
                }
                else if (rec.Level.HasValue && rec.Level.Value > 3)
                {
                    return false;
                }
            }
            else if (channel == "Microsoft-Windows-PushNotification-Platform/Operational")
            {
                // 1257 為 TLS InitializeSecurityContext 交涉雜訊；1267/1268 為 1223/1225 的原始十六進位封包複本
                // 1223/1225 中的 PNG/CNT/ATH/BND/PUT/ACK/VER 皆屬傳輸層心跳與連線交涉（保留 1010/1318/1225 NFY/1025 等實質事件）
                if (rec.Id == 1257 || rec.Id == 1267 || rec.Id == 1268)
                {
                    stats.SuppressedWnpPingCount++;
                    return false;
                }
                if (rec.Id == 1223 || rec.Id == 1225)
                {
                    bool isTransportNoise =
                        desc.IndexOf(": PNG", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        desc.IndexOf(": CNT", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        desc.IndexOf(": ATH", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        desc.IndexOf(": BND", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        desc.IndexOf(": PUT", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        desc.IndexOf(": ACK", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        desc.IndexOf(": VER", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        desc.IndexOf("<ping-response>", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (isTransportNoise)
                    {
                        stats.SuppressedWnpPingCount++;
                        return false;
                    }
                }
            }
            else if (channel == "Microsoft-Windows-Store/Operational")
            {
                bool keepStore = rec.Id == 2000 ||
                                 desc.IndexOf("Invoking license manager", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 desc.IndexOf("Process Name:", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!keepStore)
                {
                    stats.SuppressedStoreNoiseCount++;
                    return false;
                }
            }
            else if (channel == "Application" &&
                     string.Equals(rec.ProviderName, "Microsoft-Windows-AppModel-State", StringComparison.OrdinalIgnoreCase))
            {
                string key = string.Format("AppModel|{0}|{1:HHmmss}", rec.Id, evTime);
                if (!dedupBuckets.Add(key))
                {
                    stats.SuppressedAppModelCount++;
                    return false;
                }
            }

            double deltaSec = (evTime - anchorWakeTime).TotalSeconds;
            string signPrefix = deltaSec >= 0 ? "+" : "";
            formattedLine = string.Format(
                "  {0}{1:0.000}s | {2} | {3} ({4}) | {5}",
                signPrefix,
                deltaSec,
                channel,
                rec.ProviderName,
                rec.Id,
                SanitizeSingleLine(desc, 220));
            return true;
        }

        internal static string SafeFormatDescription(EventRecord rec)
        {
            try
            {
                string msg = rec.FormatDescription();
                if (!string.IsNullOrEmpty(msg))
                {
                    return msg;
                }
            }
            catch
            {
            }

            try
            {
                if (rec.Properties != null && rec.Properties.Count > 0)
                {
                    var parts = new List<string>();
                    for (int i = 0; i < rec.Properties.Count && i < 5; i++)
                    {
                        object val = rec.Properties[i].Value;
                        if (val != null)
                        {
                            parts.Add(val.ToString());
                        }
                    }
                    if (parts.Count > 0)
                    {
                        return string.Join(" | ", parts.ToArray());
                    }
                }
            }
            catch
            {
            }
            return string.Empty;
        }

        internal static string ExtractXmlDataValue(EventRecord rec, string nameAttr)
        {
            try
            {
                string xml = rec.ToXml();
                string token = string.Format("Name='{0}'>", nameAttr);
                int idx = xml.IndexOf(token, StringComparison.OrdinalIgnoreCase);
                if (idx < 0)
                {
                    token = string.Format("Name=\"{0}\">", nameAttr);
                    idx = xml.IndexOf(token, StringComparison.OrdinalIgnoreCase);
                }
                if (idx >= 0)
                {
                    int start = idx + token.Length;
                    int end = xml.IndexOf('<', start);
                    if (end > start)
                    {
                        return xml.Substring(start, end - start);
                    }
                }
            }
            catch
            {
            }
            return "?";
        }

        public static string SanitizeSingleLine(string text, int maxLen)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }
            string clean = text.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ").Trim();
            while (clean.IndexOf("  ", StringComparison.Ordinal) >= 0)
            {
                clean = clean.Replace("  ", " ");
            }
            if (clean.Length > maxLen)
            {
                return clean.Substring(0, maxLen - 3) + "...";
            }
            return clean;
        }

        public static ReoffTriggerKind EvaluateWakeForReoff(
            InputSnapshot t0Input,
            ReoffOptions options,
            int rapidStreak,
            int totalReoffs,
            out string triggerReason)
        {
            return EvaluateWakeForReoff(t0Input, options, rapidStreak, totalReoffs, true, out triggerReason);
        }

        internal static ReoffTriggerKind EvaluateWakeForReoff(
            InputSnapshot t0Input,
            ReoffOptions options,
            int rapidStreak,
            int totalReoffs,
            bool checkLiveKeys,
            out string triggerReason)
        {
            triggerReason = null;
            if (options == null || !options.Enabled || t0Input == null)
            {
                return ReoffTriggerKind.None;
            }
            if (rapidStreak >= options.MaxRapidStreak || totalReoffs >= options.MaxTotalPerSession)
            {
                return ReoffTriggerKind.None;
            }
            if (!string.IsNullOrEmpty(t0Input.PressedKeys) && t0Input.PressedKeys != "無")
            {
                return ReoffTriggerKind.None;
            }
            if (checkLiveKeys && IsAnyInputKeyDown())
            {
                return ReoffTriggerKind.None;
            }
            if (!t0Input.InputChangedSinceBaseline)
            {
                triggerReason = "無任何鍵鼠 HID 輸入卻點亮螢幕";
                return ReoffTriggerKind.ZeroHidWake;
            }
            if (t0Input.ManhattanDelta == 0)
            {
                if (options.GuardZeroDeltaHid)
                {
                    triggerReason = "零位移 (0, 0) px HID 脈衝喚醒且無按鍵";
                    return ReoffTriggerKind.ZeroDeltaHidWake;
                }
                return ReoffTriggerKind.None;
            }
            if (t0Input.ManhattanDelta >= 1 && t0Input.ManhattanDelta <= options.MaxJitterPx)
            {
                triggerReason = string.Format(
                    "游標微幅位移 ({0}, {1}) px（累計 {2} px <= {3} px 門檻）且無按鍵",
                    t0Input.DeltaX,
                    t0Input.DeltaY,
                    t0Input.ManhattanDelta,
                    options.MaxJitterPx);
                return ReoffTriggerKind.MouseMicroJitter;
            }
            if (options.GuardMinorBump &&
                options.MaxBumpPx > options.MaxJitterPx &&
                t0Input.ManhattanDelta > options.MaxJitterPx &&
                t0Input.ManhattanDelta <= options.MaxBumpPx)
            {
                triggerReason = string.Format(
                    "疑似輕微碰觸位移 ({0}, {1}) px（累計 {2} px <= {3} px 輕碰門檻）且無按鍵",
                    t0Input.DeltaX,
                    t0Input.DeltaY,
                    t0Input.ManhattanDelta,
                    options.MaxBumpPx);
                return ReoffTriggerKind.MinorMouseBump;
            }

            return ReoffTriggerKind.None;
        }

        public static string FormatWakeReport(
            DateTime wakeTime,
            DateTime? offTime,
            List<string> powerTransitions,
            InputSnapshot offInput,
            InputSnapshot t0Input,
            InputSnapshot t2Input,
            bool offMuted,
            bool t0Muted,
            bool t2Muted,
            WindowBrief offFg,
            WindowBrief t0Fg,
            WindowBrief t2Fg,
            List<WindowBrief> t0VisibleWindows,
            List<ProcessEntry> newProcesses,
            EventQueryResult eventResult,
            string reoffDecisionNote = null)
        {
            var sb = new StringBuilder();
            sb.AppendLine("========================================================================");
            sb.AppendLine(string.Format("[睡覺模式 喚醒現場實證] {0:yyyy-MM-dd HH:mm:ss.fff}", wakeTime));
            sb.AppendLine("------------------------------------------------------------------------");

            if (offTime.HasValue)
            {
                double offDurationSec = (wakeTime - offTime.Value).TotalSeconds;
                sb.AppendLine(string.Format("關屏起點 : {0:yyyy-MM-dd HH:mm:ss.fff} (持續關閉 {1:0.00} 秒)", offTime.Value, offDurationSec));
            }
            else
            {
                sb.AppendLine("關屏起點 : (未捕捉到 OFF 基準，屬異常亮屏紀錄)");
            }

            sb.AppendLine(string.Format("靜音狀態 : 關屏時 muted={0} | 亮屏瞬間 muted={1} | +2秒後 muted={2}", offMuted, t0Muted, t2Muted));
            if (!string.IsNullOrEmpty(reoffDecisionNote))
            {
                sb.AppendLine("微抖守護 : " + reoffDecisionNote);
            }

            sb.AppendLine();
            sb.AppendLine("[1. 鍵盤／滑鼠 HID 輸入實證]");
            string hidVerdict;
            if (!t0Input.InputChangedSinceBaseline && offInput != null)
            {
                hidVerdict = string.Format(
                    "亮屏當下(t0) 無任何鍵盤或滑鼠輸入！(最後輸入發生於亮屏前 {0:0.00} 秒，排除鍵鼠誤觸喚醒)",
                    t0Input.MsSinceLastInput / 1000.0);
            }
            else if (t0Input.MsSinceLastInput <= 1500)
            {
                hidVerdict = string.Format(
                    "亮屏前 {0} ms 偵測到鍵鼠 HID 輸入！游標位移=({1}, {2}) px | 按下按鍵={3}",
                    t0Input.MsSinceLastInput,
                    t0Input.DeltaX,
                    t0Input.DeltaY,
                    t0Input.PressedKeys);
            }
            else
            {
                hidVerdict = string.Format(
                    "關屏期間曾有 HID 輸入，但距離亮屏瞬間已間隔 {0:0.00} 秒 (游標位移=({1}, {2}) px)",
                    t0Input.MsSinceLastInput / 1000.0,
                    t0Input.DeltaX,
                    t0Input.DeltaY);
            }
            sb.AppendLine("  實證判定    : " + hidVerdict);
            if (offInput != null)
            {
                sb.AppendLine(string.Format("  關屏基準    : LastInputTick={0} | Cursor=({1}, {2})",
                    offInput.LastInputTick, offInput.CursorPos.X, offInput.CursorPos.Y));
            }
            sb.AppendLine(string.Format("  亮屏瞬間(t0): LastInputTick={0} ({1}) | Cursor=({2}, {3}) 位移=({4}, {5}) | 按下按鍵={6}",
                t0Input.LastInputTick,
                t0Input.InputChangedSinceBaseline ? "有變動" : "未變動",
                t0Input.CursorPos.X, t0Input.CursorPos.Y,
                t0Input.DeltaX, t0Input.DeltaY,
                t0Input.PressedKeys));
            if (t2Input != null)
            {
                sb.AppendLine(string.Format("  亮屏+2秒(t2): LastInputTick={0} (最後輸入距此時 {1:0.00}s) | Cursor=({2}, {3}) | 按下按鍵={4}",
                    t2Input.LastInputTick,
                    t2Input.MsSinceLastInput / 1000.0,
                    t2Input.CursorPos.X, t2Input.CursorPos.Y,
                    t2Input.PressedKeys));
            }

            sb.AppendLine();
            sb.AppendLine("[2. 電源廣播順序與前景視窗]");
            if (powerTransitions != null && powerTransitions.Count > 0)
            {
                foreach (string tr in powerTransitions)
                {
                    sb.AppendLine("  " + tr);
                }
            }
            sb.AppendLine("  關屏前景    : " + FormatWindowBrief(offFg));
            sb.AppendLine("  亮屏前景(t0): " + FormatWindowBrief(t0Fg));
            if (t2Fg != null)
            {
                sb.AppendLine("  亮屏前景(t2): " + FormatWindowBrief(t2Fg));
            }
            if (t0VisibleWindows != null && t0VisibleWindows.Count > 0)
            {
                sb.AppendLine("  t0 可見頂層視窗 (依 Z-order 前幾名):");
                foreach (WindowBrief vw in t0VisibleWindows)
                {
                    sb.AppendLine("    - " + FormatWindowBrief(vw));
                }
            }

            sb.AppendLine();
            sb.AppendLine("[3. 關屏期間至亮屏+2s 新增或剛啟動之行程]");
            if (newProcesses == null || newProcesses.Count == 0)
            {
                sb.AppendLine("  (無偵測到新增或剛啟動之行程)");
            }
            else
            {
                foreach (ProcessEntry pe in newProcesses)
                {
                    string startStr = pe.StartTime.HasValue ? pe.StartTime.Value.ToString("HH:mm:ss.fff") : "?";
                    string pathStr = !string.IsNullOrEmpty(pe.ExecutablePath) ? pe.ExecutablePath : "(系統保護無法讀取路徑)";
                    sb.AppendLine(string.Format("  - [PID {0}] {1} | Start={2} | {3}", pe.ProcessId, pe.ProcessName, startStr, pathStr));
                }
            }

            sb.AppendLine();
            sb.AppendLine("[4. 亮屏前後 (-15s ~ +2s) 關鍵系統與通知事件 (相對 t0)]");
            if (eventResult == null || eventResult.Lines.Count == 0)
            {
                sb.AppendLine("  (此時段內 12 個無需管理員頻道皆無關鍵紀錄)");
            }
            else
            {
                foreach (string evLine in eventResult.Lines)
                {
                    sb.AppendLine(evLine);
                }
            }
            if (eventResult != null && (eventResult.SuppressedWnpPingCount > 0 || eventResult.SuppressedStoreNoiseCount > 0 || eventResult.SuppressedAppModelCount > 0 || eventResult.InaccessibleChannelCount > 0))
            {
                sb.AppendLine(string.Format(
                    "  (已自動過濾雜訊: PushNotification 傳輸心跳={0}, Store內部追蹤={1}, AppModel重複={2}, 無法存取頻道={3})",
                    eventResult.SuppressedWnpPingCount,
                    eventResult.SuppressedStoreNoiseCount,
                    eventResult.SuppressedAppModelCount,
                    eventResult.InaccessibleChannelCount));
            }

            sb.AppendLine("========================================================================");
            sb.AppendLine();
            return sb.ToString();
        }
    }

    internal sealed class WakeMonitorWindow : NativeWindow, IDisposable
    {
        private static readonly int PowerBroadcastDataOffset =
            Marshal.OffsetOf(typeof(NativeMethods.POWERBROADCAST_SETTING), "Data").ToInt32();

        private IntPtr consoleDisplayNotifyHandle;
        private IntPtr sessionDisplayNotifyHandle;

        public event Action<Guid, int, DateTime> PowerSettingChanged;
        public event Action<int, DateTime> PowerBroadcastMessage;

        public bool InitialConsoleDisplaySeen { get; private set; }
        public int LastConsoleDisplayState { get; private set; }

        public WakeMonitorWindow()
        {
            LastConsoleDisplayState = -1;
            CreateHandle(new CreateParams());
            RegisterNotifications();
        }

        private void RegisterNotifications()
        {
            Guid g1 = NativeMethods.GUID_CONSOLE_DISPLAY_STATE;
            consoleDisplayNotifyHandle = NativeMethods.RegisterPowerSettingNotification(
                Handle, ref g1, NativeMethods.DEVICE_NOTIFY_WINDOW_HANDLE);

            Guid g2 = NativeMethods.GUID_SESSION_DISPLAY_STATUS;
            sessionDisplayNotifyHandle = NativeMethods.RegisterPowerSettingNotification(
                Handle, ref g2, NativeMethods.DEVICE_NOTIFY_WINDOW_HANDLE);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_POWERBROADCAST)
            {
                int wParam = unchecked((int)m.WParam.ToInt64());
                DateTime now = DateTime.Now;

                if (wParam == NativeMethods.PBT_POWERSETTINGCHANGE && m.LParam != IntPtr.Zero)
                {
                    var header = (NativeMethods.POWERBROADCAST_SETTING)Marshal.PtrToStructure(
                        m.LParam, typeof(NativeMethods.POWERBROADCAST_SETTING));
                    int val = (header.DataLength >= 4)
                        ? Marshal.ReadInt32(m.LParam, PowerBroadcastDataOffset)
                        : Marshal.ReadByte(m.LParam, PowerBroadcastDataOffset);

                    if (header.PowerSetting == NativeMethods.GUID_CONSOLE_DISPLAY_STATE)
                    {
                        InitialConsoleDisplaySeen = true;
                        LastConsoleDisplayState = val;
                    }

                    Action<Guid, int, DateTime> handler = PowerSettingChanged;
                    if (handler != null)
                    {
                        handler(header.PowerSetting, val, now);
                    }
                }
                else
                {
                    Action<int, DateTime> apmHandler = PowerBroadcastMessage;
                    if (apmHandler != null)
                    {
                        apmHandler(wParam, now);
                    }
                }
            }

            base.WndProc(ref m);
        }

        public void Dispose()
        {
            if (consoleDisplayNotifyHandle != IntPtr.Zero)
            {
                NativeMethods.UnregisterPowerSettingNotification(consoleDisplayNotifyHandle);
                consoleDisplayNotifyHandle = IntPtr.Zero;
            }
            if (sessionDisplayNotifyHandle != IntPtr.Zero)
            {
                NativeMethods.UnregisterPowerSettingNotification(sessionDisplayNotifyHandle);
                sessionDisplayNotifyHandle = IntPtr.Zero;
            }
            if (Handle != IntPtr.Zero)
            {
                DestroyHandle();
            }
        }
    }

    internal enum ReoffTriggerKind
    {
        None,
        MouseMicroJitter,
        ZeroDeltaHidWake,
        MinorMouseBump,
        ZeroHidWake
    }

    internal sealed class ReoffOptions
    {
        public bool Enabled = true;
        public bool ShowUi = true;
        public bool ConfirmDelayExplicit = false;
        public int ConfirmDelayMs = 3000;
        public int ZeroDeltaConfirmDelayMs = 4000;
        public int MinorBumpConfirmDelayMs = 5000;
        public int MaxJitterPx = 10;
        public int MaxBumpPx = 50;
        public bool GuardZeroDeltaHid = true;
        public bool GuardMinorBump = true;
        public int EchoGraceMs = 350;
        public int MaxRapidStreak = 3;
        public int MaxTotalPerSession = 10;

        public int GetEffectiveConfirmDelayMs(ReoffTriggerKind trigger)
        {
            switch (trigger)
            {
                case ReoffTriggerKind.ZeroDeltaHidWake:
                    return ConfirmDelayExplicit
                        ? ConfirmDelayMs
                        : Math.Max(ConfirmDelayMs, ZeroDeltaConfirmDelayMs);
                case ReoffTriggerKind.MinorMouseBump:
                    return ConfirmDelayExplicit
                        ? Math.Min(30000, ConfirmDelayMs + 1000)
                        : Math.Max(ConfirmDelayMs, MinorBumpConfirmDelayMs);
                default:
                    return ConfirmDelayMs;
            }
        }
    }

    internal sealed class ReoffActivityWatcher
    {
        private readonly Point anchorCursor;
        private readonly int maxJitterPx;
        private readonly int echoGraceMs;
        private Point lastCursor;
        private uint lastTick;

        public int SuppressedEchoCount { get; private set; }

        public ReoffActivityWatcher(Point t0Cursor, uint t0LastInputTick, int maxJitterPx, int echoGraceMs = 350)
        {
            this.anchorCursor = t0Cursor;
            this.lastCursor = t0Cursor;
            this.lastTick = t0LastInputTick;
            this.maxJitterPx = Math.Max(1, maxJitterPx);
            this.echoGraceMs = Math.Max(0, echoGraceMs);
        }

        /// <summary>
        /// 檢查複核視窗期間是否出現真實人工操作（按鍵、明顯滑鼠移動或非初期殘留之零位移 HID 事件）。
        /// </summary>
        public bool HasUserActivity()
        {
            return HasUserActivity(echoGraceMs);
        }

        public bool HasUserActivity(long elapsedMs)
        {
            return EvaluateSample(
                Cursor.Position,
                NativeMethods.GetLastInputTickCount(),
                WakeForensics.IsAnyInputKeyDown(),
                elapsedMs);
        }

        internal bool EvaluateSample(Point cur, uint curTick, bool anyKeyDown, long elapsedMs)
        {
            if (anyKeyDown)
            {
                return true;
            }

            int movedFromT0 = Math.Abs(cur.X - anchorCursor.X) + Math.Abs(cur.Y - anchorCursor.Y);
            int stepDelta = Math.Abs(cur.X - lastCursor.X) + Math.Abs(cur.Y - lastCursor.Y);
            bool tickChanged = curTick != lastTick;

            lastCursor = cur;
            lastTick = curTick;

            if (movedFromT0 > maxJitterPx)
            {
                return true;
            }
            if (tickChanged && stepDelta == 0)
            {
                // 亮屏後極短期間內（預設 350 ms）偶見感測器／HID 管線補送一筆 0 px 殘留封包（如 2026-11-18 04:09 案例）
                // 若無任何按鍵按下且游標未位移，忽略該殘留脈衝；超過寬限期後的零位移輸入（如滾輪／短按鍵）仍立即取消重關
                if (elapsedMs < echoGraceMs)
                {
                    SuppressedEchoCount++;
                    return false;
                }
                return true;
            }

            return false;
        }
    }

    internal sealed class ReoffGuardForm : Form
    {
        private readonly Label statusLabel;
        private int lastDisplayedSeconds = -1;

        public event EventHandler CancelRequested;

        public ReoffGuardForm(string reasonSummary, int totalConfirmMs)
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            ClientSize = new Size(370, 128);
            BackColor = Color.FromArgb(18, 24, 42);
            DoubleBuffered = true;

            Rectangle workArea = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(workArea.Right - Width - 16, workArea.Bottom - Height - 16);

            var titleLabel = new Label
            {
                Text = AppText.Get("GuardTitle"),
                Font = new Font("Microsoft JhengHei UI", 10f, FontStyle.Bold),
                ForeColor = Color.FromArgb(251, 191, 36),
                Location = new Point(16, 12),
                Size = new Size(338, 24)
            };

            statusLabel = new Label
            {
                Font = new Font("Microsoft JhengHei UI", 11f, FontStyle.Bold),
                ForeColor = Color.FromArgb(147, 197, 253),
                Location = new Point(16, 39),
                Size = new Size(338, 24)
            };

            var reasonLabel = new Label
            {
                Text = AppText.Format("GuardSubHintFmt", WakeForensics.SanitizeSingleLine(reasonSummary, 42)),
                Font = new Font("Microsoft JhengHei UI", 8.2f),
                ForeColor = Color.FromArgb(148, 163, 184),
                Location = new Point(16, 66),
                Size = new Size(338, 18)
            };

            Button cancelButton = SleepCountdownForm.CreateActionButton(
                AppText.Get("GuardBtnKeep"),
                new Point(226, 90),
                new Size(128, 28),
                Color.FromArgb(30, 41, 59));
            cancelButton.Click += (s, e) =>
            {
                EventHandler handler = CancelRequested;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
            };

            Controls.Add(titleLabel);
            Controls.Add(statusLabel);
            Controls.Add(reasonLabel);
            Controls.Add(cancelButton);

            UpdateCountdown(totalConfirmMs);
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= NativeMethods.WS_EX_NOACTIVATE;
                return cp;
            }
        }

        public void UpdateCountdown(int remainingMs)
        {
            int sec = Math.Max(1, (int)Math.Ceiling(Math.Max(0, remainingMs) / 1000.0));
            if (sec != lastDisplayedSeconds)
            {
                lastDisplayedSeconds = sec;
                statusLabel.Text = AppText.Format("GuardCountdownFmt", sec);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var borderPen = new Pen(Color.FromArgb(217, 119, 6), 1f))
            {
                e.Graphics.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);
            }
        }
    }

    internal sealed class WakeMonitorSession : IDisposable
    {
        private enum SessionPhase
        {
            Idle,
            PendingOff,
            MonitoringOff,
            VerifyingReoff,
            ExecutingReoff,
            CollectingPostWake,
            Finished
        }

        public const string MonitorMutexName = @"Local\BenSleepModeWakeMonitorSingleton";
        public const string StopEventName = @"Local\BenSleepModeWakeMonitorStopEvent";

        public event EventHandler CycleEnded;

        private readonly string logDir;
        private readonly bool singleShotMode;
        private readonly ReoffOptions reoffOptions;
        private readonly int selfPid;

        private WakeMonitorWindow listenerWindow;
        private System.Windows.Forms.Timer pendingOffTimer;
        private System.Windows.Forms.Timer postWakeTimer;
        private System.Windows.Forms.Timer guardPollTimer;
        private ApplicationContext singleShotContext;

        private Mutex singleShotMutex;
        private EventWaitHandle stopEvent;
        private RegisteredWaitHandle registeredStopWait;

        private SessionPhase phase = SessionPhase.Idle;
        private DateTime armTime;
        private bool initialIgnoreWindowActive;
        private List<string> powerTransitions = new List<string>();

        private DateTime? offTime;
        private WakeForensics.InputSnapshot offInput;
        private WakeForensics.WindowBrief offFg;
        private Dictionary<int, string> offProcesses;
        private bool offMuted;

        private DateTime t0WakeTime;
        private WakeForensics.InputSnapshot t0Input;
        private WakeForensics.WindowBrief t0Fg;
        private List<WakeForensics.WindowBrief> t0VisibleWindows;
        private bool t0Muted;
        private int currentCycleId;

        private int rapidAutoReoffStreak;
        private int totalAutoReoffCount;
        private int activeGuardConfirmDelayMs;
        private Stopwatch guardWatch;
        private ReoffActivityWatcher guardWatcher;
        private ReoffGuardForm guardForm;
        private string guardTriggerReason;
        private bool guardUserCancelled;
        private string reoffDecisionNote;

        private readonly object logQueueLock = new object();
        private readonly Queue<Action> logWorkQueue = new Queue<Action>();
        private bool logWorkerRunning;

        public WakeMonitorSession(string logDir, bool singleShotMode, ReoffOptions reoffOptions = null)
        {
            this.logDir = logDir;
            this.singleShotMode = singleShotMode;
            this.reoffOptions = reoffOptions ?? new ReoffOptions();
            using (Process cur = Process.GetCurrentProcess())
            {
                selfPid = cur.Id;
            }
        }

        public bool NeedsSingleShotLoop
        {
            get { return singleShotMode && phase != SessionPhase.Idle && phase != SessionPhase.Finished; }
        }

        public void BeginSleepCycle()
        {
            if (singleShotMode)
            {
                AcquireSingleShotOwnership();
            }

            rapidAutoReoffStreak = 0;
            totalAutoReoffCount = 0;
            ArmCycleCore(
                "[START] 睡覺模式執行關螢幕並開始待機監聽",
                "[ARM] 準備發送 SC_MONITORPOWER(MONITOR_OFF)");
        }

        private void PrepareAutoReoffCycleImmediate()
        {
            ArmCycleCore(
                null,
                string.Format("[AUTO_RE_OFF_ARM #{0}] 重新發送 SC_MONITORPOWER(MONITOR_OFF)", totalAutoReoffCount),
                false);
        }

        private void ArmCycleCore(string logBanner, string transitionLabel, bool writeBannerNow = true)
        {
            CleanupReoffGuard();
            currentCycleId++;
            ResetCycleData();
            EnsureListenerWindow();
            EnsureTimers();

            armTime = DateTime.Now;
            phase = SessionPhase.PendingOff;
            initialIgnoreWindowActive = true;
            powerTransitions.Add(string.Format("{0:HH:mm:ss.fff} | {1}", armTime, transitionLabel));

            // 若剛建立視窗，立即泵送一次以消化系統對 RegisterPowerSettingNotification 送出的初始 ON 通知
            Application.DoEvents();
            initialIgnoreWindowActive = false;

            if (writeBannerNow && !string.IsNullOrEmpty(logBanner))
            {
                DateTime bannerTime = armTime;
                string bannerText = string.Format("[{0:yyyy-MM-dd HH:mm:ss.fff}] {1}{2}", bannerTime, logBanner, Environment.NewLine);
                EnqueueLogWork(delegate
                {
                    string logErr;
                    WakeForensics.AppendLog(logDir, bannerTime, bannerText, out logErr);
                });
            }

            pendingOffTimer.Stop();
            pendingOffTimer.Start();
        }

        private void EnqueueLogWork(Action work)
        {
            if (work == null)
            {
                return;
            }
            bool shouldStart = false;
            lock (logQueueLock)
            {
                logWorkQueue.Enqueue(work);
                if (!logWorkerRunning)
                {
                    logWorkerRunning = true;
                    shouldStart = true;
                }
            }
            if (shouldStart)
            {
                ThreadPool.QueueUserWorkItem(DrainLogWorkQueue);
            }
        }

        private void DrainLogWorkQueue(object state)
        {
            while (true)
            {
                Action next = null;
                lock (logQueueLock)
                {
                    if (logWorkQueue.Count == 0)
                    {
                        logWorkerRunning = false;
                        return;
                    }
                    next = logWorkQueue.Dequeue();
                }
                try
                {
                    next();
                }
                catch
                {
                }
            }
        }

        public void RunSingleShotLoop()
        {
            if (!NeedsSingleShotLoop)
            {
                return;
            }

            if (singleShotContext == null)
            {
                singleShotContext = new ApplicationContext();
            }

            RegisterExternalStopWait();
            Application.Run(singleShotContext);
        }

        private void AcquireSingleShotOwnership()
        {
            bool createdEvent;
            stopEvent = new EventWaitHandle(false, EventResetMode.ManualReset, StopEventName, out createdEvent);

            // 若背景已有舊的單次喚醒監聽器，通知它讓位
            stopEvent.Set();

            bool createdMutex;
            singleShotMutex = new Mutex(false, MonitorMutexName, out createdMutex);
            bool acquired = false;
            try
            {
                acquired = singleShotMutex.WaitOne(2000);
            }
            catch (AbandonedMutexException)
            {
                acquired = true;
            }

            if (acquired)
            {
                stopEvent.Reset();
            }
        }

        private void RegisterExternalStopWait()
        {
            if (stopEvent == null || registeredStopWait != null)
            {
                return;
            }

            registeredStopWait = ThreadPool.RegisterWaitForSingleObject(
                stopEvent,
                delegate(object state, bool timedOut)
                {
                    if (!timedOut)
                    {
                        PostToUiThread(OnExternalStopSignaled);
                    }
                },
                null,
                Timeout.Infinite,
                true);
        }

        private Control uiMarshalControl;

        private void EnsureListenerWindow()
        {
            if (listenerWindow == null)
            {
                listenerWindow = new WakeMonitorWindow();
                listenerWindow.PowerSettingChanged += OnPowerSettingChanged;
                listenerWindow.PowerBroadcastMessage += OnPowerBroadcastMessage;
            }
            if (uiMarshalControl == null)
            {
                uiMarshalControl = new Control();
                IntPtr forceHandle = uiMarshalControl.Handle;
                if (forceHandle == IntPtr.Zero)
                {
                    // no-op to keep compiler happy without discarding Handle
                }
            }
        }

        private void EnsureTimers()
        {
            if (pendingOffTimer == null)
            {
                pendingOffTimer = new System.Windows.Forms.Timer { Interval = 12000 };
                pendingOffTimer.Tick += OnPendingOffTimeout;
            }
            if (postWakeTimer == null)
            {
                postWakeTimer = new System.Windows.Forms.Timer { Interval = 2000 };
                postWakeTimer.Tick += OnPostWakeCollectTick;
            }
            if (guardPollTimer == null)
            {
                guardPollTimer = new System.Windows.Forms.Timer { Interval = 50 };
                guardPollTimer.Tick += OnGuardPollTick;
            }
        }

        private void ResetCycleData()
        {
            powerTransitions.Clear();
            offTime = null;
            offInput = null;
            offFg = null;
            offProcesses = null;
            t0Input = null;
            t0Fg = null;
            t0VisibleWindows = null;
            guardTriggerReason = null;
            guardUserCancelled = false;
            reoffDecisionNote = null;
            guardWatcher = null;
            guardWatch = null;
        }

        private void OnPowerBroadcastMessage(int wParam, DateTime when)
        {
            if (phase == SessionPhase.Idle || phase == SessionPhase.Finished)
            {
                return;
            }

            string name;
            switch (wParam)
            {
                case NativeMethods.PBT_APMSUSPEND: name = "PBT_APMSUSPEND (系統進入睡眠)"; break;
                case NativeMethods.PBT_APMRESUMESUSPEND: name = "PBT_APMRESUMESUSPEND (系統喚醒)"; break;
                case NativeMethods.PBT_APMRESUMEAUTOMATIC: name = "PBT_APMRESUMEAUTOMATIC (系統自動喚醒)"; break;
                case NativeMethods.PBT_APMPOWERSTATUSCHANGE: name = "PBT_APMPOWERSTATUSCHANGE (AC/DC電源變更)"; break;
                default: name = string.Format("PBT_0x{0:X}", wParam); break;
            }
            powerTransitions.Add(string.Format("{0:HH:mm:ss.fff} | {1}", when, name));
        }

        private void OnPowerSettingChanged(Guid settingGuid, int stateVal, DateTime when)
        {
            if (phase == SessionPhase.Idle || phase == SessionPhase.Finished)
            {
                return;
            }

            string guidLabel = settingGuid == NativeMethods.GUID_CONSOLE_DISPLAY_STATE
                ? "GUID_CONSOLE_DISPLAY_STATE"
                : (settingGuid == NativeMethods.GUID_SESSION_DISPLAY_STATUS ? "GUID_SESSION_DISPLAY_STATUS" : settingGuid.ToString());
            string stateLabel = stateVal == 0 ? "0(OFF)" : (stateVal == 1 ? "1(ON)" : (stateVal == 2 ? "2(DIMMED)" : stateVal.ToString()));

            if (initialIgnoreWindowActive && stateVal == 1)
            {
                powerTransitions.Add(string.Format("{0:HH:mm:ss.fff} | {1} = {2} (註冊初始狀態)", when, guidLabel, stateLabel));
                return;
            }

            powerTransitions.Add(string.Format("{0:HH:mm:ss.fff} | {1} = {2}", when, guidLabel, stateLabel));

            if (settingGuid != NativeMethods.GUID_CONSOLE_DISPLAY_STATE)
            {
                return;
            }

            if ((phase == SessionPhase.PendingOff || phase == SessionPhase.VerifyingReoff) && stateVal == 0)
            {
                if (phase == SessionPhase.VerifyingReoff)
                {
                    CleanupReoffGuard();
                }
                else
                {
                    pendingOffTimer.Stop();
                }

                phase = SessionPhase.MonitoringOff;
                CaptureOffBaseline(when);
            }
            else if (phase == SessionPhase.MonitoringOff && stateVal == 1)
            {
                t0WakeTime = when;
                Point baseCursor = offInput != null ? offInput.CursorPos : Cursor.Position;
                uint baseTick = offInput != null ? offInput.LastInputTick : 0;
                t0Input = WakeForensics.CaptureInputSnapshot(baseCursor, baseTick, true);
                t0Fg = WakeForensics.CaptureForegroundWindow();
                t0VisibleWindows = WakeForensics.CaptureVisibleWindows(8);
                AudioController.TryGetDefaultMuteState(out t0Muted);

                string reason;
                ReoffTriggerKind trigger = WakeForensics.EvaluateWakeForReoff(
                    t0Input,
                    reoffOptions,
                    rapidAutoReoffStreak,
                    totalAutoReoffCount,
                    out reason);

                if (trigger != ReoffTriggerKind.None)
                {
                    StartReoffGuardVerification(trigger, reason);
                }
                else
                {
                    if (reoffOptions.Enabled &&
                        (rapidAutoReoffStreak >= reoffOptions.MaxRapidStreak || totalAutoReoffCount >= reoffOptions.MaxTotalPerSession))
                    {
                        reoffDecisionNote = string.Format(
                            "已達安全上限（快速連觸 {0}/{1}、累計 {2}/{3}），停止自動重關並保留亮屏",
                            rapidAutoReoffStreak,
                            reoffOptions.MaxRapidStreak,
                            totalAutoReoffCount,
                            reoffOptions.MaxTotalPerSession);
                    }

                    phase = SessionPhase.CollectingPostWake;
                    postWakeTimer.Stop();
                    postWakeTimer.Interval = 2000;
                    postWakeTimer.Start();
                }
            }
        }

        private void CaptureOffBaseline(DateTime when)
        {
            offTime = when;
            offInput = WakeForensics.CaptureInputSnapshot(Cursor.Position, 0, false);
            offFg = WakeForensics.CaptureForegroundWindow();
            offProcesses = WakeForensics.CaptureProcessIdNameMap();
            AudioController.TryGetDefaultMuteState(out offMuted);
        }

        private void StartReoffGuardVerification(ReoffTriggerKind trigger, string reason)
        {
            phase = SessionPhase.VerifyingReoff;
            guardTriggerReason = reason;
            guardUserCancelled = false;
            activeGuardConfirmDelayMs = reoffOptions.GetEffectiveConfirmDelayMs(trigger);
            guardWatch = Stopwatch.StartNew();
            guardWatcher = new ReoffActivityWatcher(
                t0Input.CursorPos,
                t0Input.LastInputTick,
                reoffOptions.MaxJitterPx,
                reoffOptions.EchoGraceMs);

            if (reoffOptions.ShowUi)
            {
                guardForm = new ReoffGuardForm(reason, activeGuardConfirmDelayMs);
                guardForm.CancelRequested += delegate
                {
                    guardUserCancelled = true;
                };
                guardForm.Show();
            }

            guardPollTimer.Stop();
            guardPollTimer.Start();
        }

        private void CleanupReoffGuard()
        {
            if (guardPollTimer != null)
            {
                guardPollTimer.Stop();
            }
            if (guardForm != null)
            {
                try
                {
                    guardForm.Hide();
                    guardForm.Close();
                    guardForm.Dispose();
                }
                catch
                {
                }
                guardForm = null;
            }
        }

        private void OnGuardPollTick(object sender, EventArgs e)
        {
            if (phase != SessionPhase.VerifyingReoff)
            {
                CleanupReoffGuard();
                return;
            }

            long elapsed = guardWatch != null ? guardWatch.ElapsedMilliseconds : 0;

            if (guardUserCancelled || (guardWatcher != null && guardWatcher.HasUserActivity(elapsed)))
            {
                CleanupReoffGuard();
                rapidAutoReoffStreak = 0;
                reoffDecisionNote = string.Format(
                    "原判定「{0}」，複核 {1:0.0}s 內偵測到使用者操作已取消重關，保持亮屏",
                    guardTriggerReason,
                    elapsed / 1000.0);

                phase = SessionPhase.CollectingPostWake;
                postWakeTimer.Stop();
                postWakeTimer.Interval = (int)Math.Max(15L, 2000L - elapsed);
                postWakeTimer.Start();
                return;
            }

            int remainingMs = activeGuardConfirmDelayMs - (int)elapsed;
            if (guardForm != null && !guardForm.IsDisposed)
            {
                guardForm.UpdateCountdown(remainingMs);
            }

            if (remainingMs > 0)
            {
                return;
            }

            // 複核倒數結束且全程無人操作 -> 立即熄回螢幕並背景寫入實證
            CleanupReoffGuard();
            Application.DoEvents();

            if (guardUserCancelled || (guardWatcher != null && guardWatcher.HasUserActivity(activeGuardConfirmDelayMs)))
            {
                rapidAutoReoffStreak = 0;
                reoffDecisionNote = string.Format(
                    "原判定「{0}」，於熄屏前最後瞬間偵測到使用者操作已取消，保持亮屏",
                    guardTriggerReason);
                phase = SessionPhase.CollectingPostWake;
                postWakeTimer.Stop();
                postWakeTimer.Interval = 15;
                postWakeTimer.Start();
                return;
            }

            phase = SessionPhase.ExecutingReoff;
            bool isRapidWake = offTime.HasValue && (t0WakeTime - offTime.Value).TotalSeconds < 60.0;
            totalAutoReoffCount++;
            rapidAutoReoffStreak = isRapidWake ? (rapidAutoReoffStreak + 1) : 0;

            DateTime t2Time = DateTime.Now;
            Point baseCursor = offInput != null ? offInput.CursorPos : t0Input.CursorPos;
            uint baseTick = offInput != null ? offInput.LastInputTick : t0Input.LastInputTick;
            WakeForensics.InputSnapshot t2Input = WakeForensics.CaptureInputSnapshot(baseCursor, baseTick, true);
            WakeForensics.WindowBrief t2Fg = WakeForensics.CaptureForegroundWindow();
            bool t2Muted;
            AudioController.TryGetDefaultMuteState(out t2Muted);

            int echoSuppressed = guardWatcher != null ? guardWatcher.SuppressedEchoCount : 0;
            string echoNote = echoSuppressed > 0
                ? string.Format("，已忽略初期 {0} 次零位移殘留脈衝", echoSuppressed)
                : string.Empty;

            string note = string.Format(
                "觸發={0} -> 複核 {1:0.0}s 無人操作{2}，已立即執行自動重新關閉螢幕（累計 {3}/{4}，快速連觸 {5}/{6}）",
                guardTriggerReason,
                activeGuardConfirmDelayMs / 1000.0,
                echoNote,
                totalAutoReoffCount,
                reoffOptions.MaxTotalPerSession,
                rapidAutoReoffStreak,
                reoffOptions.MaxRapidStreak);

            string reoffBannerLine = string.Format(
                "[{0:yyyy-MM-dd HH:mm:ss.fff}] [AUTO_RE_OFF] 確認無持續操作，第 {1} 次自動重新關閉螢幕並恢復待機監聽{2}",
                t2Time,
                totalAutoReoffCount,
                Environment.NewLine);

            // 先快照本輪現場並排入 FIFO 背景佇列寫入報告＋[AUTO_RE_OFF]，再立即關閉螢幕（零延遲，不再被慢速 EventLog 阻塞）
            CaptureSnapshotAndWriteReportAsync(t2Input, t2Fg, t2Muted, t2Time, note, reoffBannerLine, null);
            DisplayController.TurnOffMonitors(PrepareAutoReoffCycleImmediate);
        }

        private void OnPendingOffTimeout(object sender, EventArgs e)
        {
            pendingOffTimer.Stop();
            if (phase != SessionPhase.PendingOff)
            {
                return;
            }

            phase = SessionPhase.Finished;
            DateTime now = DateTime.Now;
            WakeForensics.InputSnapshot snap = WakeForensics.CaptureInputSnapshot(Cursor.Position, 0, true);
            string msg = string.Format(
                "[{0:yyyy-MM-dd HH:mm:ss.fff}] [TIMEOUT] 已送出關螢幕命令但 12 秒內未收到 DisplayState=OFF (可能當下有輸入或阻擋關螢幕) | LastInput距今={1:0.00}s | 前景={2}{3}",
                now,
                snap.MsSinceLastInput / 1000.0,
                WakeForensics.FormatWindowBrief(WakeForensics.CaptureForegroundWindow()),
                Environment.NewLine);

            EnqueueLogWork(delegate
            {
                string err;
                WakeForensics.AppendLog(logDir, now, msg, out err);
                PostToUiThread(FinishCycle);
            });
        }

        private void OnPostWakeCollectTick(object sender, EventArgs e)
        {
            postWakeTimer.Stop();
            if (phase != SessionPhase.CollectingPostWake)
            {
                return;
            }

            int cycleToken = currentCycleId;
            DateTime t2Time = DateTime.Now;
            Point baseCursor = offInput != null ? offInput.CursorPos : t0Input.CursorPos;
            uint baseTick = offInput != null ? offInput.LastInputTick : t0Input.LastInputTick;
            WakeForensics.InputSnapshot t2Input = WakeForensics.CaptureInputSnapshot(baseCursor, baseTick, true);
            WakeForensics.WindowBrief t2Fg = WakeForensics.CaptureForegroundWindow();
            bool t2Muted;
            AudioController.TryGetDefaultMuteState(out t2Muted);

            CaptureSnapshotAndWriteReportAsync(t2Input, t2Fg, t2Muted, t2Time, reoffDecisionNote, null, delegate
            {
                if (currentCycleId == cycleToken && phase == SessionPhase.CollectingPostWake)
                {
                    phase = SessionPhase.Finished;
                    FinishCycle();
                }
            });
        }

        private void CaptureSnapshotAndWriteReportAsync(
            WakeForensics.InputSnapshot t2Input,
            WakeForensics.WindowBrief t2Fg,
            bool t2Muted,
            DateTime t2Time,
            string decisionNote,
            string trailingBannerLine,
            Action onCompletedOnUi)
        {
            DateTime? capOffTime = offTime;
            DateTime capWakeTime = t0WakeTime;
            WakeForensics.InputSnapshot capOffInput = offInput;
            WakeForensics.InputSnapshot capT0Input = t0Input;
            bool capOffMuted = offMuted;
            bool capT0Muted = t0Muted;
            WakeForensics.WindowBrief capOffFg = offFg;
            WakeForensics.WindowBrief capT0Fg = t0Fg;
            List<WakeForensics.WindowBrief> capT0Visible = t0VisibleWindows != null
                ? new List<WakeForensics.WindowBrief>(t0VisibleWindows)
                : null;
            var transitionsCopy = new List<string>(powerTransitions);
            Dictionary<int, string> offProcCopy = offProcesses;

            DateTime searchStart = (capOffTime.HasValue && (capWakeTime - capOffTime.Value).TotalSeconds < 12.0)
                ? capOffTime.Value.AddSeconds(-2)
                : capWakeTime.AddSeconds(-15);
            DateTime earliestProcStart = capOffTime.HasValue ? capOffTime.Value.AddSeconds(-1) : capWakeTime.AddSeconds(-15);

            EnqueueLogWork(delegate
            {
                List<WakeForensics.ProcessEntry> newProcs = WakeForensics.FindNewProcesses(offProcCopy, earliestProcStart, selfPid);
                WakeForensics.EventQueryResult evResult = WakeForensics.QueryRecentSystemEvents(capWakeTime, searchStart, t2Time);

                string report = WakeForensics.FormatWakeReport(
                    capWakeTime,
                    capOffTime,
                    transitionsCopy,
                    capOffInput,
                    capT0Input,
                    t2Input,
                    capOffMuted,
                    capT0Muted,
                    t2Muted,
                    capOffFg,
                    capT0Fg,
                    t2Fg,
                    capT0Visible,
                    newProcs,
                    evResult,
                    decisionNote);

                if (!string.IsNullOrEmpty(trailingBannerLine))
                {
                    report = report + trailingBannerLine;
                }

                string err;
                WakeForensics.AppendLog(logDir, capWakeTime, report, out err);

                if (onCompletedOnUi != null)
                {
                    PostToUiThread(onCompletedOnUi);
                }
            });
        }

        private void PostToUiThread(Action action)
        {
            if (action == null)
            {
                return;
            }
            Control ctrl = uiMarshalControl;
            if (ctrl != null && !ctrl.IsDisposed && ctrl.IsHandleCreated)
            {
                try
                {
                    ctrl.BeginInvoke(action);
                    return;
                }
                catch
                {
                }
            }
            action();
        }

        private void OnExternalStopSignaled()
        {
            CleanupReoffGuard();
            if (phase == SessionPhase.Finished || phase == SessionPhase.Idle)
            {
                FinishCycle();
                return;
            }

            if (pendingOffTimer != null) pendingOffTimer.Stop();
            if (postWakeTimer != null) postWakeTimer.Stop();

            DateTime now = DateTime.Now;
            string line = string.Format("[{0:yyyy-MM-dd HH:mm:ss.fff}] [REPLACED] 已有新啟動之睡覺模式接手，此背景監聽自動結束{1}", now, Environment.NewLine);
            phase = SessionPhase.Finished;

            EnqueueLogWork(delegate
            {
                string err;
                WakeForensics.AppendLog(logDir, now, line, out err);
                PostToUiThread(FinishCycle);
            });
        }

        private void FinishCycle()
        {
            CleanupReoffGuard();
            if (singleShotMode)
            {
                if (singleShotContext != null)
                {
                    singleShotContext.ExitThread();
                }
            }
            else
            {
                phase = SessionPhase.Idle;
                ResetCycleData();
            }

            EventHandler ended = CycleEnded;
            if (ended != null)
            {
                ended(this, EventArgs.Empty);
            }
        }

        public void Dispose()
        {
            CleanupReoffGuard();
            if (registeredStopWait != null)
            {
                try { registeredStopWait.Unregister(null); } catch { }
                registeredStopWait = null;
            }
            if (pendingOffTimer != null)
            {
                pendingOffTimer.Stop();
                pendingOffTimer.Dispose();
                pendingOffTimer = null;
            }
            if (postWakeTimer != null)
            {
                postWakeTimer.Stop();
                postWakeTimer.Dispose();
                postWakeTimer = null;
            }
            if (guardPollTimer != null)
            {
                guardPollTimer.Stop();
                guardPollTimer.Dispose();
                guardPollTimer = null;
            }
            if (listenerWindow != null)
            {
                listenerWindow.Dispose();
                listenerWindow = null;
            }
            if (uiMarshalControl != null)
            {
                uiMarshalControl.Dispose();
                uiMarshalControl = null;
            }
            if (singleShotMutex != null)
            {
                try { singleShotMutex.ReleaseMutex(); } catch { }
                singleShotMutex.Dispose();
                singleShotMutex = null;
            }
            if (stopEvent != null)
            {
                stopEvent.Dispose();
                stopEvent = null;
            }
            if (singleShotContext != null)
            {
                singleShotContext.Dispose();
                singleShotContext = null;
            }
        }
    }

    internal static class SleepWorkflow
    {
        public static bool Execute(int delayMs, bool showCountdownUi, bool dryRun, Action beforeTurnOffMonitors = null)
        {
            bool wasAlreadyMuted;
            AudioController.TryGetDefaultMuteState(out wasAlreadyMuted);
            AudioController.SetSystemMute(true);

            bool shouldTurnOff = true;

            if (delayMs > 0 && showCountdownUi)
            {
                using (var hud = new SleepCountdownForm(delayMs))
                {
                    hud.ShowDialog();
                    if (hud.Outcome == SleepCountdownOutcome.Cancelled)
                    {
                        shouldTurnOff = false;
                        if (!wasAlreadyMuted)
                        {
                            AudioController.SetSystemMute(false);
                        }
                    }
                    else if (hud.Outcome == SleepCountdownOutcome.ImmediateSleep)
                    {
                        DisplayController.WaitForInputReleaseAndSettle(650);
                    }
                }
            }
            else if (delayMs > 0)
            {
                DisplayController.WaitSilentlyForStability(delayMs);
            }
            else
            {
                DisplayController.WaitForInputReleaseAndSettle(650);
            }

            if (shouldTurnOff)
            {
                if (dryRun)
                {
                    if (!wasAlreadyMuted)
                    {
                        AudioController.SetSystemMute(false);
                    }
                    return false;
                }

                DisplayController.TurnOffMonitors(beforeTurnOffMonitors);
                return true;
            }

            return false;
        }
    }

    internal sealed class SleepTrayContext : ApplicationContext
    {
        public const string ShowWidgetEventName = @"Local\BenSleepModeShowWidgetEvent";

        private readonly NotifyIcon trayIcon;
        private readonly int settleDelayMs;
        private readonly bool showCountdownUi;
        private readonly bool wakeLogEnabled;
        private readonly string logDir;
        private readonly bool autoReoffEnabled;
        private readonly WakeMonitorSession wakeMonitor;
        private readonly AppSettings settings;
        private readonly bool forceNoWidget;

        private readonly Control uiControl;
        private readonly EventWaitHandle showWidgetEvent;
        private readonly RegisteredWaitHandle registeredShowWait;

        private readonly ToolStripMenuItem sleepItem;
        private readonly ToolStripMenuItem toggleWidgetItem;
        private readonly ToolStripMenuItem pinWidgetItem;
        private readonly ToolStripMenuItem openReportItem;
        private readonly ToolStripMenuItem openLogsItem;
        private readonly ToolStripMenuItem muteItem;
        private readonly ToolStripMenuItem unmuteItem;
        private readonly ToolStripMenuItem langMenuItem;
        private readonly ToolStripMenuItem langZhItem;
        private readonly ToolStripMenuItem langEnItem;
        private readonly ToolStripMenuItem autoStartItem;
        private readonly ToolStripMenuItem exitItem;

        private MiniControlWidgetForm widgetForm;
        private WakeAnalysisForm analysisForm;
        private bool isSleepingRunning;
        private bool restoreWidgetAfterWakeCycle;

        public SleepTrayContext(
            int settleDelayMs,
            bool showCountdownUi,
            bool wakeLogEnabled,
            string logDir,
            ReoffOptions reoffOptions,
            AppSettings settings,
            bool forceNoWidget)
        {
            this.settleDelayMs = settleDelayMs;
            this.showCountdownUi = showCountdownUi;
            this.wakeLogEnabled = wakeLogEnabled;
            this.logDir = logDir;
            this.settings = settings ?? AppText.Settings;
            this.forceNoWidget = forceNoWidget;
            this.autoReoffEnabled = reoffOptions == null || reoffOptions.Enabled;

            this.wakeMonitor = wakeLogEnabled ? new WakeMonitorSession(logDir, false, reoffOptions) : null;
            if (this.wakeMonitor != null)
            {
                this.wakeMonitor.CycleEnded += OnWakeCycleEnded;
            }

            uiControl = new Control();
            IntPtr h = uiControl.Handle;
            if (h == IntPtr.Zero) { }

            bool createdEv;
            showWidgetEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowWidgetEventName, out createdEv);
            registeredShowWait = ThreadPool.RegisterWaitForSingleObject(
                showWidgetEvent,
                delegate(object state, bool timedOut)
                {
                    if (!timedOut)
                    {
                        PostToUi(RestoreWidgetFromSignal);
                    }
                },
                null,
                Timeout.Infinite,
                false);

            var menu = new ContextMenuStrip();
            menu.Font = new Font("Microsoft JhengHei UI", 9.5f);

            sleepItem = new ToolStripMenuItem();
            sleepItem.Font = new Font("Microsoft JhengHei UI", 9.5f, FontStyle.Bold);
            sleepItem.Click += (s, e) => TriggerSleepMode();

            toggleWidgetItem = new ToolStripMenuItem();
            toggleWidgetItem.Click += (s, e) => ToggleWidgetVisibility();

            pinWidgetItem = new ToolStripMenuItem();
            pinWidgetItem.Click += (s, e) => ToggleWidgetPin();

            openReportItem = new ToolStripMenuItem();
            openReportItem.Click += (s, e) => OpenAnalysisReport();

            openLogsItem = new ToolStripMenuItem();
            openLogsItem.Click += (s, e) => OpenLogFolder();

            muteItem = new ToolStripMenuItem();
            muteItem.Click += (s, e) =>
            {
                AudioController.SetSystemMute(true);
                if (widgetForm != null && !widgetForm.IsDisposed) widgetForm.RefreshAudioStatus(true);
            };

            unmuteItem = new ToolStripMenuItem();
            unmuteItem.Click += (s, e) =>
            {
                AudioController.SetSystemMute(false);
                if (widgetForm != null && !widgetForm.IsDisposed) widgetForm.RefreshAudioStatus(true);
            };

            langMenuItem = new ToolStripMenuItem();
            langZhItem = new ToolStripMenuItem();
            langZhItem.Click += (s, e) => AppText.SetLanguage(AppLanguage.ZhTw, true);
            langEnItem = new ToolStripMenuItem();
            langEnItem.Click += (s, e) => AppText.SetLanguage(AppLanguage.EnUs, true);
            langMenuItem.DropDownItems.Add(langZhItem);
            langMenuItem.DropDownItems.Add(langEnItem);

            autoStartItem = new ToolStripMenuItem();
            autoStartItem.Click += (s, e) => ToggleAutoStart();

            exitItem = new ToolStripMenuItem();
            exitItem.Click += (s, e) => ExitTray();

            menu.Items.Add(sleepItem);
            menu.Items.Add(toggleWidgetItem);
            menu.Items.Add(pinWidgetItem);
            menu.Items.Add(openReportItem);
            menu.Items.Add(openLogsItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(muteItem);
            menu.Items.Add(unmuteItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(langMenuItem);
            menu.Items.Add(autoStartItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);
            menu.Opening += OnContextMenuOpening;

            Icon appIcon = null;
            try
            {
                appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
            }

            trayIcon = new NotifyIcon
            {
                Icon = appIcon ?? SystemIcons.Application,
                ContextMenuStrip = menu,
                Visible = true
            };
            trayIcon.MouseDoubleClick += (s, e) =>
            {
                if (e.Button == MouseButtons.Left)
                {
                    TriggerSleepMode();
                }
            };

            if (!forceNoWidget)
            {
                EnsureWidgetForm();
                if (this.settings.WidgetVisible)
                {
                    widgetForm.Show();
                }
            }

            AppText.LanguageChanged += OnLanguageChanged;
            ApplyLocalization();
        }

        private void EnsureWidgetForm()
        {
            if (widgetForm != null && !widgetForm.IsDisposed)
            {
                return;
            }

            widgetForm = new MiniControlWidgetForm(settings, autoReoffEnabled);
            widgetForm.SleepRequested += (s, e) => TriggerSleepMode();
            widgetForm.ReportRequested += (s, e) => OpenAnalysisReport();
            widgetForm.ToggleMuteRequested += (s, e) => ToggleSystemMute();
            widgetForm.HideToTrayRequested += (s, e) => HideWidgetToTray();
            widgetForm.TopMostChanged += (s, e) => pinWidgetItem.Checked = settings.WidgetTopMost;
        }

        private void ApplyLocalization()
        {
            sleepItem.Text = AppText.Get("MenuSleepNow");
            toggleWidgetItem.Text = AppText.Get("MenuToggleWidget");
            pinWidgetItem.Text = AppText.Get("MenuPinWidget");
            openReportItem.Text = AppText.Get("MenuOpenReport");
            openLogsItem.Text = AppText.Get("MenuOpenLogs");
            muteItem.Text = AppText.Get("MenuMute");
            unmuteItem.Text = AppText.Get("MenuUnmute");
            langMenuItem.Text = AppText.Get("MenuLanguage");
            langZhItem.Text = AppText.Get("LangNameZh");
            langEnItem.Text = AppText.Get("LangNameEn");
            autoStartItem.Text = AppText.Get("MenuAutoStart");
            exitItem.Text = AppText.Get("MenuExit");

            string tip = AppText.Get("TrayTooltip");
            trayIcon.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
        }

        private void OnLanguageChanged(object sender, EventArgs e)
        {
            ApplyLocalization();
        }

        private void OnContextMenuOpening(object sender, System.ComponentModel.CancelEventArgs e)
        {
            toggleWidgetItem.Checked = widgetForm != null && !widgetForm.IsDisposed && widgetForm.Visible;
            pinWidgetItem.Checked = settings.WidgetTopMost;
            langZhItem.Checked = !AppText.IsEnglish;
            langEnItem.Checked = AppText.IsEnglish;
            autoStartItem.Checked = AppSettings.IsAutoStartEnabled();
        }

        private void RestoreWidgetFromSignal()
        {
            if (forceNoWidget)
            {
                return;
            }
            EnsureWidgetForm();
            settings.WidgetVisible = true;
            settings.Save();
            if (!widgetForm.Visible)
            {
                widgetForm.Show();
            }
            widgetForm.RefreshAudioStatus(true);
            widgetForm.BringToFront();
        }

        private void ToggleWidgetVisibility()
        {
            EnsureWidgetForm();
            if (widgetForm.Visible)
            {
                HideWidgetToTray();
            }
            else
            {
                settings.WidgetVisible = true;
                settings.Save();
                widgetForm.Show();
                widgetForm.RefreshAudioStatus(true);
            }
        }

        private void HideWidgetToTray()
        {
            settings.WidgetVisible = false;
            settings.Save();
            if (widgetForm != null && !widgetForm.IsDisposed && widgetForm.Visible)
            {
                widgetForm.Hide();
            }
        }

        private void ToggleWidgetPin()
        {
            settings.WidgetTopMost = !settings.WidgetTopMost;
            settings.Save();
            if (widgetForm != null && !widgetForm.IsDisposed)
            {
                widgetForm.SyncTopMostFromSettings();
            }
        }

        private static void ToggleSystemMute()
        {
            bool muted;
            if (AudioController.TryGetDefaultMuteState(out muted))
            {
                AudioController.SetSystemMute(!muted);
            }
            else
            {
                AudioController.SetSystemMute(true);
            }
        }

        private void TriggerSleepMode()
        {
            if (isSleepingRunning)
            {
                return;
            }

            isSleepingRunning = true;
            restoreWidgetAfterWakeCycle = (widgetForm != null && !widgetForm.IsDisposed && widgetForm.Visible);
            if (restoreWidgetAfterWakeCycle)
            {
                widgetForm.Hide();
            }

            bool turnedOff = false;
            try
            {
                Action armAction = (wakeLogEnabled && wakeMonitor != null)
                    ? (Action)wakeMonitor.BeginSleepCycle
                    : null;
                turnedOff = SleepWorkflow.Execute(settleDelayMs, showCountdownUi, false, armAction);
            }
            finally
            {
                isSleepingRunning = false;
            }

            if (!turnedOff || !wakeLogEnabled || wakeMonitor == null)
            {
                RestoreWidgetAfterSleepIfNeeded();
            }
        }

        private void OnWakeCycleEnded(object sender, EventArgs e)
        {
            RestoreWidgetAfterSleepIfNeeded();
            if (analysisForm != null && !analysisForm.IsDisposed && analysisForm.Visible)
            {
                analysisForm.ReloadDataAsync();
            }
        }

        private void RestoreWidgetAfterSleepIfNeeded()
        {
            if (restoreWidgetAfterWakeCycle && settings.WidgetVisible && !forceNoWidget)
            {
                EnsureWidgetForm();
                if (!widgetForm.Visible)
                {
                    widgetForm.Show();
                }
            }
            restoreWidgetAfterWakeCycle = false;
            if (widgetForm != null && !widgetForm.IsDisposed)
            {
                widgetForm.RefreshAudioStatus(true);
            }
        }

        private void OpenAnalysisReport()
        {
            if (analysisForm != null && !analysisForm.IsDisposed)
            {
                if (analysisForm.WindowState == FormWindowState.Minimized)
                {
                    analysisForm.WindowState = FormWindowState.Normal;
                }
                analysisForm.Activate();
                analysisForm.ReloadDataAsync();
                return;
            }

            analysisForm = new WakeAnalysisForm(logDir);
            analysisForm.Show();
        }

        private void ToggleAutoStart()
        {
            bool target = !AppSettings.IsAutoStartEnabled();
            string err;
            if (!AppSettings.SetAutoStartEnabled(target, out err))
            {
                MessageBox.Show(AppText.Get("AutoStartErr") + err, AppText.Get("AppTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OpenLogFolder()
        {
            try
            {
                Directory.CreateDirectory(logDir);
                Process.Start("explorer.exe", logDir);
            }
            catch (Exception ex)
            {
                MessageBox.Show(AppText.Get("OpenFolderErr") + ex.Message, AppText.Get("AppTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void PostToUi(Action action)
        {
            if (uiControl != null && !uiControl.IsDisposed && uiControl.IsHandleCreated)
            {
                try
                {
                    uiControl.BeginInvoke(action);
                    return;
                }
                catch
                {
                }
            }
            action();
        }

        private void ExitTray()
        {
            trayIcon.Visible = false;
            trayIcon.Dispose();
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                AppText.LanguageChanged -= OnLanguageChanged;
                if (registeredShowWait != null)
                {
                    try { registeredShowWait.Unregister(null); } catch { }
                }
                if (showWidgetEvent != null)
                {
                    showWidgetEvent.Dispose();
                }
                if (widgetForm != null && !widgetForm.IsDisposed)
                {
                    widgetForm.Dispose();
                }
                if (analysisForm != null && !analysisForm.IsDisposed)
                {
                    analysisForm.Dispose();
                }
                if (wakeMonitor != null)
                {
                    wakeMonitor.CycleEnded -= OnWakeCycleEnded;
                    wakeMonitor.Dispose();
                }
                if (uiControl != null && !uiControl.IsDisposed)
                {
                    uiControl.Dispose();
                }
                if (trayIcon != null)
                {
                    trayIcon.Visible = false;
                    trayIcon.Dispose();
                }
            }
            base.Dispose(disposing);
        }
    }

    internal static class Program
    {
        private const int DefaultSettleDelayMs = 5000;
        private const int MaxSettleDelayMs = 60000;
        private const int DefaultReoffDelayMs = 3000;
        private const int DefaultReoffJitterPx = 10;
        private const int DefaultReoffBumpPx = 50;
        private const int MaxReoffBumpPx = 200;

        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
                {
                    MessageBox.Show(
                        "介面操作發生未預期錯誤：\n" + (e.Exception != null ? e.Exception.Message : "Unknown error"),
                        AppText.Get("ErrorTitle"),
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                };

                string mode;
                bool explicitMode;
                int settleDelayMs;
                bool showUi;
                bool dryRun;
                bool wakeLog;
                bool noWidget;
                string customLogDir;
                AppLanguage? cliLanguage;
                ReoffOptions reoffOptions;

                AppSettings settings = AppSettings.Load();

                if (!TryParseArgs(args, out mode, out explicitMode, out settleDelayMs, out showUi, out dryRun, out wakeLog, out noWidget, out customLogDir, out cliLanguage, out reoffOptions))
                {
                    AppText.Initialize(settings, cliLanguage);
                    ShowHelp(true);
                    return 1;
                }

                AppText.Initialize(settings, cliLanguage);
                string resolvedLogDir = WakeForensics.ResolveLogDirectory(customLogDir);

                switch (mode)
                {
                    case "help":
                        ShowHelp(false);
                        return 0;

                    case "mute-only":
                    {
                        var result = AudioController.SetSystemMute(true);
                        WriteOutputIfConsole(string.Format(
                            "MUTED endpoints={0}/{1}",
                            result.SucceededEndpoints,
                            result.TotalEndpoints));
                        return 0;
                    }

                    case "unmute":
                    {
                        var result = AudioController.SetSystemMute(false);
                        WriteOutputIfConsole(string.Format(
                            "UNMUTED endpoints={0}/{1}",
                            result.SucceededEndpoints,
                            result.TotalEndpoints));
                        return 0;
                    }

                    case "status":
                    {
                        bool isMuted;
                        string msg = AudioController.TryGetDefaultMuteState(out isMuted)
                            ? (isMuted ? "STATUS muted=true" : "STATUS muted=false")
                            : "STATUS muted=unknown";
                        if (!WriteOutputIfConsole(msg))
                        {
                            string uiText = msg == "STATUS muted=true"
                                ? AppText.Get("StatusMuted")
                                : (msg == "STATUS muted=false" ? AppText.Get("StatusUnmuted") : AppText.Get("StatusUnknown"));
                            MessageBox.Show(uiText, AppText.Get("AppTitle"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                        return 0;
                    }

                    case "test-wake-log":
                        return RunWakeLogProbe(resolvedLogDir, reoffOptions);

                    case "report":
                    {
                        if (dryRun)
                        {
                            WakeAnalysisSummary drySummary = WakeReportAnalyzer.Analyze(resolvedLogDir, 30);
                            WriteDryRunSummary("report", settleDelayMs, showUi, wakeLog, noWidget, reoffOptions, drySummary.AllRecords.Count);
                            return 0;
                        }
                        Application.Run(new WakeAnalysisForm(resolvedLogDir));
                        return 0;
                    }

                    case "tray":
                    {
                        if (dryRun)
                        {
                            WriteDryRunSummary("tray", settleDelayMs, showUi, wakeLog, noWidget, reoffOptions, -1);
                            return 0;
                        }

                        bool createdNew;
                        using (var mutex = new Mutex(true, @"Local\BenSleepModeTraySingleton", out createdNew))
                        {
                            if (!createdNew)
                            {
                                try
                                {
                                    using (var ev = EventWaitHandle.OpenExisting(SleepTrayContext.ShowWidgetEventName))
                                    {
                                        ev.Set();
                                    }
                                }
                                catch
                                {
                                }
                                return 0;
                            }

                            Application.Run(new SleepTrayContext(settleDelayMs, showUi, wakeLog, resolvedLogDir, reoffOptions, settings, noWidget));
                        }
                        return 0;
                    }

                    default:
                    {
                        WakeMonitorSession monitorSession = (!dryRun && wakeLog)
                            ? new WakeMonitorSession(resolvedLogDir, true, reoffOptions)
                            : null;
                        try
                        {
                            bool createdNew;
                            using (var mutex = new Mutex(true, @"Local\BenSleepModeActionSingleton", out createdNew))
                            {
                                if (!createdNew)
                                {
                                    return 0;
                                }

                                Action armAction = monitorSession != null ? (Action)monitorSession.BeginSleepCycle : null;
                                SleepWorkflow.Execute(settleDelayMs, showUi, dryRun, armAction);
                                if (dryRun)
                                {
                                    WriteDryRunSummary("sleep", settleDelayMs, showUi, wakeLog, noWidget, reoffOptions, -1);
                                }
                            }

                            if (monitorSession != null && monitorSession.NeedsSingleShotLoop)
                            {
                                monitorSession.RunSingleShotLoop();
                            }
                        }
                        finally
                        {
                            if (monitorSession != null)
                            {
                                monitorSession.Dispose();
                            }
                        }
                        return 0;
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "執行「睡覺模式」時發生錯誤：\n" + ex.Message,
                    AppText.Get("ErrorTitle"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return 1;
            }
        }

        private static void WriteDryRunSummary(
            string mode,
            int settleDelayMs,
            bool showUi,
            bool wakeLog,
            bool noWidget,
            ReoffOptions reoffOptions,
            int parsedCount)
        {
            string line = string.Format(
                "DRY_RUN completed mode={0} delayMs={1} showUi={2} wakeLog={3} autoReoff={4} reoffDelayMs={5} reoffJitterPx={6} zeroDeltaGuard={7} reoffBumpPx={8} widget={9} lang={10}{11}",
                mode,
                settleDelayMs,
                showUi,
                wakeLog,
                reoffOptions.Enabled,
                reoffOptions.ConfirmDelayMs,
                reoffOptions.MaxJitterPx,
                reoffOptions.GuardZeroDeltaHid,
                reoffOptions.GuardMinorBump ? reoffOptions.MaxBumpPx : 0,
                !noWidget,
                AppText.IsEnglish ? "en" : "zh",
                parsedCount >= 0 ? (" parsedRecords=" + parsedCount) : string.Empty);
            WriteOutputIfConsole(line);
        }

        private static bool VerifyAutoReoffEvaluator(ReoffOptions options)
        {
            var checkOpts = new ReoffOptions
            {
                Enabled = true,
                ShowUi = false,
                ConfirmDelayMs = options != null ? options.ConfirmDelayMs : DefaultReoffDelayMs,
                MaxJitterPx = options != null ? options.MaxJitterPx : DefaultReoffJitterPx,
                MaxBumpPx = DefaultReoffBumpPx,
                GuardZeroDeltaHid = true,
                GuardMinorBump = true,
                EchoGraceMs = 350
            };

            string dummy;
            var jitter = new WakeForensics.InputSnapshot { InputChangedSinceBaseline = true, DeltaY = -1, ManhattanDelta = 1, PressedKeys = "無" };
            var zeroHid = new WakeForensics.InputSnapshot { InputChangedSinceBaseline = false, ManhattanDelta = 0, PressedKeys = "無" };
            var zeroDelta = new WakeForensics.InputSnapshot { InputChangedSinceBaseline = true, ManhattanDelta = 0, PressedKeys = "無" };
            var minorBump = new WakeForensics.InputSnapshot { InputChangedSinceBaseline = true, DeltaX = 30, DeltaY = -10, ManhattanDelta = 40, PressedKeys = "無" };
            var humanMove = new WakeForensics.InputSnapshot { InputChangedSinceBaseline = true, DeltaX = 464, DeltaY = -24, ManhattanDelta = 488, PressedKeys = "無" };
            var keyHeld = new WakeForensics.InputSnapshot { InputChangedSinceBaseline = true, ManhattanDelta = 0, PressedKeys = "Space" };

            bool okJitter = WakeForensics.EvaluateWakeForReoff(jitter, checkOpts, 0, 0, false, out dummy) == ReoffTriggerKind.MouseMicroJitter;
            bool okZeroHid = WakeForensics.EvaluateWakeForReoff(zeroHid, checkOpts, 0, 0, false, out dummy) == ReoffTriggerKind.ZeroHidWake;
            bool okZeroDelta = WakeForensics.EvaluateWakeForReoff(zeroDelta, checkOpts, 0, 0, false, out dummy) == ReoffTriggerKind.ZeroDeltaHidWake;
            bool okMinorBump = WakeForensics.EvaluateWakeForReoff(minorBump, checkOpts, 0, 0, false, out dummy) == ReoffTriggerKind.MinorMouseBump;
            bool okHuman = WakeForensics.EvaluateWakeForReoff(humanMove, checkOpts, 0, 0, false, out dummy) == ReoffTriggerKind.None;
            bool okKeyHeld = WakeForensics.EvaluateWakeForReoff(keyHeld, checkOpts, 0, 0, false, out dummy) == ReoffTriggerKind.None;
            bool okLimit = WakeForensics.EvaluateWakeForReoff(jitter, checkOpts, checkOpts.MaxRapidStreak, 0, false, out dummy) == ReoffTriggerKind.None;

            // 驗證停用開關
            var disabledOpts = new ReoffOptions { Enabled = true, GuardZeroDeltaHid = false, GuardMinorBump = false, MaxBumpPx = 0 };
            bool okZeroDisabled = WakeForensics.EvaluateWakeForReoff(zeroDelta, disabledOpts, 0, 0, false, out dummy) == ReoffTriggerKind.None;
            bool okBumpDisabled = WakeForensics.EvaluateWakeForReoff(minorBump, disabledOpts, 0, 0, false, out dummy) == ReoffTriggerKind.None;

            // 驗證 ReoffActivityWatcher 亮屏初期 350ms 零位移殘留脈衝寬限與真實操作即時取消
            var w1 = new ReoffActivityWatcher(new Point(725, 1065), 394375u, 10, 350);
            bool okEchoIgnored = !w1.EvaluateSample(new Point(725, 1065), 394828u, false, 100) && w1.SuppressedEchoCount == 1;
            bool okDriftIgnored = !w1.EvaluateSample(new Point(726, 1065), 395100u, false, 450);
            bool okLateZeroCancels = w1.EvaluateSample(new Point(726, 1065), 395400u, false, 600);

            var w2 = new ReoffActivityWatcher(new Point(725, 1065), 394375u, 10, 350);
            bool okEarlyKeyCancels = w2.EvaluateSample(new Point(725, 1065), 394450u, true, 50);

            var w3 = new ReoffActivityWatcher(new Point(725, 1065), 394375u, 10, 350);
            bool okEarlyMoveCancels = w3.EvaluateSample(new Point(760, 1065), 394450u, false, 50);

            return okJitter && okZeroHid && okZeroDelta && okMinorBump && okHuman && okKeyHeld && okLimit &&
                   okZeroDisabled && okBumpDisabled &&
                   okEchoIgnored && okDriftIgnored && okLateZeroCancels && okEarlyKeyCancels && okEarlyMoveCancels;
        }

        private static int RunWakeLogProbe(string logDir, ReoffOptions reoffOptions)
        {
            bool powerSeen = false;
            int powerState = -1;
            using (var win = new WakeMonitorWindow())
            {
                var sw = Stopwatch.StartNew();
                while (!win.InitialConsoleDisplaySeen && sw.ElapsedMilliseconds < 1000)
                {
                    Application.DoEvents();
                    Thread.Sleep(15);
                }
                powerSeen = win.InitialConsoleDisplaySeen;
                powerState = win.LastConsoleDisplayState;
            }

            WakeForensics.InputSnapshot input = WakeForensics.CaptureInputSnapshot(Cursor.Position, 0, true);
            WakeForensics.WindowBrief fg = WakeForensics.CaptureForegroundWindow();
            List<WakeForensics.WindowBrief> visible = WakeForensics.CaptureVisibleWindows(5);
            Dictionary<int, string> procMap = WakeForensics.CaptureProcessIdNameMap();

            DateTime now = DateTime.Now;
            WakeForensics.EventQueryResult ev = WakeForensics.QueryRecentSystemEvents(now, now.AddSeconds(-15), now);
            bool reoffEvalOk = VerifyAutoReoffEvaluator(reoffOptions);

            bool analyzerOk = false;
            int parsedSessions = 0;
            int osSleeps = 0;
            int autoReoffs = 0;
            int totalAnomalies = 0;
            bool i18nOk = false;
            try
            {
                WakeAnalysisSummary analysis = WakeReportAnalyzer.Analyze(logDir, 30);
                string zhReport = WakeReportAnalyzer.BuildAnalysisText(analysis, false);
                string enReport = WakeReportAnalyzer.BuildAnalysisText(analysis, true);
                parsedSessions = analysis.SleepModeSessions;
                osSleeps = analysis.OsSystemSleepCount;
                autoReoffs = analysis.TotalAutoReoffProtected;
                totalAnomalies = analysis.TotalAnomaliesAndIntercepts;
                analyzerOk = !string.IsNullOrEmpty(zhReport) && !string.IsNullOrEmpty(enReport);

                AppLanguage prevLang = AppText.CurrentLanguage;
                AppText.SetLanguage(AppLanguage.ZhTw, false);
                string zhBtn = AppText.Get("WidgetBtnSleep");
                AppText.SetLanguage(AppLanguage.EnUs, false);
                string enBtn = AppText.Get("WidgetBtnSleep");
                AppText.SetLanguage(prevLang, false);
                i18nOk = zhBtn != enBtn && !string.IsNullOrEmpty(zhBtn) && !string.IsNullOrEmpty(enBtn);
            }
            catch
            {
            }

            bool uiSmokeOk = false;
            try
            {
                AppLanguage savedLang = AppText.CurrentLanguage;
                using (var analysisForm = new WakeAnalysisForm(logDir))
                {
                    analysisForm.ShowInTaskbar = false;
                    analysisForm.Opacity = 0.0;
                    analysisForm.Show();
                    Application.DoEvents();
                    AppText.SetLanguage(AppLanguage.EnUs, false);
                    Application.DoEvents();
                    AppText.SetLanguage(AppLanguage.ZhTw, false);
                    Application.DoEvents();
                    analysisForm.Close();
                }
                using (var widgetForm = new MiniControlWidgetForm(new AppSettings(), true))
                {
                    widgetForm.Opacity = 0.0;
                    widgetForm.Show();
                    Application.DoEvents();
                    widgetForm.Close();
                }
                AppText.SetLanguage(savedLang, false);
                uiSmokeOk = true;
            }
            catch
            {
            }

            bool writeOk = false;
            string writeErr = null;
            try
            {
                Directory.CreateDirectory(logDir);
                string probePath = Path.Combine(logDir, ".wake-log-probe.tmp");
                File.WriteAllText(probePath, "probe", Encoding.UTF8);
                File.Delete(probePath);
                writeOk = true;
            }
            catch (Exception ex)
            {
                writeErr = ex.Message;
            }

            string report = string.Format(
                "WAKE_LOG_PROBE powerEventSeen={0} displayState={1} lastInputMsAgo={2} procCount={3} visibleWindows={4} recentEvents={5} inaccessibleChannels={6} logDirWritable={7} reoffSelfCheck={8} analyzerOk={9} parsedSessions={10} osSleeps={11} autoReoffs={12} anomalies={13} i18nOk={14} uiSmokeOk={15} logDir={16}{17}",
                powerSeen,
                powerState,
                input.MsSinceLastInput,
                procMap.Count,
                visible.Count,
                ev.Lines.Count,
                ev.InaccessibleChannelCount,
                writeOk,
                reoffEvalOk,
                analyzerOk,
                parsedSessions,
                osSleeps,
                autoReoffs,
                totalAnomalies,
                i18nOk,
                uiSmokeOk,
                logDir,
                writeErr != null ? (" writeError=" + writeErr) : (" fg=" + WakeForensics.FormatWindowBrief(fg)));

            if (!WriteOutputIfConsole(report))
            {
                MessageBox.Show(report, AppText.Get("AppTitle"), MessageBoxButtons.OK, writeOk && powerSeen && reoffEvalOk && analyzerOk && i18nOk && uiSmokeOk ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            }

            return (powerSeen && writeOk && reoffEvalOk && analyzerOk && i18nOk && uiSmokeOk) ? 0 : 1;
        }

        private static bool TryParseArgs(
            string[] args,
            out string mode,
            out bool explicitMode,
            out int settleDelayMs,
            out bool showUi,
            out bool dryRun,
            out bool wakeLog,
            out bool noWidget,
            out string customLogDir,
            out AppLanguage? cliLanguage,
            out ReoffOptions reoffOptions)
        {
            mode = "tray";
            explicitMode = false;
            settleDelayMs = DefaultSettleDelayMs;
            showUi = true;
            dryRun = false;
            wakeLog = true;
            noWidget = false;
            customLogDir = null;
            cliLanguage = null;
            reoffOptions = new ReoffOptions
            {
                Enabled = true,
                ShowUi = true,
                ConfirmDelayExplicit = false,
                ConfirmDelayMs = DefaultReoffDelayMs,
                MaxJitterPx = DefaultReoffJitterPx,
                MaxBumpPx = DefaultReoffBumpPx,
                GuardZeroDeltaHid = true,
                GuardMinorBump = true
            };

            if (args == null || args.Length == 0)
            {
                return true;
            }

            for (int i = 0; i < args.Length; i++)
            {
                string raw = args[i] ?? string.Empty;
                string arg = raw.Trim();
                string lower = arg.ToLowerInvariant();
                string val;

                if (lower == "--help" || lower == "-h" || lower == "/?")
                {
                    mode = "help";
                    explicitMode = true;
                }
                else if (lower == "--mute-only")
                {
                    mode = "mute-only";
                    explicitMode = true;
                }
                else if (lower == "--unmute")
                {
                    mode = "unmute";
                    explicitMode = true;
                }
                else if (lower == "--status")
                {
                    mode = "status";
                    explicitMode = true;
                }
                else if (lower == "--tray")
                {
                    mode = "tray";
                    explicitMode = true;
                }
                else if (lower == "--sleep" || lower == "--sleep-now")
                {
                    mode = "sleep";
                    explicitMode = true;
                }
                else if (lower == "--report")
                {
                    mode = "report";
                    explicitMode = true;
                }
                else if (lower == "--test-wake-log")
                {
                    mode = "test-wake-log";
                    explicitMode = true;
                }
                else if (lower == "--no-widget")
                {
                    noWidget = true;
                }
                else if (lower == "--no-ui")
                {
                    showUi = false;
                    reoffOptions.ShowUi = false;
                }
                else if (lower == "--dry-run")
                {
                    dryRun = true;
                }
                else if (lower == "--no-wake-log")
                {
                    wakeLog = false;
                }
                else if (lower == "--no-auto-reoff")
                {
                    reoffOptions.Enabled = false;
                }
                else if (lower == "--no-zero-delta-reoff")
                {
                    reoffOptions.GuardZeroDeltaHid = false;
                }
                else if (lower == "--no-bump-reoff")
                {
                    reoffOptions.GuardMinorBump = false;
                    reoffOptions.MaxBumpPx = 0;
                }
                else if (TryConsumeValueArg(args, ref i, arg, lower, "--lang", out val))
                {
                    string lowLang = (val ?? string.Empty).ToLowerInvariant();
                    if (lowLang == "en" || lowLang == "en-us" || lowLang == "english")
                    {
                        cliLanguage = AppLanguage.EnUs;
                    }
                    else if (lowLang == "zh" || lowLang == "zh-tw" || lowLang == "chinese")
                    {
                        cliLanguage = AppLanguage.ZhTw;
                    }
                    else
                    {
                        return false;
                    }
                }
                else if (TryConsumeValueArg(args, ref i, arg, lower, "--log-dir", out val))
                {
                    if (string.IsNullOrEmpty(val))
                    {
                        return false;
                    }
                    customLogDir = val;
                }
                else if (TryConsumeValueArg(args, ref i, arg, lower, "--delay", out val))
                {
                    if (!TryParseIntRange(val, 0, MaxSettleDelayMs, DefaultSettleDelayMs, out settleDelayMs))
                    {
                        return false;
                    }
                }
                else if (TryConsumeValueArg(args, ref i, arg, lower, "--reoff-delay", out val))
                {
                    int parsed;
                    if (!TryParseIntRange(val, 500, 30000, DefaultReoffDelayMs, out parsed))
                    {
                        return false;
                    }
                    reoffOptions.ConfirmDelayMs = parsed;
                    reoffOptions.ConfirmDelayExplicit = true;
                }
                else if (TryConsumeValueArg(args, ref i, arg, lower, "--reoff-jitter", out val))
                {
                    int parsed;
                    if (!TryParseIntRange(val, 1, 100, DefaultReoffJitterPx, out parsed))
                    {
                        return false;
                    }
                    reoffOptions.MaxJitterPx = parsed;
                }
                else if (TryConsumeValueArg(args, ref i, arg, lower, "--reoff-bump", out val))
                {
                    int parsed;
                    if (!TryParseIntRange(val, 0, MaxReoffBumpPx, DefaultReoffBumpPx, out parsed))
                    {
                        return false;
                    }
                    reoffOptions.MaxBumpPx = parsed;
                    reoffOptions.GuardMinorBump = parsed > 0;
                }
                else
                {
                    return false;
                }
            }

            return true;
        }

        private static bool TryConsumeValueArg(string[] args, ref int index, string arg, string lower, string optionName, out string value)
        {
            if (lower == optionName)
            {
                if (index + 1 >= args.Length)
                {
                    value = string.Empty;
                    return true;
                }
                value = (args[++index] ?? string.Empty).Trim();
                return true;
            }
            string prefix = optionName + "=";
            if (lower.StartsWith(prefix))
            {
                value = arg.Substring(prefix.Length).Trim();
                return true;
            }
            value = null;
            return false;
        }

        private static bool TryParseIntRange(string value, int min, int max, int fallback, out int parsed)
        {
            if (!string.IsNullOrEmpty(value) && int.TryParse(value, out parsed) && parsed >= min && parsed <= max)
            {
                return true;
            }
            parsed = fallback;
            return false;
        }

        private static bool WriteOutputIfConsole(string text)
        {
            bool hasConsole = Console.IsOutputRedirected || NativeMethods.AttachConsole(NativeMethods.ATTACH_PARENT_PROCESS);
            if (!hasConsole)
            {
                return false;
            }

            Console.WriteLine(text);
            return true;
        }

        private static void ShowHelp(bool invalidArgument)
        {
            string title = invalidArgument ? "睡覺模式 - 參數錯誤" : "睡覺模式 - 使用說明";
            string body = AppText.IsEnglish
                ? (
                    "SleepMode.exe launches into the bottom-right System Tray + Floating Mini Card:\n" +
                    "  - One-click Mute + Stable Countdown Display Off + Wake Forensics + Auto Re-off Guard\n" +
                    "  - Live English / Traditional Chinese switcher\n" +
                    "  - Built-in Wake & Sleep History + Diagnostic Report viewer\n\n" +
                    "CLI Options:\n" +
                    "  (no args)              Launch System Tray + Bottom-Right Control Card\n" +
                    "  --sleep                Run single-shot Sleep Mode immediately without tray card\n" +
                    "  --tray                 Launch System Tray mode (add --no-widget for tray icon only)\n" +
                    "  --no-widget            Hide desktop bottom-right floating card in tray mode\n" +
                    "  --report               Open Wake & Sleep History & Analysis Report window\n" +
                    "  --lang <zh|en>         Select UI language (zh=Traditional Chinese, en=English)\n" +
                    "  --delay <ms>           Countdown delay before monitor off (default 5000 ms)\n" +
                    "  --no-ui                Hide countdown & jitter-guard popups\n" +
                    "  --no-wake-log          Do not monitor or log wake events\n" +
                    "  --no-auto-reoff        Disable all automatic re-off phantom-wake guards\n" +
                    "  --no-zero-delta-reoff  Disable automatic re-off for 0px HID pulse wakes\n" +
                    "  --no-bump-reoff        Disable automatic re-off for minor mouse/desk bumps (11~50px)\n" +
                    "  --reoff-delay <ms>     Guard confirmation window (default 3000 ms, 500~30000)\n" +
                    "  --reoff-jitter <px>    Max jitter displacement for guard (default 10 px, 1~100)\n" +
                    "  --reoff-bump <px>      Max minor bump displacement (default 50 px, 0=off, 0~200)\n" +
                    "  --log-dir <dir>        Custom logs directory\n" +
                    "  --test-wake-log        Run self-diagnostics (power events, EventLog, analyzer, i18n)\n" +
                    "  --mute-only / --unmute / --status\n" +
                    "  --help                 Show this help message"
                )
                : (
                    "直接點擊「睡覺模式.exe」會常駐於右下角系統匣，並顯示極簡懸浮控制小卡片：\n" +
                    "1. 可隨時一鍵進入「靜音 + 5 秒防誤觸倒數關螢幕」與背景喚醒實證\n" +
                    "2. 內建多層次「異常喚醒自動重關守護」（1~10 px 微抖 3s、0 px 零位移脈衝 4s、11~50 px 輕碰 5s、無輸入亮屏 3s，無人操作即零延遲熄回）\n" +
                    "3. 支援即時「中／英文切換」及開啟「喚醒／睡眠紀錄與分析報告中心」\n\n" +
                    "進階命令列參數：\n" +
                    "  (無參數)               常駐右下角系統匣並顯示極簡控制小卡片\n" +
                    "  --sleep                直接執行單次關螢幕流程後結束（不顯示小卡片）\n" +
                    "  --tray                 常駐系統匣模式（可搭 --no-widget 隱藏懸浮卡片）\n" +
                    "  --no-widget            在常駐模式下僅保留系統匣圖示，不顯示桌面右下角小卡片\n" +
                    "  --report               直接開啟「喚醒／睡眠紀錄與分析報告」視窗\n" +
                    "  --lang <zh|en>         指定介面語言（zh=繁體中文，en=English）\n" +
                    "  --delay <毫秒>         設定關閉螢幕前的穩定延遲（預設 5000 ms，設為 0 立即關閉）\n" +
                    "  --no-ui                不顯示倒數／自動重關提醒框，改於背景靜默判斷\n" +
                    "  --no-wake-log          不留駐記錄喚醒實證與自動重關守護\n" +
                    "  --no-auto-reoff        停用所有異常喚醒自動重關螢幕守護，僅記錄 Log\n" +
                    "  --no-zero-delta-reoff  停用「0 px 零位移 HID 脈衝」自動重關防護\n" +
                    "  --no-bump-reoff        停用「11~50 px 輕微碰觸」自動重關防護\n" +
                    "  --reoff-delay <毫秒>   設定疑似誤喚後的觀察複核時間（預設 3000 ms，範圍 500~30000）\n" +
                    "  --reoff-jitter <像素>  設定微抖守護的游標位移上限（預設 10 px，範圍 1~100）\n" +
                    "  --reoff-bump <像素>    設定輕微碰觸守護的位移上限（預設 50 px，0=停用，範圍 0~200）\n" +
                    "  --log-dir <目錄>       指定喚醒實證 Log 儲存資料夾（預設為程式旁 logs\\）\n" +
                    "  --test-wake-log        自我檢測電源通知、日誌分析器與多語系模組（不關螢幕）\n" +
                    "  --mute-only            僅靜音，不關閉螢幕\n" +
                    "  --unmute               解除靜音\n" +
                    "  --status               查詢目前靜音狀態\n" +
                    "  --help                 顯示此說明"
                );

            if (!WriteOutputIfConsole(body))
            {
                MessageBox.Show(
                    body,
                    title,
                    MessageBoxButtons.OK,
                    invalidArgument ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
            }
        }
    }
}
