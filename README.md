<div align="center">

# 🛡️ KidGuard v2.0 — Hệ thống Quản lý & Bảo vệ Máy tính Gia đình (Open Source)

**🇻🇳 Tiếng Việt** | [🇬🇧 English](README_EN.md) | [📘 Hướng dẫn sử dụng chi tiết (VI)](docs/USER_GUIDE_VI.md) | [📗 Full User Guide (EN)](docs/USER_GUIDE_EN.md)

[![License: Non-Commercial](https://img.shields.io/badge/License-Non--Commercial-orange.svg)](LICENSE)
[![Version](https://img.shields.io/badge/Version-2.0.0-4F46E5.svg)](../../releases)
[![PC Agent](https://img.shields.io/badge/PC%20Agent-Freeware%20Windows%20x64-512BD4.svg)](#tải-và-cài-đặt-nhanh-open-core)
[![Mobile App](https://img.shields.io/badge/Parent%20App-Ready%20APK%20%2B%20Flutter%20Source-02569B.svg)](#tải-và-cài-đặt-nhanh-chỉ-2-tệp--không-cần-fork-hay-build)
[![Firebase](https://img.shields.io/badge/Backend-Firebase%20Spark%20(Free)-FFCA28.svg)](#thiết-lập-firebase-spark-miễn-phí-trong-5-phút)
[![Privacy](https://img.shields.io/badge/Privacy-ZERO%20Screenshots-10B981.svg)](#cam-kết-bảo-mật--quyền-riêng-tư)

</div>

**KidGuard** là giải pháp quản lý thời gian sử dụng máy tính và bảo vệ trẻ em trên Windows hoàn toàn **mã nguồn mở, miễn phí trọn đời**, tự vận hành trên tài khoản Firebase Spark miễn phí của chính gia đình bạn — đi kèm ứng dụng điều khiển từ xa trên Android chuẩn Material 3.

---

## ✨ Tính năng nổi bật (Full Option v2.0)

| Nhóm tính năng | Chi tiết |
|---|---|
| ⏱️ **Hạn mức phiên & Tổng ngày (T2–CN)** | Giới hạn phiên chơi liên tục (30p/nghỉ 15p) **và** hạn mức tổng trong ngày tách riêng **Ngày thường (T2–T6, mặc định 60p)** & **Cuối tuần (T7–CN, mặc định 120p)**; hỗ trợ **Giờ giới nghiêm (Curfew)** riêng cuối tuần (`22:30 – 07:00`). |
| ⭐ **Ngân hàng phút thưởng (Reward Bank)** | Phụ huynh thưởng phút nhanh (`+15p Xong bài tập`, `+15p Đọc sách`, `+10p Việc nhà`) theo cơ chế Firestore Transaction chống âm/trừ đôi; bé có thể xin đổi phút thưởng khi hết giờ. |
| 👨‍👩‍👧 **Chế độ Bố/mẹ dùng máy & Vai trò Bố/Mẹ** | Định danh thiết bị là **Bố** / **Mẹ** để tránh duyệt trùng (`lastActionSummary`); bật **Chế độ Phụ huynh** (30/60/120p) để dùng máy tạm không bị đếm giờ, tắt lọc VPN & YouTube Restricted. |
| 📚 **Giờ học bài 1 chạm (Focus Mode)** | Bật từ điện thoại (`30/45/60/90p`) để chặn tức thì YouTube, TikTok, Roblox và khóa game cài sẵn đến khi hết giờ học. |
| 🛡️ **Phòng thủ Web 4 lớp & YouTube Restricted** | Chặn web người lớn, cờ bạc, lừa đảo ở tầng DNS Gia đình (`1.1.1.3` + `94.140.14.15` + IPv6 `::1`), ép SafeSearch, ép **YouTube Restricted Mode** (`restrictmoderate.youtube.com`, TTL 30s), và tự đóng tab nhạy cảm bằng `Ctrl+W`. |
| 🔒 **Chống lách luật toàn diện (Anti-Bypass)** | • Tự động tắt **Ẩn danh (Incognito/InPrivate)** & **Guest Mode** trên Chrome/Edge/Firefox.<br>• **Lá chắn VPN/Proxy (`VpnShield`)**: chặn 19 tên miền VPN và tắt tiến trình WARP, ProtonVPN, Psiphon, NordVPN... (so khớp chính xác tên tiến trình).<br>• **Chống chỉnh đồng hồ Windows (`NetworkTimeService`)** và **Chống gỡ cài đặt bằng mã PIN** (chặn cả *Your Uninstaller!* / *Revo* / *IObit* / *unins000*). |
| 🚀 **Tự khởi động chuẩn UniKey & Độ bền Offline** | `KidGuard.Tray` chạy quyền `asInvoker` qua `HKLM\...\Run` (`--autostart`), hiện khay hệ thống tức thì trước khi chờ mạng (retry mỗi 5s); hàng đợi `offline_queue` tách riêng Service/Tray tự đẩy bù khi có mạng lại. |
| 👀 **Nhắc nghỉ mắt 20-20-20 & Thống kê 7 ngày** | Nhắc bé nghỉ mắt mỗi 20 phút tương tác (dùng `GetLastInputInfo`, không dùng Hook); biểu đồ **Donut hôm nay** & **biểu đồ cột 7 ngày** trực quan trên Android. |
| 📲 **Điều khiển từ xa & Khóa App Vân tay** | Gửi lời nhắn (tùy chọn bắt buộc dừng), khóa máy tạm thời, hẹn tắt máy đếm ngược `60s/10s` + Hủy tắt máy, thông báo đẩy FCM nổi, và khóa app bằng **Vân tay / Mã PIN**. |

---

## 🔐 Cam kết Bảo mật & Quyền riêng tư

- 🚫 **TUYỆT ĐỐI KHÔNG chụp ảnh màn hình (ZERO Screenshots):** KidGuard không chụp ảnh màn hình, không quay webcam, không thu âm micro và **không sử dụng Global Keyboard/Mouse Hook** (keylogger).
- 🏠 **100% Tự chủ dữ liệu (Self-Hosted):** Toàn bộ dữ liệu nằm trên dự án Firebase miễn phí của gia đình bạn — không gửi dữ liệu ra máy chủ thứ ba.
- 🔑 **Mô hình Open-Core bảo vệ bản quyền:** Kho mã nguồn công khai gồm toàn bộ mã nguồn **App Android (`mobile-app/`)**, **Firestore Rules (`firestore.rules`)**, công cụ khôi phục mạng (`tools/`) và tài liệu hướng dẫn. Phần **PC Agent (`KidGuard_Setup_Public.exe`)** được đóng gói sạch hoàn toàn (không nhúng khóa Firebase) và phát hành miễn phí dưới dạng tệp cài đặt ở mục **[GitHub Releases](../../releases)**.
- 📖 **Giấy phép Cá nhân & Phi thương mại:** Xem chi tiết tại [`LICENSE`](LICENSE) — miễn phí trọn đời cho gia đình và giáo dục, nghiêm cấm thương mại hóa/bán lại.

---

## 🏗️ Kiến trúc hệ thống (Architecture)

```mermaid
flowchart LR
    subgraph PC["💻 Máy tính của con (Windows 10/11 x64)"]
        SVC["KidGuard.Service (.NET 8 SYSTEM)<br/>• DNS Gia đình 4 lớp & YouTube Restricted<br/>• VpnShield, Incognito/Guest Policy & Anti-Uninstall<br/>• Offline Queue & RuntimeState Sync"]
        TRAY["KidGuard.Tray (WPF asInvoker HKLM Run)<br/>• Daily Quota, Focus/Parent Mode & Curfew<br/>• NetworkTime, Eye Care 20-20-20 & PIN Unlock"]
        SVC <-->|"runtime_state.json + Named Pipe"| TRAY
    end

    subgraph FB["☁️ Firebase Spark của gia đình (Miễn phí)"]
        FS[("Cloud Firestore<br/>config / devices / commands / blocked_logs")]
        AUTH["Firebase Auth<br/>(Email / Password)"]
        FCM["Firebase Cloud Messaging"]
    end

    subgraph MOBILE["📱 Điện thoại Phụ huynh (Android Flutter)"]
        APP["KidGuard Parent App (Material 3)<br/>• 7-Day BarChart & Donut Stats<br/>• Reward Bank, Parent Mode & Focus Mode<br/>• Remote Shutdown, Biometric Lock & OTA Check"]
    end

    PC <-->|"firebase-admin.json (Admin SDK)"| FS
    PC -->|"Alerts"| FCM
    FCM --> APP
    APP <-->|"google-services.json + Auth"| AUTH
    APP <-->|"Bảo vệ bởi firestore.rules"| FS
```

---

## 🚀 Thiết lập Firebase Spark miễn phí trong 5 phút

1. **Tạo dự án Firebase:** Truy cập [Firebase Console](https://console.firebase.google.com/) → **Add project** → đặt tên (ví dụ `kidguard-gia-dinh`) → **Create project**.
2. **Bật đăng nhập Phụ huynh:** Vào **Build → Authentication → Get started → Sign-in method** → bật **Email/Password** → sang tab **Users → Add user** tạo tài khoản Email & Mật khẩu cho bố/mẹ.
3. **Tạo cơ sở dữ liệu Firestore:** Vào **Build → Firestore Database → Create database** → chọn khu vực `asia-southeast1` (Singapore) → **Start in production mode** → **Create**.
4. **Dán Security Rules:** Vào tab **Firestore → Rules**, sao chép toàn bộ nội dung tệp [`firestore.rules`](firestore.rules) dán vào và nhấn **Publish**.
5. **Tải 2 tệp JSON của gia đình (cùng 1 tài khoản Google / 1 dự án Firebase):**
   - **Tệp 1 — Cho máy tính PC (`firebase-admin.json`):** Lấy theo 7 bước chi tiết ngay dưới đây.
   - **Tệp 2 — Cho điện thoại Android (`google-services.json`, mất ~20 giây ngay cùng chỗ):** Ở **Project settings (⚙️) → tab General**, cuộn xuống mục **Your apps** → bấm biểu tượng **Android** → nhập chính xác Android package name là **`com.kidguard.parent`** → bấm **Register app** → bấm **Download `google-services.json`**.

### 🔑 Hướng dẫn chi tiết cách tạo tệp `firebase-admin.json` (từng cú nhấp chuột)

Nhiều phụ huynh lần đầu dùng Firebase thường bỏ sót mục này — bạn chỉ cần làm đúng 7 bước sau:

1. Truy cập https://console.firebase.google.com/ và bấm mở dự án Firebase bạn vừa tạo.
2. Nhìn menu bên trái trên cùng, nhấp vào **biểu tượng bánh răng (⚙️)** ngay cạnh chữ **Project Overview** → chọn **Project settings** (*Cài đặt dự án*).
3. Ở thanh tab ngang phía trên cùng của trang Cài đặt, chuyển sang tab **Service accounts** (*Tài khoản dịch vụ*).
4. Tại mục **Firebase Admin SDK** (giữ nguyên ngôn ngữ mặc định), cuộn xuống dưới bấm nút màu xanh **Generate new private key** (*Tạo khóa riêng tư mới*).
5. Trình duyệt hiện hộp thoại cảnh báo bảo mật → bấm **Generate key** (*Tạo khóa*).
6. Một tệp JSON có tên dạng `ten-du-an-firebase-adminsdk-xxxxx-yyyyy.json` sẽ tự động tải về thư mục **Downloads**.
7. **Cách dùng tệp vừa tải khi cài đặt PC:**
   - **Cách dễ nhất (khuyên dùng):** Giữ nguyên tệp trong thư mục **Downloads** hoặc copy đặt cùng thư mục với `KidGuard_Setup_Public.exe`. Trình cài đặt **tự động nhận diện** cả tên `firebase-admin.json` lẫn tên gốc `*firebase-adminsdk*.json`!
   - **Nếu muốn đổi tên thủ công:** Đổi tên tệp thành `firebase-admin.json` *(Lưu ý trên Windows: nếu máy đang ẩn đuôi `.json`, bạn chỉ gõ `firebase-admin` để tránh bị thành tên kép `firebase-admin.json.json`)*.

> ⚠️ **Cảnh báo bảo mật:** Tệp `firebase-admin.json` chứa toàn quyền quản trị cơ sở dữ liệu Firebase của gia đình bạn. Tuyệt đối **KHÔNG** gửi tệp này cho người lạ hay đăng tải lên mạng / GitHub.

---

## 📥 Tải và Cài đặt nhanh (Chỉ 2 tệp — Không cần Fork hay Build)

Người dùng phổ thông **không cần cài .NET, không cần Flutter, không cần Fork GitHub**. Chỉ cần tải sẵn **2 tệp** tại trang **[GitHub Releases](../../releases)**:

1. **Trên máy tính Windows của con — tải `KidGuard_Setup_Public.exe`:**
   - Mở `KidGuard_Setup_Public.exe` → chọn tệp **`firebase-admin.json`** (bộ cài tự nhận diện cả tên gốc `*firebase-adminsdk*.json` nếu để trong `Downloads` hoặc cùng thư mục với file cài).
   - Cài đặt xong sẽ tự bật lá chắn DNS Gia đình, chống ẩn danh/VPN và tự khởi động cùng Windows.

2. **Trên điện thoại Android của bố/mẹ — tải `KidGuard-Parent-Public.apk`:**
   - Cài và mở ứng dụng **KidGuard Phụ Huynh** (phiên bản không khóa dùng chung cho mọi gia đình).
   - Lần đầu mở app, màn hình **"Kết nối dự án Firebase của gia đình"** sẽ hiện ra → bấm nút **"Chọn tệp `google-services.json`"** (hoặc bấm **"Hoặc dán nội dung JSON"**).
   - Ứng dụng tự trích xuất `apiKey`, `appId`, `messagingSenderId`, `projectId` và **lưu vĩnh viễn** trên máy.
   - Đăng nhập bằng **Email & Mật khẩu** phụ huynh vừa tạo ở Firebase Authentication là sử dụng ngay **100% tính năng**, bao gồm **thông báo đẩy FCM tức thì**!

<details>
<summary>⚙️ Tùy chọn nâng cao: Tự build APK gắn sẵn cấu hình bằng GitHub Actions</summary>

Nếu bạn muốn đóng gói sẵn `google-services.json` vào trong file APK riêng (không cần chọn file trên điện thoại khi cài nhiều máy của bố và mẹ):

1. Nhấn **Fork** ở góc trên bên phải repository này về tài khoản GitHub của bạn.
2. Mã hóa tệp `google-services.json` sang Base64:
   ```powershell
   [Convert]::ToBase64String([IO.File]::ReadAllBytes("path\to\google-services.json")) | Set-Clipboard
   ```
   *(macOS/Linux: `base64 -w 0 path/to/google-services.json`)*
3. Trên GitHub repo vừa Fork, vào **Settings → Secrets and variables → Actions → New repository secret** → tạo secret tên **`GOOGLE_SERVICES_JSON_B64`** và dán chuỗi vừa copy.
4. Vào tab **Actions → Build & Release KidGuard (Android Parent App) → Run workflow** → chờ khoảng 3–5 phút để tải về **`KidGuard-Parent.apk`** (và **`KidGuard-Parent-Public.apk`**).
</details>

---

## 📘 Tài liệu & Video hướng dẫn

- 📘 **Hướng dẫn sử dụng đầy đủ (Tiếng Việt):** [docs/USER_GUIDE_VI.md](docs/USER_GUIDE_VI.md)
- 📗 **Complete User Guide (English):** [docs/USER_GUIDE_EN.md](docs/USER_GUIDE_EN.md)
- 📦 **Bản phát hành (PC Installer & Android APK):** [GitHub Releases](../../releases)

<details>
<summary>🛠️ Dành cho lập trình viên: Build App Android cục bộ</summary>

Yêu cầu: [Flutter SDK (Stable)](https://docs.flutter.dev/get-started/install), JDK 17/21 và Android SDK.

1. Đặt `google-services.json` vào `mobile-app/android/app/google-services.json`.
2. Đổi hằng số `githubRepo` trong [`update_check_service.dart`](mobile-app/lib/services/update_check_service.dart) thành `ten-github-cua-ban/KidGuard`.
3. Build APK:
   ```cmd
   cd mobile-app
   flutter pub get
   flutter build apk --release
   ```
</details>
