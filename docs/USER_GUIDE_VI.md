# 📘 Hướng dẫn sử dụng chi tiết KidGuard v2.2.0 (Tiếng Việt)

[🇬🇧 English User Guide](USER_GUIDE_EN.md) | [🏠 Trang chủ (README)](../README.md)

> **Phiên bản:** PC Agent `v2.2.0` | Android App `v2.2.0+6` | **Chất lượng:** 71 bài Unit Test tự động (52 xUnit + 19 Flutter) | **Chế độ kết nối:** `self_hosted` / `cloud_shared`

---

## Tổng quan cài đặt siêu nhanh (Chỉ 2 tệp — KHÔNG cần Fork hay Build)

Người dùng phổ thông chỉ cần tải sẵn **2 tệp** từ trang **[GitHub Releases](../../../releases)** và tạo **1 dự án Firebase Spark miễn phí** (dùng chung 1 email Google):

| Thiết bị | Tệp cần tải từ GitHub Releases | Tệp JSON lấy từ Firebase (cùng 1 dự án) |
|---|---|---|
| 💻 **Máy tính Windows (của con)** | `KidGuard_Setup_Public.exe` | `firebase-admin.json` *(hoặc `*firebase-adminsdk*.json`)* |
| 📱 **Điện thoại Android (của bố/mẹ)** | `KidGuard-Parent-Public.apk` | `google-services.json` *(lấy cùng chỗ, mất ~20 giây)* |

---

## Phần 0: Tạo 1 dự án Firebase Spark miễn phí & Tải 2 tệp JSON (Cùng 1 email Google)

1. Truy cập https://console.firebase.google.com/ (đăng nhập bằng Gmail của bố/mẹ) → **Add project** → đặt tên (ví dụ `kidguard-gia-dinh`) → **Create project**.
2. **Bật đăng nhập phụ huynh:** Vào menu trái **Build → Authentication → Get started → Sign-in method** → bật **Email/Password** → chuyển sang tab **Users → Add user**, tạo tài khoản Email + Mật khẩu cho bố/mẹ.
3. **Tạo cơ sở dữ liệu Firestore:** Vào **Build → Firestore Database → Create database** → chọn vùng **`asia-southeast1` (Singapore)** → **Start in production mode** → **Create**.
4. **Dán Security Rules:** Vào tab **Firestore → Rules**, sao chép toàn bộ nội dung tệp [`firestore.rules`](../firestore.rules) dán vào và bấm **Publish**.
5. **Tải Tệp 1 — `firebase-admin.json` (cho PC):**
   - Nhấp vào **biểu tượng bánh răng (⚙️)** cạnh **Project Overview** → chọn **Project settings** (*Cài đặt dự án*).
   - Chuyển sang tab **Service accounts** (*Tài khoản dịch vụ*).
   - Tại mục **Firebase Admin SDK**, cuộn xuống bấm nút **Generate new private key** → xác nhận **Generate key**.
   - Tệp dạng `ten-du-an-firebase-adminsdk-xxxx-yyyy.json` sẽ tải về thư mục **Downloads**. *(Bạn có thể giữ nguyên tên trong Downloads hoặc đổi tên thành `firebase-admin.json` — lưu ý trên Windows nếu ẩn đuôi `.json` thì chỉ gõ `firebase-admin`).*
6. **Tải Tệp 2 — `google-services.json` (cho Android — mất ~20 giây ngay cùng chỗ):**
   - Vẫn ở màn hình **Project settings (⚙️)** vừa mở, chuyển sang tab **General** (*Chung*).
   - Cuộn xuống dưới cùng tới mục **Your apps** → bấm biểu tượng **Android**.
   - Nhập chính xác **Android package name** là **`com.kidguard.parent`** → bấm **Register app**.
   - Bấm **Download `google-services.json`** và lưu ngay trên máy tính (từ `v2.2.0`, bạn **không cần gửi file qua Zalo/Drive** — chỉ cần mở mã QR trên PC rồi dùng điện thoại quét trong 2 giây!).

> ⚠️ **Lưu ý bảo mật:** Giữ kín tệp `firebase-admin.json` cho gia đình, tuyệt đối không gửi lên mạng công cộng hay chia sẻ cho người lạ.

---

## Phần 1: Cài đặt trên Máy tính (Windows 10/11)

