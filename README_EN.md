<div align="center">

# 🛡️ KidGuard v2.0 — Open-Source Family PC Parental Control & Screen-Time Suite

[🇻🇳 Tiếng Việt](README.md) | **🇬🇧 English** | [📘 Hướng dẫn tiếng Việt](docs/USER_GUIDE_VI.md) | [📗 Full User Guide (EN)](docs/USER_GUIDE_EN.md)

[![License: Non-Commercial](https://img.shields.io/badge/License-Non--Commercial-orange.svg)](LICENSE)
[![Version](https://img.shields.io/badge/Version-2.0.0-4F46E5.svg)](../../releases)
[![PC Agent](https://img.shields.io/badge/PC%20Agent-Freeware%20Windows%20x64-512BD4.svg)](#quick-install-open-core-model)
[![Mobile App](https://img.shields.io/badge/Parent%20App-Ready%20APK%20%2B%20Flutter%20Source-02569B.svg)](#quick-install-just-2-files--no-forking-or-building-required)
[![Firebase](https://img.shields.io/badge/Backend-Firebase%20Spark%20(Free)-FFCA28.svg)](#5-minute-free-firebase-spark-setup)
[![Privacy](https://img.shields.io/badge/Privacy-ZERO%20Screenshots-10B981.svg)](#privacy--security-pledge)

</div>

**KidGuard** is a free, open-source, self-hosted parental control system for Windows PCs (.NET 8 Windows Service + WPF System Tray) paired with a Material 3 Flutter Android app for parents. Everything runs on your family's own free **Firebase Spark** project — no subscriptions, no third-party tracking servers, and **zero screenshots**.

---

## ✨ Key Features (Full Option v2.0)

| Area | Capabilities |
|---|---|
| ⏱️ **Session Limits, Daily Quotas & Schedules** | Continuous session timer (30 min play / 15 min break reset) **plus** separate daily totals for **Weekdays (Mon–Fri, default 60 min)** and **Weekends (Sat–Sun, default 120 min)**, with dedicated weekday and weekend **Curfew** windows (`22:30 – 07:00`). |
| ⭐ **Reward Bank (Transaction-Safe)** | Parents grant instant reward minutes (`+15m Homework`, `+15m Reading`, `+10m Chores`) backed by Firestore Transactions so balances never go negative or double-deduct; children can request to redeem earned minutes. |
| 👨‍👩‍👧 **Parent Mode & Parent Role Identity** | Tag each parent phone as **Dad** (`Bố`), **Mom** (`Mẹ`), or custom name (`lastActionSummary` avoids duplicate approvals). Activate **Parent Mode** (`30/60/120 min`) from Mobile or PC Tray to temporarily pause monitoring & filtering while a parent uses the PC. |
| 📚 **One-Tap Focus Mode** | Lock down entertainment sites (`youtube.com`, `tiktok.com`, `roblox.com`, etc.) and tracked PC games for `30 / 45 / 60 / 90` minutes while homework is in progress. |
| 🛡️ **4-Layer Web Filtering & YouTube Restricted Mode** | Family-safe DNS proxy (`1.1.1.3` + `94.140.14.15` + IPv6 `::1`), forced SafeSearch, forced **YouTube Restricted Mode** (`restrictmoderate.youtube.com`, 30s TTL), multi-source community blocklists, custom keyword filtering, and Layer-4 automatic `Ctrl+W` closing of sensitive browser tabs. |
| 🔒 **Anti-Bypass & Anti-Tamper Defense** | • Disables **Incognito / InPrivate / Private Browsing** and **Guest Mode** in Chrome, Edge, and Firefox via Windows Policies.<br>• **VPN/Proxy Shield (`VpnShield`)**: exact-match process termination for WARP, ProtonVPN, Psiphon, NordVPN, Windscribe, Tor, etc., plus DNS blocks on 19 VPN/proxy domains.<br>• **Network Clock Tamper Detection (`NetworkTimeService`)** using trusted HTTP Date headers.<br>• **PIN-Protected Anti-Uninstall**: blocks force-uninstaller tools (*Your Uninstaller!*, *Revo*, *IObit*, *unins000*) and Inno Setup uninstallation until unlocked for 15 minutes from the System Tray with the parent PIN. |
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
    subgraph PC["💻 Child's Windows 10/11 PC (x64)"]
        SVC["KidGuard.Service (.NET 8 SYSTEM)<br/>• 4-Layer Family DNS & YouTube Restricted<br/>• VpnShield, Browser Policies & Anti-Uninstall<br/>• Offline Queue & RuntimeState Sync"]
        TRAY["KidGuard.Tray (WPF asInvoker HKLM Run)<br/>• Daily Quota, Focus/Parent Mode & Curfew<br/>• NetworkTime, Eye Care 20-20-20 & PIN Unlock"]
        SVC <-->|"runtime_state.json + Named Pipe"| TRAY
    end

    subgraph FB["☁️ Your Family's Free Firebase Spark"]
        FS[("Cloud Firestore<br/>config / devices / commands / blocked_logs")]
        AUTH["Firebase Auth<br/>(Email / Password)"]
        FCM["Firebase Cloud Messaging"]
    end

    subgraph MOBILE["📱 Parent's Android Phone (Flutter)"]
        APP["KidGuard Parent App (Material 3)<br/>• 7-Day BarChart & Donut Stats<br/>• Reward Bank, Parent Mode & Focus Mode<br/>• Remote Shutdown, Biometric Lock & OTA Check"]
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
