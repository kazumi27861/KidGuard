# 📗 KidGuard v2.2.0 Complete User Guide (English)

[🇻🇳 Hướng dẫn tiếng Việt](USER_GUIDE_VI.md) | [🏠 Home (README_EN)](../README_EN.md)

> **Version:** PC Agent `v2.2.0` | Android App `v2.2.0+6` | **Quality:** 71 Automated Unit Tests (52 xUnit + 19 Flutter) | **Connection Modes:** `self_hosted` / `cloud_shared`

---

## Super-Quick Setup Overview (Just 2 Files — NO Forking or Building)

Everyday parents only need **2 prebuilt files** from **[GitHub Releases](../../../releases)** and **1 free Firebase Spark project** (under the same Google email):

| Device | File from GitHub Releases | JSON File from Firebase (same project) |
|---|---|---|
| 💻 **Child's Windows PC** | `KidGuard_Setup_Public.exe` | `firebase-admin.json` *(or `*firebase-adminsdk*.json`)* |
| 📱 **Parent's Android Phone** | `KidGuard-Parent-Public.apk` | `google-services.json` *(takes ~20s in the same settings page)* |

---

## Part 0: Create 1 Free Firebase Spark Project & Download Both JSON Files

1. Open https://console.firebase.google.com/ (sign in with your parent Gmail) → **Add project** → name it (e.g., `kidguard-family`) → **Create project**.
2. **Enable Parent Login:** Go to **Build → Authentication → Get started → Sign-in method** → enable **Email/Password** → open **Users → Add user** and create your parent Email + Password account.
3. **Create Firestore Database:** Go to **Build → Firestore Database → Create database** → choose your nearest region → **Start in production mode** → **Create**.
4. **Publish Security Rules:** Go to **Firestore → Rules**, paste the contents of [`firestore.rules`](../firestore.rules), and click **Publish**.
5. **Download File 1 — `firebase-admin.json` (for Windows PC):**
   - Click the **gear icon (⚙️)** next to **Project Overview** → select **Project settings**.
   - Switch to the **Service accounts** tab.
   - Under **Firebase Admin SDK**, scroll down and click **Generate new private key** → confirm **Generate key**.
   - A file named `your-project-firebase-adminsdk-xxxx-yyyy.json` downloads to **Downloads**. *(Keep it in Downloads or rename it to `firebase-admin.json` — tip: if Windows hides `.json`, type only `firebase-admin`.)*
6. **Download File 2 — `google-services.json` (for Android — takes ~20s in the same place):**
   - Still inside **Project settings (⚙️)**, switch to the **General** tab.
   - Scroll to **Your apps** → click the **Android** icon.
   - Enter the exact **Android package name**: **`com.kidguard.parent`** → click **Register app**.
   - Click **Download `google-services.json`** and keep it on your PC (starting in `v2.2.0`, you no longer need to transfer the file manually — generate a pairing QR code on your PC and scan it with your phone in 2 seconds!).

> ⚠️ **Security Note:** Keep `firebase-admin.json` private for your family; never upload or share it publicly.

---

## Part 1: Windows PC Installation (Windows 10/11 x64)

### PC Installation Steps
1. Have your **`firebase-admin.json`** (or `*firebase-adminsdk*.json` from Part 0) ready.
2. Keep it in **Downloads** or place it next to **`KidGuard_Setup_Public.exe`**.
3. Double-click **`KidGuard_Setup_Public.exe`** (if **Windows SmartScreen** appears, click **More info → Run anyway** — see Part 2.5 for `SHA256SUMS.txt` verification) and approve the Administrator UAC prompt:
   - If the installer finds `firebase-admin.json` automatically, setup completes cleanly in seconds.
   - Otherwise, enter the PC display name (e.g., `Study PC - Minh`) and browse to `firebase-admin.json`.
4. After setup finishes:
   - **`KidGuardService`** starts automatically in the background (Family DNS proxy on `127.0.0.1` & `[::1]`).
   - **`KidGuard.Tray.exe`** launches immediately into your desktop System Tray and registers standard UniKey-style `HKLM\...\Run` (`asInvoker`, `--autostart`) so it starts reliably on every Windows logon — even for non-admin child accounts.