### Các bước cài đặt trên PC
1. Chuẩn bị tệp **`firebase-admin.json`** (hoặc `*firebase-adminsdk*.json` vừa tải ở Phần 0).
2. Đặt tệp này trong thư mục **Downloads** hoặc đặt cùng thư mục với **`KidGuard_Setup_Public.exe`**.
3. Nhấp đúp **`KidGuard_Setup_Public.exe`** (nếu hiện cảnh báo xanh **Windows SmartScreen**, bấm **More info → Run anyway** — xem hướng dẫn kiểm tra `SHA256SUMS.txt` ở Phần 2.5) và chọn **Yes** khi Windows hỏi quyền Administrator:
   - Nếu trình cài đặt tìm thấy tệp khóa Firebase tự động, quá trình cài sẽ chạy hoàn toàn tự động trong vài giây.
   - Nếu hiện cửa sổ chọn tệp: đặt tên máy hiển thị (ví dụ `PC Phong Hoc - Be Minh`) và bấm **Chọn tệp...** trỏ tới `firebase-admin.json`.
4. Sau khi cài xong, hệ thống tự động:
   - Khởi chạy dịch vụ bảo vệ nền **`KidGuardService`** (DNS Gia đình `127.0.0.1` & `[::1]`).
   - Khởi chạy ngay **`KidGuard.Tray.exe`** dưới khay hệ thống và đăng ký tự khởi động cùng Windows theo chuẩn `asInvoker`.
5. **Liên kết lần đầu:** Nếu máy tính chưa liên kết, cửa sổ đăng nhập Fluent Design sẽ mở ra để phụ huynh chọn **"Đăng ký máy tính mới"** hoặc **"Chọn thay thế máy đã có"** (tránh tạo máy rác khi cài lại Windows).

> **Lưu ý:** Để cài ngầm trên nhiều máy, đặt `firebase-admin.json` cạnh bộ cài và chạy `Cai-Dat-An-Hoan-Toan.bat`.

---

## Phần 2: Cài đặt & Kết nối Firebase trên Điện thoại (Android)

1. Tải **`KidGuard-Parent-Public.apk`** từ **[GitHub Releases](../../../releases)** về điện thoại Android của bố/mẹ (Android 6.0 trở lên; bật *Cho phép cài đặt từ nguồn không xác định* khi được hỏi; nếu Google Play Protect hiện cảnh báo nhà phát hành mới, bấm *Chi tiết thêm → Vẫn cài đặt*).
2. Mở **KidGuard Phụ Huynh** lần đầu tiên — màn hình **"Kết nối dự án Firebase của gia đình"** sẽ tự động hiện ra với **3 cách kết nối**:
   - **Cách 1 — Ghép đôi bằng Mã QR từ PC (Mới v2.2.0, khuyên dùng, chỉ 2 giây):**
     1. Trên máy tính Windows đã cài KidGuard, nhấp chuột phải vào biểu tượng chiếc khiên **KidGuard** dưới khay hệ thống → chọn **"Tạo mã QR ghép đôi"**.
     2. Chọn tệp **`google-services.json`** trên máy tính. Cửa sổ mã QR hiện ra **chỉ chứa 4 trường client công khai** (`apiKey`, `appId`, `messagingSenderId`, `projectId`) — tuyệt đối **không** chứa `private_key` hay thông tin quản trị.
     3. Trên điện thoại Android, bấm **"Quét mã QR từ máy tính"** và đưa camera vào mã QR trên màn hình PC → kết nối tự động hoàn tất trong 2 giây!
   - **Cách 2 — Chọn tệp `google-services.json`:** Bấm **"Chọn tệp `google-services.json`"** nếu bạn đã chép tệp vào điện thoại.
   - **Cách 3 — Dán nội dung JSON:** Bấm **"Hoặc dán nội dung JSON"** nếu bạn sao chép văn bản JSON.
   - Ứng dụng sẽ **tự động trích xuất** 4 trường client và **lưu vĩnh viễn** trên điện thoại (không phải làm lại ở các lần mở sau).
3. Đăng nhập bằng tài khoản **Email & Mật khẩu** phụ huynh đã tạo trong Firebase Authentication ở Phần 0, và cấp quyền **Thông báo** khi Android hỏi:
   - Mọi thông báo lỗi cấu hình Firebase (sai mật khẩu, chưa bật Email/Password, thiếu Firestore Rules...) từ `v2.2.0` đều hiển thị bằng **tiếng Việt rõ ràng kèm hướng dẫn xử lý**.
   - Dùng đầy đủ **100% tính năng** điều khiển từ xa và nhận **thông báo đẩy FCM tức thì** đã kiểm chứng hoàn chỉnh trên bản Public APK (xin thêm giờ, truy cập web bị chặn, cảnh báo gỡ phần mềm...).
   - Nếu có **2 điện thoại (Bố và Mẹ)**, chỉ cần cài `KidGuard-Parent-Public.apk` trên cả 2 máy, quét cùng mã QR (hoặc chọn cùng `google-services.json`) và đăng nhập cùng tài khoản Firebase đó (chọn vai trò **Bố** / **Mẹ** ở Tab 4).
