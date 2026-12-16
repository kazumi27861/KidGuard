# 📘 Hướng dẫn sử dụng chi tiết KidGuard v2.0 (Tiếng Việt)

[🇬🇧 English User Guide](USER_GUIDE_EN.md) | [🏠 Trang chủ (README)](../README.md)

---

## Phần 1: Cài đặt trên Máy tính (Windows 10/11)

### Bước 0: Cách tự tạo tệp khóa `firebase-admin.json` trên Firebase Console
Nếu bạn chưa biết lấy tệp khóa cho máy tính ở đâu, hãy làm đúng theo từng bước dưới đây:
1. Mở https://console.firebase.google.com/ và chọn dự án Firebase của gia đình bạn *(nếu chưa bật **Build → Authentication → Sign-in method → Email/Password** và **Build → Firestore Database**, hãy bật 2 mục này trước)*.
2. Nhìn menu bên trái trên cùng, bấm **biểu tượng bánh răng (⚙️)** cạnh chữ **Project Overview** → chọn **Project settings** (*Cài đặt dự án*).
3. Bấm chọn tab **Service accounts** (*Tài khoản dịch vụ*) ở phía trên.
4. Tại mục **Firebase Admin SDK**, bấm nút **Generate new private key** → chọn **Generate key** để tải tệp JSON dạng `ten-du-an-firebase-adminsdk-xxxx.json` về máy.
5. *(Không bắt buộc)* Nếu muốn đổi tên thành `firebase-admin.json` trên Windows mà không thấy đuôi `.json`, chỉ gõ `firebase-admin` (tránh thành `firebase-admin.json.json`). Hoặc cứ giữ nguyên tên gốc trong thư mục **Downloads** / đặt cùng thư mục với `KidGuard_Setup_Public.exe`, bộ cài đều tự động tìm thấy!

### Các bước cài đặt trên PC
1. Chuẩn bị tệp **`firebase-admin.json`** (hoặc tệp `*firebase-adminsdk*.json` vừa tải ở Bước 0).
2. Đặt tệp `firebase-admin.json` vào cùng thư mục với **`KidGuard_Setup_Public.exe`** (hoặc để trong `Downloads` / `Desktop`).
3. Nhấp đúp **`KidGuard_Setup_Public.exe`** và chọn **Yes** khi Windows hỏi quyền Administrator:
   - Nếu trình cài đặt tìm thấy `firebase-admin.json` tự động, quá trình cài sẽ chạy hoàn toàn tự động trong vài giây.
   - Nếu chưa thấy, màn hình chọn tệp sẽ hiện ra: đặt tên máy hiển thị (ví dụ `PC Phong Hoc - Be Minh`) và bấm **Chọn tệp...** trỏ tới `firebase-admin.json`.
4. Sau khi cài xong, hệ thống tự động:
   - Khởi chạy dịch vụ bảo vệ nền **`KidGuardService`** (DNS Gia đình `127.0.0.1` & `[::1]`).
   - Khởi chạy ngay **`KidGuard.Tray.exe`** dưới khay hệ thống và đăng ký tự khởi động cùng Windows theo chuẩn `asInvoker`.
5. **Liên kết lần đầu:** Nếu máy tính chưa liên kết, cửa sổ đăng nhập Fluent Design sẽ mở ra để phụ huynh chọn **"Đăng ký máy tính mới"** hoặc **"Chọn thay thế máy đã có"** (tránh tạo máy rác khi cài lại Windows).

> **Lưu ý:** Để cài ngầm trên nhiều máy, đặt `firebase-admin.json` cạnh bộ cài và chạy `Cai-Dat-An-Hoan-Toan.bat`.

---

## Phần 2: Cài đặt & Mở khóa trên Điện thoại (Android)

1. Tải **`KidGuard-Parent.apk`** từ GitHub Actions / GitHub Releases về điện thoại Android (Android 6.0 trở lên, bật *Cho phép cài đặt từ nguồn này* khi được hỏi).
2. Mở **KidGuard Phụ Huynh**, đăng nhập bằng tài khoản Email & Mật khẩu đã tạo trong Firebase Authentication.
3. Khi mở lại app ở những lần sau, nếu đã bật **Khóa ứng dụng**, xác thực bằng **Vân tay / Khuôn mặt** hoặc bấm **Nhập mã PIN phụ huynh** (mã PIN mặc định ban đầu là **`1234`** — hãy đổi ngay ở Tab 4!).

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
- **Nút "Giờ học bài" (Focus Mode):** Chọn `30 / 45 / 60 / 90 phút` để tạm chặn YouTube, TikTok, Roblox và nhắc nhở khi mở game PC trong lúc học bài.
- **Nút "Bố/mẹ dùng máy" (Parent Mode):** Chọn `30 / 60 / 120 phút` (hoặc Tắt ngay) khi chính bố mẹ sử dụng máy để không bị đếm giờ, tắt cảnh báo và tạm mở VPN/YouTube Restricted.
- **Ngân hàng phút thưởng:** Cộng nhanh `+15p Xong bài tập`, `+15p Đọc sách`, `+10p Việc nhà` hoặc `+ / -` tùy chỉnh (an toàn giao dịch, không bao giờ âm).
- **Thống kê hôm nay & Biểu đồ 7 ngày:** Xem Donut phân bổ thời gian theo app hôm nay và biểu đồ cột xu hướng **7 ngày gần nhất** kèm so sánh trung bình tuần.
- **Lịch Ngày thường & Cuối tuần:** Thiết lập riêng Hạn mức tổng ngày và Giờ giới nghiêm cho **Thứ 2 – Thứ 6** (mặc định 60p) và **Thứ 7 – Chủ nhật** (mặc định 120p, giới nghiêm `22:30 – 07:00`).

