# 📗 KidGuard User Guide (English)

[🇻🇳 Hướng dẫn tiếng Việt](USER_GUIDE_VI.md) | [🏠 Home](../README_EN.md) | [🌐 iPhone/iPad Web App](https://kidguard.pages.dev) | [🛡️ Security](../SECURITY.md) | [❓ FAQ](FAQ.md) | [📊 Comparison](COMPARISON.md) | [📡 Router DNS](ROUTER_SETUP.md) | [🔐 Verify Releases](REPRODUCIBLE_BUILDS.md)

> **Version:** PC Agent `v3.2.7` | Android App `v3.2.7+19` | Web App PWA `v3.2.7`  
> **Connection Modes:** **Family Cloud** *(Default — zero config files)* | **Self-Hosted Firebase** *(Advanced)*

---

## Quick Table of Contents

- [Part 1: 30-Second Quick Setup (Default — Family Cloud)](#part-1-30-second-quick-setup-default--family-cloud)
- [Part 2: Using the 4 Control Tabs & PC System Tray](#part-2-using-the-4-control-tabs--pc-system-tray)
- [Part 3: Handling Install Warnings & Verifying File Integrity](#part-3-handling-install-warnings--verifying-file-integrity)
- [Part 4: Advanced Mode — Self-Hosted Firebase](#part-4-advanced-mode--self-hosted-firebase)
- [Part 5: Troubleshooting](#part-5-troubleshooting)

### Quick Comparison of Connection Modes

| Mode | What You Need | Setup Time | Best For |
|---|---|---|---|
| ☁️ **Family Cloud (Default)** | Just a parent Email & Password (zero JSON files) | **~30 seconds** | Most families who want instant setup |
| 🔧 **Self-Hosted Firebase (Advanced)** | 1 free personal Firebase project + `firebase-admin.json` + `google-services.json` | **~5 minutes** | Families who want 100% independent data ownership |

**Official Downloads & Web App:**
- 💻 **Child's Windows 10/11 PC:** `KidGuard_Setup_Public_v3.2.7.exe` at https://github.com/kazumi27861/KidGuard/releases/latest
- 📱 **Parent's Android Phone:** `KidGuard-Parent-Public-v3.2.7-arm64.apk` (~28.5 MB, modern 64-bit) or `KidGuard-Parent-Public-v3.2.7-universal.apk` at https://github.com/kazumi27861/KidGuard/releases/latest
- 🌐 **iPhone / iPad / Desktop Browser:** open https://kidguard.pages.dev in **Safari**

> [!NOTE]
> Official builds come pre-connected to the **default Cloud configuration** and free push relay — simply download, sign up, and start in 30 seconds. If heavy community traffic ever hits the shared daily free quota, open **Tab 4 (Settings)** and switch to **Self-Hosted Mode** ([Part 4](#part-4-advanced-mode--self-hosted-firebase)) to keep running 100% free with your own quota. *(For custom backend hosting, see [CLOUD_DEPLOY_GUIDE_VI.md](CLOUD_DEPLOY_GUIDE_VI.md).)*

---

## Part 1: 30-Second Quick Setup (Default — Family Cloud)

### Step 1 — Install on the Child's Windows 10/11 PC (`KidGuard_Setup_Public.exe`)
1. Download **`KidGuard_Setup_Public.exe`** from https://github.com/kazumi27861/KidGuard/releases/latest and double-click to install. *(If Windows warns about an unrecognized publisher, see [Part 3](#part-3-handling-install-warnings--verifying-file-integrity).)*
2. The 1-click installer runs **without needing any configuration file**, starts the background protection service automatically, and places the KidGuard shield icon in the Windows System Tray (bottom-right near the clock).
3. The tray displays: **"KidGuard đã sẵn sàng — hãy đăng nhập tài khoản phụ huynh"** (*KidGuard is ready — please sign in with your parent account*).

### Step 2 — Set Up the Parent's Phone (Android or iPhone/iPad)

#### On Android
1. Download and install **`KidGuard-Parent-Public.apk`** from https://github.com/kazumi27861/KidGuard/releases/latest *(Android 6.0+; allow installing from this source when prompted)*.
2. Open **KidGuard Phụ Huynh** and keep **Family Cloud (0 JSON files)** selected.
3. Switch to **Create new account**, enter your **Parent Email & Password** (at least 6 characters), tap **Create**, and allow **Notifications** when prompted.

#### On iPhone / iPad (iOS 16.4+ — Web App, No App Store Required)
1. Open Apple's **Safari** browser *(do **not** use Chrome or an in-app browser inside Messenger/Zalo/Facebook)* and go to **https://kidguard.pages.dev**.
2. Tap **Share** (the square with an upward arrow at the bottom) → **Add to Home Screen** → **Add**.
3. Exit Safari and **always launch KidGuard from the new Home Screen icon** so it runs full-screen and enables push alerts.
4. Stay on **Family Cloud (0 JSON files)** → **Create Account** (or **Sign In** if you already created one).
5. Open **Tab 4 (Settings)** → enable **Web Push Notifications** and tap **Allow**; optionally enable the **4-digit PIN Web App Lock** (auto-locks after > 60 seconds in the background).

**Quick iPhone Troubleshooting:**

| Symptom | Fix |
|---|---|
| Web Push button missing or unsupported | You opened the site in a normal Safari tab, Chrome, or an in-app browser. Open **https://kidguard.pages.dev** in **Safari**, tap **Add to Home Screen**, and launch from the Home Screen icon. |
| Notifications were denied earlier | Open **iPhone Settings → Notifications → KidGuard** → enable **Allow Notifications**, then return to **Tab 4** and resync Web Push. |
| Unauthorized domain error (self-hosted only) | Add your Web App domain to *Authorized domains* in your Firebase Authentication settings. |

### Step 3 — Link the PC & Apply Initial Safety Tips
1. On the child's PC, in the **Link KidGuard Device** window *(or right-click the tray shield → **Đăng nhập / Liên kết tài khoản**)*:
   - Choose **Use now — 0 JSON files** → sign in with the **exact same Email & Password** created on your phone *(with **Forgot password?** available)*.
2. Choose **Register new PC** (give it a friendly name like `Study PC - Minh` and keep hardware-ID binding checked to prevent duplicates after reinstalling Windows) → click **Save & Activate**.
3. **Done!** The PC polls for lock/approval/config updates every **30 seconds** in Family Cloud mode and sends usage heartbeats every **30 seconds** (plus instant updates whenever the active app, lock state, or blocked alerts change). Starting in `v3.2.2`, the PC also tracks short-video sections (**Facebook Reels**, **Facebook Watch**, **Instagram Reels**, **TikTok**, **YouTube Shorts**) **strictly in RAM** without counting regular Facebook feed, groups, or chat.

- **Using both Mom's and Dad's phones:** Install the Android APK or iPhone Web App on both phones, sign in with the **same Email & Password**, and set each device's role (**Dad / Mom**) in **Tab 4 (Settings)**.
- **Two different PINs — don't mix them up:**
  1. **PC Parent PIN (custom 4–6 digits):** Used on the child's PC for *Parent Mode* and *Unlock Protection for Uninstall/Maintenance*. Set a unique strong PIN in **Tab 4** (weak defaults are rejected on new setup), or enable **6-digit offline TOTP one-time code only** to prevent shoulder-surfing.
  2. **Phone App Lock:** Uses your phone's **Fingerprint / Face / device PIN** (or a separate 4-digit browser PIN on iPhone PWA) so kids cannot grant themselves extra time on an unlocked parent phone.
- **Recommended Windows account setup:** Create a **Windows Standard User** account for your child and keep the **Administrator** password for parents. Running without admin privileges provides the strongest protection against tampering.

---

## Part 2: Using the 4 Control Tabs & PC System Tray

### Tab 1 — Devices Overview
- **Top Summary Banner:** Shows online PCs, today's blocked attempts, and total entertainment time.
- **Smart Sorting & 1-Tap Approvals:** Online PCs appear at the top with badges when **Focus Mode** or **Exam Mode** is active. When a child requests extra time, permission to run a downloaded file, or access to a blocked study site, an approval card appears right here with **Approve Once (15m)**, **Always Allow** (files are pinned by exact SHA-256 hash so modified files are blocked again), or **Deny**.
- **Key Icon (Top Bar):** View your **6-digit offline TOTP one-time code** (rotates every 15 minutes, works even offline).
- **4 Quick Actions under every card:**
  1. **Grant Time:** Quick-pick `5–60 min` or enter a custom amount with a message (optionally deducted from the **Reward Bank**).
  2. **Send Message:** Display a prominent on-screen message (with 1-tap presets and an optional *require closing entertainment app* lock).
  3. **Lock / Unlock:** Remotely lock or unlock the PC screen immediately.
  4. **Shutdown:** Schedule a **60-second** (time to save homework) or **10-second** countdown with an instant **Cancel Shutdown** button.
- **Clean up old disconnected PCs (3 ways):** Open the **3-dot menu (`⋮`)** in the top bar to **Delete old disconnected PCs** (optionally removing their logs), use a card's **3-dot menu (`⋮`)** to rename/delete one PC, or **long-press** a card for batch deletion.

### Device Detail Screen (tap any PC card)
Organized into 3 clean tabs (*Controls*, *Stats*, *Schedules & Limits*):
- **Focus Mode & Recurring Weekly Schedules:** Start one-tap `30 / 45 / 60 / 90 min` study sessions or add automatic weekday/weekend schedules (Mon–Sun).
- **Educational YouTube in Focus Mode:** Allows lecture/study videos matching approved keywords without deducting daily quota, while closing entertainment tabs within seconds.
- **Automatic Weekly Digest:** Every **Sunday from 20:00**, compiles weekly screen time, top apps, and blocked attempts into a **weekly summary card** with a push alert.
- **Parent Mode:** Pause timers, reminders, and extra filters for `30 / 60 / 120 min` while a parent borrows the PC.
- **Reward Bank:** Grant `+15m Homework`, `+15m Reading`, `+10m Chores`, or custom amounts safely (never goes negative).
- **Today Breakdown & 7-Day Chart:** Inspect per-app usage today and the rolling 7-day bar chart.
- **Exam Allowlist Mode:** Block the entire Internet except approved study sites. *(Note: the Pause Internet button is no longer shown in the UI due to LAN compatibility issues — use **Exam Allowlist Mode** or **Lock PC** instead.)*
- **Today Only Override:** Extend today's quota, push bedtime later, or waive curfew **for today only** (auto-resets after `00:00`).
- **Per-App Daily Limits:** Set daily caps per game/app (friendly 5m/1m warnings; closes **only that app** when exceeded so the PC stays open for homework).
- **Weekday vs. Weekend Schedules:** Configure independent daily limits and curfews for Mon–Fri (default `60m`) and Sat–Sun (default `120m`, curfew `22:30 – 07:00`).

### Tab 2 — Blocked Logs & Security Alerts
- Grouped by date (*Today*, *Yesterday*...) with device and category filters (*Adult*, *Gambling*, *Phishing*, *Security Alerts*).
- Attempts to run uninstallers, VPN/Proxy tools, unknown installers from Downloads/USB, VPN browsers (Opera), or tamper with the Windows clock appear highlighted in red.
- Tap **Allow this site** on any false-positive study site to whitelist it immediately.
- Pull down to refresh; open **3-dot menu (`⋮`)** to remove logs from old disconnected PCs, purge logs older than 30 days, or clear the filtered view.

### Tab 3 — Games & Web Rules
Organized into 3 clean horizontal sheet tabs (*Quick Block* • *Web Filter Keywords* • *Apps & Study* — in Vietnamese UI: *Chặn nhanh* • *Từ khóa lọc web* • *Ứng dụng & Học tập*):
- **Quick Block:** Toggle **TikTok, Roblox, Discord, Steam, Twitch, Facebook, AI Chat** instantly.
- **Web Filter Keywords:** Searchable rule groups for blocked domain keywords, blocked page title keywords (automatically closes matching tabs), domain whitelist exceptions, study page title exceptions, and custom blocked domains.
- **Apps & Study:** Manage **Always Allowed Study Apps**, **Exam Mode Study Sites** (with one-tap restore defaults), **educational YouTube keywords**, and **monitored PC games**.

### Tab 4 — Settings
Organized into 4 clean horizontal sheet tabs (*Account* • *Security* • *Limits & Backup* • *System* — in Vietnamese UI: *Tài khoản* • *Bảo mật* • *Hạn mức & Sao lưu* • *Hệ thống*):
- **Account:** **This Device's Role** (*Dad / Mom / Custom*), active **Connection Mode** (switch between Cloud / Self-Hosted), and **Push Notification** resync.
- **Security:** **Biometric / PIN App Lock**, **6-Digit Offline TOTP One-Time Code** (rotates every 15 minutes, works offline, with **One-time code only on PC (Disable static PIN)**), **Change PC Parent PIN**, **Advanced Protection** (**SafeSearch** for Google/Bing/DuckDuckGo, **YouTube Restricted Mode**, **Block VPN & Proxy**, **Block VPN Browsers Opera / Opera GX**, **Block unknown `.exe`/`.msi` from Downloads & USB**, and **20-20-20 Eye Care Reminders**), and **Experimental Features (Default Off)** — see [AGREEMENT_MODE.md](AGREEMENT_MODE.md):
  - **Audit-Only Mode:** Logs bypass events locally and sends alerts without hard-blocking.
  - **Agreement Mode:** Shows *Thỏa thuận & Quy định của con* in the PC Status window so kids can read rules and send adjustment proposals (15-minute anti-spam cooldown).
- **Limits & Backup:** **Global Family Limits** and **JSON Backup & Restore** (export and restore rules, quotas, and schedules **without ever exporting or overwriting your PIN, TOTP secret, or push tokens**).
- **System:** **Light / Dark Mode**, and **SHA-256 Verified Auto-Updates** (toggle silent PC auto-updates and check/install Android APK updates in-app).
*(On Windows, KidGuard also blocks Incognito/Guest across Chrome, Edge, Firefox, Brave, and Cốc Cốc, and prevents muting the browser to dodge the timer.)*

### PC System Tray & Safe Uninstallation
Right-click the **KidGuard** shield icon near the Windows clock:
- **Sign In / Link Account:** Switch family account, switch Cloud / Self-Hosted mode, or re-link an existing PC.
- **Status:** View connection status, today's screen time, curfew, Focus/Exam status (and the Agreement section when enabled).
- **Request Unblock for Recently Blocked Site:** Ask parents to unblock a study site blocked in the last 5 minutes.
- **Generate Pairing QR:** Show a 2-second pairing QR code containing only public connection fields (Self-Hosted mode).
- **Parent Mode (Requires PIN / One-Time Code):** Grant unrestricted access for `30 / 60 / 120 min`.
- **Unlock Protection for Uninstall/Maintenance (Requires PIN / One-Time Code — REQUIRED before uninstalling or reinstalling):** Starting in `v3.2.0`, KidGuard protects its service and process at `SYSTEM` level (`UserSessionTrayLauncher`, Service/Process DACL lock, and 2-min `KidGuardSystemWatchdog`), so Windows blocks **Stop / End Task / Uninstall / Overwrite** (`Access is denied`) even for Administrator accounts while locked. Parents **must** click this option first to safely unlock protection for **15 minutes** before uninstalling or running the installer manually. The installer **never alters static adapter IP/DNS settings** during setup; clean uninstallation automatically removes the system watchdog task and clears browser policies. *(Note: `KidGuard.Tray` no longer appears in Windows **Startup Apps** because the background service launches it directly.)*

---

## Part 3: Handling Install Warnings & Verifying File Integrity

**KidGuard** is **free, non-commercial software with 100% publicly auditable source code across all 4 components (Source-Available Non-Commercial)** under [`LICENSE`](../LICENSE). Because it does not buy an expensive commercial EV Code Signing certificate, Windows or Android may show an unrecognized publisher warning on first install:

- **Windows 10/11 (SmartScreen):** Click **More info** → **Run anyway**.
- **Android (Play Protect):** Enable installing from this source; if Play Protect prompts, tap **More details** → **Install anyway**.
- **Verify Integrity with `SHA256SUMS.txt` (Recommended):** Download `SHA256SUMS.txt` from https://github.com/kazumi27861/KidGuard/releases/latest, open **PowerShell** in your download folder, and run:
  ```powershell
  Get-FileHash .\KidGuard_Setup_Public.exe -Algorithm SHA256
  Get-FileHash .\KidGuard-Parent-Public.apk -Algorithm SHA256
  ```
  Match the 64-character hex output (case-insensitive) against `SHA256SUMS.txt`. A 100% match confirms the installer is authentic and unmodified.
- **Advanced Verification:** Releases also include **Sigstore Cosign** signatures (`*.sigstore.json`) and a **Reproducible Build** manifest. See [SECURITY.md](../SECURITY.md) and [REPRODUCIBLE_BUILDS.md](REPRODUCIBLE_BUILDS.md).

---

## Part 4: Advanced Mode — Self-Hosted Firebase

<details>
<summary><b>🔧 Expand detailed Self-Hosted Firebase setup guide</b></summary>

Best for families who want 100% independent database ownership on their own free Firebase Spark project.

### Step 0: Create 1 Free Firebase Project & Download Both JSON Files
1. Visit https://console.firebase.google.com/ → **Add project** → name it (e.g., `kidguard-family`) → **Create project**.
2. **Enable Auth:** **Build → Authentication → Get started → Sign-in method** → enable **Email/Password** → **Users → Add user** to create your parent account.
3. **Create Firestore:** **Build → Firestore Database → Create database** → pick nearest region (e.g., `asia-southeast1`) → **Start in production mode** → **Create**.
4. **Publish Rules:** Open **Rules**, paste [`firestore.rules`](../firestore.rules), and click **Publish**.
5. **Download `firebase-admin.json` (PC):** **Settings (⚙️) → Project settings → Service accounts → Generate new private key**. Keep this file private — never share it publicly.
6. **Download `google-services.json` (Android):** **Project settings (⚙️) → General → Your apps → Android** → enter **`com.kidguard.parent`** → **Register app** → **Download `google-services.json`**.

### Step 1: Install & Link on Windows PC
1. Place `firebase-admin.json` next to `KidGuard_Setup_Public.exe` before installing, **or** open **Link Device** → **Advanced: Self-Hosted Firebase** → select `firebase-admin.json`.
2. Enter your Parent PIN, choose **Register new PC** (or replace an existing one), and click **Save & Activate**.
3. *Silent multi-PC install:* place `firebase-admin.json` alongside the installer and run `pc-agent\installer\Cai-Dat-An-Hoan-Toan.bat` (or `releases\PC\Cai-Dat-An-Hoan-Toan.bat`) as Administrator.

### Step 2: Connect Android (2-Second QR or JSON)
1. On the Android login screen, choose **Advanced: Self-Hosted Firebase (QR / JSON)** (or switch from Tab 4).
2. Choose any of 3 options:
   - **Scan PC Pairing QR (Recommended):** Right-click the Windows tray shield → **Tạo mã QR ghép đôi** → select `google-services.json` → scan on Android in 2 seconds *(QR contains only 4 public client fields, never any private key)*.
   - **Pick `google-services.json` file** on your phone.
   - **Paste JSON text**.
3. Sign in with your Email & Password from Step 0 and allow notifications.

### Note on Web Push on iPhone in Self-Hosted Mode
The PC QR code and Android `google-services.json` only carry the 4 core client fields (enough for monitoring, approvals, logs, and rules). To receive Web Push alerts on iPhone in Self-Hosted mode, add a **Web App** and generate a **Web Push certificate (`VAPID Key`)** in your Firebase Console, paste it into the **Web Push VAPID Key** field in Tab 4 / setup screen, and add your Web App domain to *Authorized domains*.

</details>

---

## Part 5: Troubleshooting

| Issue | Resolution |
|---|---|
| Shows *"Default Cloud unconfigured"* | You are running a custom self-build without embedded Cloud config. Switch to **Self-Hosted Firebase** (Part 4) or follow [CLOUD_DEPLOY_GUIDE_VI.md](CLOUD_DEPLOY_GUIDE_VI.md). |
| PC installed but does not appear on phone | Verify both PC and phone signed in with the **exact same Email & Password** and you clicked **Save & Activate** on the PC. |
| Not receiving push alerts in Cloud Mode | Open **Tab 4 (Settings)** and tap the push status row to resync; for custom deployments see [cloud-relay/DEPLOY_EN.md](../cloud-relay/DEPLOY_EN.md). |
| Phone warns *"DO NOT load `firebase-admin.json`"* | You picked the PC key by mistake. On Android, select **`google-services.json`** or scan the PC pairing QR. |
| Self-Hosted login fails | Confirm **Email/Password** auth is enabled, **Firestore Database** is created, and [`firestore.rules`](../firestore.rules) is **Published**. |
| Cloud login reports wrong email/password | If this is your first time using Family Cloud (or you previously used Self-Hosted Firebase), switch to **Create New Account** or switch to **Self-Hosted Mode**. |
| Tab 1 shows a connection error instead of devices | Tap **Retry** directly on the Tab 1 error card (KidGuard separates Firestore/network errors from truly empty device lists). |
| Reinstalling `KidGuard-Parent-Public.apk` fails with *"App not installed"* | If an older debug or differently signed APK was installed, **uninstall the old KidGuard app** first, then install the new release APK. |
| Reinstalling on PC reports `DeleteFile failed; code 5 (Access is denied)` | Click **Cancel**, open KidGuard Tray → **Unlock Protection for Uninstall/Maintenance (15 min)** → enter PIN/TOTP, then re-run the installer. |
| System tray icon fails to start | Check diagnostics at `C:\ProgramData\KidGuard\tray_startup.log`. |
| No Internet after unexpected shutdown during maintenance | Run **`tools\Restore-DNS.bat`** as Administrator to restore DHCP DNS and clear browser policies immediately. |
| Clean up old PC profiles after reinstalling Windows | Use the **3-dot menu (`⋮`)** or **long-press** batch delete in **Tab 1**. |

**More reading:** [FAQ (FAQ.md)](FAQ.md) · [Supplementary Router DNS Guide (ROUTER_SETUP.md)](ROUTER_SETUP.md) · [Self-Host Web App Guide (DEPLOY_WEB_VI.md)](../web-app/DEPLOY_WEB_VI.md)
