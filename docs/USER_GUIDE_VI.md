# 📘 Hướng dẫn sử dụng chi tiết KidGuard v3.1.0 (Tiếng Việt)

[🇬🇧 English User Guide](USER_GUIDE_EN.md) | [🏠 Trang chủ (README)](../README.md) | [🌐 Web App iOS/PWA](https://kidguard.pages.dev) | [🚀 Triển khai Web App](../web-app/DEPLOY_WEB_VI.md) | [☁️ Triển khai Cloud 0-JSON (Maintainer)](CLOUD_DEPLOY_GUIDE_VI.md)

> **Phiên bản:** PC Agent `v3.1.0` | Android App `v3.1.0+12` | Web App PWA `v3.1.0` (`web-app/`) | **Chất lượng:** 196 bài Unit Test tự động (85 xUnit + 51 Flutter + 47 Vitest + 13 Worker) | **Chế độ kết nối:** `cloud_shared` *(Mặc định — 0 file JSON)* / `self_hosted` *(Nâng cao — Tự chủ Firebase riêng)*

---

## Tổng quan cài đặt nhanh (2 Chế độ kết nối)

Người dùng chỉ cần tải sẵn **2 tệp** từ trang **[GitHub Releases](../../../releases)** (hoặc dùng **Web App** nếu dùng iPhone/iPad):
- 💻 **`KidGuard_Setup_Public.exe`** (cho máy tính Windows 10/11 x64 của con)
- 📱 **`KidGuard-Parent-Public.apk`** (cho điện thoại Android của bố/mẹ)
- 🌐 **Web App PWA (`https://kidguard.pages.dev`):** Dành cho **iPhone / iPad (iOS 16.4+)** hoặc trình duyệt máy tính — mở bằng **Safari → Thêm vào Màn hình chính**, không cần App Store.

| Chế độ | Cần chuẩn bị gì | Thời gian cài đặt | Cơ chế bảo mật |
|---|---|---|---|
| ☁️ **Chế độ Mặc định — Cloud Gia Đình ("Dùng ngay — 0 file JSON")** | Chỉ cần Email & Mật khẩu của bố/mẹ (**không cần tạo dự án Firebase, không cần tệp JSON**) | **~30 giây** | Dữ liệu cô lập tuyệt đối theo `/families/{uid}/...` ([`firestore.rules`](../firestore.rules)); phiên PC mã hóa bằng **Windows DPAPI (`LocalMachine`)** (`cloud_session.dat`); thông báo đẩy FCM qua **Cloudflare Worker miễn phí** ([`cloud-relay/`](../cloud-relay/DEPLOY_VI.md)). |
| 🔧 **Chế độ Nâng cao — Tự chủ Firebase riêng (`Self-hosted`)** | 1 dự án Firebase Spark miễn phí của riêng gia đình + `firebase-admin.json` (PC) + `google-services.json` hoặc Mã QR (Android) | **~5 phút** | Toàn bộ dữ liệu nằm 100% trên dự án Firebase của gia đình bạn; `firebase-admin.json` khóa quyền cho `SYSTEM`/`Administrators`. |

> [!NOTE]
> **Sẵn sàng dùng ngay trên Release `v3.1.0`:** Bản cài công khai trên **[GitHub Releases](../../../releases)** đã được kết nối sẵn máy chủ Cloud gia đình + Cloudflare Worker FCM miễn phí — chỉ cần tải 2 tệp và tạo tài khoản Email/Mật khẩu là dùng ngay trong 30 giây. Nếu vào thời điểm lượng người dùng cộng đồng tăng đột biến chạm trần hạn mức miễn phí trong ngày của gói Firebase Spark, phụ huynh chỉ cần bấm **"Chuyển chế độ Cloud / Tự chủ"** ở **Tab 4 (Cài đặt)** để chuyển sang **Phương án B** và tiếp tục dùng miễn phí hoàn toàn độc lập không chia sẻ hạn mức. *(Chỉ fork/tự biên dịch riêng chưa chạy `.\apply-cloud-config.ps1` mới cần xem [CLOUD_DEPLOY_GUIDE_VI.md](CLOUD_DEPLOY_GUIDE_VI.md)).*

---

## Phương án A (Mặc định): Dùng ngay trên Cloud Gia Đình ("0 file JSON" — Xong trong 30 giây)

### Bước 1: Cài đặt trên Máy tính Windows của con (`KidGuard_Setup_Public.exe`)
1. Tải **`KidGuard_Setup_Public.exe`** và nhấp đúp để cài đặt (nếu hiện bảng xanh **Windows SmartScreen**, bấm **More info → Run anyway** — xem Phần 2.5 để kiểm tra `SHA256SUMS.txt`).
2. Trình cài đặt chạy 1 chạm **không đòi tệp `firebase-admin.json`**, tự động thiết lập dịch vụ bảo vệ nền **`KidGuardService`** (DNS Gia đình `127.0.0.1` & `[::1]`) và mở **`KidGuard.Tray.exe`** dưới khay hệ thống.
3. Khay hệ thống sẽ hiện thông báo: **"KidGuard đã sẵn sàng — hãy đăng nhập tài khoản phụ huynh"**.

### Bước 2: Cài đặt & Tạo tài khoản trên Điện thoại Phụ huynh (`KidGuard-Parent-Public.apk`)
> 📱 **Dùng iPhone / iPad?** Không cần tải tệp `.apk` — mở **https://kidguard.pages.dev** bằng trình duyệt **Safari** để tạo tài khoản và xem hướng dẫn ghim ra Màn hình chính tại **[Phần 2.6](#phần-26-hướng-dẫn-sử-dụng-web-app-cho-iphone--ios-pwa--không-cần-app-store)**.

1. Tải và cài **`KidGuard-Parent-Public.apk`** lên điện thoại Android (Android 6.0 trở lên; bật *Cho phép cài đặt từ nguồn không xác định* khi được hỏi; nếu Google Play Protect cảnh báo nhà phát hành mới, bấm *Chi tiết thêm → Vẫn cài đặt*).
2. Mở **KidGuard Phụ Huynh** → bấm **"Dùng ngay trên Cloud miễn phí (0 file JSON)"** *(nếu màn hình đăng nhập đã mở sẵn, kiểm tra nhãn `Cloud gia đình (0 file JSON)`)*.
3. Chuyển sang tab **"Tạo tài khoản mới"**, nhập **Email phụ huynh** và **Mật khẩu** (tối thiểu 6 ký tự) rồi bấm **"Tạo tài khoản"** và cấp quyền **Thông báo** khi Android hỏi.
   - Hệ thống tự khởi tạo cấu hình mặc định cho riêng gia đình bạn tại `/families/{uid}/config/global` và đồng bộ mã thông báo đẩy FCM.

### Bước 3: Liên kết Máy tính với Tài khoản vừa tạo
1. Trên máy tính của con, tại cửa sổ **"Liên kết thiết bị KidGuard v3.1.0"** *(hoặc nhấp chuột phải biểu tượng KidGuard dưới khay hệ thống → chọn **"Đăng nhập / Liên kết tài khoản"**)*:
   - Chọn tab **"☁️ Dùng ngay — 0 file JSON"** → chọn **"Đăng nhập"**.
   - Nhập đúng **Email & Mật khẩu** vừa tạo trên điện thoại → bấm **"Đăng nhập"** *(nếu quên mật khẩu, cả app Android và cửa sổ PC đều có nút **"Quên mật khẩu?"** để gửi liên kết đặt lại qua email)*.
2. Chọn **"Đăng ký máy tính mới"** (đặt tên máy dễ nhớ như `PC Phong Hoc - Be Minh` và giữ tick *Sử dụng mã phần cứng cố định* để tránh trùng khi cài lại Windows) hoặc **"Chọn thay thế máy đã có"** → bấm **"Lưu & Kích hoạt"**.
3. Xong! PC đồng bộ nhịp thông minh mỗi 45 giây (và đẩy tức thì ngay khi đổi ứng dụng, đổi trạng thái hoặc có cảnh báo chặn) — mọi cảnh báo tức thì được chuyển tới điện thoại qua **Cloudflare Worker FCM Relay**.
4. **Mã PIN phụ huynh mặc định trên PC là `1234`** (dùng khi bấm *Chế độ Bố/mẹ dùng máy* hoặc *Mở khóa bảo vệ để gỡ/bảo trì* ở Phần 4) — hãy vào **Tab 4 (Cài đặt)** đổi ngay sau khi liên kết.

> **Dùng 2 điện thoại (Bố và Mẹ) trong chế độ Cloud:** Cài `KidGuard-Parent-Public.apk` trên máy còn lại, chọn **Dùng ngay trên Cloud miễn phí** và bấm **"Đăng nhập"** bằng cùng Email & Mật khẩu trên, rồi đặt vai trò **Bố** / **Mẹ** ở Tab 4.

---

## Phương án B (Nâng cao): Tự chủ Firebase Spark riêng (`Self-hosted`)

Nếu gia đình muốn tự sở hữu 100% cơ sở dữ liệu trên tài khoản Google cá nhân (**vẫn hoàn toàn miễn phí**), hãy thực hiện Phần 0 → Phần 1 → Phần 2 ngay dưới đây.

### Phần 0: Tạo 1 dự án Firebase Spark miễn phí & Tải 2 tệp JSON (Cùng 1 email Google)

1. Truy cập https://console.firebase.google.com/ (đăng nhập bằng Gmail của bố/mẹ) → **Add project** → đặt tên (ví dụ `kidguard-gia-dinh`) → **Create project**.
2. **Bật đăng nhập phụ huynh:** Vào menu trái **Build → Authentication → Get started → Sign-in method** → bật **Email/Password** → chuyển sang tab **Users → Add user**, tạo tài khoản Email + Mật khẩu cho bố/mẹ.
3. **Tạo cơ sở dữ liệu Firestore:** Vào **Build → Firestore Database → Create database** → chọn vùng **`asia-southeast1` (Singapore)** → **Start in production mode** → **Create**.
4. **Dán Security Rules:** Vào tab **Firestore → Rules**, sao chép toàn bộ nội dung tệp [`firestore.rules`](../firestore.rules) dán vào và bấm **Publish**.
5. **Tải Tệp 1 — `firebase-admin.json` (cho PC):**
   - Nhấp vào **biểu tượng bánh răng (⚙️)** cạnh **Project Overview** → chọn **Project settings** (*Cài đặt dự án*).
   - Chuyển sang tab **Service accounts** (*Tài khoản dịch vụ*).
   - Tại mục **Firebase Admin SDK**, cuộn xuống bấm nút **Generate new private key** → xác nhận **Generate key**.
   - Tệp dạng `ten-du-an-firebase-adminsdk-xxxx-yyyy.json` sẽ tải về thư mục **Downloads**. *(Bạn có thể đặt cùng thư mục với `KidGuard_Setup_Public.exe`, đổi tên thành `firebase-admin.json`, hoặc chọn trực tiếp trong tab **"🔧 Chế độ nâng cao: Dùng Firebase riêng"** trên cửa sổ Liên kết thiết bị PC).*
6. **Tải Tệp 2 — `google-services.json` (cho Android — mất ~20 giây ngay cùng chỗ):**
   - Vẫn ở màn hình **Project settings (⚙️)** vừa mở, chuyển sang tab **General** (*Chung*).
   - Cuộn xuống dưới cùng tới mục **Your apps** → bấm biểu tượng **Android**.
   - Nhập chính xác **Android package name** là **`com.kidguard.parent`** → bấm **Register app**.
   - Bấm **Download `google-services.json`** và lưu ngay trên máy tính (chỉ cần mở mã QR trên PC rồi dùng điện thoại quét trong 2 giây!).

> ⚠️ **Lưu ý bảo mật:** Giữ kín tệp `firebase-admin.json` cho gia đình, tuyệt đối không gửi lên mạng công cộng hay chia sẻ cho người lạ.

### Phần 1: Cài đặt & Liên kết trên Máy tính (`Self-hosted`)
1. Đặt **`firebase-admin.json`** (hoặc `*firebase-adminsdk*.json`) cùng thư mục với **`KidGuard_Setup_Public.exe`** rồi nhấp đúp để cài đặt; **hoặc** cài đặt trước rồi mở cửa sổ **Liên kết thiết bị KidGuard v3.1.0** → chọn tab **"🔧 Chế độ nâng cao: Dùng Firebase riêng"** → bấm **"📂 Chọn tệp..."** để nạp `firebase-admin.json`.
2. Nhập Email phụ huynh (tùy chọn để kiểm tra tài khoản) và **Mã PIN phụ huynh** (mặc định ban đầu là **`1234`**).
3. Chọn **"Đăng ký máy tính mới"** hoặc **"Chọn thay thế máy đã có"** → bấm **"Lưu & Kích hoạt"**.

> **Lưu ý triển khai hàng loạt:** Để cài ngầm trên nhiều máy `Self-hosted`, đặt `firebase-admin.json` cạnh bộ cài và chạy `Cai-Dat-An-Hoan-Toan.bat`.

### Phần 2: Kết nối Firebase riêng trên Điện thoại (Android)
1. Nếu màn hình Đăng nhập đang hiển thị, bấm **"Chế độ nâng cao: Dùng Firebase riêng (QR / JSON)"** *(hoặc ở Tab 4 bấm **"Chuyển chế độ Cloud / Tự chủ"**)*.
2. Chọn **1 trong 3 cách kết nối** trên màn hình **"Kết nối KidGuard cho gia đình"**:
   - **Cách 1 — Ghép đôi bằng Mã QR từ PC (Khuyên dùng, chỉ 2 giây):**
     1. Trên máy tính Windows đã cài KidGuard, nhấp chuột phải vào biểu tượng chiếc khiên **KidGuard** dưới khay hệ thống → chọn **"Tạo mã QR ghép đôi"** *(hoặc bấm nút `📱 Tạo mã QR ghép đôi` ở tab Firebase riêng)*.
     2. Chọn tệp **`google-services.json`** trên máy tính. Cửa sổ mã QR hiện ra **chỉ chứa 4 trường client công khai** (`apiKey`, `appId`, `messagingSenderId`, `projectId`) — tuyệt đối **không** chứa `private_key`.
     3. Trên điện thoại Android, bấm **"Quét mã QR từ máy tính"** và đưa camera vào mã QR trên màn hình PC → kết nối tự động hoàn tất trong 2 giây!
   - **Cách 2 — Chọn tệp `google-services.json`:** Bấm **"Chọn tệp `google-services.json`"** nếu đã chép tệp vào điện thoại.
   - **Cách 3 — Dán nội dung JSON:** Bấm **"Dán nội dung JSON"** nếu bạn sao chép văn bản JSON.
3. Đăng nhập bằng tài khoản **Email & Mật khẩu** phụ huynh đã tạo trong Firebase Authentication ở Phần 0 và cấp quyền **Thông báo**.
4. Khi mở lại app ở những lần sau, nếu đã bật **Khóa ứng dụng**, xác thực bằng **Vân tay / Khuôn mặt** hoặc bấm **Nhập mã PIN phụ huynh** (mã PIN mặc định ban đầu là **`1234`** — hãy đổi ngay ở Tab 4!).

---

## Phần 2.5: Xử lý cảnh báo Windows SmartScreen / Android Play Protect & Kiểm tra `SHA256SUMS.txt`

Vì **KidGuard** là phần mềm **mã nguồn mở miễn phí trọn đời**, dự án không mua chứng chỉ chữ ký số thương mại EV Code Signing (~$300–$500/năm). Do đó hệ điều hành có thể hiển thị cảnh báo nhà phát hành mới khi bạn tải lần đầu:

- **Trên Windows 10/11 (Windows SmartScreen):** Khi hộp thoại xanh *"Windows protected your PC"* xuất hiện, bấm **`More info`** (*Thông tin thêm*) → bấm **`Run anyway`** (*Vẫn chạy*).
- **Trên Android (Nguồn không xác định & Play Protect):** Bật quyền **`Cho phép cài đặt từ nguồn này`** (*Install unknown apps*). Nếu **Google Play Protect** hiện cảnh báo, bấm **`Chi tiết thêm`** (*More details*) → chọn **`Vẫn cài đặt`** (*Install anyway*).
- **Kiểm tra toàn vẹn tệp bằng `SHA256SUMS.txt`:** Tải tệp `SHA256SUMS.txt` trên trang **[GitHub Releases](../../../releases)**, sau đó mở **PowerShell** tại thư mục chứa tệp vừa tải và chạy:
  ```powershell
  Get-FileHash .\KidGuard_Setup_Public.exe -Algorithm SHA256
  Get-FileHash .\KidGuard-Parent-Public.apk -Algorithm SHA256
  ```
  So sánh mã hash 64 ký tự hex (không phân biệt hoa/thường) với giá trị trong `SHA256SUMS.txt`. Nếu khớp chính xác 100%, tệp cài đặt là bản gốc chính chủ chưa bị can thiệp.

---

## Phần 2.6: Hướng dẫn sử dụng Web App cho iPhone / iOS (PWA — Không cần App Store)

Nếu bố/mẹ dùng **iPhone hoặc iPad**, bạn không cần tải tệp cài đặt từ App Store — hãy dùng **KidGuard Web App (PWA)** chạy toàn màn hình tương đương app gốc tại địa chỉ chính thức:

- **URL sử dụng trực tiếp:** https://kidguard.pages.dev *(hoặc URL riêng của gia đình nếu bạn tự triển khai theo [web-app/DEPLOY_WEB_VI.md](../web-app/DEPLOY_WEB_VI.md))*

### 1. Yêu cầu trên iPhone / iPad
- Phiên bản **iOS 16.4 / iPadOS 16.4 trở lên** (bắt buộc để Apple hỗ trợ Thông báo đẩy Web Push).
- Mở bằng trình duyệt **Safari** mặc định của Apple *(không dùng Chrome, Cốc Cốc hoặc trình duyệt mở trong Zalo/Messenger/Facebook vì Apple chỉ cho phép cài PWA và nhận Web Push từ Safari)*.

### 2. Cài đặt lên Màn hình chính iPhone (chỉ 20 giây)
1. Mở **Safari** trên iPhone → truy cập **https://kidguard.pages.dev**.
2. Bấm nút **Chia sẻ (Share)** (biểu tượng hình vuông có mũi tên hướng lên ở thanh dưới cùng).
3. Kéo xuống và bấm **Thêm vào Màn hình chính (Add to Home Screen)** → kiểm tra tên `KidGuard` → bấm **Thêm (Add)**.
4. Thoát Safari và **luôn mở KidGuard từ biểu tượng mới trên Màn hình chính** để app chạy toàn màn hình (ẩn thanh địa chỉ Safari) và kích hoạt được Thông báo đẩy.

### 3. Đăng nhập & Đồng bộ với PC (Cloud 0-JSON hoặc Tự chủ)
- **Chế độ Mặc định (`Cloud gia đình — 0 file JSON`):** Màn hình đăng nhập sẽ tự chọn sẵn chế độ Cloud. Nhập đúng **Email & Mật khẩu** phụ huynh đã liên kết trên máy tính PC (hoặc chuyển sang **Tạo tài khoản mới** nếu đây là thiết bị đầu tiên).
- **Chế độ Nâng cao (`Tự chủ Firebase riêng`):** Bấm **"Chế độ nâng cao: Dùng Firebase riêng (QR / JSON)"**, sau đó chọn 1 trong 3 cách:
  1. **Quét mã QR từ PC:** Trên PC nhấp chuột phải khay hệ thống KidGuard → *Tạo mã QR ghép đôi* → đưa camera iPhone quét (hoạt động trực tiếp trên Safari HTTPS).
  2. **Chọn tệp JSON:** Chọn tệp cấu hình web/Android JSON (`google-services.json` hoặc cấu hình Web).
  3. **Dán nội dung JSON:** Dán trực tiếp JSON cấu hình.
- **Dùng song song cả Bố & Mẹ:** Bố có thể dùng App Android (`KidGuard-Parent-Public.apk`) còn Mẹ dùng iPhone PWA (`https://kidguard.pages.dev`) với **cùng 1 tài khoản Email/Mật khẩu**, đặt tên vai trò **Bố** / **Mẹ** ở **Tab 4 (Cài đặt)** để phân biệt ai vừa thao tác.

### 4. Bật Thông báo đẩy (Web Push) trên iPhone
1. Sau khi đăng nhập (trong ứng dụng đã mở từ **Màn hình chính**), vào **Tab 4 (Cài đặt)** → kéo tới mục **Thông báo đẩy (Web Push)**.
2. Bấm **Bật Thông báo đẩy** và chọn **Cho phép (Allow)** khi iOS hiện hộp thoại hỏi quyền.
3. Khi trạng thái hiển thị đã kích hoạt, Web Push token của iPhone sẽ tự lưu vào danh sách `parentFcmTokens` chung — mỗi khi con vào web bị chặn, bấm **Xin thêm giờ** hay cố gỡ phần mềm trên PC, thông báo đẩy sẽ hiện trực tiếp trên màn hình khóa iPhone (bấm vào thông báo sẽ mở thẳng tab tương ứng).

> **Lưu ý về `VAPID Key` giữa 2 chế độ:**
> - **Chế độ Cloud Gia Đình (Mặc định):** Đã bật sẵn Web Push (tích hợp sẵn Web App & `VAPID Key`) — bạn chỉ cần ghim ra Màn hình chính và bấm bật là nhận chuông ngay.
> - **Chế độ Tự chủ Firebase riêng:** Mã QR từ PC hoặc tệp `google-services.json` của Android chỉ gồm 4 trường kết nối cơ bản (đủ để theo dõi, duyệt giờ, xem lịch sử và chỉnh quy tắc) chứ **không chứa `VAPID Key`**. Nếu muốn nhận chuông đẩy trên iPhone ở chế độ Tự chủ, hãy tạo thêm **Web App** và sinh **Web Push certificate (`VAPID Key`)** trong Firebase Console của gia đình rồi dán vào ô **Web Push VAPID Key** (trên màn hình *Cấu hình Firebase riêng* hoặc *Tab 4*), đồng thời thêm tên miền Web App vào **Authentication → Settings → Authorized domains**.

### 5. Bật Khóa Web App bằng Mã PIN 4 số
- Trong **Tab 4 (Cài đặt)**, bật công tắc **Khóa Web App bằng mã PIN** và đặt mã PIN 4 chữ số riêng trên trình duyệt này.
- Mỗi lần mở lại ứng dụng hoặc quay lại sau **> 60 giây chạy nền**, màn hình khóa PIN sẽ tự bật để tránh con cầm nhầm điện thoại tự bấm cho thêm giờ.

### 6. Xử lý nhanh các lỗi thường gặp trên iPhone
| Tình huống trên iPhone | Nguyên nhân & Cách xử lý |
|---|---|
| Không thấy nút bật Thông báo đẩy hoặc báo không hỗ trợ | Bạn đang mở trong tab Safari thường, Chrome hoặc trình duyệt Zalo/Facebook. Hãy mở **https://kidguard.pages.dev** bằng **Safari** và bấm **Thêm vào Màn hình chính**, rồi mở từ icon ngoài Màn hình chính. |
| Lỡ bấm *"Không cho phép"* thông báo nên không nhận được cảnh báo | Vào **Cài đặt iPhone → Thông báo (Notifications) → KidGuard** → bật **Cho phép thông báo**, sau đó vào lại **Tab 4** của KidGuard bấm đồng bộ lại Web Push. |
| Đăng nhập báo lỗi `auth/unauthorized-domain` (chỉ gặp khi tự host domain riêng) | Vào **Firebase Console → Authentication → Settings → Authorized domains** và thêm tên miền Web App của bạn (không gồm `https://`). |

---

## Phần 3: Hướng dẫn 4 Tab điều khiển trên App Android & Web App iOS

### 1. Tab 1 — Tổng quan thiết bị (`DevicesScreen`)
- **Hero Shield Banner:** Hiển thị số máy đang Trực tuyến, số trang độc hại đã chặn hôm nay và tổng thời gian giải trí trong ngày.
- **Lọc nhanh, Duyệt 1 chạm & Mã truy cập 1 lần (`v3.1.0`):**
  - Máy Trực tuyến luôn xếp lên trên, hiển thị rõ nhãn **Đang cắt mạng — Mở máy offline** hoặc **Đang ở Chế độ Mùa thi** khi đang bật.
  - Khi bé xin thêm giờ hoặc bấm **"🙋 Xin bố/mẹ cho chạy tệp này"** / **"🙋 Xin bố/mẹ mở trang web vừa bị chặn"** trên PC, thẻ duyệt 1 chạm xuất hiện ngay trên Tab 1 với 3 nút: **Cho phép 1 lần (15p)**, **Luôn cho phép** (theo mã băm **SHA-256** tệp hoặc tên miền) và **Từ chối**.
  - Bấm biểu tượng **Chìa khóa (Mã truy cập 1 lần)** ngay trên thanh tiêu đề Tab 1 để xem nhanh **mã TOTP 6 số (đổi mỗi 15 phút, dùng được cả khi điện thoại offline)**.
- **Thanh Quick Action Dock ngay dưới mỗi thẻ máy:**
  1. **Thêm giờ:** Chọn nhanh `5 / 10 / 15 / 20 / 30 / 45 / 60 phút` hoặc tự nhập số phút + lời nhắn; nếu bé có **Ngân hàng phút thưởng**, có thể bật công tắc trừ vào phút thưởng.
  2. **Nhắn tin:** Gửi tin nhắn hiện nổi giữa màn hình máy tính kèm các câu mẫu 1 chạm; bật **Yêu cầu bắt buộc dừng/tắt** để khóa bảng nhắc cho đến khi bé tắt ứng dụng giải trí.
  3. **Cắt mạng (`Pause Internet`) & Khóa máy / Mở khóa:** Bấm **Cắt mạng** để ngắt Internet toàn máy (`30p / 60p / Cho đến khi bật lại`) nhưng **vẫn mở máy cho con làm bài offline**, hoặc khóa/mở khóa màn hình từ xa.
  4. **Tắt máy:** Hẹn tắt máy đếm ngược **60 giây** (để bé lưu bài) hoặc **10 giây**, lưu bền vững qua khởi động lại app kèm nút **Hủy hẹn tắt máy** bất kỳ lúc nào.
- **Xóa các máy cũ không còn kết nối hoặc đổi tên máy dư thừa (3 cách):**
  - Bấm biểu tượng **3 chấm (`⋮`)** trên thanh tiêu đề Tab 1 → chọn **"Xóa các máy cũ không còn kết nối"** để dọn toàn bộ máy đang ngoại tuyến chỉ với 1 lần xác nhận (có tùy chọn tích **"Xóa luôn lịch sử chặn web của các máy này"**), hoặc chọn **"Chọn nhiều máy để xóa"**.
  - Bấm nút **3 chấm (`⋮`)** góc trên phải từng thẻ → chọn *Đổi tên máy* hoặc *Xóa thiết bị này* (ở chế độ Cloud, PC sẽ tự đăng xuất khỏi phiên cũ một cách an toàn).
  - Hoặc **nhấn giữ** vào thẻ bất kỳ để bật chế độ chọn nhiều máy → bấm **Chọn máy ngoại tuyến** → bấm biểu tượng **Thùng rác** để xóa sạch hàng loạt.

### 2. Màn hình Chi tiết thiết bị (`DeviceDetailScreen` — chạm vào thẻ máy)
Giao diện được chia gọn thành **3 tab phân đoạn** (*Điều khiển*, *Thống kê*, *Lịch & Giới hạn*) dễ thao tác:
- **Nút "Giờ học bài" (Focus Mode) & Lịch lặp theo tuần:**
  - Bật nhanh 1 chạm (`30 / 45 / 60 / 90 phút`) để tạm chặn web giải trí và nhắc nhở khi mở game PC trong lúc học bài.
  - **Lịch "Giờ học bài" lặp theo tuần:** Bấm **"+ Thêm lịch"** để đặt khung giờ học tự động (chọn thứ **T2–CN**, giờ bắt đầu – giờ kết thúc, bật/tắt linh hoạt). Máy tính sẽ tự vào Focus Mode đúng lịch mà bố mẹ không cần bấm lại mỗi ngày.
- **Chế độ "YouTube học tập trong Giờ học bài":**
  - Khi bật công tắc này, bé vẫn xem được các video bài giảng trên YouTube có tiêu đề chứa từ khóa học tập (`educationalYoutubeKeywords`, ví dụ *toán, tiếng anh, scratch, bài giảng...*) mà **không bị trừ hạn mức** sử dụng; mọi video giải trí không khớp từ khóa sẽ tự đóng tab sau **~2 giây**.
- **Tổng kết tuần tự động (`Weekly Digest`):**
  - Vào mỗi **tối Chủ nhật từ 20:00**, KidGuard tự động tổng hợp thời gian dùng máy, ứng dụng dùng nhiều nhất, số lần chặn trong tuần thành **Bento card** trên Chi tiết thiết bị kèm thông báo đẩy **`WEEKLY_DIGEST`**.
- **Nút "Bố/mẹ dùng máy" (Parent Mode):** Chọn `30 / 60 / 120 phút` (hoặc Tắt ngay) khi chính bố mẹ sử dụng máy để không bị đếm giờ, tắt cảnh báo và tạm mở VPN, DownloadGuard & YouTube Restricted.
- **Ngân hàng phút thưởng:** Cộng nhanh `+15p Xong bài tập`, `+15p Đọc sách`, `+10p Việc nhà` hoặc `+ / -` tùy chỉnh (an toàn giao dịch, không bao giờ âm).
- **Thống kê hôm nay & Biểu đồ 7 ngày:** Xem Donut phân bổ thời gian theo app hôm nay và biểu đồ cột xu hướng **7 ngày gần nhất** kèm so sánh trung bình tuần.
- **Chế độ Mùa thi — Chỉ cho phép (`Exam Allowlist Mode`, `v3.1.0`):**
  - Bật 1 chạm (`30 / 60 / 90 / 120 phút` hoặc không giới hạn) để chặn toàn bộ Internet ngoại trừ các trang học tập được phép (`examAllowedDomains`, chỉnh nhanh ngay trong thẻ).
- **Ngoại lệ "Chỉ hôm nay thôi" (`Today Only Override`, `v3.1.0`):**
  - Thưởng thêm hạn mức ngày, lùi giờ giới nghiêm ban đêm hoặc miễn giới nghiêm **duy nhất hôm nay** (tự động hết hạn sau `00:00` để không ảnh hưởng lịch cố định các ngày sau).
- **Hạn mức riêng từng ứng dụng (`Per-App Limits`, `v3.1.0`):**
  - Đặt giới hạn phút/ngày riêng cho từng game/ứng dụng (ví dụ Roblox 30p/ngày) kèm thanh tiến độ sử dụng. Khi sắp hết sẽ nhắc ở mốc 5 phút & 1 phút; khi vượt mức, KidGuard chỉ đóng **đúng ứng dụng đó** mà không khóa cả máy tính.
- **Lịch Ngày thường & Cuối tuần:** Thiết lập riêng Hạn mức tổng ngày và Giờ giới nghiêm cho **Thứ 2 – Thứ 6** (mặc định 60p) và **Thứ 7 – Chủ nhật** (mặc định 120p, giới nghiêm `22:30 – 07:00`).

### 3. Tab 2 — Lịch sử chặn & Cảnh báo bảo mật (`BlockedLogsScreen`)
- Log được gom theo ngày (*Hôm nay*, *Hôm qua*...), hỗ trợ lọc theo tên máy và phân loại (*Người lớn*, *Cờ bạc*, *Lừa đảo*, *Cảnh báo bảo mật*).
- Các sự cố như mở công cụ gỡ cài đặt, chạy VPN/Proxy, chạy file `.exe`/`.msi`/script lạ từ `Downloads`/USB (`DownloadGuard`), mở trình duyệt VPN Opera/Opera GX hoặc tua giờ Windows hiện nền đỏ nổi bật.
- Với trang web học tập bị chặn nhầm, bấm **Cho phép trang này** để đưa vào danh sách ngoại lệ ngay lập tức.
- Kéo xuống để làm mới hoặc dùng menu `⋮` trên thanh tiêu đề để **Xóa lịch sử máy cũ không còn kết nối** (chọn từng máy đã gỡ/ngoại tuyến còn sót thẻ lọc để dọn sạch), **Xóa lịch sử cũ hơn 30 ngày**, hoặc **Xóa toàn bộ lịch sử đang lọc**.

### 4. Tab 3 — Quản lý Game & Web (`RulesScreen`)
- **Chặn nhanh theo Dịch vụ 1 chạm (`v3.1.0`):** Lưới 2 cột bật/tắt tức thì 7 dịch vụ phổ biến (**TikTok, Roblox, Discord, Steam, Twitch, Facebook, AI Chat**) — chặn toàn bộ tên miền chính lẫn CDN mà không cần nhập tay từng domain.
- **Ứng dụng học tập — Luôn cho phép & Trang học tập Mùa thi (`v3.1.0`):** Quản lý danh sách ứng dụng học tập miễn trừ hạn mức giải trí (`alwaysAllowedApps`) và tên miền được mở trong **Chế độ Mùa thi** (`examAllowedDomains`), đều hỗ trợ nút *Khôi phục mặc định*.
- Quản lý 6 nhóm quy tắc trực quan:
  1. **Từ khóa chặn tên miền** (có thanh tìm kiếm và nút *Nạp lại từ khóa mặc định*).
  2. **Từ khóa tiêu đề web** (chính xác hóa **Layer 4 `Ctrl+W`** tự đóng tab nhạy cảm).
  3. **Ngoại lệ (Cho phép)** (`whitelistDomainKeywords`).
  4. **Từ khóa tiêu đề ngoại lệ** (`whitelistTitleKeywords` — giúp các trang học tập không bị Layer 4 đóng nhầm).
  5. **Từ khóa YouTube học tập** (`educationalYoutubeKeywords` — nhận diện video bài giảng khi bật *YouTube học tập trong Giờ học bài*).
  6. **Tên miền chặn riêng & Game PC theo dõi**.

### 5. Tab 4 — Cài đặt (`SettingsScreen`)
- **Vai trò thiết bị này:** Chọn **Bố**, **Mẹ** hoặc tự đặt tên để phân biệt ai vừa duyệt giờ/khóa máy (`lastActionSummary`).
- **Giao diện Sáng / Tối (Dark Mode)** và **Khóa App bằng Vân tay / PIN**.
- **Mã truy cập 1 lần — TOTP 6 số (`v3.1.0`):** Hiển thị mã 6 số tự đổi mỗi 15 phút (hoạt động ngay cả khi offline nhờ lưu bộ đệm bí mật an toàn) cùng công tắc **"Chỉ dùng mã 1 lần trên PC (Tắt PIN tĩnh)"** để tăng cường bảo mật khi mở khóa trên máy tính.
- **Bảo vệ nâng cao:**
  - Bật/tắt **Ép SafeSearch (Google/Bing/DuckDuckGo — mặc định bật)**, **Ép YouTube Restricted Mode**, **Chặn VPN & Proxy**, **Chặn trình duyệt VPN (Opera / Opera GX)**, **Chặn file `.exe`/`.msi` lạ từ Downloads & USB (`DownloadGuard`)**, và **Nhắc nghỉ mắt 20-20-20**.
  - Ở tầng hệ thống PC, `KidGuardService` tự động khóa chặt `cloud_session.dat` & `totp_secret.dat` (DPAPI) hoặc `firebase-admin.json` chỉ cho `SYSTEM` & `Administrators` qua **Named Pipe Proxy**, bịt lỗ hổng DoH / Ẩn danh / Guest trên **Chrome, Edge, Firefox, Brave, Cốc Cốc** và sửa bẫy tắt tiếng 45s.
- **Sao lưu & Khôi phục cấu hình (`.json`):**
  - Bấm **Xuất cấu hình (`.json`)** để chia sẻ tệp `kidguard_backup_YYYYMMDD.json` (hoặc tự động sao chép JSON vào Clipboard).
  - Bấm **Khôi phục từ tệp (`.json`)** hoặc **Hoặc dán nội dung JSON để khôi phục** để áp dụng lại bộ lọc, hạn mức, dịch vụ chặn nhanh và lịch Giờ học bài mà **không bao giờ xuất hay ghi đè khóa TOTP, mã PIN hay token FCM**.
- **Chế độ kết nối & Thông báo đẩy (FCM):**
  - Xem chế độ hiện tại (`Cloud miễn phí (0 file JSON)` hoặc `Tự chủ Firebase riêng (<projectId>)`) và bấm **"Chuyển chế độ Cloud / Tự chủ"** nếu muốn chuyển đổi.
  - Xem **Trạng thái thông báo đẩy (FCM)** và chạm để đồng bộ lại token FCM nếu cần.
- **Tự động cập nhật OTA an toàn kiểm tra `SHA256`:**
  - **Trên PC (`autoUpdatePc`):** Bật công tắc **"Tự động cập nhật PC Agent"** để `KidGuard.Service` định kỳ kiểm tra GitHub Releases, xác minh mã băm **`SHA256`** đối chiếu `SHA256SUMS.txt` và tự cài đè âm thầm (giữ nguyên toàn bộ cấu hình, chế độ kết nối & phiên đăng nhập).
  - **Trên Android:** Bấm **"Phiên bản v3.1.0+12 & Kiểm tra cập nhật"** → khi có bản mới, ứng dụng tải APK ngay trong app kèm **thanh tiến trình `%`**, tự kiểm tra `SHA256` và mở trình cài đặt Android chỉ với 1 chạm.
- **Giới hạn mặc định toàn gia đình** & **Đổi mã PIN phụ huynh trên PC**.

---

## Phần 4: Menu Khay Hệ thống PC & Cách Gỡ Cài Đặt An Toàn

Nhấp chuột phải vào biểu tượng chiếc khiên **KidGuard** cạnh đồng hồ Windows (góc dưới phải màn hình):
- **Đăng nhập / Liên kết tài khoản** *(cần Mã truy cập 1 lần / PIN khi máy đã liên kết)*: Mở cửa sổ *Liên kết thiết bị KidGuard v3.1.0* để đăng nhập Cloud, đổi tài khoản gia đình, chuyển sang Tự chủ Firebase riêng, hoặc thay thế máy tính cũ.
- **Trạng thái:** Mở bảng điều khiển giao diện Windows 11 Fluent với **3 thẻ Bento KPI**, hiển thị đầy đủ một lần toàn bộ thông số (chế độ kết nối, tài khoản phụ huynh, phiên chơi, tổng hôm nay, trạng thái **Cắt mạng** / **Chế độ Mùa thi**, giới hạn hiệu lực hôm nay và đồng bộ) không cần thanh cuộn.
- **🙋 Xin bố/mẹ mở trang web vừa bị chặn (`v3.1.0`):** Gửi yêu cầu mở nhanh trang web học tập vừa bị DNS chặn trong vòng 5 phút gần nhất tới điện thoại bố/mẹ để duyệt 1 chạm.
- **Tạo mã QR ghép đôi:** Chọn tệp `google-services.json` để hiển thị mã QR ghép đôi 2 giây với App Android ở chế độ Tự chủ (chỉ chứa 4 trường client công khai, tuyệt đối không chứa `private_key`).
- **Chế độ Bố/mẹ dùng máy (Cần Mã 1 lần / PIN):** Bật nhanh 30/60/120 phút khi bố mẹ mượn máy tính của con.
- **Mở khóa bảo vệ để gỡ/bảo trì (Cần Mã 1 lần / PIN):** Nhập đúng mã truy cập 1 lần TOTP 6 số (hoặc mã PIN tĩnh nếu chưa tắt) để mở khóa lá chắn trong **15 phút** (cho phép thoát ứng dụng hoặc chạy **Gỡ cài đặt KidGuard**; mọi nỗ lực dùng *Your Uninstaller!* hay gỡ từ Settings khi chưa mở khóa đều bị chặn).
- Khi gỡ cài đặt hợp lệ, hệ thống tự động **trả DNS IPv4/IPv6 về DHCP** và xóa sạch khóa Registry chính sách trình duyệt để máy luôn có Internet bình thường.

---

## Phần 5: Khắc phục sự cố thường gặp

| Tình huống | Cách xử lý |
|---|---|
| PC/App báo *"Chưa cấu hình Cloud dùng chung (`CloudDefaults`)"* | Bạn đang dùng bản tự build/fork chưa gắn sẵn `cloud-config.json`. Hãy chuyển sang tab **"Chế độ nâng cao: Dùng Firebase riêng"** (Phương án B), hoặc xem [CLOUD_DEPLOY_GUIDE_VI.md](CLOUD_DEPLOY_GUIDE_VI.md) để tự triển khai Cloud 0-JSON. |
| PC đã cài xong ở chế độ Cloud nhưng chưa thấy hiện trên điện thoại | Hãy đảm bảo bạn đã đăng nhập **cùng 1 Email & Mật khẩu** ở cả App Android và cửa sổ *Liên kết thiết bị* trên PC, sau đó chọn **Lưu & Kích hoạt**. |
| Không nhận được thông báo đẩy FCM ở chế độ Cloud | Vào **Tab 4 (Cài đặt) → Trạng thái thông báo đẩy (FCM)** chạm để đồng bộ lại token; nếu là Maintainer tự deploy, kiểm tra `pushRelayUrl` và `/health` của Cloudflare Worker ([`cloud-relay/DEPLOY_VI.md`](../cloud-relay/DEPLOY_VI.md)). |
| App Android báo *"KHÔNG nạp hoặc quét tệp `firebase-admin.json` lên điện thoại"* | Bạn đã chọn nhầm tệp của máy tính PC (`firebase-adminsdk`). Trên điện thoại Android ở chế độ Tự chủ, hãy chọn **`google-services.json`** hoặc quét mã QR từ PC. |
| Đăng nhập Android báo lỗi ở chế độ Tự chủ (`Self-hosted`) | Kiểm tra lại ở Firebase Console đã bật **Authentication (Email/Password)**, đã tạo **Firestore Database**, và đã **Publish** nội dung [`firestore.rules`](../firestore.rules) chưa. |
| Kiểm tra lý do lỗi khởi động Tray trên PC | Xem nhật ký tại `C:\ProgramData\KidGuard\tray_startup.log`. |
| Mất mạng sau khi tắt nóng máy lúc đang bảo trì | Chạy tệp `tools\Restore-DNS.bat` với quyền Administrator để khôi phục DNS DHCP và xóa các chính sách trình duyệt (Chrome, Edge, Brave, Cốc Cốc, Firefox) ngay lập tức. |
| Muốn chuyển dữ liệu sang máy tính mới mà không bị trùng thẻ máy | Xóa thẻ máy cũ bằng nút 3 chấm hoặc nhấn giữ trên App Android (máy cũ tự ngắt kết nối và tự đăng xuất phiên Cloud). |