5. **First-time Device Linking:** If unlinked, the Fluent Design login window opens so you can register a new PC or re-attach an existing device profile after a Windows reinstall.

> **Silent multi-PC deployment:** Place `firebase-admin.json` alongside the installer and run `Cai-Dat-An-Hoan-Toan.bat` as Administrator.

---

## Part 2: Android Parent App Setup & App Lock

1. Download **`KidGuard-Parent-Public.apk`** from **[GitHub Releases](../../../releases)** onto the parent's Android phone (Android 6.0+; enable *Install unknown apps* when prompted; if Google Play Protect warns about an unknown publisher, tap *More details → Install anyway*).
2. Open **KidGuard Phụ Huynh** for the first time — the **"Kết nối dự án Firebase của gia đình"** (Connect Family Firebase Project) screen appears with **3 connection methods**:
   - **Method 1 — Scan Pairing QR from PC (New in v2.2.0, Recommended, 2 seconds):**
     1. On your Windows PC, right-click the **KidGuard** shield in the System Tray → click **"Tạo mã QR ghép đôi"** (*Generate Pairing QR*).
     2. Select **`google-services.json`** on the PC. The displayed QR code encodes **only 4 public client fields** (`apiKey`, `appId`, `messagingSenderId`, `projectId`) and **never** includes any `private_key` or admin credential.
     3. On the Android phone, tap **"Quét mã QR từ máy tính"** (*Scan QR from PC*) and scan the screen — setup completes in 2 seconds!
   - **Method 2 — Pick `google-services.json` file:** Tap **"Chọn tệp `google-services.json`"** if you transferred the file to your phone.
   - **Method 3 — Paste JSON text:** Tap **"Hoặc dán nội dung JSON"** to paste the file content.
   - The app automatically extracts the 4 client fields and **persists them permanently** on your device.
3. Sign in with the **Email & Password** created in Firebase Authentication (Part 0) and grant notification permission:
   - Starting in `v2.2.0`, all Firebase setup/auth errors display clear, actionable Vietnamese guidance.
   - Enjoy **100% of features including verified FCM push notifications on the Public APK** (extra-time requests, blocked-site alerts, tamper alerts).
   - Setting up both **Mom's and Dad's phones**? Install `KidGuard-Parent-Public.apk` on both, scan the same QR code (or load the same `google-services.json`), and tag each phone's role (**Bố** / **Mẹ**) in Tab 4!
4. **Switching Firebase projects later:** Tap **"Đổi dự án Firebase / Nạp lại `google-services.json`"** on the Login screen or inside **Tab 4 (Settings) → Dự án Firebase**.
5. On subsequent launches (when App Lock is enabled in Tab 4), unlock via **Fingerprint / Biometrics** or tap **Enter Parent PIN** (the default PIN is **`1234`** — change it right away in Tab 4!).

---

## Part 2.5: Windows SmartScreen / Android Play Protect Warnings & `SHA256SUMS.txt` Verification

Because **KidGuard** is a **free, non-commercial open-source project**, it does not buy a commercial EV Code Signing certificate (~$300–$500/year). Windows or Android may therefore show an "unrecognized publisher" prompt on first install:

- **Windows 10/11 (Windows SmartScreen):** On the blue *"Windows protected your PC"* window, click **`More info`** → **`Run anyway`**.
- **Android (Unknown Sources & Play Protect):** Enable **`Allow from this source`** (*Install unknown apps*). If **Google Play Protect** prompts, tap **`More details`** → **`Install anyway`**.
- **Verify integrity via `SHA256SUMS.txt`:** Download `SHA256SUMS.txt` from **[GitHub Releases](../../../releases)**, open **PowerShell** in your download folder, and run:
  ```powershell
  Get-FileHash .\KidGuard_Setup_Public.exe -Algorithm SHA256
  Get-FileHash .\KidGuard-Parent-Public.apk -Algorithm SHA256
  ```
  Compare the 64-character hex hash (case-insensitive) against `SHA256SUMS.txt`. A 100% match guarantees the installer is authentic and untampered.

---

## Part 3: Navigating the 4 Parent App Tabs

