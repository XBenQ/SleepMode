# 睡覺模式 (SleepMode)

> Windows 一鍵靜音關螢幕工具：整合穩定倒數防誤觸、多層次異常喚醒自動重關守護、右下角懸浮控制小卡片、中／英雙語即時切換與內建喚醒／睡眠分析報告中心。

![Version](https://img.shields.io/badge/version-v1.6.0-blue)
![License](https://img.shields.io/badge/license-MIT-green)
![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11-lightgrey)
![Runtime](https://img.shields.io/badge/.NET%20Framework-4.8-512BD4)

**[繁體中文](#-專案特點) | [English](#-english)**

<p align="center">
  <img src="docs/images/ui-showcase.png" alt="睡覺模式 UI 總覽：控制小卡片、穩定倒數 HUD、異常喚醒自動重關守護與英文切換" width="760" />
</p>

---

## ✨ 專案特點

針對「夜間想關螢幕掛機、卻常被滑鼠微抖／無線接收器脈衝或桌面震動誤喚醒，甚至誤入 Windows S3 深睡導致鍵鼠無法喚醒」等痛點，提供輕量、免安裝且可實證分析的解決方案：

- **一鍵靜音＋穩定倒數關螢幕**：左鍵雙擊右下角系統匣圖示或點擊懸浮小卡片，自動將系統靜音，並經 5 秒穩定倒數（偵測移動自動延長）後關閉螢幕，避免操作殘留導致剛關即亮。
- **多層次異常喚醒自動重關守護**：
  - **滑鼠微抖防護**（預設 `1~10 px`）：無按鍵且僅極小位移時，預設 `3 秒` 複核無人操作即自動重新關閉螢幕。
  - **零位移 `(0, 0) px` HID 脈衝防護**：攔截無線滑鼠休眠訊號或感測器 `+1/-1` 抵銷造成的無位移異常喚醒，預設 `4 秒` 複核（真實按鍵喚醒後只要隨即操作即自動取消）。
  - **輕微碰觸防護**（預設 `11~50 px`）：針對桌面震動或滑鼠誤碰，預設 `5 秒` 複核；若隨即有真實移動或按鍵即取消重關。
  - **亮屏初期 `350 ms` 殘留脈衝寬限**：自動忽略 HID 管線補送的零位移回音封包，避免剛亮屏就被誤判取消倒數。
  - **零延遲優先重關架構**：複核結束瞬間立即於 UI 執行緒關閉螢幕，再透過背景 FIFO 佇列非同步寫入現場紀錄，消除慢速 EventLog 查詢造成的重關中斷。
- **喚醒現場實證與分析報告中心**：自動記錄輸入狀態、游標位移、前景視窗與關鍵系統事件（已過濾繁中／英文環境 WNP 心跳雜訊），並內建圖形化報表統計實際挽回的待機時長。
- **中／英雙語即時切換與單執行檔免安裝**：純 C# / `.NET Framework 4.8` WinForms 開發，無外部相依套件，支援繁體中文（`zh-TW`）與英文（`en-US`）即時切換，偏好自動保存至 `settings.ini`。

<p align="center">
  <img src="docs/images/analysis-report-zh.png" alt="喚醒／睡眠紀錄與分析報告中心（繁體中文介面，使用示範日誌資料）" width="840" />
</p>

---

## 📥 下載方式

### 方式一：下載最新版成品（一般使用者推薦）
1. 前往本專案的 [Releases 最新版本頁面](https://github.com/XBenQ/SleepMode/releases/latest)。
2. 下載 **`SleepMode_v1.6.0_win64.zip`**（免安裝完整壓縮包，內含 `睡覺模式.exe`）或單一執行檔 **`SleepMode.exe`**（與 `睡覺模式.exe` 為同一檔案，因應 GitHub Releases 英文檔名規則命名）。
3. 若下載壓縮包，請先解壓縮至任意固定資料夾即可使用。

### 方式二：透過 Git 取得原始碼（開發者）
```bash
git clone https://github.com/XBenQ/SleepMode.git
cd SleepMode
```
*(若未安裝 Git，也可點擊頁面上方綠色 **`Code`** 按鈕 → **`Download ZIP`**。)*

---

## 🛠️ 安裝方式

### 系統與環境需求
- **作業系統**：Windows 10 / 11（64-bit）
- **執行環境**：Windows 內建 `.NET Framework 4.8`（免額外安裝任何套件或 Visual Studio）

### 免安裝版使用準備
1. 下載 `SleepMode_v1.6.0_win64.zip` 並解壓縮（建議放置於固定資料夾，例如 `D:\Tools\SleepMode\`）。
2. 直接雙擊 **`睡覺模式.exe`** 即可啟動，無需系統管理員權限。
3. 若要開機自動常駐右下角，可於系統匣右鍵選單勾選「開機自動常駐於右下角」。

### 從原始碼自行編譯（選用）
於專案目錄執行內建編譯腳本（使用 Windows 內建 `csc.exe`，無需 Visual Studio）：

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

> **提示**：重新編譯前請先結束正在執行中的 `睡覺模式.exe`；內建 `.NET Framework 4.8` 的 `csc.exe` 僅支援 C# 5.0 語法。

---

## 🚀 使用方式

### 快速開始
1. **啟動程式**：雙擊 `睡覺模式.exe`，程式將常駐於右下角系統匣，並顯示極簡懸浮控制小卡片。
2. **進入睡覺模式**：左鍵雙擊系統匣圖示，或點擊小卡片上的 **`進入睡覺模式`**。
3. **查看喚醒紀錄分析**：點擊小卡片上的 **`紀錄分析`**，或從系統匣右鍵選單開啟分析報告視窗。
4. **切換語言**：點擊小卡片右上角 **`EN` / `中`**，或於系統匣右鍵選單與分析視窗隨時切換。

### 常用命令列參數（CLI Options）

| 參數 | 說明 | 預設值／備註 |
| :--- | :--- | :--- |
| `(無參數)` | 常駐右下角系統匣並顯示極簡懸浮控制小卡片 | 預設模式 |
| `--sleep` | 執行單次「靜音 + 5 秒倒數關螢幕 + 喚醒監聽」後結束 | 適合做成桌面捷徑 |
| `--tray` | 常駐系統匣模式（可搭配 `--no-widget` 隱藏小卡片） | 常駐模式 |
| `--no-widget` | 常駐模式下僅保留系統匣圖示，不顯示桌面小卡片 | 隱藏卡片 |
| `--report` | 直接開啟「喚醒／睡眠紀錄與分析報告」視窗 | 報告模式 |
| `--lang <zh\|en>` | 指定介面語言（`zh` 繁體中文 / `en` English） | 依 `settings.ini` |
| `--delay <ms>` | 設定關螢幕前的穩定延遲毫秒數 | `5000`（`0` 為立即關閉） |
| `--no-ui` | 不顯示倒數或自動重關提醒視窗，改於背景靜默執行 | 背景模式 |
| `--no-wake-log` | 關螢幕後不留駐背景記錄喚醒現場與守護 | 關閉監聽 |
| `--no-auto-reoff` | 停用所有異常喚醒自動重關守護（僅記錄 Log） | 啟用 |
| `--no-zero-delta-reoff` | 停用零位移 `(0, 0) px` HID 脈衝自動重關防護 | 啟用（`4s` 複核） |
| `--no-bump-reoff` | 停用輕微碰觸（`11~50 px`）自動重關防護 | 啟用（`5s` 複核） |
| `--reoff-delay <ms>` | 設定疑似誤喚後的觀察複核時間 | `3000`（範圍 `500~30000`） |
| `--reoff-jitter <px>` | 設定微抖守護游標位移上限像素 | `10`（範圍 `1~100`） |
| `--reoff-bump <px>` | 設定輕微碰觸守護位移上限像素 | `50`（`0` 停用，範圍 `0~200`） |
| `--log-dir <path>` | 指定喚醒紀錄 Log 輸出資料夾 | 程式同層 `logs\` |
| `--test-wake-log` | 執行內建喚醒實證、異常防護與分析器自檢 | 不關螢幕、不寫入正式 Log |
| `--mute-only` / `--unmute` | 僅將系統靜音 / 解除系統靜音 | 音訊控制 |
| `--status` | 查詢目前預設音訊裝置靜音狀態 | 音訊狀態 |
| `--dry-run` | 演練模式：檢查參數與流程，不實際關閉螢幕或進入常駐 | 測試用 |
| `--help` | 顯示完整命令列使用說明 | 說明文件 |

### 常見問題（FAQ）
- **Q：Windows SmartScreen 跳出「Windows 已保護您的電腦」怎麼辦？**  
  A：本程式為個人開源工具且未購買商業程式碼簽章，若確定自本專案 [Releases](https://github.com/XBenQ/SleepMode/releases) 下載，可點選「其他資訊」→「仍要執行」，或自行從原始碼執行 `build.ps1` 編譯。
- **Q：為什麼需要關閉程式才能重新編譯 `build.ps1`？**  
  A：執行中的 `睡覺模式.exe` 會鎖定檔案，請先從系統匣右鍵選單點選「結束程式」後再編譯。
- **Q：執行 `build.ps1` 被 PowerShell 執行原則阻擋？**  
  A：請加上 `-ExecutionPolicy Bypass` 參數執行：`powershell -ExecutionPolicy Bypass -File build.ps1`。
- **Q：我的電腦按滑鼠或鍵盤叫不醒，必須按機殼開機鍵？**  
  A：這通常是進入了 Windows 系統級 **S3 深睡**（可在分析報告中查看 `OS System Sleeps (S3)` 欄位確認）；本程式僅關閉螢幕並保持系統低功耗運作，可避免 S3 強制鎖定與 USB 無法喚醒問題。

---

## 📁 專案結構

```text
SleepMode/
├── docs/
│   └── images/                # README 使用之實際介面截圖（示範資料）
├── SleepMode.cs               # 主程式進入點、系統匣、靜音／關螢幕、零延遲重關守護與 WNP 過濾
├── DashboardForms.cs          # 懸浮控制小卡片與喚醒／睡眠分析報告視窗
├── WakeAnalyzer.cs            # 日誌與 Windows System 事件日誌整合分析引擎
├── Localization.cs            # 繁體中文／英文雙語詞庫與 settings.ini 讀寫
├── build.ps1                  # PowerShell 一鍵編譯腳本（使用內建 csc.exe）
├── SleepMode.ico              # 應用程式圖示
├── 睡覺模式.exe                # 已編譯之 Windows 執行檔 (v1.6.0.0)
├── CHANGELOG.md               # v1.0.0 至 v1.6.0 完整改版紀錄
├── PROJECT_HISTORY.md         # 專案開發歷程與維護交接筆記
├── LICENSE                    # MIT 授權條款
└── .gitignore                 # 排除 logs/、backups/、settings.ini 等本機檔案
```

---

## 📝 更新紀錄

詳細版本變更請參考 [CHANGELOG.md](./CHANGELOG.md) 或 [Releases 頁面](https://github.com/XBenQ/SleepMode/releases)。

---

## 📄 授權條款

本專案採用 [MIT License](./LICENSE) 授權。如有問題或建議，歡迎至 [Issues](https://github.com/XBenQ/SleepMode/issues) 回報。

---

<a id="-english"></a>

# SleepMode (English)

> A lightweight Windows tray utility that mutes audio, runs a stable anti-accidental countdown, turns off your monitor, automatically re-sleeps phantom wakeups with multi-tier guards, and ships with a live bilingual UI and built-in wake forensics analyzer.

**[繁體中文](#-專案特點) | [English](#-english)**

## ✨ Features

Built to stop overnight screen wakeups caused by optical mouse micro-jitter, wireless receiver pulses, or desk vibrations—and to avoid Windows S3 deep sleep where USB peripherals fail to wake the PC:

- **One-Click Mute + Stable Display-Off Countdown**: Double-click the system tray icon (or click the bottom-right mini widget) to mute system audio and turn off the monitor after a 5-second stability countdown that resets if movement is detected.
- **Multi-Tier Phantom Wake Auto Re-off Guard**:
  - **Mouse Micro-Jitter (`1~10 px`)**: Automatically turns the display back off after `3s` of inactivity when no key is held.
  - **Zero-Displacement (`0, 0 px`) HID Pulse Guard**: Catches phantom wakes caused by wireless mouse idle pings or `+1/-1` sensor cancellation with a `4s` verification window (auto-cancels immediately if you wake with a key and move/type).
  - **Minor Desk/Mouse Bump (`11~50 px`)**: Guards accidental bumps with a `5s` confirmation window.
  - **Early `350 ms` HID Echo Grace**: Ignores trailing zero-delta HID ticks right after wake so the guard is not prematurely cancelled.
  - **Zero-Latency Re-off Architecture**: Turns the monitor off immediately on the UI thread once verification finishes, then writes forensic logs asynchronously via a background FIFO queue so slow Windows EventLog queries never abort re-off.
- **Wake Forensics & Diagnostic Report Center**: Logs input deltas, foreground windows, and relevant Windows events (filtering noisy WNP heartbeat packets in both Chinese and English Windows) with visual charts/tables showing reclaimed standby time.
- **Live Bilingual UI & Zero External Dependencies**: Pure C# / `.NET Framework 4.8` WinForms portable executable supporting live Traditional Chinese (`zh-TW`) / English (`en-US`) switching saved to `settings.ini`.

<p align="center">
  <img src="docs/images/analysis-report-en.png" alt="SleepMode Wake & Sleep History & Analysis Report (English UI with synthetic demo data)" width="840" />
</p>

---

## 📥 Download

### Option 1: Download Prebuilt Release (Recommended)
1. Visit the [Latest Releases page](https://github.com/XBenQ/SleepMode/releases/latest).
2. Download **`SleepMode_v1.6.0_win64.zip`** (portable bundle containing `睡覺模式.exe`) or the standalone **`SleepMode.exe`**.
3. If downloading the ZIP archive, extract it to any folder and run immediately.

### Option 2: Clone Source Code (Developers)
```bash
git clone https://github.com/XBenQ/SleepMode.git
cd SleepMode
```
*(Or click the green **`Code`** button → **`Download ZIP`**.)*

---

## 🛠️ Installation

### Prerequisites
- **OS**: Windows 10 / 11 (64-bit)
- **Runtime**: Built-in `.NET Framework 4.8` (no Visual Studio or extra runtime packages required)

### Portable Setup
1. Extract `SleepMode_v1.6.0_win64.zip` to a permanent folder (e.g., `D:\Tools\SleepMode\`).
2. Double-click **`睡覺模式.exe`** (no administrator privileges required).
3. Optional: Right-click the tray icon and enable **Launch at Windows Startup**.

### Build from Source (Optional)
```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```
> Close any running `睡覺模式.exe` instance before rebuilding. The built-in `.NET Framework 4.8` `csc.exe` compiler targets C# 5.0.

---

## 🚀 Usage

### Quick Start
1. Launch `睡覺模式.exe` — it sits in the bottom-right system tray with an optional floating mini control card.
2. **Double-click** the tray icon (or click **Sleep Now** on the mini widget) to mute audio and turn off the display.
3. Click **Report** (or open from the tray context menu) to inspect wake/sleep history and diagnostic recommendations.
4. Click **`EN` / `中`** to toggle languages live.

### CLI Options
Key flags include `--sleep`, `--tray`, `--no-widget`, `--report`, `--lang <zh|en>`, `--delay <ms>`, `--no-ui`, `--no-wake-log`, `--no-auto-reoff`, `--no-zero-delta-reoff`, `--no-bump-reoff`, `--reoff-delay <ms>`, `--reoff-jitter <px>`, `--reoff-bump <px>`, `--log-dir <path>`, `--test-wake-log`, `--mute-only`, `--unmute`, `--status`, `--dry-run`, and `--help`.

See the full option descriptions in the [Traditional Chinese CLI table](#常用命令列參數cli-options) above or run `睡覺模式.exe --help --lang en`.

### FAQ
- **Windows SmartScreen warning?** The binary is unsigned. Verify it came from the official [Releases](https://github.com/XBenQ/SleepMode/releases) page, click **More info → Run anyway**, or build it yourself via `build.ps1`.
- **ExecutionPolicy error when running `build.ps1`?** Use `powershell -ExecutionPolicy Bypass -File build.ps1`.
- **PC requires pressing the physical power button to wake?** Your PC likely entered Windows **S3 deep sleep** (shown under `OS System Sleeps (S3)` in the report). SleepMode turns off only the monitor to avoid S3 lockouts.

---

## License

Licensed under the [MIT License](./LICENSE). Feel free to open an issue on [GitHub Issues](https://github.com/XBenQ/SleepMode/issues).