4. **Đổi dự án Firebase về sau:** Tại màn hình Đăng nhập bấm **"Đổi dự án Firebase / Nạp lại `google-services.json`"**, hoặc vào **Tab 4 (Cài đặt) → Dự án Firebase**.
5. Khi mở lại app ở những lần sau, nếu đã bật **Khóa ứng dụng**, xác thực bằng **Vân tay / Khuôn mặt** hoặc bấm **Nhập mã PIN phụ huynh** (mã PIN mặc định ban đầu là **`1234`** — hãy đổi ngay ở Tab 4!).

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

## Phần 3: Hướng dẫn 4 Tab điều khiển trên App Android

### 1. Tab 1 — Tổng quan thiết bị (`DevicesScreen`)
- **Hero Shield Banner:** Hiển thị số máy đang Trực tuyến, số trang độc hại đã chặn hôm nay và tổng thời gian giải trí trong ngày.
- **Lọc nhanh & Trạng thái:** Máy Trực tuyến luôn xếp lên trên. Khi bé bấm **"Xin bố/mẹ thêm giờ"**, thẻ máy sẽ phát sáng viền cam kèm nút **Cho thêm giờ** / **Từ chối**.
- **4 nút điều khiển nhanh ngay dưới mỗi thẻ máy:**
  1. **Thêm giờ:** Chọn nhanh `5 / 10 / 15 / 20 / 30 / 45 / 60 phút` hoặc tự nhập số phút + lời nhắn; nếu bé có **Ngân hàng phút thưởng**, có thể bật công tắc trừ vào phút thưởng.
  2. **Nhắn/Cảnh báo:** Gửi tin nhắn hiện nổi giữa màn hình máy tính kèm các câu mẫu 1 chạm; bật **Yêu cầu bắt buộc dừng/tắt** để khóa bảng nhắc cho đến khi bé tắt ứng dụng giải trí.
  3. **Khóa máy / Mở khóa:** Khóa tạm màn hình ngay lập tức hoặc mở khóa từ xa.
  4. **Tắt máy:** Hẹn tắt máy đếm ngược **60 giây** (để bé lưu bài) hoặc **10 giây**, kèm nút **Hủy tắt máy** bất kỳ lúc nào.
- **Xóa hoặc đổi tên máy dư thừa (2 cách):**
  - Bấm nút **3 chấm (`⋮`)** góc trên phải thẻ → chọn *Đổi tên máy* hoặc *Xóa thiết bị này*.
  - Hoặc **nhấn giữ** vào thẻ bất kỳ để bật chế độ chọn nhiều máy → bấm **Chọn máy ngoại tuyến** → bấm biểu tượng **Thùng rác** để xóa sạch hàng loạt.

### 2. Màn hình Chi tiết thiết bị (`DeviceDetailScreen` — chạm vào thẻ máy)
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
- **Lịch Ngày thường & Cuối tuần:** Thiết lập riêng Hạn mức tổng ngày và Giờ giới nghiêm cho **Thứ 2 – Thứ 6** (mặc định 60p) và **Thứ 7 – Chủ nhật** (mặc định 120p, giới nghiêm `22:30 – 07:00`).

### 3. Tab 2 — Lịch sử chặn & Cảnh báo bảo mật (`BlockedLogsScreen`)
- Log được gom theo ngày (*Hôm nay*, *Hôm qua*...), hỗ trợ lọc theo tên máy và phân loại (*Người lớn*, *Cờ bạc*, *Lừa đảo*, *Cảnh báo bảo mật*).
- Các sự cố như mở công cụ gỡ cài đặt, chạy VPN/Proxy, chạy file `.exe`/`.msi`/script lạ từ `Downloads`/USB (`DownloadGuard`), mở trình duyệt VPN Opera/Opera GX hoặc tua giờ Windows hiện nền đỏ nổi bật.
- Với trang web học tập bị chặn nhầm, bấm **Cho phép trang này** để đưa vào danh sách ngoại lệ ngay lập tức.
- Kéo xuống để làm mới hoặc dùng menu `⋮` để **Xóa lịch sử cũ hơn 30 ngày**.

### 4. Tab 3 — Quản lý Game & Web (`RulesScreen`)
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
- **Bảo vệ nâng cao:**
  - Bật/tắt **Ép YouTube Restricted Mode**, **Chặn VPN & Proxy**, **Chặn trình duyệt VPN (Opera / Opera GX)**, **Chặn file `.exe`/`.msi` lạ từ Downloads & USB (`DownloadGuard`)**, và **Nhắc nghỉ mắt 20-20-20**.
  - Ở tầng hệ thống PC, `KidGuardService` tự động khóa chặt `firebase-admin.json` (chỉ `SYSTEM` & `Administrators`) qua **Named Pipe Proxy**, bịt lỗ hổng DoH / Ẩn danh / Guest trên **Chrome, Edge, Firefox, Brave, Cốc Cốc** và sửa bẫy tắt tiếng 45s.