### 1. Tab 1 — Devices Overview (`DevicesScreen`)
- **Hero Shield Banner:** Shows online PCs, today's blocked domains, and total screen time across all devices.
- **Smart Sorting & Alerts:** Online PCs always appear at the top. When a child taps **"Xin bố/mẹ thêm giờ"** (Request Extra Time), the card highlights in amber with instant **Grant Time** / **Deny** actions.
- **2×2 Quick-Action Grid under every device card:**
  1. **Thêm giờ (Grant Time):** Quick-pick `5–60` min or enter a custom duration + personal message, optionally deducting from the child's **Reward Bank**.
  2. **Nhắn/Cảnh báo (Send Message):** Show a prominent message window on the PC; toggle **Require app close** to keep it locked until the child closes the entertainment app.
  3. **Khóa máy / Mở khóa (Lock / Unlock):** Lock or unlock the PC screen remotely.
  4. **Tắt máy (Remote Shutdown):** Trigger a `60s` or `10s` shutdown countdown (giving the child time to save work) with a live **Cancel Shutdown** button.
- **Renaming or Deleting Redundant PCs (2 methods):**
  - Tap the **3-dot menu (`⋮`)** on a card to rename or delete a single device.
  - Or **long-press** any card to enter batch selection mode, tap **Select Offline** (`Chọn máy ngoại tuyến`), and press the **Trash** icon to clean up old profiles in batches.

### 2. Device Detail Center (`DeviceDetailScreen` — tap any card)
- **Focus Mode (`Giờ học bài`) & Recurring Weekly Schedules:**
  - Start an instant `30 / 45 / 60 / 90`-minute Focus Mode session with one tap.
  - **Recurring Weekly Focus Schedules:** Tap **"+ Thêm lịch"** to add automatic weekly schedules (Mon–Sun, start–end time, individual enable toggle). The PC automatically enters Focus Mode during scheduled study windows.
- **Educational YouTube in Focus Mode (`YouTube học tập`):**
  - When enabled, children can watch YouTube study/lecture videos matching `educationalYoutubeKeywords` (e.g., *math, english, scratch, bài giảng...*) **without deducting daily quota**, while entertainment video tabs are automatically closed after **~2 seconds**.
- **Automatic Weekly Digest (`Weekly Digest`):**
  - Every **Sunday from 20:00**, KidGuard compiles weekly screen time, top apps, and blocked attempts into a **Bento card** in Device Details plus a **`WEEKLY_DIGEST`** push notification.
- **Parent Mode (`Bố/mẹ dùng máy`):** Pause screen-time counting, curfews, DownloadGuard, VPN blocking, and YouTube Restricted Mode for `30 / 60 / 120` minutes while a parent uses the PC.
- **Reward Bank (`Ngân hàng phút thưởng`):** Award `+15m Homework`, `+15m Reading`, `+10m Chores`, or custom adjustments via safe Firestore Transactions.
- **Today Donut & 7-Day Trend BarChart:** Inspect per-app breakdown for today plus the rolling **7-day screen time bar chart** and weekly average comparison.
- **Weekday vs. Weekend Schedules:** Configure independent daily quotas and curfew hours for **Mon–Fri** (default `60m`) and **Sat–Sun** (default `120m`, weekend curfew `22:30 – 07:00`).

### 3. Tab 2 — Blocked Logs & Security Alerts (`BlockedLogsScreen`)
- Grouped by date (*Today*, *Yesterday*, etc.) with device and category filter chips (*Adult*, *Gambling*, *Phishing*, *Security Alerts*).
- Attempts to run uninstallers, VPN/Proxy tools, VPN browsers (Opera / Opera GX), unknown `.exe`/`.msi`/script installers from `Downloads` or `USB` (`DownloadGuard`), or tamper with the Windows clock appear highlighted in red.
- Tap **Allow this site** (`Cho phép trang này`) on any false-positive educational site to whitelist it immediately.
- Pull down to refresh or open `⋮` to prune logs older than 30 days.

### 4. Tab 3 — Games & Web Rules (`RulesScreen`)
- Manage 6 rule groups cleanly:
  1. **Blocked Domain Keywords** (searchable + *Restore Defaults*).
  2. **Blocked Web Title Keywords** (refined **Layer-4 `Ctrl+W`** tab closing).
  3. **Whitelist Exceptions** (`whitelistDomainKeywords`).
  4. **Title Whitelist Keywords** (`whitelistTitleKeywords` — prevents Layer-4 false positives on educational pages).
  5. **Educational YouTube Keywords** (`educationalYoutubeKeywords` — identifies study videos allowed during Focus Mode).
  6. **Custom Blocked Domains & Monitored PC Games**.

