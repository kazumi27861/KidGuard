# Frequently Asked Questions (`FAQ.md`)

### 1. Where is the PC Agent source code?
All 4 core components of KidGuard are public in this repository: `pc-agent/` (Windows .NET 8 Service & Tray), `mobile-app/` (Android Flutter), `web-app/` (iOS/Desktop PWA), and `cloud-relay/` (Cloudflare Worker).

### 2. Why do Windows SmartScreen or Android Play Protect show a warning?
Because KidGuard is a free, non-commercial project and does not purchase an expensive commercial EV Code Signing certificate (~$300–$500/year). Always verify downloaded installers against **`SHA256SUMS.txt`** on the GitHub Releases page before running them.

### 3. Does KidGuard hide itself, or will my child know it is installed?
KidGuard is **not spyware**. The shield icon is visible in the Windows System Tray, friendly warning/reminder windows appear when limits or Focus Mode trigger, and children can even submit 1-tap requests to ask parents for extra time or file/site approval.

### 4. What data is sent to the cloud?
Only minimal operational data: active app name, screen-time counters, parent-configured rules/schedules, approval requests (plus file SHA-256 hash when a download is blocked), and blocked domain/file alerts. **Zero screenshots, zero keystrokes, zero chat messages, zero full browsing histories.**

### 5. Should I create a Standard (non-Admin) Windows user account for my child?
**Yes — strongly recommended.** Giving a child Windows Administrator rights lets them stop system services or bypass local OS controls. Separate your parent Administrator account from your child's Standard User account for the strongest protection.

### 6. How do I unlock or uninstall KidGuard if the PC has no Internet?
Use your **6-digit offline TOTP Parent Access Code** (available inside the Android app and iOS PWA even when offline; rotates every 15 minutes). If you have not enabled *"One-time code only"*, your static Parent PIN also works offline.

### 7. Can I use KidGuard on iPhone or iPad?
Yes! Open **https://kidguard.pages.dev** in **Safari** (iOS 16.4+) → tap **Share → Add to Home Screen**. It works as a full-screen standalone PWA with Web Push notifications and a 4-digit PIN lock — no App Store required.

### 8. What if my child gets blocked from a legitimate study website or installer?
On the PC, click **"Xin bố/mẹ cho chạy tệp này"** (blocked file) or use the System Tray menu **"Xin bố/mẹ mở trang web vừa bị chặn"** (blocked site). Parents receive a 1-tap card to **Approve Once (15m)**, **Always Allow** (pinned by file SHA-256 or domain allowlist), or **Deny**.

### 9. What happens if I lose Internet after an unexpected shutdown during maintenance?
Run **`tools\Restore-DNS.bat`** as Administrator. It immediately resets network adapters back to DHCP and cleans up KidGuard browser policies (Chrome, Edge, Brave, Cốc Cốc, Firefox).

### 10. Can I self-host my own completely separate database?
Yes. Select **Self-Hosted Firebase (`self_hosted`)** mode using a free personal Firebase Spark project — 100% of your family's data stays inside your own Google Cloud project.
