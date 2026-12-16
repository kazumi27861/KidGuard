<div align="center">

# 🛡️ KidGuard v2.1.0 — Open-Source Family PC Parental Control & Screen-Time Suite

[🇻🇳 Tiếng Việt](README.md) | **🇬🇧 English** | [📘 Hướng dẫn tiếng Việt](docs/USER_GUIDE_VI.md) | [📗 Full User Guide (EN)](docs/USER_GUIDE_EN.md)

[![License: Non-Commercial](https://img.shields.io/badge/License-Non--Commercial-orange.svg)](LICENSE)
[![Version](https://img.shields.io/badge/Version-2.1.0-4F46E5.svg)](../../releases)
[![PC Agent](https://img.shields.io/badge/PC%20Agent-v2.1.0%20Windows%20x64-512BD4.svg)](#quick-install-just-2-files--no-forking-or-building-required)
[![Mobile App](https://img.shields.io/badge/Parent%20App-v2.1.0%2B5%20APK%20%2B%20Flutter-02569B.svg)](#quick-install-just-2-files--no-forking-or-building-required)
[![Firebase](https://img.shields.io/badge/Backend-Firebase%20Spark%20(Free)-FFCA28.svg)](#5-minute-free-firebase-spark-setup)
[![Privacy](https://img.shields.io/badge/Privacy-ZERO%20Screenshots-10B981.svg)](#privacy--security-pledge)

</div>

**KidGuard** is a free, open-source, self-hosted parental control system for Windows PCs (.NET 8 Windows Service + WPF System Tray) paired with a Material 3 Flutter Android app for parents. Everything runs on your family's own free **Firebase Spark** project — no subscriptions, no third-party tracking servers, and **zero screenshots**.

---

## ✨ Key Features (PC Agent v2.1.0 | Android App v2.1.0+5)

| Area | Capabilities |
|---|---|
| ⏱️ **Session Limits, Daily Quotas & Curfews** | Continuous session timer (30 min play / 15 min break reset) **plus** separate daily totals for **Weekdays (Mon–Fri, default 60 min)** and **Weekends (Sat–Sun, default 120 min)**, with dedicated weekday and weekend **Curfew** windows (`22:30 – 07:00`). |
| 📅 **Recurring Weekly Focus Schedules (New in v2.1.0)** | Configure automatic weekly **Focus Mode ("Giờ học bài")** schedules (Mon–Sun, start–end time) so the PC enters Focus Mode on schedule without manual tapping every day; one-tap `30 / 45 / 60 / 90` min Focus Mode remains available. |
| 🎓 **Educational YouTube in Focus Mode (New in v2.1.0)** | Allow study/lecture YouTube videos matching `educationalYoutubeKeywords` during Focus Mode **without deducting screen-time quota**, while automatically closing entertainment video tabs after **~2 seconds**. |
| 🧱 **Untrusted Installer & Script Blocking (`DownloadGuard`, New in v2.1.0)** | Blocks unknown `.exe`, `.msi`, and script files launched from **`Downloads`** and **`USB`** drives whenever **Parent Mode** is off — preventing unauthorized game installs or bypass tools. |
| 📊 **Automatic Weekly Digest (New in v2.1.0)** | Every **Sunday from 20:00**, KidGuard compiles a weekly usage & safety summary displayed as a **Bento card** on Device Details and delivered via **`WEEKLY_DIGEST`** push notification. |
| 💾 **JSON Config Backup & Restore (New in v2.1.0)** | Export all keyword filters, quotas, and Focus schedules from **Tab 4 (Settings)** via **Share / Clipboard**, and restore safely from a `.json` file or pasted JSON without overwriting your parent PIN or FCM tokens. |
| ⭐ **Reward Bank (Transaction-Safe)** | Parents grant instant reward minutes (`+15m Homework`, `+15m Reading`, `+10m Chores`) backed by Firestore Transactions so balances never go negative or double-deduct; children can request to redeem earned minutes. |
| 👨‍👩‍👧 **Parent Mode & Parent Role Identity** | Tag each parent phone as **Dad** (`Bố`), **Mom** (`Mẹ`), or custom name (`lastActionSummary` avoids duplicate approvals). Activate **Parent Mode** (`30/60/120 min`) from Mobile or PC Tray to temporarily pause monitoring, DownloadGuard, VPN & YouTube Restricted filtering while a parent uses the PC. |
| 🛡️ **4-Layer Web Filtering & Title Whitelist** | Family-safe DNS proxy (`1.1.1.3` + `94.140.14.15` + IPv6 `::1`), forced SafeSearch, forced **YouTube Restricted Mode** (`restrictmoderate.youtube.com`, 30s TTL), multi-source blocklists, and refined **Layer-4 `Ctrl+W`** tab closing paired with **Title Whitelist Keywords** (`whitelistTitleKeywords`) to avoid false positives on study pages. |
| 🔒 **Anti-Bypass & v2.1.0 Security Hardening** | • **Hardened Named Pipe Proxy:** Locks `firebase-admin.json` ACL strictly to `SYSTEM` & `Administrators`; `KidGuard.Tray` communicates over an authenticated Named Pipe.<br>• **DoH, Incognito/Guest & VPN Browser Closure:** Closes DoH, Private/Incognito, and Guest Mode bypasses across **Chrome, Edge, Firefox, Brave, and Cốc Cốc**, plus optional blocking of VPN-bundled browsers (**Opera / Opera GX**).<br>• **45-second mute-trap fix**, **`VpnShield`** process/domain blocking, **Network Clock Tamper Detection (`NetworkTimeService`)**, and **PIN-Protected Anti-Uninstall**. |
| 🚀 **Reliable UniKey-Style Auto-Startup & Offline Queue** | `KidGuard.Tray` runs as `asInvoker` via `HKLM\...\Run` (`--autostart`), initializes its System Tray icon immediately before network calls, retries Firebase every 5 seconds at boot, and buffers blocked logs in isolated Service/Tray offline queues. |
| 👀 **20-20-20 Eye Care & 7-Day Analytics** | Gentle balloon reminder every 20 minutes of active PC interaction (`GetLastInputInfo`, zero global hooks); interactive **Today Donut** and **7-Day Screen Time BarChart** on Android. |
| 📲 **Remote Control & Biometric App Lock** | Send on-screen messages (with optional lock-until-closed), lock the PC, trigger safe 60s/10s countdown shutdown (with cancel), receive instant FCM alerts, and protect the mobile app with **Biometrics / PIN**. |

---

## 🔐 Privacy & Security Pledge

- 🚫 **ZERO Screenshots & ZERO Keylogging:** KidGuard never captures screenshots, webcam frames, microphone audio, or global keyboard/mouse hooks.
- 🏠 **100% Self-Hosted Data:** All telemetry, logs, and rules live inside your family's own Firebase Spark project.
- 🔑 **Open-Core Distribution:** This public repository provides full source-available code for the **Android Parent App (`mobile-app/`)**, **Firestore Rules (`firestore.rules`)**, recovery utilities (`tools/`), and bilingual guides. The **Windows PC Agent (`KidGuard_Setup_Public.exe`)** is published as a clean, keyless freeware binary on **[GitHub Releases](../../releases)** (no embedded credentials).
- 📖 **Personal & Non-Commercial License:** Free for personal, family, and non-profit educational use; commercial resale or SaaS hosting is prohibited (see [`LICENSE`](LICENSE)).

---

## 🏗️ Architecture

```mermaid
flowchart LR
    subgraph PC["💻 Child's Windows 10/11 PC (x64 — v2.1.0)"]
        SVC["KidGuard.Service (.NET 8 SYSTEM)<br/>• 4-Layer Family DNS, DoH/Browser Policies & YouTube Restricted<br/>• VpnShield, DownloadGuard (.exe/.msi/script) & Anti-Uninstall<br/>• Named Pipe Proxy (locks firebase-admin.json to SYSTEM/Admin)"]
        TRAY["KidGuard.Tray (WPF asInvoker HKLM Run)<br/>• Daily Quota, Weekly Focus Schedules & Educational YouTube<br/>• NetworkTime, Eye Care 20-20-20 & PIN Unlock"]
        SVC <-->|"Named Pipe Proxy + runtime_state.json"| TRAY
    end

    subgraph FB["☁️ Your Family's Free Firebase Spark"]
        FS[("Cloud Firestore<br/>config / devices / commands / blocked_logs")]
        AUTH["Firebase Auth<br/>(Email / Password)"]
        FCM["Firebase Cloud Messaging"]
    end

    subgraph MOBILE["📱 Parent's Android Phone (Flutter v2.1.0+5)"]
        APP["KidGuard Parent App (Material 3)<br/>• 7-Day BarChart, Weekly Digest Bento & Donut Stats<br/>• Weekly Focus Schedules, Reward Bank & JSON Backup/Restore<br/>• Remote Shutdown, Biometric Lock & OTA Check"]
    end

    PC <-->|"firebase-admin.json (Admin SDK)"| FS
    PC -->|"Push Alerts"| FCM
    FCM --> APP
    APP <-->|"google-services.json + Auth"| AUTH
    APP <-->|"Protected by firestore.rules"| FS
```

---

## 🚀 5-Minute Free Firebase Spark Setup

1. **Create a Firebase Project:** Open [Firebase Console](https://console.firebase.google.com/) → **Add project** → name it (e.g., `kidguard-family`) → **Create project**.
2. **Enable Parent Authentication:** Go to **Build → Authentication → Get started → Sign-in method** → enable **Email/Password** → open **Users → Add user** and create your parent account.
3. **Create Firestore Database:** Go to **Build → Firestore Database → Create database** → pick your nearest region → **Start in production mode** → **Create**.
4. **Publish Security Rules:** Open **Firestore → Rules**, paste the contents of [`firestore.rules`](firestore.rules), and click **Publish**.
5. **Download Your 2 Family JSON Files (same Google email / same Firebase project):**
   - **File 1 — For Windows PC (`firebase-admin.json`):** Follow the step-by-step click-by-click instructions right below.
   - **File 2 — For Android Phone (`google-services.json`, takes ~20 seconds in the same place):** In **Project settings (⚙️) → General**, scroll to **Your apps** → click the **Android** icon → enter Package Name **`com.kidguard.parent`** → click **Register app** → click **Download `google-services.json`**.

### 🔑 Step-by-Step: How to Create `firebase-admin.json`

1. Open https://console.firebase.google.com/ and select your newly created Firebase project.
2. In the top-left sidebar, click the **gear icon (⚙️)** next to **Project Overview** → select **Project settings**.
3. Switch to the **Service accounts** tab along the top horizontal navigation bar.
4. Under **Firebase Admin SDK**, scroll down and click the blue **Generate new private key** button.
5. Confirm the security dialog by clicking **Generate key**.
6. Your browser downloads a JSON file named like `your-project-firebase-adminsdk-xxxxx-yyyyy.json` into your **Downloads** folder.
7. **How to use it with the PC installer:**
   - **Easiest option (Recommended):** Leave the file in **Downloads** or place it in the same folder as `KidGuard_Setup_Public.exe` — the installer **automatically detects** both `firebase-admin.json` and `*firebase-adminsdk*.json`!
   - **Manual rename:** Rename the file to `firebase-admin.json` *(Windows tip: if File Explorer hides `.json` extensions, type only `firebase-admin` so you don't end up with `firebase-admin.json.json`)*.

> ⚠️ **Security Warning:** `firebase-admin.json` grants full Admin access to your family's Firebase database. **NEVER** share it with anyone or upload it publicly to GitHub.

---

## 📥 Quick Install (Just 2 Files — No Forking or Building Required)

Non-technical parents do **not** need .NET, Flutter, or GitHub Actions. Simply download **2 prebuilt files** from **[GitHub Releases](../../releases)**:

1. **On the child's Windows PC — download `KidGuard_Setup_Public.exe`:**
   - Run `KidGuard_Setup_Public.exe` and select your **`firebase-admin.json`** file (the installer automatically detects `*firebase-adminsdk*.json` in your `Downloads` folder or alongside the setup executable).
   - Setup installs the Family DNS shield, anti-bypass protection, and reliable Windows auto-startup in seconds.

2. **On the parent's Android phone — download `KidGuard-Parent-Public.apk`:**
   - Install and open **KidGuard Phụ Huynh** (keyless universal APK — works with any family's Firebase project).
   - On first launch, the **"Connect Your Family Firebase Project"** screen appears → tap **"Chọn tệp `google-services.json`"** (or paste the JSON text).
   - The app automatically extracts `apiKey`, `appId`, `messagingSenderId`, and `projectId`, saves them permanently, and signs in with your Email & Password — unlocking **100% of features including instant FCM push notifications**!

<details>
<summary>⚙️ Optional: Build a Personalized Embedded-Config APK via GitHub Actions</summary>

If you prefer an APK pre-baked with your `google-services.json` (so parents never have to select the file on multiple phones):

1. **Fork** this repository to your GitHub account.
2. Encode your `google-services.json` as Base64:
   - **Windows PowerShell:**
     ```powershell
     [Convert]::ToBase64String([IO.File]::ReadAllBytes("path\to\google-services.json")) | Set-Clipboard
     ```
   - **macOS / Linux:**
     ```bash
     base64 -w 0 path/to/google-services.json
     ```
3. In your forked repository, go to **Settings → Secrets and variables → Actions → New repository secret**, create **`GOOGLE_SERVICES_JSON_B64`**, and paste the Base64 string.
4. Go to **Actions → Build & Release KidGuard (Android Parent App) → Run workflow** and wait ~3–5 minutes to download **`KidGuard-Parent.apk`** (and **`KidGuard-Parent-Public.apk`**).
</details>

---

## 📘 User Guides & Releases

- 📗 **Complete User Guide (English):** [docs/USER_GUIDE_EN.md](docs/USER_GUIDE_EN.md)
- 📘 **Hướng dẫn sử dụng đầy đủ (Tiếng Việt):** [docs/USER_GUIDE_VI.md](docs/USER_GUIDE_VI.md)
- 📦 **Precompiled Releases:** [GitHub Releases](../../releases)

<details>
<summary>🛠️ For Developers: Local Android APK Build</summary>

Prerequisites: [Flutter SDK (Stable)](https://docs.flutter.dev/get-started/install), JDK 17/21, and Android SDK.

1. Place `google-services.json` at `mobile-app/android/app/google-services.json`.
2. Update `githubRepo` in [`update_check_service.dart`](mobile-app/lib/services/update_check_service.dart) to `your-username/KidGuard`.
3. Build release APK:
   ```cmd
   cd mobile-app
   flutter pub get
   flutter build apk --release
   ```
</details>

## 📄 License

Licensed under the [KidGuard Personal & Non-Commercial Open-Core License](LICENSE).
