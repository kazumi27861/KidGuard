<div align="center">

# 🛡️ KidGuard v3.1.0 — Hệ thống Quản lý & Bảo vệ Máy tính Gia đình

**Miễn phí phi thương mại • Công khai mã nguồn App/Web/Cloud (PC Agent đóng gói riêng để chống lách)**

**🇻🇳 Tiếng Việt** | [🇬🇧 English](README_EN.md) | [🌐 Web App iOS/PWA](https://kidguard.pages.dev) | [📘 Hướng dẫn sử dụng (VI)](docs/USER_GUIDE_VI.md) | [📗 User Guide (EN)](docs/USER_GUIDE_EN.md) | [🚀 Triển khai Web App](web-app/DEPLOY_WEB_VI.md) | [☁️ Triển khai Cloud 0-JSON (Maintainer)](docs/CLOUD_DEPLOY_GUIDE_VI.md)

[![License: Non-Commercial / Source-Available](https://img.shields.io/badge/License-Non--Commercial%20%2F%20Source--Available-orange.svg)](LICENSE)
[![Source Model](https://img.shields.io/badge/Source-App%2FWeb%2FCloud%20Public%20%7C%20PC%20Closed-4F46E5.svg)](#kiến-trúc-mã-nguồn--minh-bạch-bảo-mật)
[![Version](https://img.shields.io/badge/Version-3.1.0-4F46E5.svg)](../../releases)
[![PC Agent](https://img.shields.io/badge/PC%20Agent-v3.1.0%20Windows%20x64-512BD4.svg)](#tải-và-cài-đặt-nhanh-chỉ-2-tệp--0-file-json)
[![Mobile App](https://img.shields.io/badge/Parent%20App-v3.1.0%2B12%20APK%20%2B%20Flutter-02569B.svg)](#tải-và-cài-đặt-nhanh-chỉ-2-tệp--0-file-json)
[![Web App](https://img.shields.io/badge/Web_App-v3.1.0%20iOS%20%2F%20PWA%20(Live)-10B981.svg)](https://kidguard.pages.dev)
[![Tests](https://img.shields.io/badge/Unit%20Tests-196%20Passed%20(85%20xUnit%20%2B%2051%20Flutter%20%2B%2047%20Vitest%20%2B%2013%20Worker)-10B981.svg)](#tính-năng-nổi-bật-pc-agent-v310--android-app-v31012--web-app-pwa-v310)
[![Cloud](https://img.shields.io/badge/Backend-Firebase%20Spark%20%2B%20Cloudflare%20Workers%20(Free)-FFCA28.svg)](#2-chế-độ-kết-nối-linh-hoạt-cloud-0-json--tự-chủ)
[![Privacy](https://img.shields.io/badge/Privacy-ZERO%20Screenshots-10B981.svg)](#cam-kết-bảo-mật--quyền-riêng-tư)

</div>

**KidGuard** là **phần mềm miễn phí phi thương mại** — công khai mã nguồn App/Web/Cloud (PC Agent đóng gói riêng để chống lách), chạy trên **Windows 10/11** và điều khiển từ xa trực tiếp qua **điện thoại Android** hoặc **iPhone / iPad / trình duyệt** (**Web App PWA tại https://kidguard.pages.dev** — không cần cài từ App Store). Phần mềm giúp bố mẹ đồng hành cùng con sử dụng máy tính lành mạnh mà vẫn tôn trọng quyền riêng tư (**không chụp màn hình, không theo dõi bàn phím**):

- ⏱️ **Kiểm soát thời gian giải trí thông minh:** Tự động giới hạn phiên chơi game/xem YouTube liên tục, đặt hạn mức tổng mỗi ngày (tách riêng ngày thường & cuối tuần), giờ giới nghiêm ban đêm và nhắc nghỉ mắt 20-20-20.
- 🛡️ **Chặn web độc hại & phần mềm lạ 4 lớp:** Ngăn truy cập web người lớn, cờ bạc, lừa đảo ở tầng DNS và trình duyệt; chặn VPN/ẩn danh đi vòng và chặn chạy tệp `.exe`/`.msi` lạ tải từ Internet hoặc USB.
- 📚 **Hỗ trợ học tập & Tạo động lực cho con:** Bật **"Giờ học bài" (Focus Mode)** theo lịch lặp hàng tuần (vẫn cho phép YouTube bài giảng học tập) và thưởng thêm phút chơi qua **Ngân hàng phút thưởng** khi con làm tốt việc nhà, bài tập.
- 📱 **Điều khiển & Cảnh báo tức thì từ điện thoại:** Xem máy con đang dùng gì theo thời gian thực, duyệt/từ chối khi con xin thêm giờ, gửi lời nhắn nổi lên màn hình, khóa hoặc tắt máy từ xa, và nhận thông báo đẩy ngay khi phát hiện web xấu hay hành vi cố gỡ phần mềm.

Cài đặt cực nhanh chỉ với **2 tệp** và linh hoạt **2 chế độ miễn phí trọn đời**: dùng ngay trong **30 giây** trên **Cloud Gia Đình (0 file JSON)** hoặc **Tự chủ trên dự án Firebase Spark riêng**.

---

## 🔍 Kiến trúc mã nguồn & Minh bạch bảo mật

| Nhóm thành phần | Trạng thái mã nguồn | Phạm vi & Cam kết minh bạch |
|---|---|---|
| **App Android, Web App, Cloud & Công cụ** | ✅ **Công khai mã nguồn** *(100% kiểm chứng được trên repo này)* | • [`mobile-app/`](mobile-app/) — App Android Flutter<br>• [`web-app/`](web-app/) — Web App PWA cho iPhone/iPad & Desktop<br>• [`cloud-relay/`](cloud-relay/) — Cloudflare Worker đẩy thông báo FCM<br>• [`firestore.rules`](firestore.rules) — Quy tắc cô lập dữ liệu từng gia đình (`/families/{uid}/...`)<br>• [`tools/`](tools/) — Kịch bản khôi phục DNS DHCP khẩn cấp & tài liệu hướng dẫn |
| **PC Agent (`KidGuard_Setup_Public.exe`)** | 🔒 **Đóng mã nguồn** *(Phân phối qua bản cài đã kiểm băm `SHA-256` trên [GitHub Releases](../../releases))* | Windows Service & Tray được giữ kín mã nguồn để hạn chế việc tìm lỗ hổng vượt rào/tắt lá chắn bảo vệ và chống đóng gói lại thương mại hóa trái phép.<br>**Cam kết minh bạch:** Đi kèm mã băm `SHA256SUMS.txt` kiểm chứng toàn vẹn tệp, **hoàn toàn miễn phí**, **KHÔNG chụp màn hình**, **KHÔNG keylogger** và có sẵn công cụ [`tools\Restore-DNS.bat`](tools/Restore-DNS.bat) mở mã nguồn để khôi phục mạng bất kỳ lúc nào. |

---

## 🔀 2 Chế độ kết nối linh hoạt (Cloud 0-JSON & Tự chủ)

| Chế độ | Dành cho ai | Cách thiết lập | Cơ chế bảo mật & Thông báo đẩy |
|---|---|---|---|
| ☁️ **Chế độ Mặc định — Cloud Gia Đình ("Dùng ngay — 0 file JSON")** | Phụ huynh phổ thông muốn dùng ngay lập tức | Cài `KidGuard_Setup_Public.exe` & `KidGuard-Parent-Public.apk` → **Tạo tài khoản Email/Mật khẩu** → **Dùng ngay trong 30 giây** | Dữ liệu cô lập tuyệt đối theo `/families/{uid}/...` ([`firestore.rules`](firestore.rules)); phiên PC mã hóa bằng **Windows DPAPI (`LocalMachine`)** (`cloud_session.dat`); thông báo đẩy **FCM HTTP v1** đi qua **Cloudflare Worker miễn phí** ([`cloud-relay/`](cloud-relay/DEPLOY_VI.md)). |
| 🔧 **Chế độ Nâng cao — Tự chủ Firebase riêng (`Self-hosted`)** | Gia đình muốn toàn quyền sở hữu database trên tài khoản Google riêng | Tạo 1 dự án Firebase Spark miễn phí → nạp `firebase-admin.json` lên PC & **Quét mã QR từ PC** (hoặc chọn `google-services.json`) trên Android | Dữ liệu nằm 100% trên dự án Firebase của gia đình bạn; `firebase-admin.json` khóa ACL cho `SYSTEM`/`Administrators` qua Named Pipe Proxy. |

> [!NOTE]
> **Sẵn sàng dùng ngay trên Release `v3.1.0`:** Bản phát hành chính thức trên **[GitHub Releases](../../releases)** đã được kết nối sẵn máy chủ Cloud cộng đồng + Cloudflare Worker FCM miễn phí — phụ huynh tải về là **đăng ký & dùng ngay trong 30 giây, không cần bất kỳ tệp JSON nào**. Nếu lượng người dùng tăng đột biến chạm trần hạn mức miễn phí trong ngày của gói Firebase Spark, bạn chỉ cần bấm **"Chuyển chế độ Cloud / Tự chủ"** ở **Tab 4 (Cài đặt)** sang **Phương án B** để tiếp tục dùng miễn phí không chia sẻ hạn mức. *(Nếu bạn Fork repo để tự dựng hạ tầng riêng, hãy làm theo [`docs/CLOUD_DEPLOY_GUIDE_VI.md`](docs/CLOUD_DEPLOY_GUIDE_VI.md)).*

---

## ✨ Tính năng nổi bật (PC Agent v3.1.0 | Android App v3.1.0+12 | Web App PWA v3.1.0)

| Nhóm tính năng | Chi tiết |
|---|---|
| 🙋 **Con xin phép — Bố mẹ duyệt 1 chạm (`v3.1.0`)** | Khi `DownloadGuard` chặn tệp `.exe`/`.msi`/script từ `Downloads`/USB hoặc DNS chặn trang web học tập, con chỉ cần bấm **"🙋 Xin bố/mẹ cho chạy tệp này"** (hoặc menu khay hệ thống **"🙋 Xin bố/mẹ mở trang web vừa bị chặn"**). Điện thoại/Web App hiện ngay thẻ duyệt 1 chạm: **Cho phép 1 lần (15 phút)**, **Luôn cho phép** (ghim chính xác mã băm **SHA-256** của tệp — nếu tệp bị sửa đổi sẽ tự động chặn lại — hoặc thêm tên miền vào danh sách cho phép), hay **Từ chối**. |
| 🔐 **Mã truy cập phụ huynh 1 lần Offline — TOTP 6 số (`v3.1.0`)** | Mã **TOTP 6 số chuẩn RFC 6238** tự đổi mỗi **15 phút**, hoạt động **100% offline** trên PC (khóa bí mật mã hóa **DPAPI** trong `KidGuard.Service`, không bao giờ truyền sang Tray), Android và Web App PWA. Bật tùy chọn **"Chỉ dùng mã 1 lần trên PC (Tắt PIN tĩnh)"** để tránh con nhìn trộm và dùng lại mã PIN cũ. |
| 🎯 **Hạn mức riêng từng ứng dụng, Ứng dụng học tập & "Chỉ hôm nay thôi" (`v3.1.0`)** | • **Ứng dụng học tập — Luôn cho phép:** Các app học tập (`Word`, `Excel`, `PowerPoint`, `VS Code`, `Zoom`, `Teams`, `OneNote`...) tự động miễn trừ khỏi hạn mức giải trí.<br>• **Hạn mức riêng từng ứng dụng (`Per-App Limits`):** Giới hạn riêng từng game/ứng dụng (nhắc trước 5p/1p và chỉ đóng đúng ứng dụng vượt mức, **không khóa cả máy** để con vẫn học bài).<br>• **"Chỉ hôm nay thôi" (`Today Only Override`):** Cộng thêm hạn mức ngày, nới giờ đi ngủ hoặc miễn giới nghiêm duy nhất hôm nay — tự động hết hạn sau `00:00`. |
| 🌐 **DNS Pro — SafeSearch, Chặn nhanh 7 Dịch vụ & Mùa thi (`v3.1.0`)** | • **SafeSearch mặc định bật** cho Google, Bing và DuckDuckGo.<br>• **Chặn nhanh 1 chạm 7 Dịch vụ:** `TikTok`, `Roblox`, `Discord`, `Steam`, `Twitch`, `Facebook`, `AI Chat` (chặn cả tên miền chính + CDN, TTL 10s).<br>• **Chế độ Mùa thi (`Exam Allowlist Mode`):** Chặn toàn bộ Internet ngoại trừ danh sách trang học tập được phép (`examAllowedDomains`). |
| ☁️ **Cloud Gia Đình "Dùng ngay — 0 file JSON"** | Không cần tạo dự án Firebase hay sao chép bất kỳ tệp JSON nào! Cài đặt 1 chạm trên PC và Android, tạo tài khoản Email/Mật khẩu (hỗ trợ sẵn nút **"Quên mật khẩu?"** khôi phục qua email trên cả Android và PC), đặt tên máy tính và bắt đầu bảo vệ trong **30 giây**. Toàn bộ dữ liệu từng gia đình được cô lập nghiêm ngặt tại `/families/{familyUid}/...` trong [`firestore.rules`](firestore.rules). |
| ⚡ **Cloudflare Worker FCM Relay 0đ & Bảo mật DPAPI** | • **Relay thông báo đẩy miễn phí ([`cloud-relay/`](cloud-relay/)):** Cloudflare Worker không phụ thuộc npm (100.000 lượt/ngày miễn phí) xác thực Firebase ID Token, giới hạn 60 lượt/10 phút/gia đình, dùng secret mã hóa để gửi FCM HTTP v1 và tự dọn token hết hạn.<br>• **Không nhúng `firebase-admin.json`:** Phiên đăng nhập Cloud và khóa TOTP trên PC được mã hóa cục bộ bằng **Windows DPAPI (`DataProtectionScope.LocalMachine`)** (khóa ACL chỉ cho `SYSTEM` & `Administrators`), nhịp đồng bộ thông minh 45s + đẩy tức thì khi đổi app/trạng thái/cảnh báo. |
| 📷 **Chế độ Tự chủ & Ghép đôi Mã QR 2 giây (`Self-hosted`)** | Giữ nguyên 100% luồng tự chủ Firebase Spark: bấm **"Tạo mã QR ghép đôi"** ở khay hệ thống PC (chỉ nhúng 4 trường client công khai `apiKey`, `appId`, `messagingSenderId`, `projectId` — tuyệt đối **không** chứa `private_key`) → trên Android bấm **"Quét mã QR từ máy tính"** để kết nối trong **2 giây**, có thể chuyển qua lại Cloud / Tự chủ bất kỳ lúc nào ở Tab 4. |
| 🔄 **Tự động cập nhật OTA an toàn kiểm tra `SHA256`** | • **Trên PC:** `KidGuard.Service` tự động kiểm tra bản mới trên GitHub Releases, tải về, xác minh toàn vẹn **`SHA256`** với `SHA256SUMS.txt` rồi cài đè âm thầm mà giữ nguyên cấu hình & chế độ kết nối (`autoUpdatePc` ở Tab 4).<br>• **Trên Android:** Tải và cài trực tiếp tệp APK ngay trong ứng dụng kèm thanh tiến trình `%` và tự kiểm tra mã `SHA256`. |
| 🌐 **Web App PWA cho iPhone / iOS & Desktop (`web-app/`)** | Phụ huynh dùng iPhone/iPad mở **Safari → https://kidguard.pages.dev → Thêm vào Màn hình chính** để dùng như ứng dụng độc lập **không cần App Store**. Hỗ trợ đầy đủ **Thông báo đẩy Web Push (iOS 16.4+)**, khóa **PIN 4 số**, chế độ **Cloud 0-JSON** lẫn **Tự chủ Firebase riêng (Quét QR Safari / JSON)** và đồng bộ 100% tính năng `v3.1.0` với App Android. |
| 🧪 **Chất lượng kiểm chứng 196 bài Unit Test tự động** | Bao phủ đồng bộ 4 nền tảng: **85 bài xUnit** (.NET 8 PC Core, TOTP RFC 6238, SHA-256 Approval, AppQuota, DNS Pro 7-step & Cloud REST/DPAPI), **51 bài Flutter Test** (Android UI, TOTP cross-platform, ShutdownRegistry, Cloud/Tự chủ), **47 bài Vitest** (Web App PWA TOTP, Backup/Restore secret strip, Service Worker, Reward Bank, best-effort summary) và **13 bài Node.js Test** (Cloudflare Worker JWT, rate-limit, FCM HTTP v1 + Web Push deep-link & token pruning). |
| ⏱️ **Hạn mức phiên & Tổng ngày (T2–CN)** | Giới hạn phiên chơi liên tục (30p/nghỉ 15p) **và** hạn mức tổng trong ngày tách riêng **Ngày thường (T2–T6, mặc định 60p)** & **Cuối tuần (T7–CN, mặc định 120p)**; hỗ trợ **Giờ giới nghiêm (Curfew)** riêng cuối tuần (`22:30 – 07:00`). |
| 📅 **Lịch "Giờ học bài" lặp theo tuần & YouTube học tập** | Tạo nhiều lịch học tự động theo thứ trong tuần (**T2–CN**, giờ bắt đầu – kết thúc) để PC tự vào **Focus Mode** đúng giờ học; hỗ trợ bật nhanh 1 chạm (`30/45/60/90p`) và chế độ **YouTube học tập** cho phép video bài giảng khớp `educationalYoutubeKeywords` mà không trừ hạn mức (video giải trí tự đóng sau **~2 giây**). |
| 🧱 **Chặn cài đặt phần mềm lạ (`DownloadGuard`)** | Tự động ngăn chạy file `.exe`, `.msi` và các script lạ (`.bat`, `.cmd`, `.ps1`, `.vbs`...) khởi chạy từ thư mục **`Downloads`** và ổ **`USB`** khi chưa bật **Chế độ Bố/mẹ dùng máy**. |
| 📊 **Tổng kết tuần tự động (`Weekly Digest`) & Sao lưu JSON** | Tối Chủ nhật từ **20:00**, tự tổng hợp thời gian dùng máy, ứng dụng dùng nhiều, số lần chặn thành **Bento card** kèm thông báo đẩy `WEEKLY_DIGEST`; hỗ trợ **Xuất / Khôi phục cấu hình (`.json`)** ở Tab 4 mà không ghi đè PIN hay token FCM. |
| ⭐ **Ngân hàng phút thưởng & Vai trò Bố/Mẹ** | Thưởng phút nhanh (`+15p Xong bài tập`, `+15p Đọc sách`, `+10p Việc nhà`) theo Firestore Transaction chống âm/trừ đôi; định danh thiết bị **Bố** / **Mẹ** (`lastActionSummary`) và bật **Chế độ Phụ huynh** (`30/60/120p`). |
| 🛡️ **Phòng thủ Web 4 lớp, Chống lách luật & Bảo mật nâng cao** | • DNS Gia đình (`1.1.1.3` + `94.140.14.15` + IPv6 `::1`), ép SafeSearch, ép **YouTube Restricted Mode** (`restrictmoderate.youtube.com`, TTL 30s), **Layer 4 `Ctrl+W`** kết hợp **Từ khóa tiêu đề ngoại lệ** (`whitelistTitleKeywords`).<br>• **Bịt DoH / Ẩn danh / Guest & Trình duyệt VPN** (Chrome, Edge, Firefox, Brave, Cốc Cốc; tùy chọn chặn **Opera / Opera GX**), **Lá chắn VPN/Proxy (`VpnShield`)**, **Chống chỉnh đồng hồ (`NetworkTimeService`)**, **Sửa bẫy tắt tiếng 45s**, **Nhắc nghỉ mắt 20-20-20** và **Chống gỡ cài đặt bằng mã PIN**. |
| 🚀 **Tự khởi động chuẩn UniKey & Độ bền Offline** | `KidGuard.Tray` chạy quyền `asInvoker` qua `HKLM\...\Run` (`--autostart`), hiện khay hệ thống tức thì trước khi chờ mạng; hàng đợi `offline_queue` tách riêng Service/Tray tự đẩy bù khi có mạng lại; khóa App Android bằng **Vân tay / PIN**. |

---

## 🔐 Cam kết Bảo mật & Quyền riêng tư

- 🚫 **TUYỆT ĐỐI KHÔNG chụp ảnh màn hình (ZERO Screenshots):** KidGuard không chụp ảnh màn hình, không quay webcam, không thu âm micro và **không sử dụng Global Keyboard/Mouse Hook** (keylogger).
- 🛡️ **Cô lập gia đình & Bảo vệ khóa tuyệt đối:**
  - Ở chế độ **Cloud Gia Đình (`cloud_shared`)**, dữ liệu từng gia đình bị khóa chặt trong `/families/{familyUid}/...` bởi [`firestore.rules`](firestore.rules) (`request.auth.uid == familyUid`); bộ cài Public **không chứa `firebase-admin.json`**; phiên đăng nhập PC mã hóa bằng **Windows DPAPI**.
  - Ở chế độ **Tự chủ (`self_hosted`)**, toàn bộ dữ liệu nằm 100% trên dự án Firebase Spark của riêng gia đình bạn.
- 🔑 **Mô hình mã nguồn kết hợp (App/Web/Cloud công khai — PC Agent đóng gói riêng):** Kho mã nguồn công khai gồm toàn bộ **App Android (`mobile-app/`)**, **Web App PWA iOS/Desktop (`web-app/`)**, **Cloudflare Worker FCM + Web Push Relay (`cloud-relay/`)**, **Firestore Rules (`firestore.rules`)**, script cấu hình (`apply-cloud-config.ps1`), công cụ khôi phục mạng (`tools/`) và tài liệu hướng dẫn. Phần **PC Agent (`KidGuard_Setup_Public.exe`)** được giữ kín mã nguồn để hạn chế dò lỗ hổng vượt rào/chống lách và chống thương mại hóa trái phép, phát hành miễn phí kèm `SHA256SUMS.txt` ở mục **[GitHub Releases](../../releases)**.
- 📖 **Giấy phép Cá nhân & Phi thương mại:** Xem chi tiết tại [`LICENSE`](LICENSE) — miễn phí trọn đời cho gia đình và giáo dục, nghiêm cấm thương mại hóa/bán lại.

---

## 🏗️ Kiến trúc hệ thống (Architecture)

```mermaid
flowchart LR
    subgraph PC["💻 Máy tính của con (Windows 10/11 x64 — v3.1.0)"]
        SVC["KidGuard.Service (.NET 8 SYSTEM)<br/>• DNS Pro (SafeSearch, 7 Dịch vụ & Mùa thi) & DownloadGuard SHA-256<br/>• Cloud REST Bridge + DPAPI cloud_session.dat & totp_secret.dat<br/>• Hoặc Admin SDK + Named Pipe Proxy (self_hosted)"]
        TRAY["KidGuard.Tray (WPF asInvoker HKLM Run)<br/>• Dual-Mode Login, Per-App Limits, Always Allowed, Today Override<br/>• Xin phép 1 chạm (Tệp/Web), Eye Care 20-20-20 & Mã 1 lần TOTP"]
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

    subgraph MOBILE["📱 Điện thoại Android (Flutter v3.1.0+12)"]
        APP["KidGuard Parent App (Material 3)<br/>• Chế độ Cloud 0-JSON (Đăng ký/Đăng nhập 30s)<br/>• Duyệt 1 chạm, Mã 1 lần TOTP Offline & Mùa thi<br/>• Biểu đồ 7 ngày, Focus Schedules, Reward Bank & OTA SHA256"]
    end

    subgraph WEB["🌐 iPhone / iPad / Desktop (Web App PWA v3.1.0)"]
        PWA["KidGuard Web App (https://kidguard.pages.dev)<br/>• Safari Add to Home Screen (không cần App Store)<br/>• iOS 16.4+ Web Push + Khóa PIN 4 số + Mã TOTP Offline<br/>• Đồng bộ 100% 4 Tab v3.1.0 + QR Scanner Safari"]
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

Người dùng phổ thông **không cần cài .NET, không cần Flutter, không cần Fork GitHub**. Chỉ cần tải sẵn **2 tệp** tại trang **[GitHub Releases](../../releases)**:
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
3. **Liên kết máy tính trong 10 giây:** Trên máy tính PC, tại cửa sổ *"Liên kết thiết bị KidGuard v3.1.0"* (hoặc nhấp chuột phải khay hệ thống → **"Đăng nhập / Liên kết tài khoản"**), chọn tab **"☁️ Dùng ngay — 0 file JSON"**, đăng nhập đúng Email & Mật khẩu vừa tạo (hỗ trợ **"Quên mật khẩu?"** nếu cần đặt lại qua email) → đặt tên máy → bấm **"Lưu & Kích hoạt"** là xong! *(Mã PIN phụ huynh mặc định trên PC là **`1234`** — hãy vào **Tab 4** đổi ngay hoặc dùng **Mã truy cập 1 lần TOTP 6 số** sau khi liên kết.)*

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

Vì **KidGuard** là **phần mềm miễn phí phi thương mại** (công khai mã nguồn App/Web/Cloud, đóng gói riêng PC Agent để bảo vệ chống lách — không thu phí nên không mua chứng chỉ chữ ký số thương mại EV Code Signing giá ~$300–$500/năm), Windows hoặc Android có thể hiển thị cảnh báo *"Nhà phát hành không xác định"* khi bạn cài đặt lần đầu. Điều này **hoàn toàn bình thường** với các dự án cộng đồng phi thương mại độc lập.

### 1. Trên Windows 10/11 (Windows Defender SmartScreen)
Khi mở `KidGuard_Setup_Public.exe`, nếu hiện bảng xanh **"Windows protected your PC"**:
1. Bấm dòng chữ **`More info`** (*Thông tin thêm*).
2. Bấm nút **`Run anyway`** (*Vẫn chạy*) để bắt đầu cài đặt.

### 2. Trên Android (Nguồn không xác định & Google Play Protect)
Khi mở `KidGuard-Parent-Public.apk`:
1. Nếu Android hỏi quyền cài APK ngoài Play Store → bật **`Cho phép từ nguồn này`** (*Install unknown apps*).
2. Nếu **Google Play Protect** hiện thông báo kiểm tra ứng dụng không rõ nguồn gốc → bấm **`Chi tiết thêm`** (*More details*) → chọn **`Vẫn cài đặt`** (*Install anyway*).

### 3. Tự kiểm tra tính toàn vẹn tệp bằng `SHA256SUMS.txt` (Khuyến nghị)
Mỗi bản phát hành trên **[GitHub Releases](../../releases)** đều đính kèm tệp **`SHA256SUMS.txt`** chứa mã băm mật mã `SHA-256` của từng tệp cài đặt. Bạn có thể mở **PowerShell** tại thư mục chứa tệp vừa tải và chạy:

```powershell
Get-FileHash .\KidGuard_Setup_Public.exe -Algorithm SHA256
Get-FileHash .\KidGuard-Parent-Public.apk -Algorithm SHA256
```

Đối chiếu chuỗi 64 ký tự hex trả về (không phân biệt chữ hoa/thường) với nội dung tệp **`SHA256SUMS.txt`** trên GitHub Releases. Nếu khớp 100%, tệp cài đặt là nguyên bản chưa từng bị chỉnh sửa. *(Hệ thống tự động cập nhật OTA của KidGuard cũng tự động thực hiện bước kiểm tra `SHA256` này trước mọi lần cài đặt!)*

---

## 📘 Tài liệu Hướng dẫn & Triển khai (Dành cho Phụ huynh & Maintainer)

- 🌐 **Web App PWA chính thức (iPhone / iPad / Desktop):** https://kidguard.pages.dev
- 🚀 **Hướng dẫn tự triển khai Web App PWA miễn phí (Cloudflare Pages / Firebase Hosting):** [web-app/DEPLOY_WEB_VI.md](web-app/DEPLOY_WEB_VI.md)
- 📘 **Hướng dẫn sử dụng đầy đủ (Tiếng Việt):** [docs/USER_GUIDE_VI.md](docs/USER_GUIDE_VI.md)
- 📗 **Complete User Guide (English):** [docs/USER_GUIDE_EN.md](docs/USER_GUIDE_EN.md)
- ☁️ **Checklist Go-Live 5 phút cho Maintainer (Cloud 0-JSON + Release v3.1.0):** [docs/CLOUD_DEPLOY_GUIDE_VI.md](docs/CLOUD_DEPLOY_GUIDE_VI.md)
- ⚡ **Triển khai Cloudflare Worker FCM Relay (0đ):** [cloud-relay/DEPLOY_VI.md](cloud-relay/DEPLOY_VI.md) | [English](cloud-relay/DEPLOY_EN.md)
- 📦 **Bản phát hành (PC Installer & Android APK):** [GitHub Releases](../../releases)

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

KidGuard là phần mềm **miễn phí 100%** và phi thương mại dành cho các gia đình (công khai mã nguồn App/Web/Cloud, đóng gói riêng PC Agent để chống lách). Nếu phần mềm giúp ích cho việc đồng hành và bảo vệ con cái của bạn, bạn có thể mời tác giả một ly cà phê để tiếp thêm động lực duy trì và nâng cấp tính năng mới:

- ☕ **PayPal:** `kazumi2786` — https://paypal.me/kazumi2786

---

## 📄 Giấy phép

Phát hành theo giấy phép [KidGuard Personal & Non-Commercial Open-Core License](LICENSE) *(Non-Commercial / Source-Available cho App/Web/Cloud; PC Agent là phần mềm miễn phí đóng mã nguồn)*.
