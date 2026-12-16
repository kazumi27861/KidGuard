# 📗 KidGuard v2.0 Complete User Guide (English)

[🇻🇳 Hướng dẫn tiếng Việt](USER_GUIDE_VI.md) | [🏠 Home (README_EN)](../README_EN.md)

---

## Part 1: Windows PC Installation (Windows 10/11 x64)

### Step 0: How to Create Your `firebase-admin.json` Key File
1. Open https://console.firebase.google.com/ and open your family's Firebase project *(ensure **Build → Authentication → Sign-in method → Email/Password** and **Build → Firestore Database** are enabled first)*.
2. Click the **gear icon (⚙️)** next to **Project Overview** in the top-left menu → select **Project settings**.
3. Open the **Service accounts** tab at the top.
4. Under **Firebase Admin SDK**, click **Generate new private key** → confirm **Generate key** to download `your-project-firebase-adminsdk-xxxx.json` to your **Downloads** folder.
5. *(Optional)* If you rename it manually on Windows while file extensions are hidden, type only `firebase-admin` (to avoid `firebase-admin.json.json`). Or simply keep the original `*firebase-adminsdk*.json` filename in **Downloads** or alongside `KidGuard_Setup_Public.exe` — the installer detects it automatically!

### PC Installation Steps
1. Have your **`firebase-admin.json`** (or `*firebase-adminsdk*.json` from Step 0) ready.
2. Place `firebase-admin.json` next to **`KidGuard_Setup_Public.exe`** (or in your `Downloads` / `Desktop` folder).
3. Double-click **`KidGuard_Setup_Public.exe`** and approve the Administrator UAC prompt:
   - If the installer finds `firebase-admin.json` automatically, setup completes cleanly in seconds.
   - Otherwise, enter the PC display name (e.g., `Study PC - Minh`) and browse to `firebase-admin.json`.
4. After setup finishes:
   - **`KidGuardService`** starts automatically in the background (Family DNS proxy on `127.0.0.1` & `[::1]`).
   - **`KidGuard.Tray.exe`** launches immediately into your desktop System Tray and registers standard UniKey-style `HKLM\...\Run` (`asInvoker`, `--autostart`) so it starts reliably on every Windows logon — even for non-admin child accounts.
5. **First-time Device Linking:** If unlinked, the Fluent Design login window opens so you can register a new PC or re-attach an existing device profile after a Windows reinstall.

> **Silent multi-PC deployment:** Place `firebase-admin.json` alongside the installer and run `Cai-Dat-An-Hoan-Toan.bat` as Administrator.

---

## Part 2: Android Parent App Setup & App Lock

1. Install **`KidGuard-Parent.apk`** from GitHub Actions or GitHub Releases on the parent's Android phone (Android 6.0+).
2. Open **KidGuard Phụ Huynh** and sign in with the Email & Password created in Firebase Authentication.
3. On subsequent launches (when App Lock is enabled in Tab 4), unlock via **Fingerprint / Biometrics** or tap **Enter Parent PIN** (the default PIN is **`1234`** — change it right away in Tab 4!).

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
- **Focus Mode (`Giờ học bài`):** Block YouTube, TikTok, Roblox, and tracked PC games for `30 / 45 / 60 / 90` minutes with one tap.
- **Parent Mode (`Bố/mẹ dùng máy`):** Pause screen-time counting, curfews, VPN blocking, and YouTube Restricted Mode for `30 / 60 / 120` minutes while a parent uses the PC.
- **Reward Bank (`Ngân hàng phút thưởng`):** Award `+15m Homework`, `+15m Reading`, `+10m Chores`, or custom adjustments via safe Firestore Transactions.
- **Today Donut & 7-Day Trend BarChart:** Inspect per-app breakdown for today plus the rolling **7-day screen time bar chart** and weekly average comparison.
- **Weekday vs. Weekend Schedules:** Configure independent daily quotas and curfew hours for **Mon–Fri** (default `60m`) and **Sat–Sun** (default `120m`, weekend curfew `22:30 – 07:00`).

### 3. Tab 2 — Blocked Logs & Security Alerts (`BlockedLogsScreen`)
- Grouped by date (*Today*, *Yesterday*, etc.) with device and category filter chips (*Adult*, *Gambling*, *Phishing*, *Security Alerts*).
- Attempts to run uninstallers, VPN/Proxy tools, or tamper with Windows clock appear highlighted in red.
- Tap **Allow this site** (`Cho phép trang này`) on any false-positive educational site to whitelist it immediately.
- Pull down to refresh or open `⋮` to prune logs older than 30 days.

### 4. Tab 3 — Games & Web Rules (`RulesScreen`)
- Manage 4 groups cleanly: **Blocked Domain Keywords** (searchable + *Restore Defaults*), **Blocked Web Title Keywords**, **Whitelist Exceptions**, and **Custom Blocked Domains / Monitored PC Games**.

### 5. Tab 4 — Settings (`SettingsScreen`)
- **This Device's Parent Role:** Choose **Dad** (`Bố`), **Mom** (`Mẹ`), or a custom name so `lastActionSummary` shows who approved extra time.
- **Light / Dark Mode** and **Biometric / PIN App Lock**.
- **Advanced Protection Toggles:** Toggle **YouTube Restricted Mode**, **Block VPN & Proxy**, and **20-20-20 Eye Care Reminders**.
- **Global Limits**, **Change PC Parent PIN**, and **Check for GitHub Release Updates**.

---

## Part 4: PC System Tray & Safe PIN-Protected Uninstallation

Right-click the **KidGuard** shield icon in the Windows notification area:
- **Status (`Trạng thái`):** Inspect live session usage, daily quota, Firebase sync state, and version.
- **Parent Mode (`Chế độ Bố/mẹ dùng máy`):** Unlock full unrestricted access for `30 / 60 / 120` minutes with your parent PIN.
- **Unlock Protection for Uninstall/Maintenance (`Mở khóa bảo vệ để gỡ/bảo trì`):** Enter your parent PIN to unlock the self-defense shield for **15 minutes**, enabling Exit or safe **Uninstall KidGuard** (`unins000.exe`). While locked, *Your Uninstaller!*, *Revo*, *IObit*, and unauthorized uninstaller launches are terminated automatically and reported to the parent phone.
- Uninstalling cleanly restores IPv4/IPv6 network adapters to **DHCP** and removes browser policy registry values.

---

## Part 5: Troubleshooting

| Issue | Resolution |
|---|---|
| Inspect Tray startup diagnostics | Open `C:\ProgramData\KidGuard\tray_startup.log`. |
| Restore normal DNS after unexpected shutdown during maintenance | Run `tools\Restore-DNS.bat` as Administrator to reset adapters back to DHCP and clear browser policies. |
| Clean up old PC profiles after reinstalling Windows | Use the 3-dot delete menu or long-press multi-select delete in Tab 1. |
