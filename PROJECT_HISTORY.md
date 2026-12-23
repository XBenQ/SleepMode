# PROJECT_HISTORY — 睡覺模式 (`睡覺模式/`)

## 1. 專案總覽與環境資訊 (Project Overview & Environment)
- **所屬專案**：`AI`
- **子資料夾路徑**：`e:\Google雲端硬碟\Ben\Antigravity project\AI\睡覺模式`
- **核心目標**：Windows 一鍵進入「睡覺模式」（靜音 ＋ 5 秒穩定倒數關閉螢幕 ＋ 喚醒現場實證與多層次異常喚醒自動重關守護）、右下角系統匣與極簡懸浮控制小卡片、中／英雙語即時切換與內建喚醒／睡眠分析報告中心。
- **技術棧**：`C#`（.NET Framework WinForms，模組化拆分 `SleepMode.cs`、`DashboardForms.cs`、`WakeAnalyzer.cs`、`Localization.cs`）+ PowerShell 編譯腳本 `build.ps1`。
- **編譯指令**：於本資料夾執行 `powershell -ExecutionPolicy Bypass -File build.ps1`（編譯前須先關閉常駐中之 `睡覺模式.exe` 並完成備份）。
- **外部綁定**：Windows 桌面捷徑 `睡覺模式.lnk` 直接指向 `E:\Google雲端硬碟\Ben\Antigravity project\AI\睡覺模式\睡覺模式.exe`（**嚴禁更動路徑**）；GitHub 公開倉庫：`https://github.com/XBenQ/SleepMode`（Release `v1.6.0`：`https://github.com/XBenQ/SleepMode/releases/tag/v1.6.0`）。

---

## 2. 當前進度與狀態快照 (Current Status Snapshot)
- **目前版本**：`v1.6.0`（`FileVersion=1.6.0.0`，`175,616 bytes`，最後更新：`2026-12-05 06:39 +08:00`）
- **當前狀態**：已完成 `v1.6.0` 編譯與全套 CLI 驗證；編譯前已停止舊版 `v1.5.2` 常駐執行個體（`PID 37824`），請由使用者於桌面雙擊 `睡覺模式.lnk` 或 `睡覺模式.exe` 啟動 `v1.6.0` 常駐。詳盡逐版變更紀錄請參閱同目錄之 `CHANGELOG.md`（`v1.0.0`–`v1.6.0`）。

---

## 3. 無縫交接指南與下一步待辦 (Handover Guide & Next Steps)
- **進行中任務（In-Progress）**：無。
- **下一步行動（Next Actions）**：
  - 後續改版前：1) 先備份所有 `.cs` / `.ps1` / `.ini` / `.exe` 至 `backups/vX.Y.Z/`；2) 結束常駐之 `睡覺模式.exe`；3) 修改並以 `build.ps1` 零警告編譯；4) 執行完整 CLI 自我驗證（`--status`、`--test-wake-log`、`--dry-run`、`--help --lang en`）；5) 同步更新 `CHANGELOG.md` 與本檔案。
- **已知問題與注意事項（Known Issues & Decisions）**：
  - `WakeAnalysisForm` 之 `SplitContainer` 尺寸設定必須保留在 `OnLoad` 的 `ApplySafeSplitLayout()` 中延後夾限計算（避免不同 DPI 下拋出 `InvalidOperationException`）。
  - `logs/wake-events-*.log` 為真實現場喚醒日誌，測試驗證時不可覆寫或破壞。
  - **嚴禁以 PowerShell `[Reflection.Assembly]::LoadFrom` 載入未簽章 `.exe`**（曾觸發 Kaspersky `PDM:Trojan.Win32.Generic.nblk` 誤報）；所有單元驗證須內建於 `--test-wake-log` 並以標準 CLI 子程序執行。
  - `build.ps1` 使用 `.NET Framework 4.8 csc.exe`（僅支援 **C# 5.0 語法**，禁用 `$"..."`、`?.`、`nameof`、`out var` 等新版語法）。

---

## 4. 檔案與模組索引 (Key Files & Modules Index)
| 檔案／目錄 | 職責說明 |
| :--- | :--- |
| `SleepMode.cs` | 主程式進入點、系統匣（雙擊進入睡覺模式／右鍵選單）、靜音與倒數關螢幕、多層次異常喚醒零延遲自動重關守護、FIFO 日誌佇列與 WNP 雜訊過濾 |
| `DashboardForms.cs` | 懸浮小卡片（`MiniControlWidgetForm`）與喚醒／睡眠分析報告視窗（`WakeAnalysisForm`） |
| `WakeAnalyzer.cs` | 整合 `logs/wake-events-*.log`（含 `0 px` 脈衝、輕碰、`[AUTO_RE_OFF_ABORTED]` 與精準挽回時數）與 Windows `System` 事件日誌分析引擎 |
| `Localization.cs` | 繁體中文（`zh-TW`）與英文（`en-US`）即時雙語詞庫與 `settings.ini` 偏好設定 |
| `build.ps1` / `SleepMode.ico` / `settings.ini` | 編譯腳本、應用程式圖示與使用者偏好檔 |
| `睡覺模式.exe` | 已編譯執行檔（桌面捷徑目標，`v1.6.0.0`，`175,616 bytes`） |
| `CHANGELOG.md` | `v1.0.0` 至 `v1.6.0` 完整詳細改版日誌 |
| `backups/` / `logs/` | `v1.0.0`–`v1.5.2` 歷代完整備份與每月喚醒紀錄檔 |

