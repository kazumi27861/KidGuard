# 📘 Hướng dẫn sử dụng KidGuard (Tiếng Việt)

[🇬🇧 English Guide](USER_GUIDE_EN.md) | [🏠 Trang chủ](../README.md) | [🌐 Web App iPhone/iPad](https://kidguard.pages.dev) | [🛡️ Bảo mật](../SECURITY.md) | [❓ Câu hỏi thường gặp](FAQ.md) | [📊 So sánh](COMPARISON.md) | [📡 Chặn DNS Router](ROUTER_SETUP.md) | [🔐 Xác minh bản cài](REPRODUCIBLE_BUILDS.md)

> **Phiên bản:** PC Agent `v3.2.7` | Android App `v3.2.7+19` | Web App PWA `v3.2.7`  
> **Chế độ kết nối:** **Cloud Gia Đình** *(Mặc định — không cần file cấu hình)* | **Tự chủ Firebase riêng** *(Nâng cao)*

---

## Mục lục nhanh

- [Phần 1: Cài đặt nhanh trong 30 giây (Mặc định — Cloud Gia Đình)](#phần-1-cài-đặt-nhanh-trong-30-giây-mặc-định--cloud-gia-đình)
- [Phần 2: Hướng dẫn sử dụng 4 Tab điều khiển & Khay hệ thống PC](#phần-2-hướng-dẫn-sử-dụng-4-tab-điều-khiển--khay-hệ-thống-pc)
- [Phần 3: Xử lý cảnh báo cài đặt & Xác minh an toàn tệp](#phần-3-xử-lý-cảnh-báo-cài-đặt--xác-minh-an-toàn-tệp)
- [Phần 4: Chế độ Nâng cao — Tự chủ Firebase riêng](#phần-4-chế-độ-nâng-cao--tự-chủ-firebase-riêng)
- [Phần 5: Khắc phục sự cố thường gặp](#phần-5-khắc-phục-sự-cố-thường-gặp)

### So sánh nhanh 2 chế độ kết nối

| Chế độ | Cần chuẩn bị gì | Thời gian cài | Phù hợp với |
|---|---|---|---|
| ☁️ **Cloud Gia Đình (Mặc định)** | Chỉ cần Email & Mật khẩu của bố/mẹ (không cần file JSON) | **~30 giây** | Hầu hết các gia đình muốn cài nhanh, dùng ngay |
| 🔧 **Tự chủ Firebase riêng (Nâng cao)** | 1 dự án Firebase miễn phí riêng + `firebase-admin.json` + `google-services.json` | **~5 phút** | Gia đình muốn tự quản lý 100% dữ liệu riêng |

**Tệp & đường dẫn tải chính thức:**
- 💻 **Máy tính Windows 10/11 (của con):** `KidGuard_Setup_Public_v3.2.7.exe` tại https://github.com/kazumi27861/KidGuard/releases/latest
- 📱 **Điện thoại Android (của bố/mẹ):** `KidGuard-Parent-Public-v3.2.7-arm64.apk` (~28.5 MB, máy 64-bit đời mới) hoặc `KidGuard-Parent-Public-v3.2.7-universal.apk` tại https://github.com/kazumi27861/KidGuard/releases/latest
- 🌐 **iPhone / iPad / Trình duyệt máy tính:** mở trực tiếp https://kidguard.pages.dev bằng **Safari**

> [!NOTE]
> Bản phát hành chính thức đã được kết nối sẵn **cấu hình Cloud mặc định** và dịch vụ gửi thông báo đẩy miễn phí — tải về là đăng ký và dùng ngay. Nếu một ngày lượng người dùng tăng đột biến chạm trần miễn phí trong ngày của gói Cloud dùng chung, bố/mẹ chỉ cần vào **Tab 4 (Cài đặt)** bấm **Chuyển chế độ Cloud / Tự chủ** sang **Phần 4** để dùng hoàn toàn độc lập (**khuyến nghị Tự chủ Firebase riêng** nếu gia đình dùng thường xuyên/cộng đồng vì mỗi gia đình được cấp riêng hạn mức miễn phí **50.000 lượt đọc / 20.000 lượt ghi mỗi ngày**). *(Nếu bạn tự triển khai máy chủ riêng, xem [CLOUD_DEPLOY_GUIDE_VI.md](CLOUD_DEPLOY_GUIDE_VI.md).)*

---

## Phần 1: Cài đặt nhanh trong 30 giây (Mặc định — Cloud Gia Đình)

### Bước 1 — Cài trên máy tính Windows 10/11 của con (`KidGuard_Setup_Public.exe`)
1. Tải **`KidGuard_Setup_Public.exe`** từ https://github.com/kazumi27861/KidGuard/releases/latest rồi nhấp đúp để cài đặt. *(Nếu Windows hiện cảnh báo nhà phát hành mới, xem cách bấm tiếp ở [Phần 3](#phần-3-xử-lý-cảnh-báo-cài-đặt--xác-minh-an-toàn-tệp).)*
2. Trình cài đặt chạy 1 chạm **không đòi bất kỳ file cấu hình nào**, tự động bật dịch vụ bảo vệ nền và hiển thị biểu tượng chiếc khiên KidGuard dưới khay hệ thống (góc dưới bên phải màn hình, cạnh đồng hồ).
3. Khay hệ thống sẽ hiện thông báo: **"KidGuard đã sẵn sàng — hãy đăng nhập tài khoản phụ huynh"**.

### Bước 2 — Cài trên điện thoại Bố/Mẹ (Android hoặc iPhone/iPad)

#### Nếu dùng điện thoại Android
1. Tải và cài **`KidGuard-Parent-Public.apk`** từ https://github.com/kazumi27861/KidGuard/releases/latest *(Android 6.0 trở lên; bật cho phép cài từ nguồn này khi được hỏi)*.
2. Mở ứng dụng **KidGuard Phụ Huynh**, giữ nguyên chế độ **Cloud gia đình (0 file JSON)**.
3. Chuyển sang mục **Tạo tài khoản mới**, nhập **Email phụ huynh** và **Mật khẩu** (ít nhất 6 ký tự), bấm **Tạo tài khoản** và chọn **Cho phép thông báo** khi Android hỏi.

#### Nếu dùng iPhone / iPad (iOS 16.4+ — Web App không cần App Store)
1. Mở trình duyệt **Safari** của Apple *(lưu ý: **không** dùng Chrome, Cốc Cốc hoặc trình duyệt mở bên trong Zalo/Facebook/Messenger)* và truy cập **https://kidguard.pages.dev**.
2. Bấm nút **Chia sẻ** (biểu tượng hình vuông có mũi tên hướng lên ở thanh dưới cùng) → chọn **Thêm vào Màn hình chính** → bấm **Thêm**.
3. Thoát Safari và **luôn mở KidGuard từ biểu tượng mới trên Màn hình chính** để chạy toàn màn hình và nhận được thông báo đẩy.
4. Giữ chế độ **Cloud gia đình (0 file JSON)** → **Tạo tài khoản mới** (hoặc **Đăng nhập** nếu đã tạo trên máy khác).
5. Vào **Tab 4 (Cài đặt)** → bật **Thông báo đẩy (Web Push)** và chọn **Cho phép**; có thể bật thêm **Khóa Web App bằng mã PIN 4 số** riêng trên trình duyệt này (khóa tự bật lại khi rời ứng dụng hơn 60 giây).

**Xử lý nhanh 3 lỗi thường gặp trên iPhone:**

| Tình huống trên iPhone | Cách xử lý |
|---|---|
| Không thấy nút bật thông báo đẩy hoặc báo không hỗ trợ | Bạn đang mở trong tab Safari thường, Chrome hoặc trình duyệt Zalo/Facebook. Hãy mở bằng **Safari**, ghim ra **Màn hình chính**, rồi mở lại từ biểu tượng ngoài Màn hình chính. |
| Lỡ bấm *Không cho phép* thông báo | Vào **Cài đặt iPhone → Thông báo → KidGuard** → bật **Cho phép thông báo**, sau đó vào **Tab 4** bấm đồng bộ lại. |
| Báo lỗi tên miền chưa được phép khi tự triển khai | Chỉ gặp khi dùng máy chủ riêng: thêm tên miền Web App vào danh sách *Authorized domains* trong bảng quản trị Firebase. |

### Bước 3 — Liên kết máy tính & Thiết lập an toàn ban đầu
1. Trên máy tính của con, tại cửa sổ **Liên kết thiết bị KidGuard** *(hoặc nhấp chuột phải vào biểu tượng khiên dưới khay hệ thống → **Đăng nhập / Liên kết tài khoản**)*:
   - Chọn **Dùng ngay — 0 file JSON** → nhập đúng **Email & Mật khẩu** vừa tạo trên điện thoại → bấm **Đăng nhập** *(có sẵn nút **Quên mật khẩu?** để đặt lại qua email)*.
2. Chọn **Đăng ký máy tính mới** (đặt tên dễ nhớ như `PC Phong Hoc - Be Minh` và giữ tùy chọn cố định theo phần cứng để không sinh máy trùng khi cài lại Windows) → bấm **Lưu & Kích hoạt**.
3. **Hoàn tất!** Máy tính tự kiểm tra lệnh khóa / duyệt xin phép / cài đặt mới mỗi **10 giây** ở chế độ Cloud Gia Đình và gửi cập nhật thời gian sử dụng mỗi **15 giây** (kèm cảnh báo tức thì ngay khi đổi ứng dụng, đổi trạng thái hoặc phát hiện truy cập bị chặn). Từ `v3.2.2`, PC còn tự đếm riêng các trang video ngắn (**Facebook Reels**, **Facebook Watch**, **Instagram Reels**, **TikTok**, **YouTube Shorts**) bằng cách kiểm tra URL thanh địa chỉ **chỉ trong RAM** mà không tính nhầm Facebook bảng tin, nhóm hay chat học tập.

- **Dùng song song 2 điện thoại (Bố và Mẹ):** Bố dùng Android còn Mẹ dùng iPhone (hoặc cả hai dùng cùng hệ điều hành) chỉ cần đăng nhập **chung 1 tài khoản Email & Mật khẩu**, sau đó vào **Tab 4 (Cài đặt)** đặt vai trò **Bố** / **Mẹ** để biết ai vừa duyệt giờ.
- **Phân biệt rõ 2 loại mã khóa để không nhầm:**
  1. **Mã PIN phụ huynh trên PC (tự đặt 4–6 số riêng):** Dùng để mở *Chế độ Bố/mẹ dùng máy* hoặc *Mở khóa bảo vệ để gỡ/bảo trì* ngay trên máy tính. Thiết lập ngay mã PIN riêng khó đoán ở **Tab 4** (hệ thống từ chối mã yếu khi tạo mới), hoặc bật tùy chọn **Chỉ dùng mã 1 lần TOTP 6 số** để chống con nhìn trộm.
  2. **Khóa ứng dụng trên điện thoại:** Dùng **Vân tay / Khuôn mặt / PIN riêng của điện thoại** (trên iPhone PWA là mã PIN 4 số riêng trên trình duyệt) để con không tự bấm cho thêm giờ nếu cầm điện thoại của bố/mẹ.
- **Mẹo bảo mật Windows rất nên làm:** Nên tạo một **tài khoản Windows Standard User (người dùng thường)** riêng cho con và giữ mật khẩu cho tài khoản **Administrator** của bố/mẹ. Khi con không có quyền quản trị máy tính, khả năng chống lách và chống gỡ cài đặt sẽ đạt mức cao nhất.

---

## Phần 2: Hướng dẫn sử dụng 4 Tab điều khiển & Khay hệ thống PC

### Tab 1 — Tổng quan thiết bị
- **Thẻ tổng quan đầu trang:** Cho biết nhanh số máy đang trực tuyến, lượt chặn hôm nay và tổng thời gian giải trí trong ngày.
- **Sắp xếp & duyệt 1 chạm:** Máy đang bật luôn nằm trên đầu, hiển thị nhãn rõ khi đang trong **Giờ học bài** hoặc **Chế độ Mùa thi**. Khi con bấm xin thêm giờ, xin chạy một tệp vừa tải về hoặc xin mở trang học tập bị chặn nhầm, thẻ duyệt hiện ngay tại đây với 3 lựa chọn: **Cho phép 1 lần (15 phút)**, **Luôn cho phép** (với tệp tải về sẽ ghim đúng dấu vân tay SHA-256 — nếu tệp bị sửa đổi sẽ tự động chặn lại) hoặc **Từ chối**.
- **Nút Chìa khóa trên góc trên:** Xem nhanh **mã truy cập 1 lần TOTP 6 số** (đổi mỗi 15 phút, dùng được cả khi điện thoại mất mạng).
- **4 nút thao tác nhanh ngay dưới mỗi thẻ máy:**
  1. **Thêm giờ:** Chọn nhanh `5–60 phút` hoặc tự nhập kèm lời nhắn; có thể trừ trực tiếp vào **Ngân hàng phút thưởng**.
  2. **Nhắn tin:** Hiện lời nhắn nổi giữa màn hình máy tính (có câu mẫu 1 chạm và tùy chọn bắt buộc đóng ứng dụng giải trí).
  3. **Khóa máy / Mở khóa:** Khóa hoặc mở màn hình máy tính của con ngay lập tức.
  4. **Tắt máy:** Hẹn đếm ngược **60 giây** (để con kịp lưu bài) hoặc **10 giây**, kèm nút **Hủy hẹn tắt máy** bất kỳ lúc nào.
- **Dọn thẻ máy cũ không còn kết nối (3 cách):** Dùng menu **3 chấm (`⋮`)** trên thanh tiêu đề để **Xóa các máy cũ không còn kết nối** (có thể chọn xóa kèm lịch sử của máy đó), bấm **3 chấm (`⋮`)** góc từng thẻ để đổi tên/xóa lẻ, hoặc **nhấn giữ** vào một thẻ để chọn xóa hàng loạt.

### Màn hình Chi tiết thiết bị (chạm vào thẻ máy)
Chia gọn thành 3 mục (*Điều khiển*, *Thống kê*, *Lịch & Giới hạn*):
- **Giờ học bài & Lịch học lặp theo tuần:** Bật nhanh `30 / 45 / 60 / 90 phút` hoặc tạo lịch tự động theo thứ (Thứ 2 – Chủ nhật) để máy tính tự chuyển sang chế độ học tập đúng giờ.
- **YouTube học tập trong Giờ học bài:** Cho phép xem video bài giảng khớp từ khóa học tập mà không trừ hạn mức chơi; video giải trí sẽ tự đóng tab sau vài giây.
- **Tổng kết tuần tự động:** Tối Chủ nhật từ **20:00**, tự động tổng hợp thời gian dùng máy, ứng dụng dùng nhiều nhất và số lần chặn thành **thẻ tổng kết tuần** kèm thông báo đẩy.
- **Chế độ Bố/mẹ dùng máy:** Chọn `30 / 60 / 120 phút` (hoặc tắt ngay) khi bố/mẹ mượn máy để không bị đếm giờ, tắt nhắc nhở và tạm mở các bộ lọc nâng cao.
- **Ngân hàng phút thưởng:** Cộng nhanh `+15p Xong bài tập`, `+15p Đọc sách`, `+10p Việc nhà` hoặc tự nhập (không bao giờ bị âm).
- **Biểu đồ hôm nay & 7 ngày:** Xem phân bổ theo từng ứng dụng hôm nay và xu hướng 7 ngày gần nhất.
- **Chế độ Mùa thi — Chỉ cho phép trang học tập:** Chặn toàn bộ trang web khác và chỉ mở danh sách trang học tập do bố/mẹ duyệt. *(Lưu ý: nút Cắt mạng tạm thời / Pause Internet không còn hiển thị trên giao diện vì không tương thích ổn định với mọi máy mạng LAN — hãy dùng **Chế độ Mùa thi** hoặc **Khóa máy** khi cần.)*
- **Ngoại lệ "Chỉ hôm nay thôi":** Nới thêm giờ chơi, lùi giờ đi ngủ hoặc tạm tắt giờ giới nghiêm **duy nhất hôm nay** (tự động hết hạn sau `00:00`).
- **Hạn mức riêng từng ứng dụng:** Đặt giới hạn phút/ngày riêng cho từng game (nhắc trước 5 phút & 1 phút; hết giờ chỉ đóng **đúng ứng dụng đó** để con vẫn dùng máy học bài).
- **Lịch Ngày thường & Cuối tuần:** Chỉnh riêng hạn mức tổng ngày và giờ giới nghiêm cho Thứ 2–Thứ 6 (mặc định 60 phút) và Thứ 7–Chủ nhật (mặc định 120 phút, giới nghiêm `22:30 – 07:00`).

### Tab 2 — Lịch sử chặn & Cảnh báo bảo mật
- Gom lịch sử theo ngày (*Hôm nay*, *Hôm qua*...), lọc nhanh theo máy và loại (*Người lớn*, *Cờ bạc*, *Lừa đảo*, *Cảnh báo bảo mật*).
- Các cảnh báo như cố gỡ ứng dụng, mở VPN/Proxy, chạy tệp lạ từ Downloads/USB, mở trình duyệt VPN Opera hoặc chỉnh sai đồng hồ Windows được tô **nền đỏ nổi bật**.
- Nếu một trang học tập bị chặn nhầm, bấm **Cho phép trang này** để mở lại ngay.
- Kéo xuống để làm mới; mở menu **3 chấm (`⋮`)** ở góc trên để xóa lịch sử máy cũ không còn kết nối, xóa lịch sử cũ hơn 30 ngày hoặc xóa toàn bộ mục đang lọc.

### Tab 3 — Quản lý Game & Web
Được chia thành 3 thẻ ngang gọn gàng (*Chặn nhanh* • *Từ khóa lọc web* • *Ứng dụng & Học tập*):
- **Chặn nhanh:** Bật/tắt tức thì 7 dịch vụ (**TikTok, Roblox, Discord, Steam, Twitch, Facebook, AI Chat**).
- **Từ khóa lọc web:** Quản lý các nhóm quy tắc lọc dễ tìm kiếm gồm từ khóa chặn tên miền, từ khóa tiêu đề web (tự động đóng tab khi tiêu đề trang chứa từ khóa xấu), ngoại lệ tên miền cho phép, ngoại lệ tiêu đề trang học tập, và tên miền chặn riêng.
- **Ứng dụng & Học tập:** Cấu hình **Ứng dụng học tập luôn cho phép**, **Trang học tập Mùa thi** (đều có nút khôi phục mặc định), **từ khóa YouTube học tập**, và danh sách **game PC theo dõi**.

### Tab 4 — Cài đặt
Được chia thành 4 thẻ ngang rõ ràng (*Tài khoản* • *Bảo mật* • *Hạn mức & Sao lưu* • *Hệ thống*):
- **Tài khoản:** Vai trò thiết bị này (*Bố / Mẹ / Tùy chỉnh*), chế độ kết nối hiện tại (chuyển đổi qua lại giữa Cloud / Tự chủ), và đồng bộ lại thông báo đẩy khi cần.
- **Bảo mật:** Khóa ứng dụng bằng Vân tay / PIN, **Mã truy cập 1 lần TOTP 6 số** (đổi mỗi 15 phút, hoạt động cả khi mất mạng; có công tắc **Chỉ dùng mã 1 lần trên PC (Tắt PIN tĩnh)**), **Đổi mã PIN phụ huynh trên PC**, **Bảo vệ nâng cao** (ép **SafeSearch** Google/Bing/DuckDuckGo, **YouTube Restricted Mode**, **Chặn VPN & Proxy**, **Chặn trình duyệt VPN Opera / Opera GX**, **Chặn tệp `.exe`/`.msi` lạ từ Downloads & USB**, **Nhắc nghỉ mắt 20-20-20**), và **Tính năng thử nghiệm (Mặc định tắt)** — xem [AGREEMENT_MODE.md](AGREEMENT_MODE.md):
  - **Chế độ đồng hành mềm (Audit-only):** Chỉ ghi nhận sự kiện cục bộ và gửi cảnh báo thay vì chặn cứng.
  - **Agreement Mode (Thỏa thuận với con):** Hiện mục *Thỏa thuận & Quy định của con* trong cửa sổ Trạng thái trên PC để con xem rõ quy định và gửi đề xuất điều chỉnh cho bố/mẹ (chống gửi lặp 15 phút).
- **Hạn mức & Sao lưu:** **Giới hạn chung gia đình** và **Sao lưu & Khôi phục cấu hình (`.json`)** (xuất và nhập lại bộ lọc, hạn mức, lịch học nhanh chóng mà **không bao giờ xuất hay ghi đè mã PIN, khóa TOTP hay mã thông báo đẩy**).
- **Hệ thống:** **Giao diện Sáng / Tối**, và **Tự động cập nhật có kiểm tra an toàn SHA-256** (bật/tắt tự cập nhật ngầm cho PC và bấm kiểm tra/tải bản APK mới trực tiếp trong ứng dụng Android).
*(Trên Windows, hệ thống tự động chống chế độ Ẩn danh/Guest trên Chrome, Edge, Firefox, Brave, Cốc Cốc và chống tình trạng trình duyệt bị tự tắt tiếng để lách bộ đếm giờ.)*

### Menu Khay hệ thống PC & Cách gỡ cài đặt an toàn
Nhấp chuột phải vào biểu tượng chiếc khiên **KidGuard** cạnh đồng hồ Windows:
- **Đăng nhập / Liên kết tài khoản:** Đổi tài khoản gia đình, chuyển chế độ Cloud / Tự chủ, hoặc liên kết lại máy cũ.
- **Trạng thái:** Xem toàn bộ thông tin kết nối, thời gian chơi trong ngày, giờ giới nghiêm, trạng thái Giờ học bài / Mùa thi (và khối **Thỏa thuận & Quy định của con** khi bố/mẹ bật tính năng thử nghiệm).
- **Xin bố/mẹ mở trang web vừa bị chặn:** Con gửi yêu cầu mở nhanh trang học tập vừa bị chặn trong 5 phút gần nhất.
- **Tạo mã QR ghép đôi:** Tạo mã QR chỉ chứa thông tin kết nối công khai để điện thoại quét trong 2 giây (dùng cho chế độ Tự chủ).
- **Chế độ Bố/mẹ dùng máy (Cần PIN / Mã 1 lần):** Bật nhanh `30 / 60 / 120 phút`.
- **Mở khóa bảo vệ để gỡ/bảo trì (Cần PIN / Mã 1 lần — BẮT BUỘC trước khi gỡ hoặc cài đè):** Từ `v3.2.0`, KidGuard bảo vệ dịch vụ và tiến trình ở mức quyền `SYSTEM` (`UserSessionTrayLauncher`, khóa Service/Process DACL và `KidGuardSystemWatchdog` 2 phút), nên ngay cả tài khoản Administrator cũng bị Windows chặn **Stop / End Task / Gỡ cài đặt / Cài đè** (lỗi `Access is denied`) khi lá chắn đang khóa. Để gỡ hoặc cài lại thủ công, bố/mẹ **bắt buộc** bấm mục này để mở khóa an toàn trong **15 phút** trước khi chạy trình cài đặt/gỡ cài đặt. Khi cài đặt mới, bộ cài **không tự ý sửa IP/DNS tĩnh** của card mạng hệ thống; khi gỡ hợp lệ, KidGuard tự động xóa tác vụ dự phòng và xóa các thiết lập trình duyệt. *(Lưu ý: `KidGuard.Tray` không còn nằm trong mục **Startup Apps** của Windows vì được dịch vụ nền tự khởi chạy trực tiếp.)*

---

## Phần 3: Xử lý cảnh báo cài đặt & Xác minh an toàn tệp

**KidGuard** là phần mềm **miễn phí phi thương mại, công khai 100% mã nguồn trên cả 4 thành phần (Source-Available Non-Commercial)** theo giấy phép [`LICENSE`](../LICENSE) — không phải giấy phép thương mại nên dự án không mua chứng chỉ chữ ký số doanh nghiệp đắt đỏ. Vì vậy Windows hoặc Android có thể hiện cảnh báo nhà phát hành mới ở lần cài đầu:

- **Windows 10/11 (SmartScreen):** Bấm **More info** (*Thông tin thêm*) → bấm **Run anyway** (*Vẫn chạy*).
- **Android (Play Protect):** Bật cho phép cài đặt từ nguồn này; nếu Google Play Protect nhắc kiểm tra, bấm **Chi tiết thêm** → **Vẫn cài đặt**.
- **Tự kiểm tra tệp bằng `SHA256SUMS.txt` (Khuyến nghị):** Tải `SHA256SUMS.txt` từ https://github.com/kazumi27861/KidGuard/releases/latest, mở **PowerShell** tại thư mục chứa tệp vừa tải và chạy:
  ```powershell
  Get-FileHash .\KidGuard_Setup_Public.exe -Algorithm SHA256
  Get-FileHash .\KidGuard-Parent-Public.apk -Algorithm SHA256
  ```
  Đối chiếu chuỗi 64 ký tự (không phân biệt hoa/thường) với `SHA256SUMS.txt`. Nếu khớp hoàn toàn, tệp cài đặt là bản gốc chưa từng bị chỉnh sửa.
- **Kiểm chứng nâng cao:** Mọi bản phát hành còn đính kèm chữ ký **Sigstore Cosign** (`*.sigstore.json`) và manifest **Reproducible Build** để cộng đồng tự kiểm chứng. Xem chi tiết tại [Bảo mật (SECURITY.md)](../SECURITY.md) và [Xác minh bản dựng (REPRODUCIBLE_BUILDS.md)](REPRODUCIBLE_BUILDS.md).

---

## Phần 4: Chế độ Nâng cao — Tự chủ Firebase riêng

<details>
<summary><b>🔧 Mở hướng dẫn chi tiết thiết lập Tự chủ Firebase riêng (Self-hosted)</b></summary>

Dành cho gia đình muốn tự sở hữu 100% cơ sở dữ liệu trên tài khoản Google cá nhân (vẫn hoàn toàn miễn phí trên gói Firebase Spark).

### Bước 0: Tạo 1 dự án Firebase miễn phí & Tải 2 tệp JSON
1. Truy cập https://console.firebase.google.com/ → **Add project** → đặt tên (ví dụ `kidguard-gia-dinh`) → **Create project**.
2. **Bật đăng nhập:** Vào **Build → Authentication → Get started → Sign-in method** → bật **Email/Password** → sang **Users → Add user** tạo tài khoản Email & Mật khẩu cho bố/mẹ.
3. **Tạo cơ sở dữ liệu:** Vào **Build → Firestore Database → Create database** → chọn vùng `asia-southeast1` (Singapore) → **Start in production mode** → **Create**.
4. **Áp dụng quy tắc bảo mật:** Vào tab **Rules**, dán toàn bộ nội dung tệp [`firestore.rules`](../firestore.rules) rồi bấm **Publish**.
5. **Tải `firebase-admin.json` (dành cho PC):** Bánh răng **(⚙️) → Project settings → Service accounts → Generate new private key**. Giữ kín tệp này cho gia đình, tuyệt đối không chia sẻ lên mạng.
6. **Tải `google-services.json` (dành cho Android):** Vẫn trong **Project settings (⚙️) → General → Your apps** → chọn biểu tượng **Android** → nhập chính xác `com.kidguard.parent` → **Register app** → **Download `google-services.json`**.

### Bước 1: Cài đặt & Liên kết trên PC
1. Đặt `firebase-admin.json` cạnh `KidGuard_Setup_Public.exe` rồi chạy cài đặt, **hoặc** cài trước rồi mở cửa sổ **Liên kết thiết bị** → chọn tab **Chế độ nâng cao: Dùng Firebase riêng** → bấm **Chọn tệp...** để nạp `firebase-admin.json`.
2. Nhập mã PIN phụ huynh đã thiết lập, chọn **Đăng ký máy tính mới** (hoặc thay thế máy đã có) → **Lưu & Kích hoạt**.
3. *Triển khai ngầm nhiều máy:* đặt `firebase-admin.json` cạnh bộ cài và chạy `pc-agent\installer\Cai-Dat-An-Hoan-Toan.bat` (hoặc `releases\PC\Cai-Dat-An-Hoan-Toan.bat`) với quyền Administrator.

### Bước 2: Kết nối Android (Mã QR 2 giây hoặc JSON)
1. Ở màn hình Đăng nhập Android, chọn **Chế độ nâng cao: Dùng Firebase riêng (QR / JSON)** *(hoặc chuyển từ Tab 4)*.
2. Chọn 1 trong 3 cách:
   - **Quét mã QR từ PC (Khuyên dùng):** Trên PC nhấp chuột phải biểu tượng khiên → **Tạo mã QR ghép đôi** → chọn `google-services.json` → đưa điện thoại quét trong 2 giây *(mã QR chỉ chứa 4 thông tin kết nối công khai, không bao giờ chứa khóa bí mật)*.
   - **Chọn tệp `google-services.json`** trực tiếp trên điện thoại.
   - **Dán nội dung JSON**.
3. Đăng nhập Email & Mật khẩu đã tạo ở Bước 0 và cấp quyền thông báo.

### Lưu ý khi bật Thông báo đẩy Web Push trên iPhone ở chế độ Tự chủ
Mã QR từ PC và tệp `google-services.json` của Android chỉ chứa 4 thông tin kết nối cơ bản (đủ để theo dõi, duyệt giờ, xem lịch sử và chỉnh quy tắc). Nếu muốn nhận thông báo đẩy trên iPhone khi dùng chế độ Tự chủ, hãy tạo thêm **Web App** và **Web Push certificate (`VAPID Key`)** trong Firebase Console của gia đình, dán vào ô **Web Push VAPID Key** ở Tab 4 / màn hình cấu hình riêng, và thêm tên miền Web App vào *Authorized domains*.

</details>

---

## Phần 5: Khắc phục sự cố thường gặp

| Tình huống | Cách xử lý |
|---|---|
| Báo *"Chưa cấu hình Cloud mặc định"* | Bạn đang dùng bản tự biên dịch chưa gắn cấu hình Cloud dùng chung. Hãy chuyển sang **Chế độ Nâng cao: Tự chủ Firebase riêng** (Phần 4) hoặc xem [CLOUD_DEPLOY_GUIDE_VI.md](CLOUD_DEPLOY_GUIDE_VI.md). |
| PC đã cài xong nhưng chưa hiện trên điện thoại | Kiểm tra cả PC và điện thoại đã đăng nhập **cùng 1 Email & Mật khẩu** và đã bấm **Lưu & Kích hoạt** trên PC chưa. |
| Không nhận được thông báo đẩy ở chế độ Cloud | Vào **Tab 4 (Cài đặt)** chạm mục trạng thái thông báo đẩy để đồng bộ lại; nếu tự triển khai máy chủ, xem [cloud-relay/DEPLOY_VI.md](../cloud-relay/DEPLOY_VI.md). |
| Điện thoại báo *"KHÔNG nạp hoặc quét tệp `firebase-admin.json`"* | Bạn đã chọn nhầm tệp dành cho máy tính PC. Trên điện thoại, hãy chọn **`google-services.json`** hoặc quét mã QR từ PC. |
| Đăng nhập thất bại ở chế độ Tự chủ | Kiểm tra lại trên Firebase Console đã bật **Email/Password**, đã tạo **Firestore Database**, và đã **Publish** đúng tệp [`firestore.rules`](../firestore.rules). |
| Đăng nhập báo sai email/mật khẩu ở chế độ Cloud | Nếu mới dùng Cloud gia đình lần đầu (hoặc trước đây dùng Firebase riêng), hãy chuyển sang tab **Tạo tài khoản mới** hoặc chuyển sang **Chế độ Tự chủ Firebase riêng**. |
| Tab 1 báo lỗi kết nối thay vì hiện danh sách máy | Bấm nút **Thử lại** ngay trên thông báo lỗi ở Tab 1 (KidGuard tách riêng lỗi mạng/Firestore với trạng thái chưa có máy kết nối). |
| Cài đè `KidGuard-Parent-Public.apk` trên Android báo lỗi *"App not installed"* | Nếu máy từng cài bản debug hoặc bản ký khác khóa, hãy **gỡ bản KidGuard cũ** trên điện thoại rồi cài lại tệp APK mới. |
| Cài đè trên PC báo `DeleteFile failed; code 5 (Access is denied)` | Bấm **Cancel**, mở Khay hệ thống KidGuard → **Mở khóa bảo vệ để gỡ/bảo trì (15 phút)** → nhập PIN/TOTP rồi chạy lại bộ cài. |
| Cần xem nhật ký khi biểu tượng khay hệ thống không lên | Mở tệp `C:\ProgramData\KidGuard\tray_startup.log`. |
| Mất mạng sau khi tắt nóng máy lúc đang bảo trì | Chạy tệp **`tools\Restore-DNS.bat`** với quyền Administrator để trả DNS về tự động (DHCP) và dọn chính sách trình duyệt ngay lập tức. |
| Muốn dọn máy cũ sau khi cài lại Windows | Dùng menu **3 chấm (`⋮`)** hoặc **nhấn giữ** chọn xóa trên **Tab 1**. |

**Đọc thêm:** [Câu hỏi thường gặp (FAQ.md)](FAQ.md) · [Chặn DNS/DoH bổ sung ở Router (ROUTER_SETUP.md)](ROUTER_SETUP.md) · [Triển khai Web App riêng (DEPLOY_WEB_VI.md)](../web-app/DEPLOY_WEB_VI.md)
