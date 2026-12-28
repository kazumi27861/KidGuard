<div align="center">

# 🛡️ KidGuard — Hệ thống Quản lý & Bảo vệ Máy tính Gia đình (v3.2.7)

Quản lý PC gia đình duyệt 1 chạm SHA-256, mã TOTP offline — 0 ảnh chụp màn hình, 0 keylogger, 100% minh bạch mã nguồn.

**🇻🇳 Tiếng Việt** | [🇬🇧 English](README_EN.md) | [🛡️ Bảo mật (SECURITY)](SECURITY.md) | [📊 So sánh](docs/COMPARISON.md) | [📡 Router DNS](docs/ROUTER_SETUP.md) | [❓ FAQ](docs/FAQ.md) | [🌐 Web App iOS/PWA](https://kidguard.pages.dev)

[![OpenSSF Scorecard](https://api.scorecard.dev/projects/github.com/kazumi27861/KidGuard/badge)](https://scorecard.dev/viewer/?uri=github.com/kazumi27861/KidGuard)
[![License: Source-Available / Non-Commercial](https://img.shields.io/badge/License-Source--Available%20%2F%20Non--Commercial-orange.svg)](LICENSE)
[![Platforms](https://img.shields.io/badge/Platforms-Windows%20%7C%20Android%20%7C%20iOS%20PWA-4F46E5.svg)](#tải-và-cài-đặt-nhanh-chỉ-2-tệp--0-file-json)
[![Version](https://img.shields.io/badge/Version-v3.2.7%20(PC%20%7C%20Android%20%7C%20Web)-4F46E5.svg)](https://github.com/kazumi27861/KidGuard/releases)
[![Tests](https://img.shields.io/badge/Unit%20Tests-342%20Passed%20(171%20xUnit%20%2B%2092%20Flutter%20%2B%2058%20Vitest%20%2B%2021%20Worker)-10B981.svg)](#tính-năng-nổi-bật-pc-agent-v327--android-app-v32719--web-app-pwa-v327)
[![Privacy](https://img.shields.io/badge/Privacy-ZERO%20Screenshots-10B981.svg)](SECURITY.md)

**3 điểm nổi bật:**
1. **Con xin phép — Bố mẹ duyệt 1 chạm xác thực SHA-256 tệp** (`DownloadGuard` & mở nhanh trang học tập bị chặn nhầm).
2. **Mã truy cập 1 lần TOTP 6 số ngoại tuyến** (RFC 6238, đổi mỗi 15 phút) chống nhìn trộm mã PIN trên PC.
3. **Lọc DNS & Chống tắt 4 lớp quyền `SYSTEM`** (`UserSessionTrayLauncher`, khóa Service/Process DACL, Watchdog 2 phút & Mở khóa bảo trì 15 phút).

<p>
  <a href="https://github.com/kazumi27861/KidGuard/releases"><img src="https://img.shields.io/badge/T%E1%BA%A3i%20Windows%20PC-.exe%20(v3.2.7)-512BD4?style=for-the-badge&logo=windows&logoColor=white" alt="Tải Windows PC" /></a>
  <a href="https://github.com/kazumi27861/KidGuard/releases"><img src="https://img.shields.io/badge/T%E1%BA%A3i%20Android-.apk%20(v3.2.7%2B19)-10B981?style=for-the-badge&logo=android&logoColor=white" alt="Tải Android APK" /></a>
  <a href="https://kidguard.pages.dev"><img src="https://img.shields.io/badge/iPhone%20%2F%20iPad-Web%20App%20PWA-2563EB?style=for-the-badge&logo=safari&logoColor=white" alt="Mở Web App PWA" /></a>
</p>

</div>

### ⚡ Quick Start (5 bước — Cloud 0-JSON mặc định)
1. Tải `KidGuard_Setup_Public_v3.2.7.exe` trên PC Windows 10/11 và cài đặt 1 chạm (không cần file JSON).
2. Cài `KidGuard-Parent-Public-v3.2.7-arm64.apk` (~28.5 MB, cho điện thoại Android 64-bit đời mới) hoặc bản gộp `KidGuard-Parent-Public-v3.2.7-universal.apk` (hoặc mở https://kidguard.pages.dev bằng Safari trên iPhone → *Thêm vào Màn hình chính*).
3. Chọn **Cloud gia đình (0 file JSON)** → **Tạo tài khoản mới** bằng Email & Mật khẩu phụ huynh.
4. Trên PC, đăng nhập cùng Email & Mật khẩu đó → đặt tên máy → bấm **Lưu & Kích hoạt**.
5. Thiết lập **mã PIN phụ huynh riêng (4–6 số, không dùng mã yếu)** ở **Tab 4 (Cài đặt)** hoặc bật **Mã truy cập 1 lần TOTP 6 số**.

### 📊 So sánh nhanh *(xem đầy đủ tại [`docs/COMPARISON.md`](docs/COMPARISON.md))*

| Tiêu chí | **KidGuard** | Google Family Link | Microsoft Family Safety | Qustodio | Cold Turkey |
|---|---|---|---|---|---|
| Minh bạch mã nguồn | ✅ 4/4 thành phần | ❌ Đóng | ❌ Đóng | ❌ Đóng | ❌ Đóng |
| TOTP Offline 6 số | ✅ RFC 6238 | ❌ | ❌ | ❌ | ❌ |
| Duyệt file SHA-256 | ✅ 1 chạm | ❌ | ❌ | ❌ | ❌ |
| Self-hosted riêng | ✅ Firebase Spark | ❌ | ❌ | ❌ | ❌ (Local) |
| Không chụp màn hình | ✅ Cam kết | ✅ | ✅ | ⚠️ Theo dõi chi tiết | ✅ |
| Chi phí | **Miễn phí** | Miễn phí | Miễn phí / M365 | Trả phí | Trả phí |

---

## 🔍 Kiến trúc mã nguồn & Minh bạch bảo mật

**100% mã nguồn của cả 4 thành phần đều công khai** để cộng đồng tự kiểm chứng (xem chính sách bảo mật tại [`SECURITY.md`](SECURITY.md)):

| Thành phần | Đường dẫn | Vai trò |
|---|---|---|
| **PC Agent (Windows .NET 8)** | [`pc-agent/`](pc-agent/) | Windows Service (DNS Pro, DownloadGuard SHA-256, Anti-Tamper) & WPF Tray |
| **Android Parent App (Flutter)** | [`mobile-app/`](mobile-app/) | Ứng dụng điều khiển Material 3, TOTP offline, duyệt 1 chạm, Biểu đồ 7 ngày |
| **Web App PWA (React/TS)** | [`web-app/`](web-app/) | Ứng dụng web cho iPhone/iPad (iOS 16.4+ Web Push) & trình duyệt |
| **Push Relay (Cloudflare Worker)** | [`cloud-relay/`](cloud-relay/) | Đẩy thông báo FCM HTTP v1 & Web Push (không phụ thuộc npm) |
| **Rules & Recovery Tools** | [`firestore.rules`](firestore.rules) · [`tools/`](tools/) | Cô lập dữ liệu từng gia đình (`/families/{uid}/...`) & [`Restore-DNS.bat`](tools/Restore-DNS.bat) |

> **Xác minh bản phát hành:** Mọi bản phát hành trên GitHub Releases đi kèm `SHA256SUMS.txt` để đối chiếu toàn vẹn tệp. Xem hướng dẫn Reproducible Builds & Sigstore Cosign tại [`docs/REPRODUCIBLE_BUILDS.md`](docs/REPRODUCIBLE_BUILDS.md).

---

## 🔀 2 Chế độ kết nối linh hoạt (Cloud 0-JSON & Tự chủ)

| Chế độ | Dành cho ai | Cách thiết lập | Cơ chế bảo mật & Thông báo đẩy |
|---|---|---|---|
| ☁️ **Chế độ Mặc định — Cloud Gia Đình ("Dùng ngay — 0 file JSON")** | Phụ huynh phổ thông muốn dùng ngay lập tức | Cài `KidGuard_Setup_Public.exe` & `KidGuard-Parent-Public.apk` → **Tạo tài khoản Email/Mật khẩu** → **Dùng ngay trong 30 giây** | Dữ liệu cô lập tuyệt đối theo `/families/{uid}/...` ([`firestore.rules`](firestore.rules)); phiên PC mã hóa bằng **Windows DPAPI (`LocalMachine`)** (`cloud_session.dat`); thông báo đẩy **FCM HTTP v1** đi qua **Cloudflare Worker miễn phí** ([`cloud-relay/`](cloud-relay/DEPLOY_VI.md)). |
| 🔧 **Chế độ Nâng cao — Tự chủ Firebase riêng (`Self-hosted`)** | Gia đình muốn toàn quyền sở hữu database trên tài khoản Google riêng | Tạo 1 dự án Firebase Spark miễn phí → nạp `firebase-admin.json` lên PC & **Quét mã QR từ PC** (hoặc chọn `google-services.json`) trên Android | Dữ liệu nằm 100% trên dự án Firebase của gia đình bạn; `firebase-admin.json` khóa ACL cho `SYSTEM`/`Administrators` qua Named Pipe Proxy. |

> [!NOTE]
> **Sẵn sàng dùng ngay trên Release `v3.2.0`:** Bản phát hành chính thức trên **[GitHub Releases](https://github.com/kazumi27861/KidGuard/releases)** đã được kết nối sẵn máy chủ Cloud cộng đồng + Cloudflare Worker FCM miễn phí — phụ huynh tải về là **đăng ký & dùng ngay trong 30 giây, không cần bất kỳ tệp JSON nào**. Nếu lượng người dùng tăng đột biến chạm trần hạn mức miễn phí trong ngày của gói Firebase Spark, bạn chỉ cần bấm **"Chuyển chế độ Cloud / Tự chủ"** ở **Tab 4 (Cài đặt)** sang **Phương án B** để tiếp tục dùng miễn phí không chia sẻ hạn mức (**Self-Hosted Firebase** được khuyến nghị khi dùng thường xuyên/cộng đồng vì mỗi gia đình nhận riêng hạn mức miễn phí **50.000 lượt đọc / 20.000 lượt ghi mỗi ngày**). *(Nếu bạn Fork repo để tự dựng hạ tầng riêng, hãy làm theo [`docs/CLOUD_DEPLOY_GUIDE_VI.md`](docs/CLOUD_DEPLOY_GUIDE_VI.md)).*

---

## ✨ Tính năng nổi bật (PC Agent v3.2.7 | Android App v3.2.7+19 | Web App PWA v3.2.7)

| Nhóm tính năng | Chi tiết |
|---|---|
| 🙋 **Con xin phép — Bố mẹ duyệt 1 chạm (`v3.2.0`)** | Khi `DownloadGuard` chặn tệp `.exe`/`.msi`/script từ `Downloads`/USB hoặc DNS chặn trang web học tập, con chỉ cần bấm **"🙋 Xin bố/mẹ cho chạy tệp này"** (hoặc menu khay hệ thống **"🙋 Xin bố/mẹ mở trang web vừa bị chặn"**). Điện thoại/Web App hiện ngay thẻ duyệt 1 chạm: **Cho phép 1 lần (15 phút)**, **Luôn cho phép** (ghim chính xác mã băm **SHA-256** của tệp — nếu tệp bị sửa đổi sẽ tự động chặn lại — hoặc thêm tên miền vào danh sách cho phép), hay **Từ chối**. |
| 🔐 **Mã truy cập phụ huynh 1 lần Offline — TOTP 6 số (`v3.2.0`)** | Mã **TOTP 6 số chuẩn RFC 6238** tự đổi mỗi **15 phút**, hoạt động **100% offline** trên PC (khóa bí mật mã hóa **DPAPI** trong `KidGuard.Service`, không bao giờ truyền sang Tray), Android và Web App PWA. Bật tùy chọn **"Chỉ dùng mã 1 lần trên PC (Tắt PIN tĩnh)"** để tránh con nhìn trộm và dùng lại mã PIN cũ. |
| 🎯 **Hạn mức riêng từng ứng dụng, Ứng dụng học tập & "Chỉ hôm nay thôi" (`v3.2.0`)** | • **Ứng dụng học tập — Luôn cho phép:** Các app học tập (`Word`, `Excel`, `PowerPoint`, `VS Code`, `Zoom`, `Teams`, `OneNote`...) tự động miễn trừ khỏi hạn mức giải trí.<br>• **Hạn mức riêng từng ứng dụng (`Per-App Limits`):** Giới hạn riêng từng game/ứng dụng (nhắc trước 5p/1p và chỉ đóng đúng ứng dụng vượt mức, **không khóa cả máy** để con vẫn học bài).<br>• **"Chỉ hôm nay thôi" (`Today Only Override`):** Cộng thêm hạn mức ngày, nới giờ đi ngủ hoặc miễn giới nghiêm duy nhất hôm nay — tự động hết hạn sau `00:00`. |
| 🌐 **DNS Pro — SafeSearch, Chặn nhanh 7 Dịch vụ & Mùa thi (`v3.2.0`)** | • **SafeSearch mặc định bật** cho Google, Bing và DuckDuckGo.<br>• **Chặn nhanh 1 chạm 7 Dịch vụ:** `TikTok`, `Roblox`, `Discord`, `Steam`, `Twitch`, `Facebook`, `AI Chat` (chặn cả tên miền chính + CDN, TTL 10s).<br>• **Chế độ Mùa thi (`Exam Allowlist Mode`):** Chặn toàn bộ Internet ngoại trừ danh sách trang học tập được phép (`examAllowedDomains`). |
| ☁️ **Cloud Gia Đình "Dùng ngay — 0 file JSON"** | Không cần tạo dự án Firebase hay sao chép bất kỳ tệp JSON nào! Cài đặt 1 chạm trên PC và Android, tạo tài khoản Email/Mật khẩu (hỗ trợ sẵn nút **"Quên mật khẩu?"** khôi phục qua email trên cả Android và PC), đặt tên máy tính và bắt đầu bảo vệ trong **30 giây**. Toàn bộ dữ liệu từng gia đình được cô lập nghiêm ngặt tại `/families/{familyUid}/...` trong [`firestore.rules`](firestore.rules). |
| ⚡ **Cloudflare Worker FCM Relay 0đ & Bảo mật DPAPI** | • **Relay thông báo đẩy miễn phí ([`cloud-relay/`](cloud-relay/)):** Cloudflare Worker không phụ thuộc npm (100.000 lượt/ngày miễn phí) xác thực Firebase ID Token, giới hạn 60 lượt/10 phút/gia đình, dùng secret mã hóa để gửi FCM HTTP v1 và tự dọn token hết hạn.<br>• **Không nhúng `firebase-admin.json`:** Phiên đăng nhập Cloud (`cloud_session.dat`) và khóa TOTP (`totp_secret.dat`) trên PC được mã hóa cục bộ bằng **Windows DPAPI (`DataProtectionScope.CurrentUser`) dưới tài khoản `NT AUTHORITY\SYSTEM`** (khóa ACL chỉ dành cho `SYSTEM`, tự động di trú mượt từ bản `<= v3.2.0`), nhịp kiểm tra lệnh/cài đặt **10 giây**, cập nhật sử dụng **15 giây** + đẩy tức thì khi đổi app/trạng thái/cảnh báo. |
| 📷 **Chế độ Tự chủ & Ghép đôi Mã QR 2 giây (`Self-hosted`)** | Giữ nguyên 100% luồng tự chủ Firebase Spark: bấm **"Tạo mã QR ghép đôi"** ở khay hệ thống PC (chỉ nhúng 4 trường client công khai `apiKey`, `appId`, `messagingSenderId`, `projectId` — tuyệt đối **không** chứa `private_key`) → trên Android bấm **"Quét mã QR từ máy tính"** để kết nối trong **2 giây**, có thể chuyển qua lại Cloud / Tự chủ bất kỳ lúc nào ở Tab 4. |
| 🔄 **Tự động cập nhật OTA an toàn kiểm tra `SHA256`** | • **Trên PC:** `KidGuard.Service` tự động kiểm tra bản mới trên GitHub Releases, tải về, xác minh toàn vẹn **`SHA256`** với `SHA256SUMS.txt` rồi cài đè âm thầm mà giữ nguyên cấu hình & chế độ kết nối (`autoUpdatePc` ở Tab 4).<br>• **Trên Android:** Tải và cài trực tiếp tệp APK ngay trong ứng dụng kèm thanh tiến trình `%` và tự kiểm tra mã `SHA256`. |
| 🌐 **Web App PWA cho iPhone / iOS & Desktop (`web-app/`)** | Phụ huynh dùng iPhone/iPad mở **Safari → https://kidguard.pages.dev → Thêm vào Màn hình chính** để dùng như ứng dụng độc lập **không cần App Store**. Hỗ trợ đầy đủ **Thông báo đẩy Web Push (iOS 16.4+)**, khóa **PIN 4 số**, chế độ **Cloud 0-JSON** lẫn **Tự chủ Firebase riêng (Quét QR Safari / JSON)** và đồng bộ 100% tính năng `v3.2.0` với App Android. |
| 🎬 **Đếm giờ video ngắn tự động (`v3.2.2`)** | Tự nhận diện **chỉ trong RAM** qua Windows UI Automation (không lưu/gửi full URL lên Cloud) để tính giờ riêng cho **Facebook Reels**, **Facebook Watch**, **Instagram Reels**, **TikTok** và **YouTube Shorts** — không tính nhầm Facebook bảng tin, nhóm hay chat học tập. `YouTube Shorts` không được miễn trừ là "YouTube học tập" trong Giờ học bài. |
| 🧪 **Chất lượng kiểm chứng 342 bài Unit Test tự động** | Bao phủ đồng bộ 4 nền tảng: **171 bài xUnit** (.NET 8 PC Core, DailyHistoryEntry appUsage, versioned OTA AutoUpdate, DnsTamperEvaluator IPv4+IPv6, ShortVideoUrlClassifier, TOTP RFC 6238, SHA-256 Approval, AppQuota, DNS Pro, IPv4-first HTTP, Named Pipe diagnostics, DPAPI `CurrentUser` migration, PIN strength, 4-layer `SYSTEM` anti-tamper & Cloud REST), **92 bài Flutter Test** (Android 3-tab UI, chi tiết app giải trí theo từng ngày, end-to-end OTA build comparison & tương thích v3.2.4/v3.2.5/v3.2.6, phân trang cursor & ranh giới realtime, xóa phân trang toàn phạm vi, luồng GlobalConfig dùng chung, FCM priority routing, Auth error mapper, mode persistence, PIN strength, TOTP cross-platform, ShutdownRegistry, Cloud/Tự chủ), **58 bài Vitest** (Web App PWA Auth mapper, mode persistence, PIN strength, TOTP, Backup/Restore secret strip, Service Worker, Reward Bank) và **21 bài Node.js Test** (Cloudflare Worker JWT, rate-limit, cooldown 15m, FCM HTTP v1 + Web Push deep-link & token pruning). |
| ⏱️ **Hạn mức phiên & Tổng ngày (T2–CN)** | Giới hạn phiên chơi liên tục (20p/nghỉ 20p) **và** hạn mức tổng trong ngày tách riêng **Ngày thường (T2–T6, mặc định 60p)** & **Cuối tuần (T7–CN, mặc định 120p)**; hỗ trợ **Giờ giới nghiêm (Curfew)** riêng cuối tuần (`22:30 – 07:00`). |
| 📅 **Lịch "Giờ học bài" lặp theo tuần & YouTube học tập** | Tạo nhiều lịch học tự động theo thứ trong tuần (**T2–CN**, giờ bắt đầu – kết thúc) để PC tự vào **Focus Mode** đúng giờ học; hỗ trợ bật nhanh 1 chạm (`30/45/60/90p`) và chế độ **YouTube học tập** cho phép video bài giảng khớp `educationalYoutubeKeywords` mà không trừ hạn mức (video giải trí tự đóng sau **~2 giây**). |
| 🧱 **Chặn cài đặt phần mềm lạ (`DownloadGuard`)** | Tự động ngăn chạy file `.exe`, `.msi` và các script lạ (`.bat`, `.cmd`, `.ps1`, `.vbs`...) khởi chạy từ thư mục **`Downloads`** và ổ **`USB`** khi chưa bật **Chế độ Bố/mẹ dùng máy**. |
| 📊 **Tổng kết tuần tự động (`Weekly Digest`) & Sao lưu JSON** | Tối Chủ nhật từ **20:00**, tự tổng hợp thời gian dùng máy, ứng dụng dùng nhiều, số lần chặn thành **Bento card** kèm thông báo đẩy `WEEKLY_DIGEST`; hỗ trợ **Xuất / Khôi phục cấu hình (`.json`)** ở Tab 4 mà không ghi đè PIN hay token FCM. |
| ⭐ **Ngân hàng phút thưởng & Vai trò Bố/Mẹ** | Thưởng phút nhanh (`+15p Xong bài tập`, `+15p Đọc sách`, `+10p Việc nhà`) theo Firestore Transaction chống âm/trừ đôi; định danh thiết bị **Bố** / **Mẹ** (`lastActionSummary`) và bật **Chế độ Phụ huynh** (`30/60/120p`). |
| 🛡️ **Phòng thủ Web 4 lớp, Chống lách luật & Bảo mật nâng cao** | • DNS Gia đình (`1.1.1.3` + `94.140.14.15` + IPv6 `::1`), ép SafeSearch, ép **YouTube Restricted Mode** (`restrictmoderate.youtube.com`, TTL 30s), **Layer 4 `Ctrl+W`** kết hợp **Từ khóa tiêu đề ngoại lệ** (`whitelistTitleKeywords`).<br>• **Bịt DoH / Ẩn danh / Guest & Trình duyệt VPN** (Chrome, Edge, Firefox, Brave, Cốc Cốc; tùy chọn chặn **Opera / Opera GX**), **Lá chắn VPN/Proxy (`VpnShield`)**, **Chống chỉnh đồng hồ (`NetworkTimeService`)**, **Sửa bẫy tắt tiếng 45s**, **Nhắc nghỉ mắt 20-20-20** và **Chống gỡ cài đặt bằng mã PIN**. |
| 🛡️ **Chống tắt 4 lớp quyền `SYSTEM` & Độ bền kết nối** | • **Ẩn khỏi Startup Apps:** `KidGuard.Service` (`SYSTEM`) tự khởi chạy `KidGuard.Tray` vào phiên người dùng qua `UserSessionTrayLauncher` (`CreateProcessAsUser`), không cần khóa `HKLM\...\Run`.<br>• **Khóa DACL & Watchdog 3 tầng:** `SystemDaclGuard` khóa quyền Stop/End Task ngay cả với tài khoản Administrator; phục hồi 3 tầng gồm **Tray Watchdog 4 giây** (cooldown FCM 60 giây), **Service Recovery 1 giây** (`restart/1000`) và **`KidGuardSystemWatchdog`** quyền `SYSTEM` mỗi 2 phút; hỗ trợ **Mở khóa bảo trì 15 phút** bằng PIN/TOTP và tự nhả khóa khi cập nhật OTA.<br>• **Kết nối & Mạng an toàn:** `Ipv4HttpClientFactory` ưu tiên IPv4 (`8s` connect / `25s` request), chẩn đoán lỗi rõ ràng qua Named Pipe `60s`, **trình cài đặt không tự ý đổi IP hay DNS khi mới cài; lớp lọc DNS cục bộ chỉ kích hoạt khi phụ huynh bật tính năng lọc web và tự động khôi phục khi gỡ cài đặt**. |

---

## 🔐 Cam kết Bảo mật & Quyền riêng tư

- 🚫 **TUYỆT ĐỐI KHÔNG chụp ảnh màn hình (ZERO Screenshots):** KidGuard không chụp ảnh màn hình, không quay webcam, không thu âm micro và **không sử dụng Global Keyboard/Mouse Hook** (keylogger).
- 🛡️ **Cô lập gia đình & Bảo vệ khóa tuyệt đối:**
  - Ở chế độ **Cloud Gia Đình (`cloud_shared`)**, dữ liệu từng gia đình bị khóa chặt trong `/families/{familyUid}/...` bởi [`firestore.rules`](firestore.rules) (`request.auth.uid == familyUid`); bộ cài Public **không chứa `firebase-admin.json`**; phiên đăng nhập PC mã hóa bằng **Windows DPAPI**.
  - Ở chế độ **Tự chủ (`self_hosted`)**, toàn bộ dữ liệu nằm 100% trên dự án Firebase Spark của riêng gia đình bạn.
- 🔑 **100% Minh bạch mã nguồn (4/4 thành phần công khai):** Toàn bộ mã nguồn **PC Agent (`pc-agent/`)**, **App Android (`mobile-app/`)**, **Web App PWA (`web-app/`)**, **Cloudflare Worker (`cloud-relay/`)**, **Firestore Rules (`firestore.rules`)**, script cấu hình (`apply-cloud-config.ps1`) và công cụ khôi phục mạng (`tools/`) đều được công khai trên GitHub để cộng đồng kiểm chứng.
- 📖 **Giấy phép Cá nhân & Phi thương mại:** Xem chi tiết tại [`LICENSE`](LICENSE) — miễn phí trọn đời cho gia đình và giáo dục, nghiêm cấm thương mại hóa/bán lại.

---

## 🏗️ Kiến trúc hệ thống (Architecture)

```mermaid
flowchart LR
    subgraph PC["💻 Máy tính của con (Windows 10/11 x64 — v3.2.4)"]
        SVC["KidGuard.Service (.NET 8 SYSTEM)<br/>• DNS Pro (SafeSearch, 7 Dịch vụ & Mùa thi) & DownloadGuard SHA-256<br/>• Cloud REST Bridge + DPAPI cloud_session.dat & totp_secret.dat<br/>• Hoặc Admin SDK + Named Pipe Proxy (self_hosted)"]
        TRAY["KidGuard.Tray (WPF Session Launcher)<br/>• Dual-Mode Login, Per-App Limits, Always Allowed, Today Override<br/>• Xin phép 1 chạm (Tệp/Web), Eye Care 20-20-20 & Mã 1 lần TOTP"]
        SVC <-->|"Named Pipe Proxy + runtime_state.json"| TRAY
    end

    subgraph RELAY["⚡ Cloudflare Workers Free (0đ)"]
        WK["kidguard-fcm-relay (cloud-relay/)<br/>• Xác thực Firebase ID Token + Rate Limit 60/10p<br/>• Ký JWT Web Crypto & gửi FCM HTTP v1"]
    end

    subgraph FB["☁️ Firebase Spark (cloud_shared / self_hosted)"]
        AUTH["Firebase Auth (Email/Password)"]
        FS[("Cloud Firestore<br/>cloud_shared: /families/{uid}/...<br/>self_hosted: /config, /devices, /blocked_logs")]
        FCM["Firebase Cloud Messaging"]
    end

    subgraph MOBILE["📱 Điện thoại Android (Flutter v3.2.0+15)"]
        APP["KidGuard Parent App (Material 3)<br/>• Chế độ Cloud 0-JSON (Đăng ký/Đăng nhập 30s)<br/>• Duyệt 1 chạm, Mã 1 lần TOTP Offline & Mùa thi<br/>• Biểu đồ 7 ngày, Focus Schedules, Reward Bank & OTA SHA256"]
    end

    subgraph WEB["🌐 iPhone / iPad / Desktop (Web App PWA v3.2.0)"]
        PWA["KidGuard Web App (https://kidguard.pages.dev)<br/>• Safari Add to Home Screen (không cần App Store)<br/>• iOS 16.4+ Web Push + Khóa PIN 4 số + Mã TOTP Offline<br/>• Đồng bộ 100% 4 Tab v3.2.0 + QR Scanner Safari"]
    end

    PC <-->|"Auth REST + Firestore v1 REST (hoặc Admin SDK)"| FS
    PC -->|"Bearer idToken (cloud_shared)"| WK
    WK -->|"Đọc parentFcmTokens"| FS
    WK -->|"FCM HTTP v1 + Web Push"| FCM
    FCM --> APP
    FCM --> PWA
    APP <-->|"Auth & Firestore Rules"| AUTH
    APP <-->|"Theo dõi & Điều khiển"| FS
    PWA <-->|"Auth & Firestore Rules"| AUTH
    PWA <-->|"Theo dõi & Điều khiển"| FS
```

---

## 📥 Tải và Cài đặt nhanh (Chỉ 2 tệp — 0 file JSON)

Người dùng phổ thông **không cần cài .NET, không cần Flutter, không cần Fork GitHub**. Chỉ cần tải sẵn **2 tệp** tại trang **[GitHub Releases](https://github.com/kazumi27861/KidGuard/releases)**:
- 💻 **`KidGuard_Setup_Public.exe`** (cho máy tính Windows 10/11 x64 của con)
- 📱 **`KidGuard-Parent-Public.apk`** (cho điện thoại Android của bố/mẹ)

### 📱 Dùng trên iPhone / iPad / Trình duyệt (Web App PWA — Không cần App Store)

Bố mẹ dùng **iPhone (iOS 16.4 trở lên)**, **iPad** hoặc trình duyệt máy tính có thể dùng ngay bản Web App chính thức tại **https://kidguard.pages.dev** (đồng bộ trực tiếp với cùng tài khoản PC & Android):

1. Mở trình duyệt **Safari** trên iPhone *(không dùng Chrome hoặc trình duyệt tích hợp trong Zalo/Facebook)* và truy cập: **https://kidguard.pages.dev**
2. Bấm nút **Chia sẻ (Share)** — biểu tượng hình vuông có mũi tên hướng lên ở thanh dưới cùng → chọn **Thêm vào Màn hình chính (Add to Home Screen)** → bấm **Thêm**.
3. Mở biểu tượng **KidGuard** từ Màn hình chính → giữ nguyên chế độ mặc định **Cloud gia đình (0 file JSON)** → **Đăng ký** hoặc **Đăng nhập** bằng đúng Email & Mật khẩu đã liên kết với máy tính PC *(bố dùng Android và mẹ dùng iPhone có thể đăng nhập song song)*.
4. Vào **Tab 4 (Cài đặt)** → bấm bật **Thông báo đẩy (Web Push)** và chọn **Cho phép (Allow)** để nhận cảnh báo web xấu/xin thêm giờ tức thì; có thể bật thêm **Khóa Web App bằng mã PIN 4 số** ngay bên dưới.
5. Nếu dùng **Chế độ nâng cao: Tự chủ Firebase riêng**, bấm nút chuyển ở màn hình Đăng nhập/Tab 4 để **Quét mã QR từ PC** (qua camera Safari HTTPS), **Chọn tệp JSON**, hoặc **Dán JSON** *(xem chi tiết tại [docs/USER_GUIDE_VI.md](docs/USER_GUIDE_VI.md#phần-26-hướng-dẫn-sử-dụng-web-app-cho-iphone--ios-pwa--không-cần-app-store))*.

---

### Phương án A (Mặc định — Khuyên dùng): Cloud Gia Đình ("Dùng ngay — 0 file JSON")

1. **Trên máy tính Windows của con:** Chạy **`KidGuard_Setup_Public.exe`** (cài đặt 1 chạm, không cần chọn file JSON). Sau khi cài xong, biểu tượng khiên dưới khay hệ thống hiện thông báo *"KidGuard đã sẵn sàng — hãy đăng nhập tài khoản phụ huynh"*.
2. **Trên điện thoại Android của bố/mẹ:** Cài và mở **`KidGuard-Parent-Public.apk`** → chọn **"Dùng ngay trên Cloud miễn phí (0 file JSON)"** → chuyển sang tab **"Tạo tài khoản mới"**, nhập Email & Mật khẩu của bố/mẹ và cấp quyền thông báo.
3. **Liên kết máy tính trong 10 giây:** Trên máy tính PC, tại cửa sổ *"Liên kết thiết bị KidGuard v3.2.4"* (hoặc nhấp chuột phải khay hệ thống → **"Đăng nhập / Liên kết tài khoản"**), chọn tab **"☁️ Dùng ngay — 0 file JSON"**, đăng nhập đúng Email & Mật khẩu vừa tạo (hỗ trợ **"Quên mật khẩu?"** nếu cần đặt lại qua email) → đặt tên máy → bấm **"Lưu & Kích hoạt"** là xong! *(Hãy vào **Tab 4** thiết lập **mã PIN phụ huynh riêng 4–6 số** hoặc bật **Mã truy cập 1 lần TOTP 6 số** ngay sau khi liên kết.)*

> *(Nếu bạn dùng bản tự biên dịch/fork chưa gắn sẵn `CloudDefaults`, app và PC sẽ hướng dẫn chuyển sang Phương án B bên dưới).*

### Phương án B (Nâng cao): Tự chủ Firebase Spark riêng (`Self-hosted`)

Phù hợp cho phụ huynh muốn toàn quyền vận hành trên dự án Firebase Spark cá nhân (**vẫn hoàn toàn miễn phí**):

<details>
<summary>🚀 Mở hướng dẫn 5 phút thiết lập Firebase Spark riêng + 2 tệp JSON & Quét QR</summary>

1. **Tạo dự án Firebase:** Truy cập [Firebase Console](https://console.firebase.google.com/) → **Add project** → đặt tên (ví dụ `kidguard-gia-dinh`) → **Create project**.
2. **Bật đăng nhập Phụ huynh:** Vào **Build → Authentication → Get started → Sign-in method** → bật **Email/Password** → sang tab **Users → Add user** tạo tài khoản Email & Mật khẩu cho bố/mẹ.
3. **Tạo cơ sở dữ liệu Firestore:** Vào **Build → Firestore Database → Create database** → chọn khu vực `asia-southeast1` (Singapore) → **Start in production mode** → **Create**.
4. **Dán Security Rules:** Vào tab **Firestore → Rules**, sao chép toàn bộ nội dung tệp [`firestore.rules`](firestore.rules) dán vào và nhấn **Publish**.
5. **Tải 2 tệp JSON của gia đình (cùng 1 dự án Firebase):**
   - **Tệp 1 — Cho máy tính PC (`firebase-admin.json`):**
     1. Nhấp bánh răng **(⚙️) → Project settings → tab Service accounts**.
     2. Tại mục **Firebase Admin SDK**, bấm **Generate new private key → Generate key**.
     3. Tệp `ten-du-an-firebase-adminsdk-xxxxx-yyyyy.json` tải về **Downloads**. *(Bạn có thể đặt cùng thư mục với `KidGuard_Setup_Public.exe` hoặc nạp qua tab **"🔧 Chế độ nâng cao: Dùng Firebase riêng"** trên cửa sổ Liên kết thiết bị PC; tuyệt đối không chia sẻ tệp này lên mạng).*
   - **Tệp 2 — Cho điện thoại Android (`google-services.json`):**
     - Ở **Project settings (⚙️) → tab General → Your apps**, bấm biểu tượng **Android** → nhập package name **`com.kidguard.parent`** → **Register app** → **Download `google-services.json`**.
6. **Kết nối Android chỉ 2 giây bằng Mã QR:**
   - Trên PC, nhấp chuột phải biểu tượng KidGuard ở khay hệ thống → chọn **"Tạo mã QR ghép đôi"** → chọn `google-services.json` *(chỉ nhúng 4 trường client công khai, không bao giờ chứa `private_key`)*.
   - Trên Android, vào **"Chế độ nâng cao: Dùng Firebase riêng (QR / JSON)"** → bấm **"Quét mã QR từ máy tính"** (hoặc chọn/dán `google-services.json`) → đăng nhập Email & Mật khẩu đã tạo ở bước 2!

</details>

---

## 🛡️ Xử lý cảnh báo Windows SmartScreen & Android Play Protect + Kiểm tra `SHA256SUMS.txt`

Vì **KidGuard** là **phần mềm miễn phí phi thương mại** (công khai toàn bộ mã nguồn PC Agent, App Android, Web App & Cloud Relay — không thu phí nên không mua chứng chỉ chữ ký số thương mại EV Code Signing giá ~$300–$500/năm), Windows hoặc Android có thể hiển thị cảnh báo *"Nhà phát hành không xác định"* khi bạn cài đặt lần đầu. Điều này **hoàn toàn bình thường** với các dự án cộng đồng phi thương mại độc lập.

### 1. Trên Windows 10/11 (Windows Defender SmartScreen)
Khi mở `KidGuard_Setup_Public.exe`, nếu hiện bảng xanh **"Windows protected your PC"**:
1. Bấm dòng chữ **`More info`** (*Thông tin thêm*).
2. Bấm nút **`Run anyway`** (*Vẫn chạy*) để bắt đầu cài đặt.

### 2. Trên Android (Nguồn không xác định & Google Play Protect)
Khi mở `KidGuard-Parent-Public.apk`:
1. Nếu Android hỏi quyền cài APK ngoài Play Store → bật **`Cho phép từ nguồn này`** (*Install unknown apps*).
2. Nếu **Google Play Protect** hiện thông báo kiểm tra ứng dụng không rõ nguồn gốc → bấm **`Chi tiết thêm`** (*More details*) → chọn **`Vẫn cài đặt`** (*Install anyway*).

### 3. Tự kiểm tra tính toàn vẹn tệp bằng `SHA256SUMS.txt` (Khuyến nghị)
Mỗi bản phát hành trên **[GitHub Releases](https://github.com/kazumi27861/KidGuard/releases)** đều đính kèm tệp **`SHA256SUMS.txt`** chứa mã băm mật mã `SHA-256` của từng tệp cài đặt. Bạn có thể mở **PowerShell** tại thư mục chứa tệp vừa tải và chạy:

```powershell
Get-FileHash .\KidGuard_Setup_Public.exe -Algorithm SHA256
Get-FileHash .\KidGuard-Parent-Public.apk -Algorithm SHA256
```

Đối chiếu chuỗi 64 ký tự hex trả về (không phân biệt chữ hoa/thường) với nội dung tệp **`SHA256SUMS.txt`** trên GitHub Releases. Nếu khớp 100%, tệp cài đặt là nguyên bản chưa từng bị chỉnh sửa. *(Hệ thống tự động cập nhật OTA của KidGuard cũng tự động thực hiện bước kiểm tra `SHA256` này trước mọi lần cài đặt!)*

---

## 📘 Tài liệu Hướng dẫn & Triển khai (Dành cho Phụ huynh & Maintainer)

- 🛡️ **Chính sách Bảo mật & Threat Model:** [SECURITY.md](SECURITY.md)
- 📊 **So sánh chi tiết với giải pháp khác:** [docs/COMPARISON.md](docs/COMPARISON.md)
- 📡 **Chặn DNS/DoH bổ sung ở Router:** [docs/ROUTER_SETUP.md](docs/ROUTER_SETUP.md)
- ❓ **Câu hỏi thường gặp (FAQ):** [docs/FAQ.md](docs/FAQ.md)
- 🌐 **Web App PWA chính thức (iPhone / iPad / Desktop):** https://kidguard.pages.dev
- 🚀 **Hướng dẫn tự triển khai Web App PWA miễn phí (Cloudflare Pages / Firebase Hosting):** [web-app/DEPLOY_WEB_VI.md](web-app/DEPLOY_WEB_VI.md)
- 📘 **Hướng dẫn sử dụng đầy đủ (Tiếng Việt):** [docs/USER_GUIDE_VI.md](docs/USER_GUIDE_VI.md)
- 📗 **Complete User Guide (English):** [docs/USER_GUIDE_EN.md](docs/USER_GUIDE_EN.md)
- ☁️ **Checklist Go-Live 5 phút cho Maintainer (Cloud 0-JSON + Release v3.2.0):** [docs/CLOUD_DEPLOY_GUIDE_VI.md](docs/CLOUD_DEPLOY_GUIDE_VI.md)
- ⚡ **Triển khai Cloudflare Worker FCM Relay (0đ):** [cloud-relay/DEPLOY_VI.md](cloud-relay/DEPLOY_VI.md) | [English](cloud-relay/DEPLOY_EN.md)
- 📦 **Bản phát hành (PC Installer & Android APK):** [GitHub Releases](https://github.com/kazumi27861/KidGuard/releases)

<details>
<summary>⚙️ Tùy chọn nâng cao: Tự build APK gắn sẵn cấu hình bằng GitHub Actions hoặc Build cục bộ</summary>

### 1. Build qua GitHub Actions
1. Nhấn **Fork** repository này về tài khoản GitHub của bạn.
2. Mã hóa `google-services.json` sang Base64:
   ```powershell
   [Convert]::ToBase64String([IO.File]::ReadAllBytes("path\to\google-services.json")) | Set-Clipboard
   ```
   *(macOS/Linux: `base64 -w 0 path/to/google-services.json`)*
3. Tạo Repository Secret tên **`GOOGLE_SERVICES_JSON_B64`** trong **Settings → Secrets and variables → Actions**.
4. Chạy **Actions → Build & Release KidGuard (Android Parent App) → Run workflow**.

### 2. Build App Android cục bộ
Yêu cầu: [Flutter SDK (Stable)](https://docs.flutter.dev/get-started/install), JDK 17/21 và Android SDK.
1. Để dùng chế độ Cloud 0-JSON: điền [`cloud-config.json`](cloud-config.example.json) và chạy `.\apply-cloud-config.ps1`.
2. Hoặc đặt `google-services.json` vào `mobile-app/android/app/google-services.json`.
3. Đổi hằng số `githubRepo` trong [`update_check_service.dart`](mobile-app/lib/services/update_check_service.dart) nếu dùng repo fork riêng.
4. Build APK:
   ```cmd
   cd mobile-app
   flutter pub get
   flutter build apk --release
   ```
</details>

---

## 💖 Ủng hộ dự án (Donate)

KidGuard là phần mềm **miễn phí 100%** và phi thương mại dành cho các gia đình (công khai toàn bộ mã nguồn PC Agent, App Android, Web App & Cloud Relay). Nếu phần mềm giúp ích cho việc đồng hành và bảo vệ con cái của bạn, bạn có thể mời tác giả một ly cà phê để tiếp thêm động lực duy trì và nâng cấp tính năng mới:

- ☕ **PayPal:** `kazumi2786` — https://paypal.me/kazumi2786
- 🏦 **Ngân hàng BIDV (Việt Nam):** Số tài khoản `4630088879`

---

## 📄 Giấy phép

Phát hành theo giấy phép [KidGuard Source-Available Non-Commercial License](LICENSE) *(Miễn phí phi thương mại, công khai 100% mã nguồn trên cả 4 thành phần; không phải giấy phép OSI Open Source)*.

---

## 🧪 Tính năng thử nghiệm (Experimental — Mặc định tắt)

Bật trong **Tab 4 (Cài đặt) → Tính năng thử nghiệm (Mặc định tắt)**:
- **Chế độ đồng hành mềm (`experimentalAuditOnlyMode`):** Ghi log cục bộ `bypass_events.jsonl` (xoay vòng > 5MB, pattern `healthy_stop.flag`) và cảnh báo thay vì chặn cứng.
- **Agreement Mode (`experimentalAgreementMode`):** Cho phép con lớn xem quy định và gửi đề xuất điều chỉnh (chống spam 15 phút trên `cloud-relay/` Worker). Xem chi tiết tại [`docs/AGREEMENT_MODE.md`](docs/AGREEMENT_MODE.md).
