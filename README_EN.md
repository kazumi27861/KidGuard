<div align="center">

# 🛡️ KidGuard v3.1.0 — Family PC Parental Control & Screen-Time Suite

**Free Non-Commercial • Open-Source Mobile/Web/Cloud (Closed-Source PC Agent for Anti-Tamper)**

[🇻🇳 Tiếng Việt](README.md) | **🇬🇧 English** | [🌐 Web App iOS/PWA](https://kidguard.pages.dev) | [📘 Hướng dẫn tiếng Việt](docs/USER_GUIDE_VI.md) | [📗 Full User Guide (EN)](docs/USER_GUIDE_EN.md) | [🚀 Web App Deploy (VI)](web-app/DEPLOY_WEB_VI.md) | [☁️ Cloud Go-Live Guide (VI)](docs/CLOUD_DEPLOY_GUIDE_VI.md)

[![License: Non-Commercial / Source-Available](https://img.shields.io/badge/License-Non--Commercial%20%2F%20Source--Available-orange.svg)](LICENSE)
[![Source Model](https://img.shields.io/badge/Source-App%2FWeb%2FCloud%20Public%20%7C%20PC%20Closed-4F46E5.svg)](#source-transparency)
[![Version](https://img.shields.io/badge/Version-3.1.0-4F46E5.svg)](../../releases)
[![PC Agent](https://img.shields.io/badge/PC%20Agent-v3.1.0%20Windows%20x64-512BD4.svg)](#quick-install-just-2-files--zero-json-ready)
[![Mobile App](https://img.shields.io/badge/Parent%20App-v3.1.0%2B12%20APK%20%2B%20Flutter-02569B.svg)](#quick-install-just-2-files--zero-json-ready)
[![Web App](https://img.shields.io/badge/Web_App-v3.1.0%20iOS%20%2F%20PWA%20(Live)-10B981.svg)](https://kidguard.pages.dev)
[![Tests](https://img.shields.io/badge/Unit%20Tests-196%20Passed%20(85%20xUnit%20%2B%2051%20Flutter%20%2B%2047%20Vitest%20%2B%2013%20Worker)-10B981.svg)](#key-features-pc-agent-v310--android-app-v31012--web-app-pwa-v310)
[![Cloud](https://img.shields.io/badge/Backend-Firebase%20Spark%20%2B%20Cloudflare%20Workers%20(Free)-FFCA28.svg)](#2-flexible-connection-modes-zero-json-cloud--self-hosted)
[![Privacy](https://img.shields.io/badge/Privacy-ZERO%20Screenshots-10B981.svg)](#privacy--security-pledge)

</div>

**KidGuard** is a **free, non-commercial family PC parental control and child safety suite** — **open-source Mobile/Web/Cloud with a closed-source PC Agent for anti-tamper protection** — running on **Windows 10/11**, paired with a remote control app for **Android** and a **mobile-first Web App PWA for iPhone / iPad / Desktop** (**https://kidguard.pages.dev** — zero App Store install required). It helps parents build healthy screen habits while respecting privacy (**zero screenshots, zero keylogging**):

- ⏱️ **Smart Screen-Time Management:** Automatically enforces continuous play/YouTube session limits, separate weekday and weekend daily quotas, night curfews, and 20-20-20 eye-care reminders.
- 🛡️ **4-Layer Web & Download Protection:** Blocks adult, gambling, and scam websites across DNS and browsers, prevents VPN/Incognito bypasses, and blocks untrusted `.exe`/`.msi` files launched from `Downloads` or USB drives.
- 📚 **Study Focus & Positive Rewards:** Automates recurring weekly **Focus Mode ("Giờ học bài")** schedules (with optional Educational YouTube allowance) and encourages good habits through a **Reward Bank** of bonus minutes.
- 📱 **Real-Time Remote Control & Push Alerts:** Check active apps from your phone, approve or deny extra-time requests, send on-screen parent messages, remotely lock or shut down the PC, and receive instant alerts for blocked sites or tamper attempts.

Get started with just **2 installers** and choose between **2 completely free modes**: **30-second Family Cloud (Zero JSON)** or **Self-Hosted Firebase Spark**.

---

## 🔍 Source Transparency

| Component | Source Status | Scope & Transparency Pledge |
|---|---|---|
| **Mobile App, Web App, Cloud & Tools** | ✅ **Open Source / Public** *(100% auditable in this repository)* | • [`mobile-app/`](mobile-app/) — Android Flutter Parent App<br>• [`web-app/`](web-app/) — iPhone/iPad & Desktop PWA Web App<br>• [`cloud-relay/`](cloud-relay/) — Cloudflare Worker FCM push relay<br>• [`firestore.rules`](firestore.rules) — Per-family data isolation rules (`/families/{uid}/...`)<br>• [`tools/`](tools/) — Emergency DHCP DNS recovery script & guides |
| **PC Agent (`KidGuard_Setup_Public.exe`)** | 🔒 **Closed Source** *(Distributed as a SHA-256 verified binary on [GitHub Releases](../../releases))* | The Windows Service & Tray binary is kept closed-source to reduce bypass/anti-tamper probing and prevent unauthorized commercial repackaging.<br>**Transparency pledge:** Verified by `SHA256SUMS.txt`, **100% free**, **ZERO screenshots**, **ZERO keylogging**, plus open-source [`tools\Restore-DNS.bat`](tools/Restore-DNS.bat) to restore normal DNS anytime. |

---

## 🔀 2 Flexible Connection Modes (Zero-JSON Cloud & Self-Hosted)

| Mode | Best For | Setup Flow | Security & Push Architecture |
|---|---|---|---|
| ☁️ **Default — Family Cloud ("Zero-JSON Ready")** | Everyday parents who want instant 30-second setup | Install `KidGuard_Setup_Public.exe` & `KidGuard-Parent-Public.apk` → **Create Email/Password Account** → **Ready in 30 seconds** | Strict per-family Firestore isolation at `/families/{uid}/...` ([`firestore.rules`](firestore.rules)); Windows PC session encrypted via **DPAPI (`LocalMachine`)** (`cloud_session.dat`); **FCM HTTP v1** push alerts relayed via free **Cloudflare Worker** ([`cloud-relay/`](cloud-relay/DEPLOY_EN.md)). |
| 🔧 **Advanced — Self-Hosted Firebase (`self_hosted`)** | Families who want 100% private ownership on their own Google Firebase project | Create 1 free Firebase Spark project → load `firebase-admin.json` on PC & **Scan PC QR Code** (or load `google-services.json`) on Android | All telemetry stays strictly inside your own Firebase project; `firebase-admin.json` is ACL-locked to `SYSTEM`/`Administrators` behind a hardened Named Pipe Proxy. |

> [!NOTE]
> **Live out of the box on Release `v3.1.0`:** Official builds on **[GitHub Releases](../../releases)** come pre-connected to the free community Firebase Cloud + Cloudflare Worker FCM relay — parents simply **sign up and start in 30 seconds with zero JSON files**. If traffic spikes ever hit the shared Firebase Spark daily free quota, simply tap **"Chuyển chế độ Cloud / Tự chủ"** in **Tab 4 (Settings)** to switch to **Option B** and keep running 100% free with your own dedicated quota. *(For fork maintainers deploying their own separate backend, see [`docs/CLOUD_DEPLOY_GUIDE_VI.md`](docs/CLOUD_DEPLOY_GUIDE_VI.md)).*

---

## ✨ Key Features (PC Agent v3.1.0 | Android App v3.1.0+12 | Web App PWA v3.1.0)

| Area | Capabilities |
|---|---|
| 🙋 **1-Tap Approval for Blocked Files & Websites (`v3.1.0`)** | When `DownloadGuard` blocks an untrusted `.exe`/`.msi`/script from `Downloads`/USB or DNS blocks a study site, the child can request permission right from the PC (**"🙋 Xin bố/mẹ cho chạy tệp này"** or Tray menu **"🙋 Xin bố/mẹ mở trang web vừa bị chặn"**). Parents receive an instant push card to **Approve Once (15m)**, **Always Allow** (pinned strictly by file **SHA-256** hash so modified binaries are re-blocked automatically, or domain allowlist), or **Deny**. |
| 🔐 **Offline 6-Digit 15-Min TOTP Parent Access Code (`v3.1.0`)** | **RFC 6238 HMAC-SHA1** 6-digit access code rotating every **15 minutes**, working **100% offline** across PC (secret encrypted via **DPAPI** inside `KidGuard.Service`, never exposed to Tray), Android, and Web App PWA. Optional **"One-time code only on PC (Disable static PIN)"** toggle eliminates shoulder-surfing risks. |
| 🎯 **Per-App Limits, Always Allowed Apps & "Today Only" (`v3.1.0`)** | • **Always Allowed Study Apps:** Exempt educational tools (`Word`, `Excel`, `PowerPoint`, `VS Code`, `Zoom`, `Teams`, `OneNote`, etc.) from entertainment quotas.<br>• **Per-App Daily Limits:** Cap specific games/apps individually (5m/1m tray warnings; closes **only** the exceeded app so the PC stays open for homework).<br>• **Today Only Override:** Grant one-day extra quota, a later bedtime, or bedtime exemption for today only — auto-expires after `00:00`. |
| 🌐 **DNS Pro — SafeSearch, 7-Service Block Grid & Exam Mode (`v3.1.0`)** | • **Always-On SafeSearch** enforced for Google, Bing, and DuckDuckGo.<br>• **1-Tap 7-Service Block Grid:** Instantly block `TikTok`, `Roblox`, `Discord`, `Steam`, `Twitch`, `Facebook`, or `AI Chat` (primary + CDN domains, 10s TTL).<br>• **Exam Allowlist Mode:** Block the entire Internet except approved study sites (`examAllowedDomains`). |
| ☁️ **Family Cloud "Zero-JSON Ready"** | No Firebase Console setup and zero JSON file transfers required! Install the public PC & Android builds, create one Email/Password parent account (with built-in **"Quên mật khẩu?"** / Password Reset via email on both Android & PC), name your child's PC, and start protecting in **30 seconds**. Every family's data is strictly isolated under `/families/{familyUid}/...` in [`firestore.rules`](firestore.rules). |
| ⚡ **Zero-Cost Cloudflare Worker FCM Relay & DPAPI Security** | • **Zero-Dependency FCM Relay ([`cloud-relay/`](cloud-relay/)):** Runs on **Cloudflare Workers Free** (100,000 req/day). Verifies Firebase ID tokens, enforces a 60 req / 10 min per-family rate limit, signs OAuth2 JWTs via Web Crypto, dispatches high-priority FCM HTTP v1 alerts, and prunes dead tokens.<br>• **Zero Embedded `firebase-admin.json`:** PC Cloud sessions and TOTP secrets are encrypted locally using **Windows DPAPI (`DataProtectionScope.LocalMachine`)** (ACL locked to `SYSTEM` & `Administrators`), with smart 45s heartbeat throttling and immediate sync on app/state/alert changes. |
| 📷 **Self-Hosted Mode & 2-Second QR Pairing (`self_hosted`)** | Full v2.x self-hosted Firebase Spark support preserved: click **"Tạo mã QR ghép đôi"** (*Generate Pairing QR*) in the PC System Tray (encodes **only 4 public client fields**: `apiKey`, `appId`, `messagingSenderId`, `projectId` — **never** `private_key`) → scan in Android in **2 seconds**. Switch seamlessly between Cloud and Self-Hosted in Tab 4. |
| 🔄 **SHA-256 Verified OTA Auto-Updates** | • **Windows PC:** `KidGuard.Service` checks GitHub Releases, downloads the new installer, verifies its **`SHA256`** hash against `SHA256SUMS.txt`, and silently upgrades in place while preserving your config & connection mode (`autoUpdatePc` toggle in Tab 4).<br>• **Android App:** Downloads and installs release APKs directly in-app with a live `%` progress bar and automatic `SHA256` verification. |
| 🌐 **iPhone / iOS & Desktop Web App PWA (`web-app/`)** | Parents on iPhone or iPad simply open **Safari → https://kidguard.pages.dev → Add to Home Screen** for a native-feeling standalone app with **no App Store install**. Supports **iOS 16.4+ Web Push notifications**, a **4-digit PIN app lock**, both **Zero-JSON Cloud** and **Self-Hosted Firebase (Safari QR scanner / JSON)**, and full `v3.1.0` 4-tab parity with Android. |
| 🧪 **196 Automated Unit Tests Across All 4 Stacks** | Verified end-to-end across **85 xUnit tests** (.NET 8 PC Core, RFC 6238 TOTP, SHA-256 Approvals, AppQuota, 7-step DNS Pro & Cloud REST/DPAPI), **51 Flutter tests** (Android UI, cross-platform TOTP, ShutdownRegistry, Cloud/Self-hosted), **47 Vitest tests** (Web App PWA TOTP, Backup/Restore secret stripping, Service Worker, Reward Bank, best-effort summary), and **13 Node.js tests** (Cloudflare Worker auth, JWT, rate-limit, FCM HTTP v1 + Web Push deep-link & token pruning). |
| ⏱️ **Session Limits, Daily Quotas & Curfews** | Continuous session timer (30m play / 15m break reset) **plus** separate daily totals for **Weekdays (Mon–Fri, default 60m)** and **Weekends (Sat–Sun, default 120m)**, with dedicated weekday and weekend **Curfew** windows (`22:30 – 07:00`). |
| 📅 **Recurring Weekly Focus Schedules & Educational YouTube** | Configure automatic weekly **Focus Mode ("Giờ học bài")** schedules (Mon–Sun, start–end time) or start one-tap `30 / 45 / 60 / 90` min Focus Mode; **Educational YouTube** lets study videos matching `educationalYoutubeKeywords` play without deducting quota while closing entertainment tabs in **~2 seconds**. |
| 🧱 **Untrusted Installer & Script Blocking (`DownloadGuard`)** | Blocks unknown `.exe`, `.msi`, and scripts (`.bat`, `.cmd`, `.ps1`, `.vbs`, etc.) launched from **`Downloads`** and **`USB`** drives whenever **Parent Mode** is off. |
| 📊 **Automatic Weekly Digest & JSON Backup/Restore** | Every **Sunday from 20:00**, compiles a weekly usage & safety summary into a **Bento card** on Device Details plus a **`WEEKLY_DIGEST`** push notification; export/restore rules, quotas, and Focus schedules via `.json` in Tab 4 without overwriting PINs or FCM tokens. |
| ⭐ **Reward Bank & Parent Role Identity** | Parents grant instant reward minutes (`+15m Homework`, `+15m Reading`, `+10m Chores`) via Firestore Transactions; tag each parent phone (**Dad** / **Mom** / custom) for `lastActionSummary`, and use **Parent Mode** (`30/60/120m`) when parents borrow the PC. |
| 🛡️ **4-Layer Web Filtering & Anti-Bypass Hardening** | • Family DNS proxy (`1.1.1.3` + `94.140.14.15` + IPv6 `::1`), forced SafeSearch, forced **YouTube Restricted Mode** (`restrictmoderate.youtube.com`, 30s TTL), and **Layer-4 `Ctrl+W`** paired with **Title Whitelist Keywords** (`whitelistTitleKeywords`).<br>• Blocks DoH, Incognito/Guest across **Chrome, Edge, Firefox, Brave, Cốc Cốc**, optional **Opera / Opera GX** blocking, **`VpnShield`**, **Network Clock Tamper Detection**, **45s mute-trap fix**, **20-20-20 Eye Care**, and **PIN-Protected Anti-Uninstall**. |
| 🚀 **UniKey-Style Auto-Startup, Offline Queue & Biometric App Lock** | `KidGuard.Tray` runs as `asInvoker` via `HKLM\...\Run` (`--autostart`), initializes the tray icon immediately before network calls, buffers logs in isolated Service/Tray offline queues, and locks the mobile app with **Biometrics / PIN**. |

---

## 🔐 Privacy & Security Pledge

- 🚫 **ZERO Screenshots & ZERO Keylogging:** KidGuard never captures screenshots, webcam frames, microphone audio, or global keyboard/mouse hooks.
- 🛡️ **Strict Tenant Isolation & Zero Embedded Admin Keys:**
  - In **Family Cloud Mode (`cloud_shared`)**, each family is strictly isolated to `/families/{familyUid}/...` by [`firestore.rules`](firestore.rules) (`request.auth.uid == familyUid`); public installers **never embed `firebase-admin.json`**; PC sessions are encrypted via **Windows DPAPI**.
  - In **Self-Hosted Mode (`self_hosted`)**, all telemetry, logs, and rules reside 100% inside your family's own Firebase Spark project.
- 🔑 **Hybrid Source Distribution:** This public repository provides full source-available code for the **Android Parent App (`mobile-app/`)**, **iOS/Desktop Web App PWA (`web-app/`)**, **Cloudflare Worker FCM + Web Push Relay (`cloud-relay/`)**, **Firestore Rules (`firestore.rules`)**, config tooling (`apply-cloud-config.ps1`), recovery utilities (`tools/`), and guides. The **Windows PC Agent (`KidGuard_Setup_Public.exe`)** is kept closed-source to prevent anti-tamper bypass probing and unauthorized commercial repackaging, and is published free with `SHA256SUMS.txt` on **[GitHub Releases](../../releases)**.
- 📖 **Personal & Non-Commercial License:** Free for personal, family, and non-profit educational use; commercial resale or SaaS hosting is prohibited (see [`LICENSE`](LICENSE)).

---

## 🏗️ Architecture

```mermaid
flowchart LR
    subgraph PC["💻 Child's Windows 10/11 PC (x64 — v3.1.0)"]
        SVC["KidGuard.Service (.NET 8 SYSTEM)<br/>• DNS Pro (SafeSearch, 7 Services & Exam Mode) & SHA-256 DownloadGuard<br/>• Cloud REST Bridge + DPAPI cloud_session.dat & totp_secret.dat<br/>• Or Admin SDK + Named Pipe Proxy (self_hosted)"]
        TRAY["KidGuard.Tray (WPF asInvoker HKLM Run)<br/>• Dual-Mode Login, Per-App Limits, Always Allowed & Today Override<br/>• 1-Tap File/Web Approvals, Eye Care 20-20-20 & Offline TOTP"]
        SVC <-->|"Named Pipe Proxy + runtime_state.json"| TRAY
    end

    subgraph RELAY["⚡ Cloudflare Workers Free ($0)"]
        WK["kidguard-fcm-relay (cloud-relay/)<br/>• Verifies Firebase ID Token + 60/10m Rate Limit<br/>• Signs Web Crypto JWT & sends FCM HTTP v1"]
    end

    subgraph FB["☁️ Firebase Spark (cloud_shared / self_hosted)"]
        AUTH["Firebase Auth (Email/Password)"]
        FS[("Cloud Firestore<br/>cloud_shared: /families/{uid}/...<br/>self_hosted: /config, /devices, /blocked_logs")]
        FCM["Firebase Cloud Messaging"]
    end

    subgraph MOBILE["📱 Parent's Android Phone (Flutter v3.1.0+12)"]
        APP["KidGuard Parent App (Material 3)<br/>• Zero-JSON Cloud Mode (30s Sign-Up/Sign-In)<br/>• 1-Tap Approvals, Offline TOTP & Exam Mode<br/>• 7-Day BarChart, Focus Schedules, Reward Bank & OTA SHA256"]
    end

    subgraph WEB["🌐 iPhone / iPad / Desktop (Web App PWA v3.1.0)"]
        PWA["KidGuard Web App (https://kidguard.pages.dev)<br/>• Safari Add to Home Screen (No App Store)<br/>• iOS 16.4+ Web Push + 4-Digit PIN Lock + Offline TOTP<br/>• Full v3.1.0 4-Tab Control + Safari QR Scanner"]
    end

    PC <-->|"Auth REST + Firestore v1 REST (or Admin SDK)"| FS
    PC -->|"Bearer idToken (cloud_shared)"| WK
    WK -->|"Reads parentFcmTokens"| FS
    WK -->|"FCM HTTP v1 + Web Push"| FCM
    FCM --> APP
    FCM --> PWA
    APP <-->|"Auth & Firestore Rules"| AUTH
    APP <-->|"Monitor & Control"| FS
    PWA <-->|"Auth & Firestore Rules"| AUTH
    PWA <-->|"Monitor & Control"| FS
```

---

## 📥 Quick Install (Just 2 Files — Zero-JSON Ready)

Everyday parents do **not** need .NET, Flutter, or GitHub Actions. Simply download **2 prebuilt files** from **[GitHub Releases](../../releases)**:
- 💻 **`KidGuard_Setup_Public.exe`** (for the child's Windows 10/11 x64 PC)
- 📱 **`KidGuard-Parent-Public.apk`** (for the parent's Android phone)

### 📱 Using KidGuard on iPhone / iPad / Browser (Web App PWA — No App Store Needed)

Parents on **iPhone (iOS 16.4+)**, **iPad**, or any desktop browser can open the official live Web App immediately at **https://kidguard.pages.dev** (using the exact same account as your PC and Android phone):

1. Open **Safari** on your iPhone *(do not use Chrome or an in-app browser from Messenger/Zalo)* and go to: **https://kidguard.pages.dev**
2. Tap **Share** (the square with an upward arrow at the bottom) → **Add to Home Screen** → **Add**.
3. Launch **KidGuard** from your iPhone Home Screen → stay on **Cloud gia đình (0 file JSON)** → **Sign Up** or **Sign In** with the same Email & Password linked to your PC *(Mom's iPhone and Dad's Android can stay signed in simultaneously)*.
4. Open **Tab 4 (Settings)** → enable **Web Push Notifications** and tap **Allow** when iOS asks for permission; you can also enable a **4-digit PIN Web App Lock** right below it.
5. For **Self-Hosted Firebase** mode, switch modes on the login/Settings screen to scan the **PC Pairing QR code** via Safari HTTPS camera, upload a JSON file, or paste JSON *(full guide in [docs/USER_GUIDE_EN.md](docs/USER_GUIDE_EN.md#part-26-using-kidguard-web-app-on-iphone--ios-pwa--no-app-store-required))*.

---

### Option A (Default — Recommended): Family Cloud Mode ("Zero-JSON Ready" — 30 Seconds)

1. **On the child's Windows PC:** Run **`KidGuard_Setup_Public.exe`** (1-click setup, no JSON key required). Once installed, the System Tray notifies *"KidGuard đã sẵn sàng — hãy đăng nhập tài khoản phụ huynh"*.
2. **On the parent's Android phone:** Install and open **`KidGuard-Parent-Public.apk`** → tap **"Dùng ngay trên Cloud miễn phí (0 file JSON)"** → switch to **"Tạo tài khoản mới"** (*Create new account*), enter your Email & Password, and allow notifications.
3. **Link the PC in 10 seconds:** On the PC, in the *"Liên kết thiết bị KidGuard v3.1.0"* window (or right-click the System Tray shield → **"Đăng nhập / Liên kết tài khoản"**), stay on **"☁️ Dùng ngay — 0 file JSON"**, sign in with the exact same Email & Password (with **"Quên mật khẩu?"** available if you ever need a reset email), enter the PC name, and click **"Lưu & Kích hoạt"**! *(The default PC Parent PIN is **`1234`** — change it in **Tab 4** or use the **Offline 6-Digit One-Time Code (TOTP)** right after linking.)*

> *(If you are running an unconfigured self-build/fork where `CloudDefaults` has not been populated, the PC Tray and Android app automatically direct you to Option B below.)*

### Option B (Advanced): Self-Hosted Firebase Spark (`self_hosted`)

Ideal if you prefer storing everything inside your own personal Firebase Spark project (**also 100% free**):

<details>
<summary>🚀 Expand 5-Minute Free Firebase Spark Setup + 2 JSON Files & 2-Second QR Pairing</summary>

1. **Create a Firebase Project:** Open [Firebase Console](https://console.firebase.google.com/) → **Add project** → name it (e.g., `kidguard-family`) → **Create project**.
2. **Enable Parent Authentication:** Go to **Build → Authentication → Get started → Sign-in method** → enable **Email/Password** → open **Users → Add user** and create your parent account.
3. **Create Firestore Database:** Go to **Build → Firestore Database → Create database** → pick your nearest region → **Start in production mode** → **Create**.
4. **Publish Security Rules:** Open **Firestore → Rules**, paste the contents of [`firestore.rules`](firestore.rules), and click **Publish**.
5. **Download Your 2 Family JSON Files (same Firebase project):**
   - **File 1 — For Windows PC (`firebase-admin.json`):**
     1. Click **Settings (⚙️) → Project settings → Service accounts**.
     2. Under **Firebase Admin SDK**, click **Generate new private key → Generate key**.
     3. Keep the downloaded `*firebase-adminsdk*.json` file next to `KidGuard_Setup_Public.exe` or load it in the PC Login window under **"🔧 Chế độ nâng cao: Dùng Firebase riêng"** (never share it publicly).
   - **File 2 — For Android Phone (`google-services.json`):**
     - In **Project settings (⚙️) → General → Your apps**, click **Android** → enter Package Name **`com.kidguard.parent`** → **Register app** → **Download `google-services.json`**.
6. **Connect Android in 2 Seconds via QR:**
   - Right-click the KidGuard shield in the Windows System Tray → click **"Tạo mã QR ghép đôi"** → select `google-services.json` *(encodes only 4 public client fields, never any `private_key`)*.
   - On Android, open **"Chế độ nâng cao: Dùng Firebase riêng (QR / JSON)"** → tap **"Quét mã QR từ máy tính"** (or pick/paste `google-services.json`) → sign in with your Email & Password!

</details>

---

## 🛡️ Handling Windows SmartScreen & Android Play Protect Warnings + Verifying `SHA256SUMS.txt`

Because **KidGuard** is a **free, non-commercial project** (open-source Mobile/Web/Cloud, closed-source PC Agent for anti-tamper), it does not purchase a commercial EV Code Signing certificate (~$300–$500/year). As a result, Windows Defender SmartScreen or Android Play Protect may display an "unrecognized publisher" warning during your first install. This is **completely normal** for independent non-commercial community software.

### 1. Windows 10/11 (Windows Defender SmartScreen)
When opening `KidGuard_Setup_Public.exe`, if the blue **"Windows protected your PC"** dialog appears:
1. Click **`More info`**.
2. Click **`Run anyway`** to proceed with installation.

### 2. Android (Install Unknown Apps & Google Play Protect)
When opening `KidGuard-Parent-Public.apk`:
1. If prompted, allow **`Install unknown apps`** (*Allow from this source*) for your browser or file manager.
2. If **Google Play Protect** shows a scan prompt for an unrecognized developer → tap **`More details`** → **`Install anyway`**.

### 3. Verify Binary Integrity with `SHA256SUMS.txt` (Recommended)
Every release on **[GitHub Releases](../../releases)** includes a **`SHA256SUMS.txt`** checksum file. Open **PowerShell** in the folder containing your downloaded files and run:

```powershell
Get-FileHash .\KidGuard_Setup_Public.exe -Algorithm SHA256
Get-FileHash .\KidGuard-Parent-Public.apk -Algorithm SHA256
```

Compare the 64-character hex output (case-insensitive) against **`SHA256SUMS.txt`** on the GitHub Release page. An exact match confirms the binary is unmodified. *(KidGuard's built-in PC and Android OTA updaters automatically perform this exact `SHA256` verification before every update!)*

---

## 📘 User Guides, Maintainer Cloud Deploy & Releases

- 🌐 **Official Live Web App PWA (iPhone / iPad / Desktop):** https://kidguard.pages.dev
- 🚀 **Self-Host Web App PWA Guide (Cloudflare Pages / Firebase Hosting, VI):** [web-app/DEPLOY_WEB_VI.md](web-app/DEPLOY_WEB_VI.md)
- 📗 **Complete User Guide (English):** [docs/USER_GUIDE_EN.md](docs/USER_GUIDE_EN.md)
- 📘 **Hướng dẫn sử dụng đầy đủ (Tiếng Việt):** [docs/USER_GUIDE_VI.md](docs/USER_GUIDE_VI.md)
- ☁️ **5-Minute Maintainer Go-Live Checklist (Vietnamese):** [docs/CLOUD_DEPLOY_GUIDE_VI.md](docs/CLOUD_DEPLOY_GUIDE_VI.md)
- ⚡ **Cloudflare Worker FCM Relay Deployment Guide (Zero Cost):** [cloud-relay/DEPLOY_EN.md](cloud-relay/DEPLOY_EN.md) | [Tiếng Việt](cloud-relay/DEPLOY_VI.md)
- 📦 **Precompiled Releases:** [GitHub Releases](../../releases)

<details>
<summary>🛠️ For Developers: GitHub Actions or Local Android APK Build</summary>

### 1. GitHub Actions Personalized Build
1. **Fork** this repository to your GitHub account.
2. Base64-encode your `google-services.json`:
   ```powershell
   [Convert]::ToBase64String([IO.File]::ReadAllBytes("path\to\google-services.json")) | Set-Clipboard
   ```
   *(macOS/Linux: `base64 -w 0 path/to/google-services.json`)*
3. Add a Repository Secret named **`GOOGLE_SERVICES_JSON_B64`** under **Settings → Secrets and variables → Actions**.
4. Run **Actions → Build & Release KidGuard (Android Parent App) → Run workflow**.

### 2. Local Android APK Build
Prerequisites: [Flutter SDK (Stable)](https://docs.flutter.dev/get-started/install), JDK 17/21, and Android SDK.
1. For Zero-JSON Cloud mode: fill [`cloud-config.json`](cloud-config.example.json) and run `.\apply-cloud-config.ps1`.
2. Or for Self-Hosted embedded builds: place `google-services.json` at `mobile-app/android/app/google-services.json`.
3. Update `githubRepo` in [`update_check_service.dart`](mobile-app/lib/services/update_check_service.dart) if building from your own fork.
4. Build release APK:
   ```cmd
   cd mobile-app
   flutter pub get
   flutter build apk --release
   ```
</details>

---

## 💖 Support the Project (Donate)

KidGuard is a **100% free**, non-commercial project built for families (open-source Mobile/Web/Cloud, closed-source PC Agent for anti-tamper). If it helps keep your children safe online, you can support ongoing maintenance and new features by buying the author a coffee:

- ☕ **PayPal:** `kazumi2786` — https://paypal.me/kazumi2786

## 📄 License

Licensed under the [KidGuard Personal & Non-Commercial Open-Core License](LICENSE) *(Non-Commercial / Source-Available for Mobile/Web/Cloud; closed-source freeware PC Agent)*.