- **Sao lưu & Khôi phục cấu hình (`.json`):**
  - Bấm **Xuất bản sao lưu** để chia sẻ tệp `kidguard_backup_YYYYMMDD.json` (hoặc tự động sao chép JSON vào Clipboard).
  - Bấm **Khôi phục từ tệp (`.json`)** hoặc **Hoặc dán nội dung JSON để khôi phục** để áp dụng lại bộ lọc, hạn mức và lịch Giờ học bài mà **không ghi đè mã PIN hay token FCM**.
- **Tự động cập nhật OTA an toàn kiểm tra `SHA256` (Mới v2.2.0):**
  - **Trên PC (`autoUpdatePc`):** Bật công tắc **"Tự động cập nhật PC Agent"** để `KidGuard.Service` định kỳ kiểm tra GitHub Releases, xác minh mã băm **`SHA256`** đối chiếu `SHA256SUMS.txt` và tự cài đè âm thầm (giữ nguyên toàn bộ cấu hình & khóa Firebase).
  - **Trên Android:** Bấm **"Kiểm tra cập nhật"** → khi có bản mới, ứng dụng tải APK ngay trong app kèm **thanh tiến trình `%`**, tự kiểm tra `SHA256` và mở trình cài đặt Android chỉ với 1 chạm.
- **Giới hạn mặc định toàn gia đình**, **Đổi mã PIN phụ huynh trên PC**, và **Chế độ kết nối (`self_hosted` / `cloud_shared`)**.

---

## Phần 4: Menu Khay Hệ thống PC & Cách Gỡ Cài Đặt An Toàn

Nhấp chuột phải vào biểu tượng chiếc khiên **KidGuard** cạnh đồng hồ Windows (góc dưới phải màn hình):
- **Trạng thái:** Xem thông số phiên chơi, hạn mức ngày, đồng bộ Firebase và chi tiết thiết bị.
- **Tạo mã QR ghép đôi (Mới v2.2.0):** Chọn tệp `google-services.json` để hiển thị mã QR ghép đôi tức thì với App Android (chỉ chứa 4 trường client công khai, tuyệt đối không chứa `private_key`).
- **Chế độ Bố/mẹ dùng máy (Cần PIN):** Bật nhanh 30/60/120 phút khi bố mẹ mượn máy tính của con.
- **Mở khóa bảo vệ để gỡ/bảo trì (Cần PIN):** Nhập đúng mã PIN phụ huynh để mở khóa lá chắn trong **15 phút** (cho phép thoát ứng dụng hoặc chạy **Gỡ cài đặt KidGuard**; mọi nỗ lực dùng *Your Uninstaller!* hay gỡ từ Settings khi chưa mở khóa đều bị chặn).
- Khi gỡ cài đặt hợp lệ, hệ thống tự động **trả DNS IPv4/IPv6 về DHCP** và xóa sạch khóa Registry chính sách trình duyệt để máy luôn có Internet bình thường.

---

## Phần 5: Khắc phục sự cố thường gặp

| Tình huống | Cách xử lý |
|---|---|
| App Android báo *"chọn nhầm tệp firebase-admin.json"* | Bạn đã chọn nhầm tệp của máy tính PC (`firebase-adminsdk`). Trên điện thoại Android hãy chọn tệp **`google-services.json`** tải ở tab **Project settings → General → Your apps (Android)**. |
| Đăng nhập Android báo lỗi hoặc không tải được dữ liệu | Kiểm tra lại ở Firebase Console đã bật **Authentication (Email/Password)**, đã tạo **Firestore Database**, và đã **Publish** nội dung [`firestore.rules`](../firestore.rules) chưa. |
| Kiểm tra lý do lỗi khởi động Tray trên PC | Xem nhật ký tại `C:\ProgramData\KidGuard\tray_startup.log`. |
| Mất mạng sau khi tắt nóng máy lúc đang bảo trì | Chạy tệp `tools\Restore-DNS.bat` với quyền Administrator để khôi phục DNS DHCP và xóa các chính sách trình duyệt (Chrome, Edge, Brave, Cốc Cốc, Firefox) ngay lập tức. |
| Muốn chuyển dữ liệu sang máy tính mới mà không bị trùng thẻ máy | Xóa thẻ máy cũ bằng nút 3 chấm hoặc nhấn giữ trên App Android (máy cũ tự ngắt kết nối). |
