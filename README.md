<div align="center">

# 🛡️ KidGuard v2.2.0 — Hệ thống Quản lý & Bảo vệ Máy tính Gia đình (Open Source)

**🇻🇳 Tiếng Việt** | [🇬🇧 English](README_EN.md) | [📘 Hướng dẫn sử dụng chi tiết (VI)](docs/USER_GUIDE_VI.md) | [📗 Full User Guide (EN)](docs/USER_GUIDE_EN.md)

[![License: Non-Commercial](https://img.shields.io/badge/License-Non--Commercial-orange.svg)](LICENSE)
[![Version](https://img.shields.io/badge/Version-2.2.0-4F46E5.svg)](../../releases)
[![PC Agent](https://img.shields.io/badge/PC%20Agent-v2.2.0%20Windows%20x64-512BD4.svg)](#tải-và-cài-đặt-nhanh-chỉ-2-tệp--không-cần-fork-hay-build)
[![Mobile App](https://img.shields.io/badge/Parent%20App-v2.2.0%2B6%20APK%20%2B%20Flutter-02569B.svg)](#tải-và-cài-đặt-nhanh-chỉ-2-tệp--không-cần-fork-hay-build)
[![Tests](https://img.shields.io/badge/Unit%20Tests-71%20Passed%20(52%20xUnit%20%2B%2019%20Flutter)-10B981.svg)](#tính-năng-nổi-bật-pc-agent-v220--android-app-v2206)
[![Firebase](https://img.shields.io/badge/Backend-Firebase%20Spark%20(Free)-FFCA28.svg)](#thiết-lập-firebase-spark-miễn-phí-trong-5-phút)
[![Privacy](https://img.shields.io/badge/Privacy-ZERO%20Screenshots-10B981.svg)](#cam-kết-bảo-mật--quyền-riêng-tư)

</div>

**KidGuard** là giải pháp quản lý thời gian sử dụng máy tính và bảo vệ trẻ em trên Windows hoàn toàn **mã nguồn mở, miễn phí trọn đời**, tự vận hành trên tài khoản Firebase Spark miễn phí của chính gia đình bạn — đi kèm ứng dụng điều khiển từ xa trên Android chuẩn Material 3.

---

## ✨ Tính năng nổi bật (PC Agent v2.2.0 | Android App v2.2.0+6)

| Nhóm tính năng | Chi tiết |
|---|---|
| 📷 **Ghép đôi PC → Điện thoại bằng Mã QR (Mới v2.2.0)** | Không còn phải gửi thủ công `google-services.json` sang điện thoại! Bấm **"Tạo mã QR ghép đôi"** trên khay hệ thống PC (chọn `google-services.json`, chỉ nhúng **4 trường client công khai** `apiKey`, `appId`, `messagingSenderId`, `projectId` — tuyệt đối **không** chứa `private_key`) → mở App Android bấm **"Quét mã QR từ máy tính"** là hoàn tất kết nối trong **2 giây**. |
| 🔄 **Tự động cập nhật OTA an toàn kiểm tra `SHA256` (Mới v2.2.0)** | • **Trên PC:** `KidGuard.Service` tự động kiểm tra bản mới trên GitHub Releases, tải về, xác minh toàn vẹn **`SHA256`** với `SHA256SUMS.txt` rồi cài đè âm thầm mà giữ nguyên cấu hình (bật/tắt dễ dàng bằng công tắc **`autoUpdatePc`** ở Tab 4).<br>• **Trên Android:** Tải và cài trực tiếp tệp APK ngay trong ứng dụng kèm thanh tiến trình `%` và tự kiểm tra mã `SHA256` trước khi mở trình cài đặt. |
| ☁️ **Sẵn sàng 2 chế độ kết nối & Chất lượng kiểm chứng (Mới v2.2.0)** | Hỗ trợ nền tảng 2 chế độ **`self_hosted`** (tự vận hành Firebase riêng) và **`cloud_shared`** (sẵn sàng mở rộng đám mây), toàn bộ thông báo lỗi Firebase được Việt hóa rõ ràng dễ hiểu, kiểm chứng đầy đủ thông báo đẩy **FCM trên bản Public APK**, cùng **71 bài Unit Test tự động** (52 xUnit cho PC + 19 Flutter Test cho Android). |
| ⏱️ **Hạn mức phiên & Tổng ngày (T2–CN)** | Giới hạn phiên chơi liên tục (30p/nghỉ 15p) **và** hạn mức tổng trong ngày tách riêng **Ngày thường (T2–T6, mặc định 60p)** & **Cuối tuần (T7–CN, mặc định 120p)**; hỗ trợ **Giờ giới nghiêm (Curfew)** riêng cuối tuần (`22:30 – 07:00`). |
| 📅 **Lịch "Giờ học bài" lặp theo tuần** | Tạo nhiều lịch học tự động theo thứ trong tuần (**T2–CN**, giờ bắt đầu – giờ kết thúc) để PC tự vào **Focus Mode** đúng giờ học mà bố mẹ không cần bấm tay mỗi ngày; vẫn hỗ trợ bật nhanh 1 chạm (`30/45/60/90p`). |
| 🎓 **Chế độ "YouTube học tập" trong Giờ học bài** | Cho phép xem video bài giảng trên YouTube khớp từ khóa học tập (`educationalYoutubeKeywords` như *toán, tiếng anh, scratch, bài giảng...*) trong lúc học mà **không trừ hạn mức**, đồng thời tự đóng tab video giải trí sau **~2 giây**. |
| 🧱 **Chặn cài đặt phần mềm lạ (`DownloadGuard`)** | Tự động ngăn chạy file `.exe`, `.msi` và các script lạ (`.bat`, `.cmd`, `.ps1`, `.vbs`...) khởi chạy từ thư mục **`Downloads`** và ổ **`USB`** khi chưa bật **Chế độ Bố/mẹ dùng máy** — chống bé tự cài game lậu hoặc tool vượt rào. |
| 📊 **Tổng kết tuần tự động (`Weekly Digest`)** | Tối Chủ nhật hàng tuần từ **20:00**, hệ thống tự tổng hợp thời gian dùng máy, ứng dụng dùng nhiều, số lần chặn và hiển thị **Bento card** trực quan trên Chi tiết thiết bị kèm thông báo đẩy `WEEKLY_DIGEST`. |
| 💾 **Sao lưu & Khôi phục cấu hình (`.json`)** | Xuất toàn bộ bộ lọc từ khóa, hạn mức và lịch Giờ học bài ngay trong **Tab 4 (Cài đặt)** qua **Share / Clipboard**; khôi phục lại an toàn từ tệp hoặc dán JSON mà **không ghi đè mã PIN hay token FCM**. |
| ⭐ **Ngân hàng phút thưởng (Reward Bank)** | Phụ huynh thưởng phút nhanh (`+15p Xong bài tập`, `+15p Đọc sách`, `+10p Việc nhà`) theo cơ chế Firestore Transaction chống âm/trừ đôi; bé có thể xin đổi phút thưởng khi hết giờ. |
| 👨‍👩‍👧 **Chế độ Bố/mẹ dùng máy & Vai trò Bố/Mẹ** | Định danh thiết bị là **Bố** / **Mẹ** để tránh duyệt trùng (`lastActionSummary`); bật **Chế độ Phụ huynh** (30/60/120p) để dùng máy tạm không bị đếm giờ, tắt lọc VPN, DownloadGuard & YouTube Restricted. |
| 🛡️ **Phòng thủ Web 4 lớp & Từ khóa tiêu đề ngoại lệ** | Chặn web người lớn, cờ bạc, lừa đảo ở tầng DNS Gia đình (`1.1.1.3` + `94.140.14.15` + IPv6 `::1`), ép SafeSearch, ép **YouTube Restricted Mode** (`restrictmoderate.youtube.com`, TTL 30s), chính xác hóa **Layer 4 `Ctrl+W`** kết hợp **Từ khóa tiêu đề ngoại lệ** (`whitelistTitleKeywords`) để tránh đóng nhầm trang học tập. |
| 🔒 **Chống lách luật & Bảo mật nâng cao** | • **Named Pipe Proxy bảo mật:** Khóa chặt `firebase-admin.json` chỉ cho `SYSTEM` & `Administrators` đọc; `KidGuard.Tray` giao tiếp an toàn qua Named Pipe.<br>• **Bịt lỗ hổng DoH / Ẩn danh / Guest & Trình duyệt VPN:** Chặn DNS-over-HTTPS, Ẩn danh và Guest Mode trên **Chrome, Edge, Firefox, Brave, Cốc Cốc**; tùy chọn chặn trình duyệt tích hợp VPN **Opera / Opera GX**.<br>• **Sửa bẫy tắt tiếng 45s**, **Lá chắn VPN/Proxy (`VpnShield`)** chặn WARP/ProtonVPN/Psiphon/NordVPN..., **Chống chỉnh đồng hồ Windows (`NetworkTimeService`)** và **Chống gỡ cài đặt bằng mã PIN**. |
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
    subgraph PC["💻 Máy tính của con (Windows 10/11 x64 — v2.2.0)"]
        SVC["KidGuard.Service (.NET 8 SYSTEM)<br/>• DNS Gia đình 4 lớp, DoH/Browser Policies & YouTube Restricted<br/>• VpnShield, DownloadGuard, Anti-Uninstall & Silent SHA256 OTA<br/>• Named Pipe Proxy (khóa firebase-admin.json cho SYSTEM/Admin)"]
        TRAY["KidGuard.Tray (WPF asInvoker HKLM Run)<br/>• Daily Quota, Weekly Focus Schedules, Educational YouTube & QR Pairing<br/>• NetworkTime, Eye Care 20-20-20 & PIN Unlock"]
        SVC <-->|"Named Pipe Proxy + runtime_state.json"| TRAY
    end

    subgraph FB["☁️ Firebase Spark của gia đình (self_hosted / cloud_shared)"]
        FS[("Cloud Firestore<br/>config / devices / commands / blocked_logs")]
        AUTH["Firebase Auth<br/>(Email / Password)"]
        FCM["Firebase Cloud Messaging"]
    end

    subgraph MOBILE["📱 Điện thoại Phụ huynh (Android Flutter v2.2.0+6)"]
        APP["KidGuard Parent App (Material 3)<br/>• Quét mã QR ghép đôi (2s) & Cập nhật APK SHA256 trong ứng dụng<br/>• 7-Day BarChart, Weekly Digest Bento & Donut Stats<br/>• Weekly Focus Schedules, Reward Bank & JSON Backup/Restore"]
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
   - Lần đầu mở app, màn hình **"Kết nối dự án Firebase của gia đình"** sẽ hiện ra — hỗ trợ **3 cách kết nối siêu nhanh**:
     * **Cách 1 — Quét mã QR từ PC (Khuyên dùng, chỉ mất 2 giây):** Trên máy tính Windows vừa cài KidGuard, nhấp chuột phải biểu tượng KidGuard ở khay hệ thống → chọn **"Tạo mã QR ghép đôi"** → chọn tệp `google-services.json` (mã QR chỉ chứa 4 trường client công khai `apiKey`, `appId`, `messagingSenderId`, `projectId`, tuyệt đối không chứa `private_key`) → trên điện thoại bấm **"Quét mã QR từ máy tính"**.
     * **Cách 2 — Chọn tệp `google-services.json`:** Nếu đã chép tệp sang điện thoại.
     * **Cách 3 — Dán nội dung JSON:** Bấm **"Hoặc dán nội dung JSON"**.
   - Ứng dụng tự trích xuất 4 trường client và **lưu vĩnh viễn** trên máy.
   - Đăng nhập bằng **Email & Mật khẩu** phụ huynh vừa tạo ở Firebase Authentication là sử dụng ngay **100% tính năng**, bao gồm **thông báo đẩy FCM tức thì** và **cập nhật OTA trực tiếp trong app**!

---

## 🛡️ Xử lý cảnh báo Windows SmartScreen & Android Play Protect + Kiểm tra `SHA256SUMS.txt`

Vì **KidGuard** là phần mềm **mã nguồn mở miễn phí trọn đời cho cộng đồng** (không thu phí nên không mua chứng chỉ chữ ký số thương mại EV Code Signing giá ~$300–$500/năm), Windows hoặc Android có thể hiển thị cảnh báo *"Nhà phát hành không xác định"* khi bạn cài đặt lần đầu. Điều này **hoàn toàn bình thường** với các dự án open-source độc lập.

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

Đối chiếu chuỗi 64 ký tự hex trả về (không phân biệt chữ hoa/thường) với nội dung tệp **`SHA256SUMS.txt`** trên GitHub Releases. Nếu khớp 100%, tệp cài đặt là nguyên bản chưa từng bị chỉnh sửa. *(Hệ thống tự động cập nhật OTA của KidGuard từ `v2.2.0` cũng tự động thực hiện bước kiểm tra `SHA256` này trước mọi lần cài đặt!)*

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