### 5. Tab 4 — Settings (`SettingsScreen`)
- **This Device's Parent Role:** Choose **Dad** (`Bố`), **Mom** (`Mẹ`), or a custom name so `lastActionSummary` shows who approved extra time.
- **Light / Dark Mode** and **Biometric / PIN App Lock**.
- **Advanced Protection Toggles:**
  - Toggle **YouTube Restricted Mode**, **Block VPN & Proxy**, **Block VPN Browsers (Opera / Opera GX)**, **Block unknown `.exe`/`.msi` from Downloads & USB (`DownloadGuard`)**, and **20-20-20 Eye Care Reminders**.
  - On the PC side, `KidGuardService` locks `firebase-admin.json` strictly to `SYSTEM` & `Administrators` via an authenticated **Named Pipe Proxy**, closes DoH/Incognito/Guest bypasses across **Chrome, Edge, Firefox, Brave, and Cốc Cốc**, and fixes the 45-second mute trap.
- **JSON Config Backup & Restore:**
  - Export all filters, quotas, and Focus schedules to `kidguard_backup_YYYYMMDD.json` via **Share** (with automatic **Clipboard** fallback).
  - Restore safely from a `.json` file or pasted JSON without overwriting your parent PIN or FCM tokens.
- **SHA-256 Verified OTA Auto-Updates (New in v2.2.0):**
  - **Windows PC (`autoUpdatePc`):** Toggle **"Tự động cập nhật PC Agent"** so `KidGuard.Service` automatically checks GitHub Releases, verifies **`SHA256`** against `SHA256SUMS.txt`, and performs a silent in-place upgrade while preserving all local settings and Firebase credentials.
  - **Android App:** Tap **"Kiểm tra cập nhật"** → download and install the new APK directly inside the app with a live **`%` progress bar** and automatic `SHA256` verification.
- **Global Limits**, **Change PC Parent PIN**, and **Connection Mode (`self_hosted` / `cloud_shared`)**.

---

## Part 4: PC System Tray & Safe PIN-Protected Uninstallation

Right-click the **KidGuard** shield icon in the Windows notification area:
- **Status (`Trạng thái`):** Inspect live session usage, daily quota, Firebase sync state, and version.
- **Generate Pairing QR (`Tạo mã QR ghép đôi`, New in v2.2.0):** Select `google-services.json` to display a pairing QR code for the Android app (contains only 4 public client fields, never `private_key`).
- **Parent Mode (`Chế độ Bố/mẹ dùng máy`):** Unlock full unrestricted access for `30 / 60 / 120` minutes with your parent PIN.
- **Unlock Protection for Uninstall/Maintenance (`Mở khóa bảo vệ để gỡ/bảo trì`):** Enter your parent PIN to unlock the self-defense shield for **15 minutes**, enabling Exit or safe **Uninstall KidGuard** (`unins000.exe`). While locked, *Your Uninstaller!*, *Revo*, *IObit*, and unauthorized uninstaller launches are terminated automatically and reported to the parent phone.
- Uninstalling cleanly restores IPv4/IPv6 network adapters to **DHCP** and removes browser policy registry values.

---

## Part 5: Troubleshooting

| Issue | Resolution |
|---|---|
| Android app says *"wrong file (`firebase-admin.json`)"* | You selected the PC Admin SDK JSON by mistake. On Android, pick **`google-services.json`** from **Project settings → General → Your apps (Android)**. |
| Login fails or data never loads on Android | Verify **Authentication (Email/Password)** is enabled, **Firestore Database** is created, and [`firestore.rules`](../firestore.rules) is **Published**. |
| Inspect Tray startup diagnostics | Open `C:\ProgramData\KidGuard\tray_startup.log`. |
| Restore normal DNS after unexpected shutdown during maintenance | Run `tools\Restore-DNS.bat` as Administrator to reset adapters back to DHCP and clear KidGuard browser policies (Chrome, Edge, Brave, Cốc Cốc, Firefox). |
| Clean up old PC profiles after reinstalling Windows | Use the 3-dot delete menu or long-press multi-select delete in Tab 1. |
