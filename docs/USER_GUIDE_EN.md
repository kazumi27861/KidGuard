# 📗 KidGuard v3.1.0 Complete User Guide (English)

[🇻🇳 Hướng dẫn tiếng Việt](USER_GUIDE_VI.md) | [🏠 Home (README_EN)](../README_EN.md) | [🌐 Web App iOS/PWA](https://kidguard.pages.dev) | [🚀 Web App Deploy (VI)](../web-app/DEPLOY_WEB_VI.md) | [☁️ Cloud Go-Live Guide (VI)](CLOUD_DEPLOY_GUIDE_VI.md)

> **Version:** PC Agent `v3.1.0` | Android App `v3.1.0+12` | Web App PWA `v3.1.0` (`web-app/`) | **Quality:** 196 Automated Unit Tests (85 xUnit + 51 Flutter + 47 Vitest + 13 Worker) | **Connection Modes:** `cloud_shared` *(Default — Zero-JSON)* / `self_hosted` *(Advanced — Own Firebase)*

---

## Quick Setup Overview (2 Connection Modes)

Parents only need **2 prebuilt files** from **[GitHub Releases](../../../releases)** (or open the **Web App** directly on iPhone/iPad):
- 💻 **`KidGuard_Setup_Public.exe`** (for the child's Windows 10/11 x64 PC)
- 📱 **`KidGuard-Parent-Public.apk`** (for the parent's Android phone)
- 🌐 **Web App PWA (`https://kidguard.pages.dev`):** For **iPhone / iPad (iOS 16.4+)** or desktop browsers — open in **Safari → Add to Home Screen**, no App Store required.

| Mode | What You Need | Setup Time | Security Architecture |
|---|---|---|---|
| ☁️ **Default — Family Cloud ("Zero-JSON Ready")** | Just a parent Email & Password (**zero Firebase Console setup, zero JSON files**) | **~30 seconds** | Strict per-family isolation at `/families/{uid}/...` ([`firestore.rules`](../firestore.rules)); PC session encrypted via **Windows DPAPI (`LocalMachine`)** (`cloud_session.dat`); FCM HTTP v1 push notifications relayed via free **Cloudflare Worker** ([`cloud-relay/`](../cloud-relay/DEPLOY_EN.md)). |
| 🔧 **Advanced — Self-Hosted Firebase (`self_hosted`)** | 1 free Firebase Spark project owned by your family + `firebase-admin.json` (PC) + `google-services.json` or QR Code (Android) | **~5 minutes** | 100% of data stays inside your family's own Firebase project; `firebase-admin.json` is ACL-locked to `SYSTEM`/`Administrators`. |

> [!NOTE]
> **Live out of the box on Release `v3.1.0`:** Official builds on **[GitHub Releases](../../../releases)** are pre-connected to the free Family Cloud + Cloudflare Worker FCM relay — simply download both files, create an account, and start in 30 seconds. If heavy community traffic ever approaches the shared Firebase Spark daily free quota, simply tap **"Chuyển chế độ Cloud / Tự chủ"** (*Switch Cloud / Self-Hosted Mode*) in **Tab 4 (Settings)** to switch to **Option B** and keep running 100% free with your own dedicated quota. *(Only fork maintainers building their own isolated backend need [CLOUD_DEPLOY_GUIDE_VI.md](CLOUD_DEPLOY_GUIDE_VI.md)).*

---

## Option A (Default): Family Cloud Mode ("Zero-JSON Ready" — 30 Seconds)

### Step 1: Install on the Child's Windows PC (`KidGuard_Setup_Public.exe`)
1. Download and double-click **`KidGuard_Setup_Public.exe`** (if **Windows SmartScreen** appears, click **More info → Run anyway** — see Part 2.5 for `SHA256SUMS.txt` verification).
2. The 1-click installer runs **without requiring `firebase-admin.json`**, launches **`KidGuardService`** in the background (Family DNS proxy on `127.0.0.1` & `[::1]`), and opens **`KidGuard.Tray.exe`** in the System Tray.
3. A tray balloon notifies you: **"KidGuard đã sẵn sàng — hãy đăng nhập tài khoản phụ huynh"** (*KidGuard is ready — please sign in with your parent account*).

### Step 2: Install & Create an Account on the Parent's Android Phone (`KidGuard-Parent-Public.apk`)
> 📱 **Using an iPhone / iPad?** No `.apk` download needed — open **https://kidguard.pages.dev** in **Safari** to create your account and follow the Home Screen & Web Push steps in **[Part 2.6](#part-26-using-kidguard-web-app-on-iphone--ios-pwa--no-app-store-required)**.

1. Download and install **`KidGuard-Parent-Public.apk`** (Android 6.0+; allow *Install unknown apps* when prompted; if Google Play Protect warns about an unrecognized publisher, tap *More details → Install anyway*).
2. Open **KidGuard Phụ Huynh** → tap **"Dùng ngay trên Cloud miễn phí (0 file JSON)"** *(Use free Cloud now — 0 JSON files)*.
3. Switch to the **"Tạo tài khoản mới"** (*Create new account*) segment, enter your **Parent Email & Password** (min. 6 characters), tap **"Tạo tài khoản"**, and grant notification permission.
   - The app automatically initializes your isolated `/families/{uid}/config/global` defaults and syncs your FCM push token.

### Step 3: Link the PC to Your New Account
1. On the child's PC, in the **"Liên kết thiết bị KidGuard v3.1.0"** window *(or right-click the KidGuard System Tray shield → **"Đăng nhập / Liên kết tài khoản"**)*:
   - Stay on the **"☁️ Dùng ngay — 0 file JSON"** tab → select **"Đăng nhập"** (*Sign in*).
   - Enter the exact **Email & Password** created on your phone → click **"Đăng nhập"** *(both Android & PC login screens include a **"Quên mật khẩu?"** / Forgot Password button if you ever need a password reset email)*.
2. Choose **"Đăng ký máy tính mới"** (*Register new PC*, e.g., `Study PC - Minh`, keeping hardware-ID binding checked to prevent duplicates after Windows reinstalls) or **"Chọn thay thế máy đã có"** (*Replace existing PC*) → click **"Lưu & Kích hoạt"** (*Save & Activate*).
3. Done! The PC syncs heartbeats on a smart 45-second cadence (with instant sync whenever the active app, lock state, or alerts change), while instant push alerts flow through the **Cloudflare Worker FCM Relay**.
4. **The default PC Parent PIN is `1234`** (used for *Parent Mode* and *Unlock Protection for Uninstall/Maintenance* in Part 4) — change it right away in **Tab 4 (Settings)** after linking.

> **Setting up both Mom's and Dad's phones in Cloud Mode:** Install `KidGuard-Parent-Public.apk` on the second phone, tap **Dùng ngay trên Cloud miễn phí**, sign in with the **same** Email & Password, and set each device's role (**Bố** / **Mẹ**) in Tab 4.

---

## Option B (Advanced): Self-Hosted Firebase Spark (`self_hosted`)

If you prefer full database ownership under your own Google account (**also 100% free**), follow Part 0 → Part 1 → Part 2 below.

### Part 0: Create 1 Free Firebase Spark Project & Download Both JSON Files

1. Open https://console.firebase.google.com/ (sign in with your parent Gmail) → **Add project** → name it (e.g., `kidguard-family`) → **Create project**.
2. **Enable Parent Login:** Go to **Build → Authentication → Get started → Sign-in method** → enable **Email/Password** → open **Users → Add user** and create your parent Email + Password account.
3. **Create Firestore Database:** Go to **Build → Firestore Database → Create database** → choose your nearest region → **Start in production mode** → **Create**.
4. **Publish Security Rules:** Go to **Firestore → Rules**, paste the contents of [`firestore.rules`](../firestore.rules), and click **Publish**.
5. **Download File 1 — `firebase-admin.json` (for Windows PC):**
   - Click the **gear icon (⚙️)** next to **Project Overview** → select **Project settings**.
   - Switch to the **Service accounts** tab.
   - Under **Firebase Admin SDK**, scroll down and click **Generate new private key** → confirm **Generate key**.
   - A file named `your-project-firebase-adminsdk-xxxxx-yyyy.json` downloads to **Downloads**. *(Place it alongside `KidGuard_Setup_Public.exe`, rename it to `firebase-admin.json`, or load it directly under **"🔧 Chế độ nâng cao: Dùng Firebase riêng"** in the PC linking window).*
6. **Download File 2 — `google-services.json` (for Android — takes ~20s in the same place):**
   - Still inside **Project settings (⚙️)**, switch to the **General** tab.
   - Scroll to **Your apps** → click the **Android** icon.
   - Enter the exact **Android package name**: **`com.kidguard.parent`** → click **Register app**.
   - Click **Download `google-services.json`** and keep it on your PC (generate a pairing QR code on your PC and scan it with your phone in 2 seconds!).

> ⚠️ **Security Note:** Keep `firebase-admin.json` private for your family; never upload or share it publicly.

### Part 1: Windows PC Setup (`Self-hosted`)
1. Place **`firebase-admin.json`** (or `*firebase-adminsdk*.json`) alongside **`KidGuard_Setup_Public.exe`** before installing, **or** open the PC **"Liên kết thiết bị KidGuard v3.1.0"** window → switch to **"🔧 Chế độ nâng cao: Dùng Firebase riêng"** → click **"📂 Chọn tệp..."** to load `firebase-admin.json`.
2. Optionally enter your parent email (to verify it exists in Firebase Auth) and enter your **Parent PIN** (default is **`1234`**).
3. Choose **"Đăng ký máy tính mới"** or **"Chọn thay thế máy đã có"** → click **"Lưu & Kích hoạt"**.

> **Silent multi-PC deployment:** Place `firebase-admin.json` alongside the installer and run `Cai-Dat-An-Hoan-Toan.bat` as Administrator.

### Part 2: Android Parent App Setup (`Self-hosted`)
1. On the Login screen, tap **"Chế độ nâng cao: Dùng Firebase riêng (QR / JSON)"** *(or from Tab 4 tap **"Chuyển chế độ Cloud / Tự chủ"**)*.
2. On the **"Kết nối KidGuard cho gia đình"** screen, pick any of **3 connection methods**:
   - **Method 1 — Scan Pairing QR from PC (Recommended, 2 seconds):**
     1. On your Windows PC, right-click the **KidGuard** shield in the System Tray → click **"Tạo mã QR ghép đôi"** (*Generate Pairing QR*, also available inside the Self-Hosted tab).
     2. Select **`google-services.json`** on the PC. The displayed QR code encodes **only 4 public client fields** (`apiKey`, `appId`, `messagingSenderId`, `projectId`) and **never** includes any `private_key` or admin credential.
     3. On the Android phone, tap **"Quét mã QR từ máy tính"** (*Scan QR from PC*) and scan the screen — setup completes in 2 seconds!
   - **Method 2 — Pick `google-services.json` file:** Tap **"Chọn tệp `google-services.json`"** if you transferred the file to your phone.
   - **Method 3 — Paste JSON text:** Tap **"Dán nội dung JSON"** to paste the file content.
3. Sign in with the **Email & Password** created in Firebase Authentication (Part 0) and grant notification permission.
4. On subsequent launches (when App Lock is enabled in Tab 4), unlock via **Fingerprint / Biometrics** or tap **Enter Parent PIN** (the default PIN is **`1234`** — change it right away in Tab 4!).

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

## Part 2.6: Using KidGuard Web App on iPhone / iOS (PWA — No App Store Required)

If you use an **iPhone or iPad**, you do not need to sideload or install anything from the App Store — use the official full-screen **KidGuard Web App (PWA)** at:

- **Official Live URL:** https://kidguard.pages.dev *(or your own domain if self-hosting via [web-app/DEPLOY_WEB_VI.md](../web-app/DEPLOY_WEB_VI.md))*

### 1. Requirements on iPhone / iPad
- **iOS 16.4 / iPadOS 16.4 or newer** (required by Apple for Web Push notifications).
- Must be opened in Apple's **Safari** browser *(do not use Chrome or an in-app browser inside Messenger/Zalo/Facebook, as iOS only permits PWA Home Screen installation and Web Push from Safari)*.

### 2. Install to iPhone Home Screen (20 Seconds)
1. Open **Safari** on your iPhone and navigate to **https://kidguard.pages.dev**.
2. Tap the **Share** button (the square with an upward arrow in the bottom toolbar).
3. Scroll down and tap **Add to Home Screen** → confirm the name `KidGuard` → tap **Add**.
4. Exit Safari and **always open KidGuard from the Home Screen icon** so it runs full-screen as a standalone PWA and enables Web Push notifications.

### 3. Sign In & Sync with the Child's PC (Zero-JSON Cloud or Self-Hosted)
- **Default Mode (`Family Cloud — 0 JSON files`):** Pre-selected out of the box. Sign in with the exact same parent **Email & Password** linked on your PC (or switch to **Tạo tài khoản mới** if this is your first device).
- **Advanced Mode (`Self-Hosted Firebase`):** Tap **"Chế độ nâng cao: Dùng Firebase riêng (QR / JSON)"** and connect via any of 3 options:
  1. **Scan QR from PC:** Right-click the Windows System Tray shield → *Tạo mã QR ghép đôi* → scan using Safari's HTTPS camera.
  2. **Pick JSON File:** Load `google-services.json` or Firebase Web config JSON.
  3. **Paste JSON:** Paste your JSON configuration directly.
- **Multi-Parent Simultaneous Use:** One parent can use Android (`KidGuard-Parent-Public.apk`) while the other uses iPhone PWA (`https://kidguard.pages.dev`) under the **same Email & Password**, tagging each device **Mom / Dad** in **Tab 4 (Settings)**.

### 4. Enable Web Push Notifications on iPhone
1. Once signed in inside the **Home Screen** PWA, open **Tab 4 (Settings)** → scroll to **Web Push Notifications** (`Thông báo đẩy`).
2. Tap **Enable Web Push** and tap **Allow** when iOS asks for notification permission.
3. This registers your iPhone's push token into `parentFcmTokens` alongside any Android devices — blocked-site alerts, extra-time requests, and tamper warnings appear right on your iPhone lock screen and route straight to the matching tab when tapped.

> **Note on `VAPID Key` between modes:**
> - **Family Cloud Mode (Default):** Web Push (`webAppId` & `VAPID Key`) is already pre-configured — just add the site to your Home Screen and tap enable.
> - **Self-Hosted Firebase Mode:** Scanning the PC QR code or loading Android's `google-services.json` supplies the 4 core client fields (enough for monitoring, time grants, logs, and rules) but does **not** include a `VAPID Key`. To receive Web Push notifications on iPhone in Self-Hosted mode, add a **Web App** and generate a **Web Push certificate (`VAPID Key`)** in your own Firebase Console, paste it into the **Web Push VAPID Key** field (on the Self-Hosted setup modal or Tab 4), and add your Web App domain under **Authentication → Settings → Authorized domains**.

### 5. Enable 4-Digit PIN Web App Lock
- In **Tab 4 (Settings)**, toggle **Web App PIN Lock** (`Khóa Web App bằng mã PIN`) and set a 4-digit PIN.
- When reopening the app or returning after **> 60 seconds in the background**, the PIN screen locks automatically so kids cannot grant themselves extra time on an unlocked parent phone.

### 6. Quick iOS Troubleshooting
| iPhone Symptom | Cause & Fix |
|---|---|
| Web Push button missing or shows unsupported | You opened the page in Chrome, an in-app browser, or a regular Safari tab. Open **https://kidguard.pages.dev** in **Safari**, tap **Add to Home Screen**, and launch from the Home Screen icon. |
| Notifications denied earlier and no alerts arrive | Open **iPhone Settings → Notifications → KidGuard** → enable **Allow Notifications**, then return to **Tab 4** in KidGuard and tap to resync Web Push. |
| Login fails with `auth/unauthorized-domain` (custom self-hosted domains only) | Open **Firebase Console → Authentication → Settings → Authorized domains** and add your Web App hostname (without `https://`). |

---

## Part 3: Navigating the 4 Tabs on Android & iOS Web App

### 1. Tab 1 — Devices Overview (`DevicesScreen`)
- **Hero Shield Banner:** Shows online PCs, today's blocked domains, and total screen time across all devices.
- **Smart Sorting, 1-Tap Approvals & One-Time Code (`v3.1.0`):**
  - Online PCs always appear at the top with clear status badges when **Pause Internet (Offline PC)** or **Exam Allowlist Mode** is active.
  - When a child requests extra time or taps **"🙋 Xin bố/mẹ cho chạy tệp này"** (blocked executable) / **"🙋 Xin bố/mẹ mở trang web vừa bị chặn"** (recently blocked site), a 1-tap approval card appears right on Tab 1: **Approve Once (15m)**, **Always Allow** (pinned by file **SHA-256** or domain allowlist), or **Deny**.
  - Tap the **Key icon (One-Time Code)** in the Tab 1 AppBar to view your **6-digit TOTP code (rotates every 15 minutes, works offline)**.
- **Quick Action Dock under every device card:**
  1. **Thêm giờ (Grant Time):** Quick-pick `5–60` min or enter a custom duration + personal message, optionally deducting from the child's **Reward Bank**.
  2. **Nhắn tin (Send Message):** Show a prominent message window on the PC; toggle **Require app close** to keep it locked until the child closes the entertainment app.
  3. **Cắt mạng (Pause Internet) & Lock / Unlock:** Pause Internet access (`30m / 60m / Until resumed`) while keeping the PC unlocked for offline study, or lock/unlock the screen remotely.
  4. **Tắt máy (Remote Shutdown):** Trigger a `60s` or `10s` shutdown countdown (persisted across app restarts) with a prominent **Cancel Shutdown** button.
- **Deleting Old Disconnected PCs or Renaming Cards (3 methods):**
  - Tap the **3-dot menu (`⋮`)** in the Tab 1 AppBar → choose **"Xóa các máy cũ không còn kết nối"** (*Delete old disconnected PCs*) with the optional **"Xóa luôn lịch sử chặn web của các máy này"** checkbox, or choose **"Chọn nhiều máy để xóa"** (*Select multiple PCs to delete*).
  - Tap the **3-dot menu (`⋮`)** on an individual card to rename or delete a single device (in Cloud Mode, deleting a PC cleanly signs out the old PC session).
  - Or **long-press** any card to enter batch selection mode, tap **Select Offline** (`Chọn máy ngoại tuyến`), and press the **Trash** icon to clean up old profiles in batches.

### 2. Device Detail Center (`DeviceDetailScreen` — tap any card)
Organized cleanly into **3 segmented tabs** (*Điều khiển*, *Thống kê*, *Lịch & Giới hạn*):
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
- **Exam Allowlist Mode (`Mùa thi — Chỉ cho phép`, `v3.1.0`):**
  - Activate one-tap strict study mode (`30 / 60 / 90 / 120` min or indefinite) that blocks the entire Internet except approved study domains (`examAllowedDomains`, editable right from the card).
- **Today Only Override (`Chỉ hôm nay thôi`, `v3.1.0`):**
  - Grant extra daily minutes, extend tonight's bedtime, or disable curfew **for today only** — automatically resets after `00:00` without touching your regular weekly schedule.
- **Per-App Daily Limits (`Hạn mức riêng từng ứng dụng`, `v3.1.0`):**
  - Set individual daily caps per app/game (with live usage progress bars). Children receive friendly 5m/1m tray warnings, and when exceeded KidGuard closes **only that app** so the PC stays available for schoolwork.
- **Weekday vs. Weekend Schedules:** Configure independent daily quotas and curfew hours for **Mon–Fri** (default `60m`) and **Sat–Sun** (default `120m`, weekend curfew `22:30 – 07:00`).

### 3. Tab 2 — Blocked Logs & Security Alerts (`BlockedLogsScreen`)
- Grouped by date (*Today*, *Yesterday*, etc.) with device and category filter chips (*Adult*, *Gambling*, *Phishing*, *Security Alerts*).
- Attempts to run uninstallers, VPN/Proxy tools, VPN browsers (Opera / Opera GX), unknown `.exe`/`.msi`/script installers from `Downloads` or `USB` (`DownloadGuard`), or tamper with the Windows clock appear highlighted in red.
- Tap **Allow this site** (`Cho phép trang này`) on any false-positive educational site to whitelist it immediately.
- Pull down to refresh or open `⋮` in the AppBar to **Delete logs from old disconnected PCs** (*Xóa lịch sử máy cũ không còn kết nối*), **Delete logs older than 30 days**, or **Delete all filtered logs**.

### 4. Tab 3 — Games & Web Rules (`RulesScreen`)
- **1-Tap Quick Service Block Grid (`v3.1.0`):** Toggle 7 major services (**TikTok, Roblox, Discord, Steam, Twitch, Facebook, AI Chat**) in a 2-column grid — blocks both primary and CDN domains with zero manual lists.
- **Always Allowed Study Apps & Exam Mode Domains (`v3.1.0`):** Manage `alwaysAllowedApps` (exempt from entertainment quotas) and `examAllowedDomains` (allowed during Exam Mode), both with one-tap *Restore Defaults*.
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
- **One-Time Parent Access Code — Offline 6-Digit TOTP (`v3.1.0`):** Displays a live 6-digit RFC 6238 code rotating every 15 minutes (works offline via cached secret) plus a **"One-time code only on PC (Disable static PIN)"** switch to prevent kids from reusing an observed static PIN.
- **Advanced Protection Toggles:**
  - Toggle **Enforce SafeSearch (Google/Bing/DuckDuckGo — on by default)**, **YouTube Restricted Mode**, **Block VPN & Proxy**, **Block VPN Browsers (Opera / Opera GX)**, **Block unknown `.exe`/`.msi` from Downloads & USB (`DownloadGuard`)**, and **20-20-20 Eye Care Reminders**.
  - On the PC side, `KidGuardService` locks `cloud_session.dat` & `totp_secret.dat` (DPAPI) or `firebase-admin.json` strictly to `SYSTEM` & `Administrators` via an authenticated **Named Pipe Proxy**, closes DoH/Incognito/Guest bypasses across **Chrome, Edge, Firefox, Brave, and Cốc Cốc**, and fixes the 45-second mute trap.
- **JSON Config Backup & Restore:**
  - Export all filters, quotas, service blocks, and Focus schedules to `kidguard_backup_YYYYMMDD.json` via **Share** (with automatic **Clipboard** fallback).
  - Restore safely from a `.json` file or pasted JSON without ever exporting or overwriting your TOTP secret, parent PIN, or FCM tokens.
- **Connection Mode & Push Notifications (FCM):**
  - Displays active mode (`Cloud miễn phí (0 file JSON)` or `Tự chủ Firebase riêng (<projectId>)`) with a **"Chuyển chế độ Cloud / Tự chủ"** switch action.
  - Check **FCM Push Status** (`Trạng thái thông báo đẩy (FCM)`) and tap to resync your device token anytime.
- **SHA-256 Verified OTA Auto-Updates:**
  - **Windows PC (`autoUpdatePc`):** Toggle **"Tự động cập nhật PC Agent"** so `KidGuard.Service` automatically checks GitHub Releases, verifies **`SHA256`** against `SHA256SUMS.txt`, and performs a silent in-place upgrade while preserving all local settings, connection mode, and credentials.
  - **Android App:** Tap **"Phiên bản v3.1.0+12 & Kiểm tra cập nhật"** → download and install the new APK directly inside the app with a live **`%` progress bar** and automatic `SHA256` verification.
- **Global Limits** & **Change PC Parent PIN**.

---

## Part 4: PC System Tray & Safe PIN-Protected Uninstallation

Right-click the **KidGuard** shield icon in the Windows notification area:
- **Sign In / Link Account (`Đăng nhập / Liên kết tài khoản`, requires One-Time Code / PIN when linked):** Open the *Liên kết thiết bị KidGuard v3.1.0* window to sign in to Cloud mode, switch family accounts, switch to Self-Hosted Firebase, or re-link an existing PC profile.
- **Status (`Trạng thái`):** Opens the Windows 11 Fluent status dashboard with **3 Bento KPI cards**, displaying all connection, live session, daily quota, **Pause Internet / Exam Mode** status pills, Today Override curfew, and sync details in full without scrollbars.
- **🙋 Request Unblock for Recently Blocked Site (`Xin bố/mẹ mở trang web vừa bị chặn`, `v3.1.0`):** Sends a 1-tap approval request to parents for the most recent non-security website blocked within the last 5 minutes.
- **Generate Pairing QR (`Tạo mã QR ghép đôi`):** Select `google-services.json` to display a 2-second pairing QR code for Self-Hosted Android setup (contains only 4 public client fields, never `private_key`).
- **Parent Mode (`Chế độ Bố/mẹ dùng máy`):** Unlock full unrestricted access for `30 / 60 / 120` minutes using your 6-digit One-Time Code (or static PIN if enabled).
- **Unlock Protection for Uninstall/Maintenance (`Mở khóa bảo vệ để gỡ/bảo trì`):** Enter your 6-digit One-Time Code (or static PIN if enabled) to unlock the self-defense shield for **15 minutes**, enabling Exit or safe **Uninstall KidGuard** (`unins000.exe`). While locked, *Your Uninstaller!*, *Revo*, *IObit*, and unauthorized uninstaller launches are terminated automatically and reported to the parent phone.
- Uninstalling cleanly restores IPv4/IPv6 network adapters to **DHCP** and removes browser policy registry values.

---

## Part 5: Troubleshooting

| Issue | Resolution |
|---|---|
| PC/App shows *"CloudDefaults chưa được cấu hình sẵn"* (Cloud Defaults unconfigured) | You are using an unconfigured self-build/fork without `cloud-config.json`. Switch to **"Chế độ nâng cao: Dùng Firebase riêng"** (Option B), or follow [CLOUD_DEPLOY_GUIDE_VI.md](CLOUD_DEPLOY_GUIDE_VI.md) to deploy your own zero-JSON Cloud backend. |
| PC installed in Cloud Mode does not appear in the Android app | Ensure both Android and the PC *Liên kết thiết bị* window signed in with the **exact same Email & Password**, and click **Lưu & Kích hoạt** on the PC. |
| Not receiving FCM push alerts in Cloud Mode | Open **Tab 4 (Settings) → Trạng thái thông báo đẩy (FCM)** and tap to resync your token; if self-deploying the backend, verify `pushRelayUrl` and your Worker `/health` endpoint ([`cloud-relay/DEPLOY_EN.md`](../cloud-relay/DEPLOY_EN.md)). |
| Android app says *"KHÔNG nạp hoặc quét tệp `firebase-admin.json`"* | You selected the PC Admin SDK JSON by mistake. On Android in Self-Hosted mode, pick **`google-services.json`** or scan the pairing QR from the PC. |
| Self-Hosted login fails or data never loads on Android | Verify **Authentication (Email/Password)** is enabled, **Firestore Database** is created, and [`firestore.rules`](../firestore.rules) is **Published**. |
| Inspect Tray startup diagnostics | Open `C:\ProgramData\KidGuard\tray_startup.log`. |
| Restore normal DNS after unexpected shutdown during maintenance | Run `tools\Restore-DNS.bat` as Administrator to reset adapters back to DHCP and clear KidGuard browser policies (Chrome, Edge, Brave, Cốc Cốc, Firefox). |
| Clean up old PC profiles after reinstalling Windows | Use the 3-dot delete menu or long-press multi-select delete in Tab 1 (old Cloud-linked PCs automatically disconnect and sign out). |
