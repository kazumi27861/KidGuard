<div align="center">

# 🛡️ KidGuard — Family PC Parental Control & Screen-Time Suite (v3.2.7)

Family PC control with 1-tap SHA-256 approvals and offline TOTP — zero screenshots, zero keylogging, 100% public source.

[🇻🇳 Tiếng Việt](README.md) | **🇬🇧 English** | [🛡️ Security](SECURITY.md) | [📊 Comparison](docs/COMPARISON.md) | [📡 Router DNS](docs/ROUTER_SETUP.md) | [❓ FAQ](docs/FAQ.md) | [🌐 Web App iOS/PWA](https://kidguard.pages.dev)

[![OpenSSF Scorecard](https://api.scorecard.dev/projects/github.com/kazumi27861/KidGuard/badge)](https://scorecard.dev/viewer/?uri=github.com/kazumi27861/KidGuard)
[![License: Source-Available / Non-Commercial](https://img.shields.io/badge/License-Source--Available%20%2F%20Non--Commercial-orange.svg)](LICENSE)
[![Platforms](https://img.shields.io/badge/Platforms-Windows%20%7C%20Android%20%7C%20iOS%20PWA-4F46E5.svg)](#quick-install-just-2-files--zero-json-ready)
[![Version](https://img.shields.io/badge/Version-v3.2.7%20(PC%20%7C%20Android%20%7C%20Web)-4F46E5.svg)](https://github.com/kazumi27861/KidGuard/releases)
[![Tests](https://img.shields.io/badge/Unit%20Tests-342%20Passed%20(171%20xUnit%20%2B%2092%20Flutter%20%2B%2058%20Vitest%20%2B%2021%20Worker)-10B981.svg)](#key-features-pc-agent-v327--android-app-v32719--web-app-pwa-v327)
[![Privacy](https://img.shields.io/badge/Privacy-ZERO%20Screenshots-10B981.svg)](SECURITY.md)

**3 Highlights:**
1. **1-Tap Child Request & Parent Approval with SHA-256 Verification** (`DownloadGuard` & blocked study sites).
2. **Offline 6-Digit TOTP Parent Access Code** (RFC 6238, rotates every 15 minutes) to defeat PIN shoulder-surfing.
3. **4-Layer DNS & `SYSTEM`-Level Anti-Tamper** (`UserSessionTrayLauncher`, Service/Process DACL lock, 2-min Watchdog & 15-min Maintenance Unlock).

<p>
  <a href="https://github.com/kazumi27861/KidGuard/releases"><img src="https://img.shields.io/badge/Windows%20PC-.exe%20(v3.2.7)-512BD4?style=for-the-badge&logo=windows&logoColor=white" alt="Download Windows PC" /></a>
  <a href="https://github.com/kazumi27861/KidGuard/releases"><img src="https://img.shields.io/badge/Android%20App-.apk%20(v3.2.7%2B19)-10B981?style=for-the-badge&logo=android&logoColor=white" alt="Download Android APK" /></a>
  <a href="https://kidguard.pages.dev"><img src="https://img.shields.io/badge/iPhone%20%2F%20iPad-Web%20App%20PWA-2563EB?style=for-the-badge&logo=safari&logoColor=white" alt="Open Web App PWA" /></a>
</p>

</div>

### ⚡ Quick Start (5 Steps — Zero-JSON Cloud Default)
1. Download and run `KidGuard_Setup_Public_v3.2.7.exe` on the child's Windows 10/11 PC (zero JSON files needed).
2. Install `KidGuard-Parent-Public-v3.2.7-arm64.apk` (~28.5 MB, streamlined ARM64 build for modern Android phones) or `KidGuard-Parent-Public-v3.2.7-universal.apk` (or open https://kidguard.pages.dev in iPhone Safari → *Add to Home Screen*).
3. Select **Family Cloud (Zero JSON)** → **Create Account** with your parent Email & Password.
4. On the PC, sign in with that same Email & Password → name the PC → click **Save & Activate**.
5. Set a **custom parent PIN (4–6 digits, no weak defaults)** in **Tab 4 (Settings)** or enable **Offline 6-Digit TOTP One-Time Code**.

### 📊 Quick Comparison *(see full breakdown in [`docs/COMPARISON.md`](docs/COMPARISON.md))*

| Criteria | **KidGuard** | Google Family Link | Microsoft Family Safety | Qustodio | Cold Turkey |
|---|---|---|---|---|---|
| Public Source Code | ✅ 4/4 stacks | ❌ Closed | ❌ Closed | ❌ Closed | ❌ Closed |
| Offline 6-Digit TOTP | ✅ RFC 6238 | ❌ | ❌ | ❌ | ❌ |
| File SHA-256 Approval | ✅ 1-tap | ❌ | ❌ | ❌ | ❌ |
| Self-Hosted Option | ✅ Firebase Spark | ❌ | ❌ | ❌ | ❌ (Local) |
| Zero Screenshots | ✅ Guaranteed | ✅ | ✅ | ⚠️ Detailed tracking | ✅ |
| Cost | **Free** | Free | Free / M365 | Paid | Paid |

---

## 🔍 Source Transparency

**All 4 core components are publicly auditable** in this repository (see [`SECURITY.md`](SECURITY.md)):

| Component | Path | Role |
|---|---|---|
| **PC Agent (Windows .NET 8)** | [`pc-agent/`](pc-agent/) | Windows Service (DNS Pro, SHA-256 DownloadGuard, Anti-Tamper) & WPF Tray |
| **Android Parent App (Flutter)** | [`mobile-app/`](mobile-app/) | Material 3 control app, offline TOTP, 1-tap approvals, 7-day charts |
| **Web App PWA (React/TS)** | [`web-app/`](web-app/) | iPhone/iPad (iOS 16.4+ Web Push) & Desktop web app |
| **Push Relay (Cloudflare Worker)** | [`cloud-relay/`](cloud-relay/) | Zero-dependency FCM HTTP v1 & Web Push relay |
| **Rules & Recovery Tools** | [`firestore.rules`](firestore.rules) · [`tools/`](tools/) | Per-family isolation (`/families/{uid}/...`) & [`Restore-DNS.bat`](tools/Restore-DNS.bat) |

> **Release Verification:** Every GitHub Release includes `SHA256SUMS.txt` for manual integrity checks. See [`docs/REPRODUCIBLE_BUILDS.md`](docs/REPRODUCIBLE_BUILDS.md) for Reproducible Builds & Sigstore Cosign verification.

---

## 🔀 2 Flexible Connection Modes (Zero-JSON Cloud & Self-Hosted)

| Mode | Best For | Setup Flow | Security & Push Architecture |
|---|---|---|---|
| ☁️ **Default — Family Cloud ("Zero-JSON Ready")** | Everyday parents who want instant 30-second setup | Install `KidGuard_Setup_Public.exe` & `KidGuard-Parent-Public.apk` → **Create Email/Password Account** → **Ready in 30 seconds** | Strict per-family Firestore isolation at `/families/{uid}/...` ([`firestore.rules`](firestore.rules)); Windows PC session encrypted via **DPAPI (`LocalMachine`)** (`cloud_session.dat`); **FCM HTTP v1** push alerts relayed via free **Cloudflare Worker** ([`cloud-relay/`](cloud-relay/DEPLOY_EN.md)). |
| 🔧 **Advanced — Self-Hosted Firebase (`self_hosted`)** | Families who want 100% private ownership on their own Google Firebase project | Create 1 free Firebase Spark project → load `firebase-admin.json` on PC & **Scan PC QR Code** (or load `google-services.json`) on Android | All telemetry stays strictly inside your own Firebase project; `firebase-admin.json` is ACL-locked to `SYSTEM`/`Administrators` behind a hardened Named Pipe Proxy. |

> [!NOTE]
> **Live out of the box on Release `v3.2.0`:** Official builds on **[GitHub Releases](https://github.com/kazumi27861/KidGuard/releases)** come pre-connected to the free community Firebase Cloud + Cloudflare Worker FCM relay — parents simply **sign up and start in 30 seconds with zero JSON files**. If traffic spikes ever hit the shared Firebase Spark daily free quota, simply tap **"Chuyển chế độ Cloud / Tự chủ"** in **Tab 4 (Settings)** to switch to **Option B** and keep running 100% free with your own dedicated quota. *(For fork maintainers deploying their own separate backend, see [`docs/CLOUD_DEPLOY_GUIDE_VI.md`](docs/CLOUD_DEPLOY_GUIDE_VI.md)).*

---

## ✨ Key Features (PC Agent v3.2.7 | Android App v3.2.7+19 | Web App PWA v3.2.7)

| Area | Capabilities |
|---|---|
| 🙋 **1-Tap Approval for Blocked Files & Websites (`v3.2.0`)** | When `DownloadGuard` blocks an untrusted `.exe`/`.msi`/script from `Downloads`/USB or DNS blocks a study site, the child can request permission right from the PC (**"🙋 Xin bố/mẹ cho chạy tệp này"** or Tray menu **"🙋 Xin bố/mẹ mở trang web vừa bị chặn"**). Parents receive an instant push card to **Approve Once (15m)**, **Always Allow** (pinned strictly by file **SHA-256** hash so modified binaries are re-blocked automatically, or domain allowlist), or **Deny**. |
| 🔐 **Offline 6-Digit 15-Min TOTP Parent Access Code (`v3.2.0`)** | **RFC 6238 HMAC-SHA1** 6-digit access code rotating every **15 minutes**, working **100% offline** across PC (secret encrypted via **DPAPI** inside `KidGuard.Service`, never exposed to Tray), Android, and Web App PWA. Optional **"One-time code only on PC (Disable static PIN)"** toggle eliminates shoulder-surfing risks. |
| 🎯 **Per-App Limits, Always Allowed Apps & "Today Only" (`v3.2.0`)** | • **Always Allowed Study Apps:** Exempt educational tools (`Word`, `Excel`, `PowerPoint`, `VS Code`, `Zoom`, `Teams`, `OneNote`, etc.) from entertainment quotas.<br>• **Per-App Daily Limits:** Cap specific games/apps individually (5m/1m tray warnings; closes **only** the exceeded app so the PC stays open for homework).<br>• **Today Only Override:** Grant one-day extra quota, a later bedtime, or bedtime exemption for today only — auto-expires after `00:00`. |
| 🌐 **DNS Pro — SafeSearch, 7-Service Block Grid & Exam Mode (`v3.2.0`)** | • **Always-On SafeSearch** enforced for Google, Bing, and DuckDuckGo.<br>• **1-Tap 7-Service Block Grid:** Instantly block `TikTok`, `Roblox`, `Discord`, `Steam`, `Twitch`, `Facebook`, or `AI Chat` (primary + CDN domains, 10s TTL).<br>• **Exam Allowlist Mode:** Block the entire Internet except approved study sites (`examAllowedDomains`). |
| ☁️ **Family Cloud "Zero-JSON Ready"** | No Firebase Console setup and zero JSON file transfers required! Install the public PC & Android builds, create one Email/Password parent account (with built-in **"Quên mật khẩu?"** / Password Reset via email on both Android & PC), name your child's PC, and start protecting in **30 seconds**. Every family's data is strictly isolated under `/families/{familyUid}/...` in [`firestore.rules`](firestore.rules). |
| ⚡ **Zero-Cost Cloudflare Worker FCM Relay & DPAPI Security** | • **Zero-Dependency FCM Relay ([`cloud-relay/`](cloud-relay/)):** Runs on **Cloudflare Workers Free** (100,000 req/day). Verifies Firebase ID tokens, enforces a 60 req / 10 min per-family rate limit, signs OAuth2 JWTs via Web Crypto, dispatches high-priority FCM HTTP v1 alerts, and prunes dead tokens.<br>• **Zero Embedded `firebase-admin.json`:** PC Cloud sessions (`cloud_session.dat`) and TOTP secrets (`totp_secret.dat`) are encrypted locally using **Windows DPAPI (`DataProtectionScope.CurrentUser`) under `NT AUTHORITY\SYSTEM`** (NTFS ACL locked exclusively to `SYSTEM`, with automatic migration from `<= v3.2.0`), with 30s lock/approval/config polling and 30s usage heartbeat throttling (immediate sync on app/state/alert changes). |
| 📷 **Self-Hosted Mode & 2-Second QR Pairing (`self_hosted`)** | Full v2.x self-hosted Firebase Spark support preserved: click **"Tạo mã QR ghép đôi"** (*Generate Pairing QR*) in the PC System Tray (encodes **only 4 public client fields**: `apiKey`, `appId`, `messagingSenderId`, `projectId` — **never** `private_key`) → scan in Android in **2 seconds**. Switch seamlessly between Cloud and Self-Hosted in Tab 4. |
| 🔄 **SHA-256 Verified OTA Auto-Updates** | • **Windows PC:** `KidGuard.Service` checks GitHub Releases, downloads the new installer, verifies its **`SHA256`** hash against `SHA256SUMS.txt`, and silently upgrades in place while preserving your config & connection mode (`autoUpdatePc` toggle in Tab 4).<br>• **Android App:** Downloads and installs release APKs directly in-app with a live `%` progress bar and automatic `SHA256` verification. |
| 🌐 **iPhone / iOS & Desktop Web App PWA (`web-app/`)** | Parents on iPhone or iPad simply open **Safari → https://kidguard.pages.dev → Add to Home Screen** for a native-feeling standalone app with **no App Store install**. Supports **iOS 16.4+ Web Push notifications**, a **4-digit PIN app lock**, both **Zero-JSON Cloud** and **Self-Hosted Firebase (Safari QR scanner / JSON)**, and full `v3.2.0` 4-tab parity with Android. |
| 🎬 **Short-Video URL Tracking (`v3.2.2`)** | Classifies active browser address bars **strictly in RAM** via Windows UI Automation (full URLs are never stored or uploaded) to count **Facebook Reels**, **Facebook Watch**, **Instagram Reels**, **TikTok**, and **YouTube Shorts** without counting regular Facebook feed, groups, or chat. `YouTube Shorts` is never exempted as educational YouTube during Focus Mode. |
| 🧪 **342 Automated Unit Tests Across All 4 Stacks** | Verified end-to-end across **171 xUnit tests** (.NET 8 PC Core, DailyHistoryEntry appUsage, versioned OTA AutoUpdate, DnsTamperEvaluator IPv4+IPv6, ShortVideoUrlClassifier, RFC 6238 TOTP, SHA-256 Approvals, AppQuota, DNS Pro, IPv4-first HTTP, Named Pipe diagnostics, DPAPI `CurrentUser` migration, PIN strength, 4-layer `SYSTEM` anti-tamper & Cloud REST), **92 Flutter tests** (Android 3-tab UI, per-day entertainment app breakdown, end-to-end OTA build comparison & v3.2.4/v3.2.5/v3.2.6 compatibility matrix, boundary-safe cursor pagination, full-scope paginated deletion, shared GlobalConfig session stream, FCM priority routing, Auth error mapper, mode persistence, PIN strength, cross-platform TOTP, ShutdownRegistry, Cloud/Self-hosted), **58 Vitest tests** (Web App PWA Auth mapper, mode persistence, PIN strength, TOTP, Backup/Restore secret stripping, Service Worker, Reward Bank), and **21 Node.js tests** (Cloudflare Worker auth, JWT, rate-limit, 15m agreement cooldown, FCM HTTP v1 + Web Push deep-link & token pruning). |
| ⏱️ **Session Limits, Daily Quotas & Curfews** | Continuous session timer (30m play / 15m break reset) **plus** separate daily totals for **Weekdays (Mon–Fri, default 60m)** and **Weekends (Sat–Sun, default 120m)**, with dedicated weekday and weekend **Curfew** windows (`22:30 – 07:00`). |
| 📅 **Recurring Weekly Focus Schedules & Educational YouTube** | Configure automatic weekly **Focus Mode ("Giờ học bài")** schedules (Mon–Sun, start–end time) or start one-tap `30 / 45 / 60 / 90` min Focus Mode; **Educational YouTube** lets study videos matching `educationalYoutubeKeywords` play without deducting quota while closing entertainment tabs in **~2 seconds**. |
| 🧱 **Untrusted Installer & Script Blocking (`DownloadGuard`)** | Blocks unknown `.exe`, `.msi`, and scripts (`.bat`, `.cmd`, `.ps1`, `.vbs`, etc.) launched from **`Downloads`** and **`USB`** drives whenever **Parent Mode** is off. |
| 📊 **Automatic Weekly Digest & JSON Backup/Restore** | Every **Sunday from 20:00**, compiles a weekly usage & safety summary into a **Bento card** on Device Details plus a **`WEEKLY_DIGEST`** push notification; export/restore rules, quotas, and Focus schedules via `.json` in Tab 4 without overwriting PINs or FCM tokens. |
| ⭐ **Reward Bank & Parent Role Identity** | Parents grant instant reward minutes (`+15m Homework`, `+15m Reading`, `+10m Chores`) via Firestore Transactions; tag each parent phone (**Dad** / **Mom** / custom) for `lastActionSummary`, and use **Parent Mode** (`30/60/120m`) when parents borrow the PC. |
| 🛡️ **4-Layer Web Filtering & Anti-Bypass Hardening** | • Family DNS proxy (`1.1.1.3` + `94.140.14.15` + IPv6 `::1`), forced SafeSearch, forced **YouTube Restricted Mode** (`restrictmoderate.youtube.com`, 30s TTL), and **Layer-4 `Ctrl+W`** paired with **Title Whitelist Keywords** (`whitelistTitleKeywords`).<br>• Blocks DoH, Incognito/Guest across **Chrome, Edge, Firefox, Brave, Cốc Cốc**, optional **Opera / Opera GX** blocking, **`VpnShield`**, **Network Clock Tamper Detection**, **45s mute-trap fix**, **20-20-20 Eye Care**, and **PIN-Protected Anti-Uninstall**. |
| 🛡️ **4-Layer `SYSTEM` Anti-Tamper & Connection Resilience** | • **Hidden from Startup Apps:** `KidGuard.Service` (`SYSTEM`) launches `KidGuard.Tray` directly into the active user session via `UserSessionTrayLauncher` (`CreateProcessAsUser`), with no `HKLM\...\Run` entry.<br>• **DACL Lock & 3-Tier Watchdog:** `SystemDaclGuard` blocks Stop/End Task even for Administrators; 3-tier recovery uses **4s Tray Watchdog** (60s FCM alert cooldown), **1s Service Recovery** (`restart/1000`), and **`KidGuardSystemWatchdog`** (`SYSTEM`, every 2m); supports **15-minute Maintenance Unlock** via PIN/TOTP and automatic unlock during OTA updates.<br>• **Network Resilience:** `Ipv4HttpClientFactory` prefers IPv4 (`8s` connect / `25s` request), `60s` Named Pipe diagnostics, and **the installer does not alter IP or DNS on initial setup; local DNS filtering activates only when web filtering is enabled and automatically restores on uninstall**. |

---

## 🔐 Privacy & Security Pledge

- 🚫 **ZERO Screenshots & ZERO Keylogging:** KidGuard never captures screenshots, webcam frames, microphone audio, or global keyboard/mouse hooks.
- 🛡️ **Strict Tenant Isolation & Zero Embedded Admin Keys:**
  - In **Family Cloud Mode (`cloud_shared`)**, each family is strictly isolated to `/families/{familyUid}/...` by [`firestore.rules`](firestore.rules) (`request.auth.uid == familyUid`); public installers **never embed `firebase-admin.json`**; PC sessions are encrypted via **Windows DPAPI**.
  - In **Self-Hosted Mode (`self_hosted`)**, all telemetry, logs, and rules reside 100% inside your family's own Firebase Spark project.
- 🔑 **100% Public Source (All 4 Stacks):** Complete source code for the **Windows PC Agent (`pc-agent/`)**, **Android Parent App (`mobile-app/`)**, **iOS/Desktop Web App PWA (`web-app/`)**, **Cloudflare Worker Relay (`cloud-relay/`)**, **Firestore Rules (`firestore.rules`)**, config tooling (`apply-cloud-config.ps1`), and recovery utilities (`tools/`) is publicly auditable on GitHub.
- 📖 **Personal & Non-Commercial License:** Free for personal, family, and non-profit educational use; commercial resale or SaaS hosting is prohibited (see [`LICENSE`](LICENSE)).

---

## 🏗️ Architecture

```mermaid
flowchart LR
    subgraph PC["💻 Child's Windows 10/11 PC (x64 — v3.2.4)"]
        SVC["KidGuard.Service (.NET 8 SYSTEM)<br/>• DNS Pro (SafeSearch, 7 Services & Exam Mode) & SHA-256 DownloadGuard<br/>• Cloud REST Bridge + DPAPI cloud_session.dat & totp_secret.dat<br/>• Or Admin SDK + Named Pipe Proxy (self_hosted)"]
        TRAY["KidGuard.Tray (WPF Session Launcher)<br/>• Dual-Mode Login, Per-App Limits, Always Allowed & Today Override<br/>• 1-Tap File/Web Approvals, Eye Care 20-20-20 & Offline TOTP"]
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

    subgraph MOBILE["📱 Parent's Android Phone (Flutter v3.2.0+15)"]
        APP["KidGuard Parent App (Material 3)<br/>• Zero-JSON Cloud Mode (30s Sign-Up/Sign-In)<br/>• 1-Tap Approvals, Offline TOTP & Exam Mode<br/>• 7-Day BarChart, Focus Schedules, Reward Bank & OTA SHA256"]
    end

    subgraph WEB["🌐 iPhone / iPad / Desktop (Web App PWA v3.2.0)"]
        PWA["KidGuard Web App (https://kidguard.pages.dev)<br/>• Safari Add to Home Screen (No App Store)<br/>• iOS 16.4+ Web Push + 4-Digit PIN Lock + Offline TOTP<br/>• Full v3.2.0 4-Tab Control + Safari QR Scanner"]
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

Everyday parents do **not** need .NET, Flutter, or GitHub Actions. Simply download **2 prebuilt files** from **[GitHub Releases](https://github.com/kazumi27861/KidGuard/releases)**:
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
3. **Link the PC in 10 seconds:** On the PC, in the *"Liên kết thiết bị KidGuard v3.2.4"* window (or right-click the System Tray shield → **"Đăng nhập / Liên kết tài khoản"**), stay on **"☁️ Dùng ngay — 0 file JSON"**, sign in with the exact same Email & Password (with **"Quên mật khẩu?"** available if you ever need a reset email), enter the PC name, and click **"Lưu & Kích hoạt"**! *(Set a **custom 4–6 digit PC Parent PIN** in **Tab 4** or enable the **Offline 6-Digit One-Time Code (TOTP)** right after linking.)*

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

Because **KidGuard** is a **free, non-commercial project** (with full public source code across PC Agent, Android, Web App & Cloud Relay), it does not purchase a commercial EV Code Signing certificate (~$300–$500/year). As a result, Windows Defender SmartScreen or Android Play Protect may display an "unrecognized publisher" warning during your first install. This is **completely normal** for independent non-commercial community software.

### 1. Windows 10/11 (Windows Defender SmartScreen)
When opening `KidGuard_Setup_Public.exe`, if the blue **"Windows protected your PC"** dialog appears:
1. Click **`More info`**.
2. Click **`Run anyway`** to proceed with installation.

### 2. Android (Install Unknown Apps & Google Play Protect)
When opening `KidGuard-Parent-Public.apk`:
1. If prompted, allow **`Install unknown apps`** (*Allow from this source*) for your browser or file manager.
2. If **Google Play Protect** shows a scan prompt for an unrecognized developer → tap **`More details`** → **`Install anyway`**.

### 3. Verify Binary Integrity with `SHA256SUMS.txt` (Recommended)
Every release on **[GitHub Releases](https://github.com/kazumi27861/KidGuard/releases)** includes a **`SHA256SUMS.txt`** checksum file. Open **PowerShell** in the folder containing your downloaded files and run:

```powershell
Get-FileHash .\KidGuard_Setup_Public.exe -Algorithm SHA256
Get-FileHash .\KidGuard-Parent-Public.apk -Algorithm SHA256
```

Compare the 64-character hex output (case-insensitive) against **`SHA256SUMS.txt`** on the GitHub Release page. An exact match confirms the binary is unmodified. *(KidGuard's built-in PC and Android OTA updaters automatically perform this exact `SHA256` verification before every update!)*

---

## 📘 User Guides, Maintainer Cloud Deploy & Releases

- 🛡️ **Security Policy & Threat Model:** [SECURITY.md](SECURITY.md)
- 📊 **Detailed Comparison vs. Alternatives:** [docs/COMPARISON.md](docs/COMPARISON.md)
- 📡 **Supplementary Router DNS/DoH Guide:** [docs/ROUTER_SETUP.md](docs/ROUTER_SETUP.md)
- ❓ **Frequently Asked Questions (FAQ):** [docs/FAQ.md](docs/FAQ.md)
- 🌐 **Official Live Web App PWA (iPhone / iPad / Desktop):** https://kidguard.pages.dev
- 🚀 **Self-Host Web App PWA Guide (Cloudflare Pages / Firebase Hosting, VI):** [web-app/DEPLOY_WEB_VI.md](web-app/DEPLOY_WEB_VI.md)
- 📗 **Complete User Guide (English):** [docs/USER_GUIDE_EN.md](docs/USER_GUIDE_EN.md)
- 📘 **Hướng dẫn sử dụng đầy đủ (Tiếng Việt):** [docs/USER_GUIDE_VI.md](docs/USER_GUIDE_VI.md)
- ☁️ **5-Minute Maintainer Go-Live Checklist (Vietnamese):** [docs/CLOUD_DEPLOY_GUIDE_VI.md](docs/CLOUD_DEPLOY_GUIDE_VI.md)
- ⚡ **Cloudflare Worker FCM Relay Deployment Guide (Zero Cost):** [cloud-relay/DEPLOY_EN.md](cloud-relay/DEPLOY_EN.md) | [Tiếng Việt](cloud-relay/DEPLOY_VI.md)
- 📦 **Precompiled Releases:** [GitHub Releases](https://github.com/kazumi27861/KidGuard/releases)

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

KidGuard is a **100% free**, non-commercial project built for families (with full public source code across PC Agent, Android, Web App & Cloud Relay). If it helps keep your children safe online, you can support ongoing maintenance and new features by buying the author a coffee:

- ☕ **PayPal:** `kazumi2786` — https://paypal.me/kazumi2786
- 🏦 **BIDV Bank (Vietnam):** Account No. `4630088879`

## 📄 License

Licensed under the [KidGuard Source-Available Non-Commercial License](LICENSE) *(100% publicly auditable across all 4 components; not an OSI-approved Open Source license)*.

---

## 🧪 Experimental Features (Default Off)

Toggle in **Tab 4 (Settings) → Tính năng thử nghiệm (Mặc định tắt)**:
- **Audit-Only Mode (`experimentalAuditOnlyMode`):** Logs bypass events locally to `bypass_events.jsonl` (> 5MB rotation, `healthy_stop.flag` pattern) and alerts instead of hard-blocking.
- **Agreement Mode (`experimentalAgreementMode`):** Lets older children view rules and submit adjustment proposals (15-minute server-side cooldown in `cloud-relay/` Worker). See [`docs/AGREEMENT_MODE.md`](docs/AGREEMENT_MODE.md).