---

## 5. 詳細變更歷程 (Chronological History Log)

### `v1.6.0`（GitHub 圖文發布與 Release 上架）— 2026-12-23
- **變更類型**：`Added` / `Changed`
- **受影響檔案**：`README.md`、`docs/images/ui-showcase.png`、`docs/images/analysis-report-zh.png`、`docs/images/analysis-report-en.png`、`PROJECT_HISTORY.md`
- **具體變更內容**：
  1. 以乾淨示範日誌資料實際渲染並截取 3 張真實介面高畫質截圖（控制小卡片／倒數 HUD／自動重關守護／中英分析報告），確認零私人路徑與隱私外洩。
  2. 將 `README.md` 升級為繁體中文＋英文雙語版，補齊專案特點、下載方式、安裝方式、使用方式、CLI 參數與 FAQ，通過 `validate_publish.py` 全數檢查（`[PASS]`）。
  3. 推送至公開倉庫 `https://github.com/XBenQ/SleepMode` 並建立首個正式 Release `v1.6.0`，上傳 `SleepMode_v1.6.0_win64.zip`（`150,495 bytes`）與 `SleepMode.exe`（`175,616 bytes`，原中文檔名於 GitHub Releases 會被轉為 `default.exe`，已替換為英文檔名）。
- **測試與驗證結果**：`validate_publish.py` 通過（Exit Code `0`）；`gh repo view` 與 `gh release view v1.6.0` 回查附件與標籤均正確無誤。

### `v1.6.0` — 2026-12-05 06:39 (+08:00)
- **變更類型**：`Added` / `Fixed` / `Changed`
- **受影響檔案**：`SleepMode.cs`、`WakeAnalyzer.cs`、`Localization.cs`、`DashboardForms.cs`、`CHANGELOG.md`、`PROJECT_HISTORY.md`、`睡覺模式.exe`、`backups/v1.5.2/*`
- **具體變更內容**：
  1. 完整分析 `logs/wake-events-2026-11.log` 與 `wake-events-2026-12.log` 共 34 筆現場紀錄，備份 `v1.5.2` 全數 9 個檔案至 `backups/v1.5.2/`。
  2. 新增 `ReoffTriggerKind.ZeroDeltaHidWake`（`0 px` 零位移 HID 脈衝，4 秒複核，`--no-zero-delta-reoff`）與 `ReoffTriggerKind.MinorMouseBump`（`11~50 px` 輕微碰觸，5 秒複核，`--reoff-bump` / `--no-bump-reoff`）。
  3. 強化 `ReoffActivityWatcher` 加入亮屏初期 `350 ms` 零位移殘留脈衝寬限，根治 11/18 `04:09:03` 之 `0.1s` 誤取消問題。
  4. 重構 `WakeMonitorSession` 為「先關螢幕、背景 FIFO 佇列寫報告與 `[AUTO_RE_OFF]`」零延遲重關架構，根治 11/25 `13:52:22` 因 EventLog 查詢逾 `3.4s` 導致的 `[AUTO_RE_OFF_ABORTED]` 競態與矛盾報告。
  5. 修復繁中環境 `Microsoft-Windows-PushNotification-Platform/Operational` 之 WNP 傳輸層心跳／十六進位複本雜訊過濾失效（`1257/1267/1268` 與 `1223/1225` 連線命令）。
  6. 升級 `WakeAnalyzer.cs` 與 `DashboardForms.cs` 精準識別歷史 `0 px` 脈衝、`11~50 px` 輕碰、`[AUTO_RE_OFF_ABORTED]` 與依 `[AUTO_RE_OFF_ARM` 計算之實際挽回待機時長（`17h 59m`），並擴充 `--test-wake-log` 至 14 項自檢。
- **測試與驗證結果**：結束舊版 `PID 37824` 後以 `build.ps1` 零錯誤零警告編譯出 `睡覺模式.exe`（`175,616 bytes`，`FileVersion=1.6.0.0`）；`--status`/`--mute-only`/`--unmute`、`--test-wake-log`（`powerEventSeen=True`、`reoffSelfCheck=True`、`analyzerOk=True`、`parsedSessions=34`、`osSleeps=1`、`autoReoffs=4`、`anomalies=11`、`i18nOk=True`、`uiSmokeOk=True`）、6 組 `--dry-run`、雙語 `--help`、7 組無效參數（Exit Code `1`）與單執行個體測試全數通過；既有日誌與 `settings.ini` 未受影響。

### `v1.5.2` — 2026-11-18（2026-11-22 補建交接歷程檔）
- **變更類型**：`Changed` / `Added`
- **受影響檔案**：`SleepMode.cs`、`Localization.cs`、`CHANGELOG.md`、`睡覺模式.exe`、`PROJECT_HISTORY.md`
- **具體變更內容**：
  1. `v1.5.2`：系統匣圖示改為左鍵雙擊直接進入睡覺模式並更新雙語提示文字（完整細目見 `CHANGELOG.md`）。
  2. `2026-11-22`：依 `project-history-and-handover.md` 補建 `PROJECT_HISTORY.md` 統一交接介面，未異動任何程式或常駐程序。
- **測試與驗證結果**：確認運作中之 `睡覺模式.exe` 與 `logs/wake-events-2026-11.log` 完好無損。