### 3. Tab 2 — Lịch sử chặn & Cảnh báo bảo mật (`BlockedLogsScreen`)
- Log được gom theo ngày (*Hôm nay*, *Hôm qua*...), hỗ trợ lọc theo tên máy và phân loại (*Người lớn*, *Cờ bạc*, *Lừa đảo*, *Cảnh báo bảo mật*).
- Các sự cố như mở công cụ gỡ cài đặt, chạy VPN/Proxy hoặc tua giờ Windows hiện nền đỏ nổi bật.
- Với trang web học tập bị chặn nhầm, bấm **Cho phép trang này** để đưa vào danh sách ngoại lệ ngay lập tức.
- Kéo xuống để làm mới hoặc dùng menu `⋮` để **Xóa lịch sử cũ hơn 30 ngày**.

### 4. Tab 3 — Quản lý Game & Web (`RulesScreen`)
- Chia 4 nhóm rõ ràng: **Từ khóa chặn tên miền** (có thanh tìm kiếm và nút *Nạp lại từ khóa mặc định*), **Từ khóa tiêu đề web**, **Ngoại lệ (Cho phép)**, và **Tên miền chặn riêng & Game PC theo dõi**.

### 5. Tab 4 — Cài đặt (`SettingsScreen`)
- **Vai trò thiết bị này:** Chọn **Bố**, **Mẹ** hoặc tự đặt tên để phân biệt ai vừa duyệt giờ/khóa máy (`lastActionSummary`).
- **Giao diện Sáng / Tối (Dark Mode)** và **Khóa App bằng Vân tay / PIN**.
- **Bảo vệ nâng cao:** Bật/tắt **Ép YouTube Restricted Mode**, **Chặn VPN & Proxy**, và **Nhắc nghỉ mắt 20-20-20**.
- **Giới hạn mặc định toàn gia đình**, **Đổi mã PIN phụ huynh trên PC**, và **Kiểm tra cập nhật từ GitHub Releases**.

---

## Phần 4: Menu Khay Hệ thống PC & Cách Gỡ Cài Đặt An Toàn

Nhấp chuột phải vào biểu tượng chiếc khiên **KidGuard** cạnh đồng hồ Windows (góc dưới phải màn hình):
- **Trạng thái:** Xem thông số phiên chơi, hạn mức ngày, đồng bộ Firebase và chi tiết thiết bị.
- **Chế độ Bố/mẹ dùng máy (Cần PIN):** Bật nhanh 30/60/120 phút khi bố mẹ mượn máy tính của con.
- **Mở khóa bảo vệ để gỡ/bảo trì (Cần PIN):** Nhập đúng mã PIN phụ huynh để mở khóa lá chắn trong **15 phút** (cho phép thoát ứng dụng hoặc chạy **Gỡ cài đặt KidGuard**; mọi nỗ lực dùng *Your Uninstaller!* hay gỡ từ Settings khi chưa mở khóa đều bị chặn).
- Khi gỡ cài đặt hợp lệ, hệ thống tự động **trả DNS IPv4/IPv6 về DHCP** và xóa sạch khóa Registry chính sách trình duyệt để máy luôn có Internet bình thường.

---

## Phần 5: Khắc phục sự cố thường gặp

| Tình huống | Cách xử lý |
|---|---|
| Kiểm tra lý do lỗi khởi động Tray | Xem nhật ký tại `C:\ProgramData\KidGuard\tray_startup.log`. |
| Mất mạng sau khi tắt nóng máy lúc đang bảo trì | Chạy tệp `tools\Restore-DNS.bat` với quyền Administrator để khôi phục DNS DHCP ngay lập tức. |
| Muốn chuyển dữ liệu sang máy tính mới mà không bị trùng thẻ máy | Xóa thẻ máy cũ bằng nút 3 chấm hoặc nhấn giữ trên App Android (máy cũ tự ngắt kết nối). |
