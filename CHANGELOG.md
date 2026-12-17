# 改版紀錄 (Changelog)

本文件記錄「睡覺模式 (SleepMode)」小程式之版本迭代與功能變更。

---

## [v1.6.0] - 2026-12-05

### Added（多層次異常喚醒防護與殘留脈衝寬限）
- **新增「零位移 `(0, 0) px` HID 脈衝」自動重關防護（`ReoffTriggerKind.ZeroDeltaHidWake`）**：
  - 根據 2026-11～2026-12 共 34 筆現場 Log 實證，4 筆 `(0, 0) px` 亮屏事件（11/19 `07:51:19`、11/19 `15:48:06`、12/04 `08:19:09`、12/04 `20:39:03`）皆為無按鍵且亮屏後完全無後續操作的異常脈衝喚醒（與 `1 px` 微抖同樣呈現亮屏前 `422~438 ms` 訊號特徵）。
  - `WakeForensics.EvaluateWakeForReoff` 現對 `InputChangedSinceBaseline && ManhattanDelta == 0 && 無按鍵` 啟動預設 **`4000 ms` 複核倒數**；若為真實鍵盤輕按喚醒（如 11/20 `08:56:00` 案例），使用者隨即移動滑鼠或再按鍵即自動取消並保持亮屏；可透過 `--no-zero-delta-reoff` 停用。
- **新增「輕微碰觸（`11~50 px`）」自動重關防護（`ReoffTriggerKind.MinorMouseBump`）**：
  - 針對如 12/04 `07:45:24`（`40 px` 位移、亮屏後完全無後續操作、35 秒後需手動重關）之桌面／滑鼠誤碰情境，啟動預設 **`5000 ms` 複核倒數**；真實操作（如 11/19 `09:00:37` 移動 `20 px` 後隨即滑動）會在複核視窗內立即取消。
  - 新增命令列參數 `--reoff-bump <px>`（預設 `50`，範圍 `0~200`，設 `0` 停用）與 `--no-bump-reoff`。
- **新增亮屏初期 `350 ms` 零位移殘留脈衝寬限（`ReoffActivityWatcher`）**：
  - 修復 11/18 `04:09:03`（`1 px` 微抖後於 `0.1s` 因 HID 管線補送一筆游標零位移封包、無按鍵卻遭誤判取消重關）的缺陷。
  - 於亮屏初期 `350 ms` 內若無任何按鍵按下且游標未位移，自動忽略殘留零位移 tick 並記錄於 `SuppressedEchoCount`；任何實際按鍵、`> 10 px` 位移或超過 `350 ms` 的滾輪／短按鍵仍即時取消重關。

### Fixed（零延遲優先重關、繁中 WNP 雜訊過濾與分析引擎校準）
- **零延遲「先關螢幕、背景寫日誌」架構（修復 11/25 `13:52:22` `[AUTO_RE_OFF_ABORTED]` 延遲中斷缺陷）**：
  - 舊版於複核 3 秒結束後先等待背景查詢 12 個 Windows `EventLog` 頻道（在 Modern Standby / WNP 通知暴增時耗時逾 `3.4` 秒）才送出關螢幕命令，導致重關被延後中斷且與已寫入的報告文字矛盾。
  - `WakeMonitorSession` 改採 FIFO 序列背景佇列（`EnqueueLogWork` / `DrainLogWorkQueue`）：複核結束後先快照現場資料並排入背景佇列（含尾端 `[AUTO_RE_OFF]` 標記），**立即**於 UI 執行緒執行 `DisplayController.TurnOffMonitors(PrepareAutoReoffCycleImmediate)`，徹底消除 EventLog 查詢延遲造成的競態中斷。
- **修復繁體中文 Windows 推播通知（WNP）心跳過濾失效**：
  - `WakeForensics.TryFormatRelevantEvent` 原僅比對英文 `"received command: PNG"` 導致繁中環境 `PushNotification PNG心跳=0` 且大量 `1223/1267/1225/1268/1257` 原始封包洗版 `[4]` 區塊。
  - 改為跨語系過濾 `1257`（TLS 交涉）、`1267/1268`（十六進位原始複本）及 `1223/1225` 的 `PNG/CNT/ATH/BND/PUT/ACK/VER` 傳輸命令，保留 `1010`/`1318`/`1225 NFY`/`1025` 等實質通知與電源事件。
