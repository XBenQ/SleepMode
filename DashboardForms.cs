// ============================================================================
// 睡覺模式 (SleepMode) - 右下角懸浮控制小卡片與喚醒／睡眠分析中心介面
// 版本: v1.6.0
// ============================================================================

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace SleepMode
{
    internal sealed class MiniControlWidgetForm : Form
    {
        private readonly bool autoReoffEnabled;
        private readonly AppSettings settings;
        private readonly ToolTip tip = new ToolTip();
        private readonly System.Windows.Forms.Timer pollTimer;

        private readonly Panel headerPanel;
        private readonly Label titleLabel;
        private readonly Button langButton;
        private readonly Button pinButton;
        private readonly Button hideButton;
        private readonly Label audioBadge;
        private readonly Label guardBadge;
        private readonly Button sleepButton;
        private readonly Button reportButton;
        private readonly Button muteToggleButton;

        private bool? lastMutedState;
        private bool isDragging;
        private Point dragStartCursor;
        private Point dragStartForm;

        public event EventHandler SleepRequested;
        public event EventHandler ReportRequested;
        public event EventHandler ToggleMuteRequested;
        public event EventHandler HideToTrayRequested;
        public event EventHandler TopMostChanged;

        public MiniControlWidgetForm(AppSettings settings, bool autoReoffEnabled)
        {
            this.settings = settings;
            this.autoReoffEnabled = autoReoffEnabled;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = settings.WidgetTopMost;
            StartPosition = FormStartPosition.Manual;
            ClientSize = new Size(318, 122);
            BackColor = Color.FromArgb(18, 24, 42);
            DoubleBuffered = true;

            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
            }

            headerPanel = new Panel
            {
                Location = new Point(1, 1),
                Size = new Size(ClientSize.Width - 2, 32),
                BackColor = Color.FromArgb(26, 35, 62),
                Cursor = Cursors.SizeAll
            };

            titleLabel = new Label
            {
                Font = new Font("Microsoft JhengHei UI", 9.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(248, 250, 252),
                Location = new Point(10, 6),
                Size = new Size(192, 20),
                Cursor = Cursors.SizeAll
            };

            langButton = CreateMiniHeaderButton(new Point(206, 4), new Size(38, 24));
            langButton.Click += (s, e) => AppText.ToggleLanguage();

            pinButton = CreateMiniHeaderButton(new Point(248, 4), new Size(28, 24));
            pinButton.Text = "📌";
            pinButton.Click += (s, e) => ToggleTopMost();

            hideButton = CreateMiniHeaderButton(new Point(280, 4), new Size(28, 24));
            hideButton.Text = "—";
            hideButton.Click += (s, e) =>
            {
                EventHandler h = HideToTrayRequested;
                if (h != null) h(this, EventArgs.Empty);
            };

            headerPanel.Controls.Add(titleLabel);
            headerPanel.Controls.Add(langButton);
            headerPanel.Controls.Add(pinButton);
            headerPanel.Controls.Add(hideButton);

            HookDragEvents(headerPanel);
            HookDragEvents(titleLabel);

            audioBadge = new Label
            {
                Font = new Font("Microsoft JhengHei UI", 8.5f, FontStyle.Bold),
                Location = new Point(12, 42),
                Size = new Size(138, 20)
            };

            guardBadge = new Label
            {
                Font = new Font("Microsoft JhengHei UI", 8.5f),
                ForeColor = Color.FromArgb(148, 163, 184),
                TextAlign = ContentAlignment.MiddleRight,
                Location = new Point(152, 42),
                Size = new Size(154, 20)
            };

            sleepButton = SleepCountdownForm.CreateActionButton(
                string.Empty,
                new Point(12, 70),
                new Size(122, 38),
                Color.FromArgb(49, 70, 128));
            sleepButton.Font = new Font("Microsoft JhengHei UI", 9f, FontStyle.Bold);
            sleepButton.FlatAppearance.BorderColor = Color.FromArgb(96, 165, 250);
            sleepButton.Click += (s, e) =>
            {
                EventHandler h = SleepRequested;
                if (h != null) h(this, EventArgs.Empty);
            };

            reportButton = SleepCountdownForm.CreateActionButton(
                string.Empty,
                new Point(140, 70),
                new Size(86, 38),
                Color.FromArgb(30, 41, 59));
            reportButton.Click += (s, e) =>
            {
                EventHandler h = ReportRequested;
                if (h != null) h(this, EventArgs.Empty);
            };

            muteToggleButton = SleepCountdownForm.CreateActionButton(
                string.Empty,
                new Point(232, 70),
                new Size(74, 38),
                Color.FromArgb(30, 41, 59));
            muteToggleButton.Click += (s, e) =>
            {
                EventHandler h = ToggleMuteRequested;
                if (h != null) h(this, EventArgs.Empty);
                RefreshAudioStatus(true);
            };

            Controls.Add(headerPanel);
            Controls.Add(audioBadge);
            Controls.Add(guardBadge);
            Controls.Add(sleepButton);
            Controls.Add(reportButton);
            Controls.Add(muteToggleButton);

            RestoreOrSnapPosition();
            ApplyLocalization();
            RefreshAudioStatus(true);

            AppText.LanguageChanged += OnLanguageChanged;

            pollTimer = new System.Windows.Forms.Timer { Interval = 1200 };
            pollTimer.Tick += (s, e) =>
            {
                if (Visible) RefreshAudioStatus(false);
            };
            pollTimer.Start();
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        public void SyncTopMostFromSettings()
        {
            TopMost = settings.WidgetTopMost;
            UpdatePinVisual();
        }

        public void SnapToBottomRight()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Right - Width - 16, wa.Bottom - Height - 16);
            settings.WidgetX = Location.X;
            settings.WidgetY = Location.Y;
            settings.Save();
        }

        private void RestoreOrSnapPosition()
        {
            if (settings.WidgetX >= 0 && settings.WidgetY >= 0)
            {
                var candidate = new Rectangle(settings.WidgetX, settings.WidgetY, Width, Height);
                foreach (Screen sc in Screen.AllScreens)
                {
                    if (sc.WorkingArea.IntersectsWith(candidate))
                    {
                        Location = new Point(settings.WidgetX, settings.WidgetY);
                        return;
                    }
                }
            }
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Right - Width - 16, wa.Bottom - Height - 16);
        }

        private void ToggleTopMost()
        {
            settings.WidgetTopMost = !settings.WidgetTopMost;
            TopMost = settings.WidgetTopMost;
            settings.Save();
            UpdatePinVisual();

            EventHandler h = TopMostChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        private void UpdatePinVisual()
        {
            pinButton.BackColor = TopMost ? Color.FromArgb(45, 78, 120) : Color.FromArgb(30, 41, 59);
            pinButton.ForeColor = TopMost ? Color.FromArgb(250, 204, 21) : Color.FromArgb(148, 163, 184);
        }

        private void HookDragEvents(Control ctrl)
        {
            ctrl.MouseDown += (s, e) =>
            {
                if (e.Button == MouseButtons.Left)
                {
                    isDragging = true;
                    dragStartCursor = Cursor.Position;
                    dragStartForm = Location;
                }
            };
            ctrl.MouseMove += (s, e) =>
            {
                if (isDragging)
                {
                    Point cur = Cursor.Position;
                    Location = new Point(
                        dragStartForm.X + (cur.X - dragStartCursor.X),
                        dragStartForm.Y + (cur.Y - dragStartCursor.Y));
                }
            };
            ctrl.MouseUp += (s, e) =>
            {
                if (isDragging)
                {
                    isDragging = false;
                    settings.WidgetX = Location.X;
                    settings.WidgetY = Location.Y;
                    settings.Save();
                }
            };
            ctrl.DoubleClick += (s, e) => SnapToBottomRight();
        }

        private static Button CreateMiniHeaderButton(Point location, Size size)
        {
            var btn = new Button
            {
                Location = location,
                Size = size,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(30, 41, 59),
                ForeColor = Color.FromArgb(226, 232, 240),
                Font = new Font("Microsoft JhengHei UI", 8f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                TabStop = false
            };
            btn.FlatAppearance.BorderSize = 1;
            btn.FlatAppearance.BorderColor = Color.FromArgb(51, 65, 85);
            return btn;
        }

        private void OnLanguageChanged(object sender, EventArgs e)
        {
            ApplyLocalization();
            RefreshAudioStatus(true);
        }

        private void ApplyLocalization()
        {
            titleLabel.Text = "🌙 " + AppText.Get("AppTitle");
            langButton.Text = AppText.Get("LangToggleShort");
            guardBadge.Text = AppText.Get(autoReoffEnabled ? "WidgetGuardOn" : "WidgetGuardOff");
            sleepButton.Text = AppText.Get("WidgetBtnSleep");
            reportButton.Text = AppText.Get("WidgetBtnReport");

            tip.SetToolTip(langButton, AppText.Get("WidgetLangTip"));
            tip.SetToolTip(pinButton, AppText.Get("WidgetPinTip"));
            tip.SetToolTip(hideButton, AppText.Get("WidgetHideTip"));
            tip.SetToolTip(headerPanel, AppText.Get("WidgetDragHint"));
            tip.SetToolTip(titleLabel, AppText.Get("WidgetDragHint"));
            UpdatePinVisual();
        }

        public void RefreshAudioStatus(bool forceUpdate)
        {
            bool muted;
            if (!AudioController.TryGetDefaultMuteState(out muted))
            {
                return;
            }
            if (!forceUpdate && lastMutedState.HasValue && lastMutedState.Value == muted)
            {
                return;
            }
            lastMutedState = muted;

            if (muted)
            {
                audioBadge.Text = AppText.Get("WidgetAudioMuted");
                audioBadge.ForeColor = Color.FromArgb(74, 222, 128);
                muteToggleButton.Text = AppText.Get("WidgetBtnUnmute");
            }
            else
            {
                audioBadge.Text = AppText.Get("WidgetAudioOn");
                audioBadge.ForeColor = Color.FromArgb(147, 197, 253);
                muteToggleButton.Text = AppText.Get("WidgetBtnMute");
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(Color.FromArgb(59, 77, 128), 1f))
            {
                e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                AppText.LanguageChanged -= OnLanguageChanged;
                if (pollTimer != null)
                {
                    pollTimer.Stop();
                    pollTimer.Dispose();
                }
                tip.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class WakeAnalysisForm : Form
    {
        private readonly string logDir;
        private readonly ComboBox filterBox;
        private readonly Button refreshBtn;
        private readonly Button copyBtn;
        private readonly Button openLogsBtn;
        private readonly Button langBtn;

        private readonly Label[] kpiTitleLabels = new Label[4];
        private readonly Label[] kpiValueLabels = new Label[4];

        private readonly SplitContainer splitContainer;
        private readonly ListView eventListView;
        private readonly TabControl detailTabs;
        private readonly TabPage reportTab;
        private readonly TabPage detailTab;
        private readonly TextBox reportTextBox;
        private readonly TextBox rawTextBox;

        private WakeAnalysisSummary currentSummary;
        private bool isLoading;
        private bool suppressFilterEvents;

        public WakeAnalysisForm(string logDir)
        {
            this.logDir = logDir;

            ClientSize = new Size(980, 680);
            MinimumSize = new Size(780, 520);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(15, 23, 42);
            ForeColor = Color.FromArgb(226, 232, 240);
            Font = new Font("Microsoft JhengHei UI", 9f);
            ShowInTaskbar = true;

            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
            }

            // 頂部工具列
            var topBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 46,
                BackColor = Color.FromArgb(22, 31, 54),
                Padding = new Padding(12, 8, 12, 8)
            };

            filterBox = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new Point(12, 10),
                Width = 220,
                BackColor = Color.FromArgb(30, 41, 59),
                ForeColor = Color.FromArgb(248, 250, 252)
            };
            filterBox.SelectedIndexChanged += (s, e) =>
            {
                if (!suppressFilterEvents) PopulateList();
            };

            refreshBtn = CreateToolButton(new Point(244, 8), 116);
            refreshBtn.Click += (s, e) => ReloadDataAsync();

            copyBtn = CreateToolButton(new Point(368, 8), 136);
            copyBtn.Click += (s, e) => CopyReportToClipboard();

            openLogsBtn = CreateToolButton(new Point(512, 8), 120);
            openLogsBtn.Click += (s, e) => OpenLogDir();

            langBtn = CreateToolButton(new Point(844, 8), 120);
            langBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            langBtn.Click += (s, e) => AppText.ToggleLanguage();

            topBar.Controls.Add(filterBox);
            topBar.Controls.Add(refreshBtn);
            topBar.Controls.Add(copyBtn);
            topBar.Controls.Add(openLogsBtn);
            topBar.Controls.Add(langBtn);

            // 四格 KPI 統計卡片
            var kpiStrip = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 76,
                ColumnCount = 4,
                RowCount = 1,
                BackColor = Color.FromArgb(15, 23, 42),
                Padding = new Padding(10, 8, 10, 6)
            };
            for (int i = 0; i < 4; i++)
            {
                kpiStrip.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
                Panel card = CreateKpiCard(i);
                kpiStrip.Controls.Add(card, i, 0);
            }

            // 中下分隔區：列表 + 詳細分析分頁（MinSize 與 SplitterDistance 延後至 OnLoad 套用，避免建構期小尺寸拋出例外）
            splitContainer = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                BackColor = Color.FromArgb(30, 41, 59)
            };

            eventListView = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = false,
                MultiSelect = false,
                HideSelection = false,
                BackColor = Color.FromArgb(17, 24, 39),
                ForeColor = Color.FromArgb(226, 232, 240),
                BorderStyle = BorderStyle.None
            };
            for (int c = 0; c < 6; c++)
            {
                eventListView.Columns.Add(string.Empty);
            }
            eventListView.Columns[0].Width = 152;
            eventListView.Columns[1].Width = 110;
            eventListView.Columns[2].Width = 112;
            eventListView.Columns[3].Width = 200;
            eventListView.Columns[4].Width = 170;
            eventListView.Columns[5].Width = 210;
            eventListView.SelectedIndexChanged += OnEventSelected;
            splitContainer.Panel1.Controls.Add(eventListView);

            detailTabs = new TabControl
            {
                Dock = DockStyle.Fill
            };

            reportTab = new TabPage { BackColor = Color.FromArgb(18, 24, 42), Padding = new Padding(8) };
            detailTab = new TabPage { BackColor = Color.FromArgb(18, 24, 42), Padding = new Padding(8) };

            reportTextBox = CreateViewerTextBox(true);
            rawTextBox = CreateViewerTextBox(false);

            reportTab.Controls.Add(reportTextBox);
            detailTab.Controls.Add(rawTextBox);
            detailTabs.TabPages.Add(reportTab);
            detailTabs.TabPages.Add(detailTab);
            splitContainer.Panel2.Controls.Add(detailTabs);

            // 加入順序（Dock Fill 放最前）
            Controls.Add(splitContainer);
            Controls.Add(kpiStrip);
            Controls.Add(topBar);

            AppText.LanguageChanged += OnLanguageChanged;
            ApplyLocalization();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            ApplySafeSplitLayout();
        }

        private void ApplySafeSplitLayout()
        {
            int h = splitContainer.ClientSize.Height;
            if (h <= 0) h = splitContainer.Height;
            if (h < 120) return;

            int usable = h - splitContainer.SplitterWidth;
            int p1Min = Math.Min(120, Math.Max(40, usable / 4));
            int p2Min = Math.Min(160, Math.Max(40, usable / 3));
            if (p1Min + p2Min >= usable)
            {
                p1Min = Math.Max(10, usable / 4);
                p2Min = Math.Max(10, usable / 4);
            }

            splitContainer.Panel1MinSize = p1Min;
            splitContainer.Panel2MinSize = p2Min;
            int desired = Math.Max(p1Min, Math.Min(usable - p2Min, (int)(h * 0.42)));
            splitContainer.SplitterDistance = desired;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ReloadDataAsync();
        }

        private Panel CreateKpiCard(int index)
        {
            var card = new Panel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(4, 0, 4, 0),
                BackColor = Color.FromArgb(24, 34, 58),
                Padding = new Padding(10, 6, 10, 6)
            };

            var title = new Label
            {
                Dock = DockStyle.Top,
                Height = 18,
                Font = new Font("Microsoft JhengHei UI", 8.5f),
                ForeColor = Color.FromArgb(148, 163, 184)
            };
            var value = new Label
            {
                Dock = DockStyle.Fill,
                Font = new Font("Microsoft JhengHei UI", 13.5f, FontStyle.Bold),
                ForeColor = index == 2
                    ? Color.FromArgb(251, 191, 36)
                    : (index == 3 ? Color.FromArgb(125, 211, 252) : Color.FromArgb(248, 250, 252)),
                Text = "-"
            };

            kpiTitleLabels[index] = title;
            kpiValueLabels[index] = value;
            card.Controls.Add(value);
            card.Controls.Add(title);
            return card;
        }

        private static Button CreateToolButton(Point location, int width)
        {
            return SleepCountdownForm.CreateActionButton(
                string.Empty,
                location,
                new Size(width, 28),
                Color.FromArgb(30, 41, 59));
        }

        private static TextBox CreateViewerTextBox(bool wordWrap)
        {
            return new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = wordWrap ? ScrollBars.Vertical : ScrollBars.Both,
                WordWrap = wordWrap,
                BorderStyle = BorderStyle.None,
                BackColor = Color.FromArgb(18, 24, 42),
                ForeColor = Color.FromArgb(226, 232, 240),
                Font = new Font(wordWrap ? "Microsoft JhengHei UI" : "Consolas", 9.5f)
            };
        }

        private void OnLanguageChanged(object sender, EventArgs e)
        {
            ApplyLocalization();
            RenderSummary();
        }

        private void ApplyLocalization()
        {
            Text = AppText.Get("RepTitle");
            refreshBtn.Text = AppText.Get("RepBtnRefresh");
            copyBtn.Text = AppText.Get("RepBtnCopy");
            openLogsBtn.Text = AppText.Get("RepBtnLogs");
            langBtn.Text = AppText.Get("RepBtnLang");

            kpiTitleLabels[0].Text = AppText.Get("RepKpiSessions");
            kpiTitleLabels[1].Text = AppText.Get("RepKpiHours");
            kpiTitleLabels[2].Text = AppText.Get("RepKpiAnomalies");
            kpiTitleLabels[3].Text = AppText.Get("RepKpiOsSleep");

            eventListView.Columns[0].Text = AppText.Get("RepColTime");
            eventListView.Columns[1].Text = AppText.Get("RepColSource");
            eventListView.Columns[2].Text = AppText.Get("RepColDuration");
            eventListView.Columns[3].Text = AppText.Get("RepColVerdict");
            eventListView.Columns[4].Text = AppText.Get("RepColTrigger");
            eventListView.Columns[5].Text = AppText.Get("RepColDetail");

            reportTab.Text = AppText.Get("RepTabReport");
            detailTab.Text = AppText.Get("RepTabRaw");

            int prevIdx = filterBox.SelectedIndex;
            suppressFilterEvents = true;
            try
            {
                filterBox.BeginUpdate();
                filterBox.Items.Clear();
                filterBox.Items.Add(AppText.Get("RepFilterAll"));
                filterBox.Items.Add(AppText.Get("RepFilterAnomaly"));
                filterBox.Items.Add(AppText.Get("RepFilterAutoReoff"));
                filterBox.Items.Add(AppText.Get("RepFilterOsSleep"));
                filterBox.SelectedIndex = (prevIdx >= 0 && prevIdx < 4) ? prevIdx : 0;
                filterBox.EndUpdate();
            }
            finally
            {
                suppressFilterEvents = false;
            }

            if (eventListView.SelectedItems.Count == 0)
            {
                rawTextBox.Text = AppText.Get("RepSelectHint");
            }
        }

        public void ReloadDataAsync()
        {
            if (isLoading) return;
            isLoading = true;
            refreshBtn.Enabled = false;
            reportTextBox.Text = AppText.Get("RepLoading");

            ThreadPool.QueueUserWorkItem(delegate
            {
                WakeAnalysisSummary result = WakeReportAnalyzer.Analyze(logDir, 30);
                if (!IsDisposed && IsHandleCreated)
                {
                    try
                    {
                        BeginInvoke((Action)delegate
                        {
                            if (IsDisposed) return;
                            currentSummary = result;
                            isLoading = false;
                            refreshBtn.Enabled = true;
                            RenderSummary();
                        });
                    }
                    catch
                    {
                    }
                }
            });
        }

        private void RenderSummary()
        {
            if (currentSummary == null) return;
            bool en = AppText.IsEnglish;

            kpiValueLabels[0].Text = (currentSummary.SleepModeSessions + currentSummary.OsSystemSleepCount).ToString();
            kpiValueLabels[1].Text = WakeReportAnalyzer.FormatDuration(currentSummary.TotalSleepModeOffSec + currentSummary.TotalOsSleepSec, en);
            kpiValueLabels[2].Text = string.Format("{0} ({1} {2})",
                currentSummary.TotalAnomaliesAndIntercepts,
                en ? "Auto:" : "重關:",
                currentSummary.TotalAutoReoffProtected);
            kpiValueLabels[3].Text = currentSummary.OsSystemSleepCount.ToString();

            reportTextBox.Text = WakeReportAnalyzer.BuildAnalysisText(currentSummary, en);
            PopulateList();
        }

        private void PopulateList()
        {
            eventListView.BeginUpdate();
            eventListView.Items.Clear();

            if (currentSummary != null)
            {
                bool en = AppText.IsEnglish;
                int filter = filterBox.SelectedIndex;

                foreach (SleepWakeRecord r in currentSummary.AllRecords)
                {
                    if (filter == 1 && (r.Category == WakeCategory.HumanOperation || r.Category == WakeCategory.OsSystemSleep))
                    {
                        continue;
                    }
                    if (filter == 2 &&
                        r.Category != WakeCategory.MouseJitterAutoReoff &&
                        r.Category != WakeCategory.ZeroDeltaAutoReoff &&
                        r.Category != WakeCategory.MinorBumpAutoReoff &&
                        r.Category != WakeCategory.ZeroHidAutoReoff)
                    {
                        continue;
                    }
                    if (filter == 3 && r.Source != WakeRecordSource.WindowsSystemSleep)
                    {
                        continue;
                    }

                    string srcLabel = r.Source == WakeRecordSource.WindowsSystemSleep
                        ? (en ? "Windows S3" : "系統 S3 睡眠")
                        : (en ? "SleepMode" : "睡覺模式");
                    string note = !string.IsNullOrEmpty(r.ReoffGuardNote)
                        ? r.ReoffGuardNote
                        : (!string.IsNullOrEmpty(r.SourceCallerOrWakeSource)
                            ? ((en ? "Caller: " : "觸發: ") + r.SourceCallerOrWakeSource)
                            : r.ForegroundAtT0);

                    var item = new ListViewItem(r.EventTime.ToString("yyyy-MM-dd HH:mm:ss"));
                    item.SubItems.Add(srcLabel);
                    item.SubItems.Add(WakeReportAnalyzer.FormatDuration(r.DurationSec, en));
                    item.SubItems.Add(WakeReportAnalyzer.GetCategoryDisplayName(r.Category, en));
                    item.SubItems.Add(r.TriggerSummary ?? string.Empty);
                    item.SubItems.Add(note ?? string.Empty);
                    item.Tag = r;
                    item.BackColor = ResolveRowColor(r.Category);
                    item.ForeColor = Color.FromArgb(241, 245, 249);
                    eventListView.Items.Add(item);
                }
            }

            eventListView.EndUpdate();

            if (eventListView.Items.Count > 0)
            {
                eventListView.Items[0].Selected = true;
            }
            else
            {
                rawTextBox.Text = AppText.Get("RepSelectHint");
            }
        }

        private static Color ResolveRowColor(WakeCategory cat)
        {
            switch (cat)
            {
                case WakeCategory.HumanOperation:
                    return Color.FromArgb(17, 36, 32);
                case WakeCategory.MouseJitterAutoReoff:
                case WakeCategory.ZeroDeltaAutoReoff:
                case WakeCategory.MinorBumpAutoReoff:
                case WakeCategory.ZeroHidAutoReoff:
                case WakeCategory.GuardCancelledByUser:
                    return Color.FromArgb(44, 34, 15);
                case WakeCategory.MouseJitterUnprotected:
                case WakeCategory.ZeroDeltaHidWake:
                case WakeCategory.MinorBumpUnprotected:
                case WakeCategory.ZeroHidWake:
                case WakeCategory.AutoReoffAborted:
                case WakeCategory.LimitStopped:
                case WakeCategory.TimeoutError:
                    return Color.FromArgb(52, 22, 27);
                case WakeCategory.OsSystemSleep:
                    return Color.FromArgb(18, 37, 63);
                default:
                    return Color.FromArgb(17, 24, 39);
            }
        }

        private void OnEventSelected(object sender, EventArgs e)
        {
            if (eventListView.SelectedItems.Count == 0)
            {
                rawTextBox.Text = AppText.Get("RepSelectHint");
                return;
            }
            var rec = eventListView.SelectedItems[0].Tag as SleepWakeRecord;
            if (rec == null) return;

            rawTextBox.Text = rec.RawText;
        }

        private void CopyReportToClipboard()
        {
            if (string.IsNullOrEmpty(reportTextBox.Text)) return;
            try
            {
                Clipboard.SetText(reportTextBox.Text);
                copyBtn.Text = AppText.Get("RepBtnCopied");
                var resetTimer = new System.Windows.Forms.Timer { Interval = 1600 };
                resetTimer.Tick += (s, e) =>
                {
                    resetTimer.Stop();
                    resetTimer.Dispose();
                    if (!IsDisposed) copyBtn.Text = AppText.Get("RepBtnCopy");
                };
                resetTimer.Start();
            }
            catch
            {
            }
        }

        private void OpenLogDir()
        {
            try
            {
                System.IO.Directory.CreateDirectory(logDir);
                System.Diagnostics.Process.Start("explorer.exe", logDir);
            }
            catch
            {
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                AppText.LanguageChanged -= OnLanguageChanged;
            }
            base.Dispose(disposing);
        }
    }
}