- **升級內建分析引擎與報告中心（`WakeAnalyzer.cs`、`DashboardForms.cs`、`Localization.cs`）**：
  - 新增 `ZeroDeltaAutoReoff`、`ZeroDeltaHidWake`、`MinorBumpAutoReoff`、`MinorBumpUnprotected`、`AutoReoffAborted` 分類，正確識別歷史 `0 px` 脈衝與 `11~50 px` 輕碰異常。
  - 支援解析 `[AUTO_RE_OFF_ABORTED]` 獨立行並回溯標記對應報告（不再將被中斷的 11/25 紀錄誤算為重關成功），並改依 `[AUTO_RE_OFF_ARM` 實證精準計算 `TotalReclaimedStandbySec` 實際挽回待機時間。
  - 新增初期殘留脈衝取消（`IsSuspectedEchoCancel`）與 Modern Standby `Kernel-Power (507)` 偵測提示，擴充 `--test-wake-log` 內建自檢至 14 項判定與寬限斷言。
- 更新組件版本為 `1.6.0.0`。

### Backup & Affected Files（備份與異動檔案）
- 改版前已完整備份 `v1.5.2` 全數 9 個檔案至 `backups\v1.5.2\`。
- 本次異動：`SleepMode.cs`、`WakeAnalyzer.cs`、`Localization.cs`、`DashboardForms.cs`、`CHANGELOG.md`、`PROJECT_HISTORY.md`、重新編譯 `睡覺模式.exe`（`175,616 bytes`，`FileVersion=1.6.0.0`）。

### Verification（測試驗證）
- 已先行結束舊版 `v1.5.2` 常駐程序（`PID 37824`）並以 `build.ps1` 零錯誤、零警告編譯完成（`175,616 bytes`，`FileVersion=1.6.0.0`）。
- `--status` / `--mute-only`（`2/2`）/ `--unmute`（`2/2`）回歸通過，恢復初始 `STATUS muted=false`。
- `--test-wake-log`（預設日誌與獨立暫存目錄）皆通過：`powerEventSeen=True`、`displayState=1`、`inaccessibleChannels=0`、`logDirWritable=True`、`reoffSelfCheck=True`（14 項自檢全數通過）、`analyzerOk=True`（`parsedSessions=34`、`osSleeps=1`、`autoReoffs=4`、`anomalies=11`）、`i18nOk=True`、`uiSmokeOk=True`。
- 6 組 `--dry-run`（含 `--no-zero-delta-reoff`、`--reoff-bump 30`、`--no-bump-reoff`、`--report` `parsedRecords=35`）、`--help` / `--help --lang en`、7 組無效參數（Exit Code `1`）與常駐單執行個體喚出訊號驗證全數通過；`settings.ini`（`85 bytes`）與兩份實證日誌（`202,672 bytes`、`58,365 bytes`）均完好無損。

---

## [v1.5.2] - 2026-11-18

### Changed（系統匣小圖示雙擊操作調整）
- **系統匣圖示（`SleepTrayContext.trayIcon`）改為左鍵「點 2 下」開啟睡覺模式**：
  - 將 `trayIcon.MouseClick` 左鍵切換小卡片事件調整為 `trayIcon.MouseDoubleClick`（左鍵雙擊）直接呼叫 `TriggerSleepMode()` 進入睡覺模式（靜音 ＋ 5 秒穩定倒數關螢幕）。
  - 完整維持右鍵功能表（仍可透過右鍵選單執行「顯示／隱藏右下角控制小卡片」、開啟分析報告、切換語言、調整靜音等所有功能）。
- **更新中／英托盤提示文字（`Localization.cs`：`TrayTooltip`）**：改為明確提示「點 2 下進入睡覺模式／右鍵開啟選單」。
- 更新組件版本為 `1.5.2.0`。

### Backup & Affected Files（備份與異動檔案）
- 改版前已完整備份 `v1.5.1` 所有檔案至 `backups\v1.5.1\`。
- 本次異動：`SleepMode.cs`、`Localization.cs`、`CHANGELOG.md`、重新編譯 `睡覺模式.exe`（`165,888 bytes`，`FileVersion=1.5.2.0`）。

### Verification（測試驗證）
- 已結束舊版 `v1.5.1` 常駐執行個體（`PID 110552`）並以 `build.ps1` 零錯誤、零警告編譯成功（`165,888 bytes`，`FileVersion=1.5.2.0`）。
- `--status` / `--mute-only` / `--unmute`、`--test-wake-log`（`powerEventSeen=True`、`reoffSelfCheck=True`、`analyzerOk=True`、`i18nOk=True`、`uiSmokeOk=True`）、`--dry-run`（`tray` / `report` / `sleep`）、`--help --lang en`、無效參數（`--bad-flag` Exit Code `1`）與預設啟動／重複啟動訊號檢查全部通過，結束恢復 `STATUS muted=false` 且既有 `wake-events-2026-11.log`（`75,769 bytes`）未受影響。

---

## [v1.5.1] - 2026-11-18

### Fixed（修正開啟「紀錄分析」視窗時之 `SplitContainer` 例外閃退）
- **根因修復（`DashboardForms.cs`：`WakeAnalysisForm`）**：
  - 修正 `WakeAnalysisForm` 建構函式在 `SplitContainer` 尚未加入視窗、高度仍為預設 `100 px` 時就設定 `SplitterDistance = 235`、`Panel1MinSize = 140`、`Panel2MinSize = 180`，導致拋出 `System.InvalidOperationException: SplitterDistance 必須介於 Panel1MinSize 和 Width - Panel2MinSize 之間` 的問題。
  - 改將 `splitContainer` 的 `Panel1MinSize`、`Panel2MinSize` 與 `SplitterDistance` 延後至表單完成排版後於 `OnLoad` 呼叫 `ApplySafeSplitLayout()` 動態夾限計算，確保在任何螢幕解析度或 Windows DPI 縮放比例下皆不會拋出例外。
- **分析介面與例外防護強化**：
  - `WakeAnalysisForm` 切換語系重填篩選下拉選單時以 `suppressFilterEvents` 避免重複觸發重繪；區分綜合報告區（`WordWrap = true` 自動換行）與單筆原始 Log 區（`WordWrap = false` 保留對齊格式）。
  - `Program.Main` 加入 `Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException)` 與 `Application.ThreadException` 防護，避免使用者介面發生未預期錯誤時跳出 JIT 除錯堆疊視窗。
  - `--test-wake-log` 新增 `uiSmokeOk` 實機冒煙驗證，實際建構並顯示 `WakeAnalysisForm`（含 `OnLoad` 與中／英雙語即時切換）與 `MiniControlWidgetForm`。

### Backup & Affected Files（備份與異動檔案）
- 改版前已完整備份 `v1.5.0` 所有檔案至 `backups\v1.5.0\`。
- 本次異動：`DashboardForms.cs`、`SleepMode.cs`、`CHANGELOG.md`、重新編譯 `睡覺模式.exe`（`165,888 bytes`，`FileVersion=1.5.1.0`）。

### Verification（測試驗證）
- 已先行結束鎖住檔案的舊版 `v1.5.0` 執行個體（`PID 105164`），並以 `build.ps1` 零錯誤、零警告編譯產出 `睡覺模式.exe`（`165,888 bytes`，`FileVersion=1.5.1.0`）。
- `--test-wake-log` 通過所有自我診斷，確認 `powerEventSeen=True`、`logDirWritable=True`、`reoffSelfCheck=True`、`analyzerOk=True`（`parsedSessions=11`、`osSleeps=1`、`autoReoffs=1`）、`i18nOk=True` 及 **`uiSmokeOk=True`**。
- `--status` / `--mute-only` / `--unmute`、各項 `--dry-run`（`tray` / `report` `parsedRecords=12` / `sleep`）、`--help --lang en`、無效參數（`--bad-flag` Exit Code `1`）與預設啟動／重複啟動訊號檢查全部通過，結束後確認 `STATUS muted=false` 與 `wake-events-2026-11.log`（`75,769 bytes`）完好。

---

## [v1.5.0] - 2026-11-18

### Added（右下角常駐小卡片、中／英雙語即時切換、內建喚醒／睡眠分析報告中心）
- **預設常駐右下角系統匣 ＋ 桌面極簡懸浮控制小卡片（`MiniControlWidgetForm`）**：
  - 直接雙擊 `睡覺模式.exe` 即常駐顯示於螢幕右下角（工作區邊緣對齊）並同步顯示右下角系統匣圖示；重複開啟程式時透過 `Local\BenSleepModeShowWidgetEvent` 喚出小卡片而不跳阻塞視窗。
  - 小卡片提供一鍵進入睡覺模式、開啟分析報告、快速切換系統靜音、即時 `中 / EN` 語言切換、`📌` 置頂鎖定與 `—` 縮小隱藏至系統匣，亦支援拖曳移動位置與雙擊標題列歸位，並於 `settings.ini` 自動記憶偏好。
  - 進入睡覺模式倒數與關螢幕期間自動隱藏小卡片，待喚醒結束監聽（`WakeMonitorSession.CycleEnded`）或取消倒數後自動恢復，避免與倒數 HUD／`ReoffGuardForm` 畫面重疊。
  - 系統匣右鍵選單亦新增「顯示／隱藏右下角控制小卡片」、「小卡片置頂顯示」、「語言 / Language」子選單與選用性「開機自動常駐於右下角」（寫入目前使用者 `HKCU\...\Run\BenSleepMode`，預設關閉）。
- **完整中／英文雙語即時切換（`Localization.cs`：`AppText` / `AppSettings`）**：
  - 統一管理繁體中文（`zh-TW`）與英文（`en-US`）介面詞庫；點擊 `中/EN` 按鈕或透過系統匣／分析視窗切換時，即時更新懸浮小卡片、系統匣右鍵選單、倒數 HUD、微抖守護 HUD 與分析報告視窗。
  - 支援命令列參數 `--lang <zh|en>`（含 `--help --lang en`）。
- **內建喚醒／睡眠紀錄與綜合分析報告視窗（`WakeAnalyzer.cs` ＋ `WakeAnalysisForm`）**：
  - `WakeReportAnalyzer` 同時讀取所有 `logs\wake-events-*.log` 睡覺模式現場實證（支援 `[睡覺模式 喚醒現場實證]`、`[微抖守護]`、`[TIMEOUT]`）與近 30 天 Windows `System` 事件紀錄之 `Power-Troubleshooter (1)` 及 `Kernel-Power (187)` 系統級 `S3` 睡眠紀錄。
  - 自動計算並呈現 4 項 KPI 總覽（總次數、累計待機時數、異常／自動重關攔截次數、系統 `S3` 深睡次數）、色彩區分之事件明細清單、5 段中／英雙語診斷報告（整體統計、異常與守護挽回時數明細、Windows `S3` 睡眠紀錄、常見待機背景行程統計、具體改善建議），以及單筆原始現場實證檢視與「複製分析報告」功能。

### Changed（命令列相容保留與模組化建置）
- 新增命令列參數 `--sleep` / `--sleep-now`（保留原單次靜音關螢幕並退出之捷徑模式）、`--report`（直接開啟分析報告視窗）、`--no-widget`（常駐模式僅保留系統匣圖示）、`--lang <zh|en>`。
- 修正 `TryParseArgs` 解析 `--help` 後不再提早跳出，使 `--help --lang en` 可正常切換語言。
- 依功能拆分為 [SleepMode.cs](SleepMode.cs)、[Localization.cs](Localization.cs)、[WakeAnalyzer.cs](WakeAnalyzer.cs) 與 [DashboardForms.cs](DashboardForms.cs) 並更新 `build.ps1`；組件版本升級至 `1.5.0.0`。

### Backup & Affected Files（備份與異動檔案）
- 改版前已完整備份 `v1.4.0` 之 `build.ps1`、`CHANGELOG.md`、`SleepMode.cs` 與 `睡覺模式.exe` 至 `backups\v1.4.0\`。
- 本次新增／異動：`Localization.cs`、`WakeAnalyzer.cs`、`DashboardForms.cs`、`SleepMode.cs`、`build.ps1`、`CHANGELOG.md`、重新編譯 `睡覺模式.exe`（`164,352 bytes`，`FileVersion=1.5.0.0`）。

### Verification（測試驗證）
- 以 `build.ps1`（`csc.exe`）零錯誤、零警告編譯成功（`164,352 bytes`，`FileVersion=1.5.0.0`）。
- `--status` / `--mute-only`（`MUTED endpoints=2/2`）/ `--unmute`（`UNMUTED endpoints=2/2`）回歸切換正常，結束恢復 `STATUS muted=false`。
- `--test-wake-log` 預設目錄及 `--log-dir` 暫存目錄皆通過（`powerEventSeen=True`、`displayState=1`、`inaccessibleChannels=0`、`logDirWritable=True`、`reoffSelfCheck=True`、`analyzerOk=True`、`parsedSessions=11`、`osSleeps=1`、`autoReoffs=1`、`i18nOk=True`）。
- `--dry-run` 涵蓋預設常駐（`tray`）、`--no-widget --lang en`、`--report`（`parsedRecords=12`）與 `--sleep` 搭配 `--delay`、`--no-ui`、`--no-wake-log`、`--no-auto-reoff`、`--reoff-delay`、`--reoff-jitter` 皆回傳 Exit Code `0`。
- `--help` 與 `--help --lang en` 雙語說明皆正確輸出（Exit Code `0`）；無效參數 `--bad-flag`、`--lang fr`、`--reoff-delay 100`、`--reoff-jitter 200`、`--log-dir` 皆正確回傳 Exit Code `1`。
- 實機啟動預設模式（右下角小卡片 + 系統匣）與重複開啟第二個執行個體驗證存活與喚出訊號通過；`--report` 分析視窗啟動後可正常關閉退出；既有 `logs\wake-events-2026-11.log`（`75,769 bytes`）未受任何測試影響。

---

## [v1.4.0] - 2026-11-17

### Added（路線 B：微抖亮屏自動重關螢幕守護 Auto Re-off Guard）
- 新增 `WakeForensics.EvaluateWakeForReoff` 與 `ReoffTriggerKind` 誤喚醒評估邏輯：
  - 針對「**滑鼠微抖誤觸**」（有 `HID` 輸入變更且總曼哈頓位移介於 `1 ~ 10 px` 之間、無任何按鍵按下）與「**無輸入誤亮屏**」（`!InputChangedSinceBaseline` 且無按鍵按下）自動觸發複核；
  - 保留「零位移鍵盤輕按或滾輪喚醒」（位移 `0 px` 但 `LastInputTick` 變動）與「明顯人為移動」（位移 `> 10 px`）立即放行，避免誤關正常操作。
- 新增 `ReoffActivityWatcher` 與無搶焦點提示窗 `ReoffGuardForm`（採用 `ShowWithoutActivation` + `WS_EX_NOACTIVATE`）：
  - 在 `WakeMonitorSession` 新增 `VerifyingReoff` 與 `ExecutingReoff` 狀態：偵測到疑似微抖／無輸入亮屏後，啟動預設 `3000 ms` 複核視窗（每秒整數倒數顯示，支援 `--no-ui` 背景靜默檢查）；
  - 若期間使用者明顯移動滑鼠（累積位移 `> 10 px`）、點擊按鍵／滾輪或按下「保持亮屏 (取消)」，即立即取消重關並保留亮屏；
  - 若全程無人操作，於非同步寫入完整現場實證與 `微抖守護` 判決至 `logs\wake-events-YYYY-MM.log` 後，自動送出 `SC_MONITORPOWER(MONITOR_OFF)` 重新關閉螢幕並恢復 `MonitoringOff` 待機監聽。
- 新增防無限閃爍雙重安全上限：連續快速誤喚（關屏 `< 60 秒`）達 `3` 次（`MaxRapidStreak = 3`）或單次待機累計重關達 `10` 次（`MaxTotalPerSession = 10`）時，自動停止重試並保留亮屏與紀錄原因。
- 新增命令列參數（並於 `--help` 與系統匣 `SleepTrayContext` 整合傳遞）：
  - `--no-auto-reoff`：停用微抖自動重關守護，僅保留 `v1.3.0` 被動紀錄 Log 行為。
  - `--reoff-delay <毫秒>` / `--reoff-delay=<毫秒>`：自訂複核等待時間（預設 `3000 ms`，範圍 `500 ~ 30000 ms`）。
  - `--reoff-jitter <像素>` / `--reoff-jitter=<像素>`：自訂微抖游標位移上限門檻（預設 `10 px`，範圍 `1 ~ 100 px`）。

### Changed（共用掃描重構與寫檔同步鎖）
- 抽離 `WakeForensics.ScanPressedKeys(bool stopAtFirst)` 共用 `GetAsyncKeyState` 掃描邏輯，供 `FormatPressedKeys()` 與新增之 `IsAnyInputKeyDown()` 複用。
- 在 `WakeForensics.AppendLog` 加入 `LogSync` 執行緒同步鎖定，並合併 `WakeMonitorSession` 報告寫入邏輯至共用的 `CaptureSnapshotAndWriteReportAsync`，確保多輪自動重關時日誌依時序寫入。
- `--test-wake-log` 內建執行 `VerifyAutoReoffEvaluator`（輸出 `reoffSelfCheck=True`）檢測誤喚評估與上限邏輯。
- 更新組件版本為 `1.4.0.0`。

### Backup & Affected Files（備份與異動檔案）
- 改版前已完整備份 `v1.3.0` 之 `build.ps1`、`CHANGELOG.md`、`SleepMode.cs` 與 `睡覺模式.exe` 至 `backups\v1.3.0\`。
- 本次異動：`SleepMode.cs`、`CHANGELOG.md`、重新編譯 `睡覺模式.exe`（`107,520 bytes`，`FileVersion=1.4.0.0`）。

### Verification（測試驗證）
- 以 `build.ps1`（`csc.exe`）編譯成功（Exit Code `0`，`107,520 bytes`，`FileVersion=1.4.0.0`）。
- `--status` / `--mute-only`（`MUTED endpoints=2/2`）/ `--unmute`（`UNMUTED endpoints=2/2`）回歸切換正常，測試結束恢復 `STATUS muted=false`。
- `--test-wake-log` 預設路徑及 `--log-dir` 暫存目錄皆通過（`powerEventSeen=True`、`displayState=1`、`inaccessibleChannels=0`、`logDirWritable=True`、`reoffSelfCheck=True`、`procCount=469`、`recentEvents=3`）。
- `--dry-run` 搭配 `--delay`、`--no-ui`、`--no-wake-log`、`--no-auto-reoff`、`--reoff-delay` 與 `--reoff-jitter` 組合皆回傳 Exit Code `0`。
- `--help` 與異常／超界參數（`--bad-flag`、`--reoff-delay 100`、`--reoff-delay 50000`、`--reoff-jitter 0`、`--reoff-jitter 101`、`--reoff-delay=`、`--log-dir`）分別回傳 Exit Code `0` 與 `1`。
- `--tray --reoff-delay 4000` 常駐啟動 `1500 ms` 穩定無異常後乾淨中止；既有 `logs\wake-events-2026-11.log`（`26,093 bytes`）未受任何測試影響。

---

## [v1.3.0] - 2026-11-15

### Added（免管理員權限「喚醒現場實證 Log」）
- 新增 `WakeMonitorWindow`（隱藏 `NativeWindow`）於背景被動訂閱 Windows 電源狀態廣播 `WM_POWERBROADCAST` / `PBT_POWERSETTINGCHANGE`（含 `GUID_CONSOLE_DISPLAY_STATE` `{6fe69556-704a-47a0-8f24-c28d936fda47}` 與 `GUID_SESSION_DISPLAY_STATUS` `{2b84c20e-ad23-4ddf-93db-05ffbd7efca5}`）及 `PBT_APM*` 電源事件。
- 新增 `WakeMonitorSession` 狀態機（`Idle` → `PendingOff` → `MonitoringOff` → `CollectingPostWake` → `Finished`）：
  - 在收到 `DisplayState = 0 (OFF)` 時記錄關屏基準（`LastInputTick`、游標座標、靜音狀態、前景視窗與當下執行中行程清單）。
  - 在螢幕點亮 `DisplayState = 1 (ON)` 的瞬間（`t0 = 0 ms`）立即快照比對 HID 輸入（`LastInputTick` 經過毫秒數與微調溢出相容、游標位移、`GetAsyncKeyState` 偵測當下按下之按鍵）、靜音狀態與 `Z-order` 前 8 名可見頂層視窗。
  - 亮屏後 `+2000 ms`（`t2`）於背景執行緒完成補抓（避免剛喚醒視窗／行程尚未就緒）並安全切回 UI 執行緒結束生命週期：彙整關屏起點至 `t2` 期間新增／剛啟動的行程（含 `QueryFullProcessImageName` 可執行檔完整路徑），以及查詢 12 個免管理員權限的 Windows Event Log 頻道在 `[-15s, +2s]` 時間窗內之事件（自動過濾 `PushNotification PNG 心跳`、`Microsoft-Windows-Store` 內部租約與 `AppModel` 重複雜訊）。
  - 將完整中文現場實證報告以 UTF-8 追加寫入程式同目錄 `logs\wake-events-YYYY-MM.log`（支援 `--log-dir <目錄>` 自訂路徑）。
- 新增命令列參數：
  - `--no-wake-log`：保留既有行為，關閉螢幕後不留駐背景等待喚醒，立即結束程式。
  - `--log-dir <目錄>` / `--log-dir=<目錄>`：自訂喚醒實證 Log 儲存目錄。
  - `--test-wake-log`：自我檢測電源通知監聽、前景／鍵鼠／行程擷取、12 頻道 `EventLogReader` 讀取與日誌目錄寫入權限（不關閉螢幕）。
- 系統匣右鍵選單（`SleepTrayContext`）新增「開啟喚醒紀錄資料夾 (logs)」，並整合背景待機監聽生命週期；單次執行完關屏後透過 `Local\BenSleepModeActionSingleton` 與 `Local\BenSleepModeWakeMonitorSingleton` / `Local\BenSleepModeWakeMonitorStopEvent` 協調，確保再次點擊「睡覺模式.exe」可平滑接手取代舊背景監聽，無須手動關閉程序。

### Changed（既有流程與建置相容調整）
- `DisplayController.TurnOffMonitors` 支援傳入前置回呼（於發送 `SC_MONITORPOWER` 前即註冊好 `WakeMonitorSession`），並改用訊息泵等待代替阻塞停頓，避免遺漏系統剛切回 `OFF` 的電源廣播。
- `build.ps1` 新增 `/r:System.Core.dll` 參照以支援 `System.Diagnostics.Eventing.Reader.EventLogReader` 查詢功能。
- 更新 `SleepMode.cs` 組件版本為 `1.3.0.0`。

### Backup & Affected Files（備份與異動檔案）
- 改版前已完整備份 `v1.2.0` 之 `build.ps1`、`CHANGELOG.md`、`SleepMode.cs` 與 `睡覺模式.exe` 至 `backups\v1.2.0\`。
- 本次異動：`SleepMode.cs`、`build.ps1`、`CHANGELOG.md`、重新編譯 `睡覺模式.exe`（`98,816 bytes`，`FileVersion=1.3.0.0`）。

### Verification（測試驗證）
- 以 `build.ps1`（`csc.exe`）編譯成功（Exit Code `0`，`98,816 bytes`，`FileVersion=1.3.0.0`）。
- `--status` / `--mute-only` / `--unmute` 循環驗證 `endpoints=2/2` 切換正常，結束後恢復 `muted=false`。
- `--test-wake-log` 預設目錄及 `--log-dir` 自訂暫存目錄皆通過（`powerEventSeen=True`、`displayState=1`、`inaccessibleChannels=0`、`logDirWritable=True`，`procCount=438`、`recentEvents=7`）。
- `--dry-run --delay 1200`、`--dry-run --no-ui --delay 1200`、`--dry-run --no-wake-log --delay=500` 皆正常退出（Exit Code `0`）且自動恢復未靜音。
- `--help` 與異常參數（`--bad-flag`、`--delay -1`、`--log-dir` 缺值）分別回傳 Exit Code `0` 與 `1`。
- `--tray` 啟動常駐 1500 ms 穩定無異常退出，確認系統匣運作正常後乾淨中止測試程序。

---

## [v1.2.0] - 2026-11-12

### Changed / Fixed（介面簡化與防閃爍修正）
- **移除閃爍的進度條，改為純粹穩定的秒數倒數顯示**：
  - 移除原本每 `50 ms` 重繪一次導致閃爍的 `progressPanel` 漸層倒數條及未使用的 `ProgressFraction`。
  - 在 [`SleepCountdownForm.UpdateLabels`](file:///e:/Google%E9%9B%B2%E7%AB%AF%E7%A1%AC%E7%A2%9F/Ben/Antigravity%20project/AI/%E7%9D%A1%E8%A6%BA%E6%A8%A1%E5%BC%8F/SleepMode.cs#L605) 中加入 `lastDisplayedSeconds` 與 `lastMovementState` 狀態比對，**僅在整數秒數變更（例如 `5` → `4` → `3`）或偵測到移動時才更新文字**，徹底消除介面重繪閃爍。
  - 調整提示視窗高度為 `340 x 134` 並放大秒數狀態字體（`11.5f Bold`，`將於 5 秒後關閉螢幕`），保留「立即關螢幕」與「取消 (Esc)」按鈕。
- **既有功能保留**：完整保留 5 秒穩定判斷、滑鼠移動延後重置、核心音訊靜音與所有 CLI 參數。
- **改版備份**：已於修改前將 `v1.1.0` 完整備份至 `backups\v1.1.0\`。

### 驗證結果（2026-11-12）
- 使用 `build.ps1` 編譯 `睡覺模式.exe`（`68,096` bytes，`FileVersion=1.2.0.0`）成功，無錯誤與警告。
- `--status`、`--mute-only`（`2/2` 端點）、`--unmute`（`2/2` 端點）驗證通過並已還原原始未靜音狀態（`STATUS muted=false`）。
- `--dry-run --delay 1200`（HUD 倒數 `1325 ms`）與 `--dry-run --no-ui --delay 1200`（背景靜默 `1523 ms`）驗證通過。
- `--help`（15 行說明）、無效參數回傳代碼 `1` 與 `--tray` 啟動測試皆通過。

---

## [v1.1.0] - 2026-11-12

### Changed / Added（功能增強與修復）
- **將預設延遲調整為 `5 秒`（`5000 ms`）並加入滑鼠靜止與防微震判斷**：
  - 新增 [`InputStabilityTracker`](file:///e:/Google%E9%9B%B2%E7%AB%AF%E7%A1%AC%E7%A2%9F/Ben/Antigravity%20project/AI/%E7%9D%A1%E8%A6%BA%E6%A8%A1%E5%BC%8F/SleepMode.cs#L360)：於初期 `350 ms` 點擊釋放寬限期過後，持續比對游標位移與 `GetLastInputInfo()`。
  - 若偵測到滑鼠實質移動（曼哈頓距離 `> 6 px`）、點擊／滾輪／鍵盤輸入，會自動重置並延後 `5` 秒倒數；同時忽略高靈敏度滑鼠（例如測得本機 Logitech `G102 LIGHTSYNC`）`<= 6 px` 的極細微桌面震動，避免無限延長。
- **新增夜間深色浮動倒數提示框 [`SleepCountdownForm`](file:///e:/Google%E9%9B%B2%E7%AB%AF%E7%A1%AC%E7%A2%9F/Ben/Antigravity%20project/AI/%E7%9D%A1%E8%A6%BA%E6%A8%A1%E5%BC%8F/SleepMode.cs#L477)**：
  - 點擊 `睡覺模式.exe` 後立即靜音，並於右下角顯示不搶焦點之深色倒數 HUD，提供 **「立即關螢幕」** 與 **「取消 (Esc)」** 按鈕（取消時若原本未靜音將自動恢復聲音）。
  - 倒數完成後先隱藏提示框並等待 `200 ms` 讓桌面重繪完成，再送出 `SC_MONITORPOWER` 關閉螢幕，消除視窗切換干擾。
- **新增防重複執行與進階參數**：
  - 加入 `Mutex`（`Local\BenSleepModeActionSingleton`）防止連點開啟多個倒數視窗。
  - 新增 `--no-ui`（背景靜默執行 5 秒穩定判斷）與 `--dry-run`（測試模式，不實際關閉螢幕）。
- **既有功能保留**：完整保留 `--delay`、`--mute-only`、`--unmute`、`--status`、`--tray`、`--help` 與多尺寸內嵌圖示。
- **改版備份**：已於修改前將 `v1.0.0` 完整備份至 `backups\v1.0.0\`。

### 驗證結果（2026-11-12）
- 使用 `build.ps1` 編譯 `睡覺模式.exe`（`68,608` bytes，`FileVersion=1.1.0.0`）成功，無錯誤與警告。
- `--status`、`--mute-only`（`2/2` 端點）、`--unmute`（`2/2` 端點）驗證通過並已還原原始靜音狀態。
- `--dry-run --delay 1200`（HUD 倒數 `1286 ms`）與 `--dry-run --no-ui --delay 1200`（背景靜默 `1517 ms`）驗證通過。
- `--help`（15 行說明）、無效參數回傳代碼 `1` 與 `--tray` 啟動測試皆通過。

---

## [v1.0.0] - 2026-11-12

### Added（新增功能）
- 建立 Windows 桌面小程式 **睡覺模式 (`睡覺模式.exe`)**，點擊執行後可立即將系統音訊設為靜音並關閉電腦螢幕（不中斷背景程式運作、不強制進入系統休眠）。
- **`AudioController`（[SleepMode.cs](file:///e:/Google雲端硬碟/Ben/Antigravity%20project/AI/睡覺模式/SleepMode.cs)）**：透過 Windows Core Audio COM 介面（`IMMDeviceEnumerator`、`IMMDeviceCollection`、`IMMDevice`、`IAudioEndpointVolume`）將所有作用中音訊輸出裝置及預設輸出角色（`Multimedia`、`Console`、`Communications`）明確設為靜音（`SetMute(true)`），避免傳統按鍵切換方式在原本已靜音時誤取消靜音。
- **`DisplayController`（[SleepMode.cs](file:///e:/Google雲端硬碟/Ben/Antigravity%20project/AI/睡覺模式/SleepMode.cs)）**：在等待滑鼠按鍵與 Enter/空白鍵釋放並穩定延遲（預設 `650 ms`）後，透過隱藏視窗 `SleepDispatchForm` 發送 `WM_SYSCOMMAND` (`SC_MONITORPOWER`, `MONITOR_OFF = 2`) 關閉電腦螢幕，避免雙擊瞬間放開按鍵或微動滑鼠立即喚醒螢幕，同時避免 `HWND_BROADCAST` 因背景無回應視窗導致卡住。
- **系統匣常駐模式 (`--tray`)**：支援透過 `--tray` 參數常駐於右下角系統匣，左鍵點擊圖示即可觸發睡覺模式，右鍵選單提供立即睡覺、僅靜音、解除靜音與結束圖示選項，並以 `Mutex` 防止重複開啟。
- **輔助 CLI 參數**：支援 `--delay <毫秒>`、`--mute-only`、`--unmute`、`--status`、`--help` / `-h` / `/?`。
- **專屬應用程式圖示與建置腳本**：生成多尺寸高解析度圖示 [SleepMode.ico](file:///e:/Google雲端硬碟/Ben/Antigravity%20project/AI/睡覺模式/SleepMode.ico)（`16x16`、`32x32`、`48x48`、`256x256`）並內嵌至 `睡覺模式.exe`，並提供 [build.ps1](file:///e:/Google雲端硬碟/Ben/Antigravity%20project/AI/睡覺模式/build.ps1) 建置腳本。

### 受影響與新增檔案
- `e:\Google雲端硬碟\Ben\Antigravity project\AI\睡覺模式\SleepMode.cs`
- `e:\Google雲端硬碟\Ben\Antigravity project\AI\睡覺模式\SleepMode.ico`
- `e:\Google雲端硬碟\Ben\Antigravity project\AI\睡覺模式\build.ps1`
- `e:\Google雲端硬碟\Ben\Antigravity project\AI\睡覺模式\睡覺模式.exe`
- `e:\Google雲端硬碟\Ben\Antigravity project\AI\睡覺模式\CHANGELOG.md`

### 驗證結果（2026-11-12）
- 使用 `csc.exe` 透過 `build.ps1` 編譯成功，產出 `睡覺模式.exe`（61,952 bytes），無錯誤與警告。
- `--status`、`--mute-only`、`--unmute` 驗證成功：可正確對 `2/2` 個作用中音訊輸出端點執行靜音與取消靜音，連續呼叫 `--mute-only` 維持冪等靜音狀態（不會反向取消靜音），測試結束後已還原原本音訊靜音狀態。
- `--help` 與無效參數錯誤處理（exit code `1`）驗證通過。
- `--tray` 常駐模式啟動與正常運作驗證通過。
- 內嵌圖示（`32x32`）與組件版本資訊（`睡覺模式` `v1.0.0.0`）驗證通過。
- 註：`SC_MONITORPOWER` 實際關螢幕行為未於自動化測試中觸發，以免中斷目前使用者桌面畫面；已採 Windows 標準 `WM_SYSCOMMAND` + `SC_MONITORPOWER` (`2`) 機制實作。
