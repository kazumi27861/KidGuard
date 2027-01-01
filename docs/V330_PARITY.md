# KidGuard v3.3.0 — Đồng bộ tính năng đa nền tảng (Phương án B)

> Bảng ánh xạ vị trí cũ -> mới, ma trận đồng nhất giữa **Android**, **Web PWA** và **Windows PC Agent**, phạm vi từng quy tắc và thứ tự ưu tiên khi nhiều chế độ chồng nhau.

---

## 1. Kiến trúc điều hướng 3 tab thống nhất (Android & Web PWA)

| Tab mới (v3.3.0) | Trước v3.3.0 | Chuyển hướng tương thích ngược |
|---|---|---|
| **1. Trang chủ** | Tổng quan / Trang chủ | Giữ nguyên tab mặc định `0` (`devices`). FCM / Web Push / deep link mở thẳng thẻ thiết bị hoặc thẻ yêu cầu chờ duyệt tương ứng. |
| **2. Bảo vệ** | Quy định / Quy tắc | Đổi nhãn `Quy định` -> `Bảo vệ` trên cả Android (`home_shell.dart`) và Web (`BottomNav.tsx`). Đường dẫn cũ trên Web (`?tab=logs`, `#logs`, `rules`) chuyển hướng đúng đích, không báo 404 hay mất lối vào nhật ký chặn. |
| **3. Cài đặt** | Cài đặt | Giữ nguyên vị trí tab cuối; tách rõ **Sao lưu cấu hình** và **Sao lưu lịch sử**; gom cấu hình kỹ thuật (Firebase/JSON/FCM/Chẩn đoán) vào mục **Nâng cao**. |

---

## 2. Bảng ánh xạ mọi thao tác cũ -> vị trí mới (khi bỏ tab `Điều khiển` ở Chi tiết PC)

Trước v3.3.0, màn hình **Chi tiết PC** có tab `Điều khiển` chứa 4 ô lớn lặp lại hoàn toàn các nút ngoài **Trang chủ**. Từ v3.3.0, Chi tiết PC chỉ còn đúng 2 tab: **Thống kê** (mặc định) và **Lịch trình**. Mọi thao tác cũ đều được giữ nguyên và ánh xạ gọn về một nơi duy nhất:

| Thao tác cũ | Vị trí mới trên Android & Web PWA (v3.3.0) | Ghi chú bảo toàn |
|---|---|---|
| **Thêm giờ** (4 ô lớn cũ) | Nút chính #1 trên thẻ PC tại **Trang chủ** -> mở bảng **Thêm giờ** 2 đích rõ ràng: **Dùng ngay** vs **Tăng hạn mức hôm nay** (`+5 / +15 / +30 / +60` phút hoặc nhập tay; tùy chọn trừ 1 lần từ số dư phút thưởng). | Nêu rõ phút trước/sau và tác động giờ ngủ. |
| **Nhắn tin cho con** | Nút chính #2 trên thẻ PC tại **Trang chủ**. | Giữ nguyên luồng gửi tin tức thời. |
| **Khóa / Mở khóa máy** | Nút chính #3 trên thẻ PC tại **Trang chủ**. | Trạng thái nút phản ánh đúng trạng thái xác nhận từ PC. |
| **Tắt máy / Hủy tắt máy** | Nút chính #4 trên thẻ PC tại **Trang chủ**. | Hộp thoại xác nhận hiển thị đúng tên PC, đếm ngược và nút **Hủy ngay** khi đang đếm. Chống gửi lệnh lặp và gắn `ExpiresAt` để máy offline không tự tắt khi mở lại sau đó. |
| **Chế độ Học tập / Mùa thi / Bố mẹ dùng máy / Tạm ngắt Internet** | Nút `⋮` trên thẻ PC -> Bảng accordion duy nhất -> nhóm **Chế độ sử dụng**. | Chỉ mở 1 nhóm tại một thời điểm, hiển thị rõ trạng thái đang bật, thời hạn và nút kết thúc về lịch gốc. |
| **Ngoại lệ giờ ngủ hôm nay / Miễn tối nay** | Nút `⋮` trên thẻ PC -> nhóm **Ngoại lệ hôm nay**. | Có xem trước và nút hủy ngoại lệ. |
| **Phút thưởng (xem số dư, cộng/trừ/đổi)** | Nút `⋮` trên thẻ PC -> dòng tóm tắt **Phút thưởng**. | Bỏ thẻ cam lớn lặp lại; giữ nguyên số dư và quy tắc thưởng cũ. |
| **Đặt lại bộ đếm phiên** | Nút `⋮` trên thẻ PC -> nhóm **Đặt lại bộ đếm**. | Reset bộ đếm phiên **không** xóa tổng lịch sử ngày. |
| **Đổi tên PC / Gỡ liên kết thiết bị** | Nút `⋮` trên thẻ PC -> nhóm **Quản lý thiết bị**. | Gỡ liên kết mặc định **`alsoDeleteLogs = false` / `deleteBlockedLogs = false`** để bảo toàn lịch sử. |
| **Duyệt tải tệp / Yêu cầu thêm giờ / Thỏa thuận gia đình** | Thẻ yêu cầu nổi ngay đầu **Trang chủ** (chỉ hiện khi có yêu cầu đang chờ, gắn đúng `deviceId` và mã yêu cầu). | Bấm thông báo đẩy mở đúng thẻ yêu cầu kể cả khi app khởi động lạnh. |
| **Mã ngoại tuyến (TOTP)** | Nút chìa khóa ở đầu **Trang chủ** (và trong **Cài đặt -> Bảo mật**). | Dùng chung 1 giao diện sau xác thực PIN/sinh trắc học; chỉ chạy bộ đếm khi hộp thoại đang mở; không hiện mã trên thông báo. |
| **Liên kết cũ trỏ tới `controls` / `?tab=logs`** | Tự chuyển hướng về đúng thiết bị tại **Trang chủ** hoặc mở đúng màn hình **Lịch sử chặn** trong **Bảo vệ**. | Tương thích bookmark và thông báo cũ. |

---

## 3. Ma trận đồng nhất đa nền tảng (Android vs Web PWA vs Windows PC)

| Nhóm tính năng | Android (`mobile-app/`) | Web PWA (`web-app/`) | Windows PC (`pc-agent/`) | Trạng thái đồng bộ |
|---|---|---|---|---|
| **3 tab chính (`Trang chủ`, `Bảo vệ`, `Cài đặt`)** | `home_shell.dart` | `BottomNav.tsx`, `App.tsx` | Không áp dụng (Tray + Status Window) | Đồng nhất |
| **Dòng trạng thái áp dụng thực tế (`X/Y máy đã áp dụng • Z máy chờ đồng bộ` / `Chưa xác nhận`)** | `devices_screen.dart` (`ConfigApplyState`) | `DevicesScreen.tsx` | `Worker.cs` + `FirebaseBridge.AcknowledgeAppliedConfigAsync` ghi `appliedConfigRevision` & `appliedConfigAt` | Đồng nhất (PC cũ hiển thị `Chưa xác nhận`) |
| **4 nút chính thẻ PC + bảng `⋮` accordion** | `devices_screen.dart`, `device_command_sheets.dart` | `DevicesScreen.tsx`, `DeviceCommandModals.tsx` | `App.xaml.cs` xử lý `commandId`, `expiresAt`, `ADD_TODAY_QUOTA` / `grantTarget` | Đồng nhất |
| **Chi tiết PC: `Thống kê` (mặc định) + `Lịch trình`** | `device_detail_screen.dart` (7 ngày, 30 ngày, tháng trước, chọn ngày; Top 5 + Xem thêm; chú thích 12 app cũ) | `DeviceDetailScreen.tsx` (cùng 4 khung thời gian, cùng mẫu số tỷ lệ & chú thích 12 app cũ) | `DurableDailyHistoryStore` + `DailyStatsManager` đồng bộ `dailyStats/{date}` | Đồng nhất |
| **Kế thừa lịch trình chung** | Banner trạng thái kế thừa/tùy chỉnh riêng + xem trước khi khôi phục mặc định | Banner trạng thái kế thừa/tùy chỉnh riêng + xem trước | `EffectivePolicy` giữ nguyên ngoại lệ từng máy | Đồng nhất |
| **Trang `Bảo vệ` (7 nhóm + Preset Cơ bản / Nghiêm ngặt / Tùy chỉnh + Hoàn tác)** | `rules_screen.dart` (`Áp dụng chung cho tất cả máy tính`) | `RulesScreen.tsx` (`Áp dụng chung cho tất cả máy tính`) | `Worker.cs` + `ActivityMonitor.cs` + `ServiceBlockCatalog.cs` | Đồng nhất |
| **Chế độ YouTube / Game / AI rõ ràng** | `youtubeMode` (`allow`/`educational_only`/`block`), `gameMode` (`allow`/`quota`/`block_list`), `aiMode` (`allow`/`block_in_study`/`block_in_exam`/`block_listed`) | Cùng 3 bộ chọn và giá trị chuỗi khớp 100% | `Worker.cs` (DNS block cho `youtubeMode=block`, `aiMode=block_listed`/học/thi) + `ActivityMonitor.cs` (lọc runtime theo chế độ) | Đồng nhất |
| **Sao lưu cấu hình vs Sao lưu lịch sử** | `settings_screen.dart` + `firestore_service.dart` | `SettingsScreen.tsx` + `firestoreService.ts` | `DurableDailyHistoryStore.ExportHistoryBackup` / `RestoreHistoryBackup` | Đồng nhất |
| **Hiển thị phiên bản động** | `v3.3.0` (tách `displayVersion` khỏi `+20`) | `v{__APP_VERSION__}` (`v3.3.0`, xóa sạch hardcode `v3.2.0`) | `KidGuardConstants.AppVersion = "3.3.0"` + gửi `pcVersion` lên Cloud | Đồng nhất (PC cũ hiện đúng phiên bản PC đó báo) |
| **Khác biệt nền tảng bắt buộc** | Sinh trắc học hệ thống, mở cài APK trực tiếp, nhận FCM nền Android | Chạy trên Safari iPhone & Desktop; cập nhật qua Service Worker an toàn (không xóa IndexedDB/đăng nhập); không có cài APK | Chạy Windows Service + Tray + DNS cục bộ | Có giải thích rõ trên giao diện |

---

## 4. Phạm vi quy tắc & Bảng ưu tiên khi nhiều chế độ chồng nhau

Mọi thay đổi trên tab **Bảo vệ** đều gắn nhãn rõ **"Áp dụng chung cho tất cả máy tính"** và tăng `configRevision` trên `GlobalConfig`. Chỉnh sửa quy định chung **không ghi đè** các máy đã bật lịch trình riêng (`hasCustomSchedule`).

### Thứ tự ưu tiên thực thi trên PC Agent (từ cao xuống thấp)
1. **Khóa máy khẩn cấp / Khóa thủ công từ phụ huynh** (`LOCK_NOW` / đang khóa) — luôn thắng mọi chế độ kể cả KidStudy.
2. **Giờ đi ngủ** (trừ khi phụ huynh cấp **Ngoại lệ hôm nay — Miễn tối nay** còn hiệu lực).
3. **Chế độ Bố mẹ dùng máy** (tạm miễn hạn mức/chặn trong đúng thời hạn xác thực; hết hạn tự tính lại theo cấu hình hiện hành, **không phục hồi bản cũ đè chỉnh sửa mới**).
4. **Phiên thi / Mùa thi** (`ExamAllowlistMode` hoặc `KidStudy EXAM_ACTIVE` trên bản INTERNAL) — chặn dịch vụ giải trí và AI bên ngoài theo danh sách hỗ trợ; các ngoại lệ phổ thông không vô hiệu hóa lớp bảo vệ thi.
5. **Chế độ Học tập (`FocusMode`) / Lịch học lặp** — chặn giải trí, mở ứng dụng học tập hợp lệ; nếu `aiMode == "block_study"` thì chặn AI bên ngoài trong suốt phiên học.
6. **Ngoại lệ hôm nay / Tăng hạn mức hôm nay (`today_quota`)** — chỉ tác động đúng ngày hiện tại, tự hết hạn khi sang ngày mới mà không sửa lịch sử ngày cũ.
7. **Lịch trình riêng của từng PC** (nếu máy đó đã tùy chỉnh riêng).
8. **Quy định chung toàn gia đình (`GlobalConfig`)** — mức nền mặc định cho mọi máy.

### Phạm vi KidStudy (chỉ bản INTERNAL — `#if KIDGUARD_INTERNAL_ONLY`)
- Bản **PUBLIC** không biên dịch, không khởi tạo `StudyBridgePipeServer` và không có bất kỳ luồng tích hợp KidStudy nào.
- Bản **INTERNAL** bảo toàn nguyên vẹn toàn bộ lớp bảo vệ AI phiên KidStudy (`KG-AI-01..15`), quy tắc thưởng **2 phút / bài 10 điểm** (tối đa 3 Toán + 3 Tiếng Việt = 12 phút/ngày), chống thưởng trùng khi đồng bộ lại/nâng cấp, và không tự mở lại dịch vụ AI mà phụ huynh đang chặn gốc sau khi kết thúc phiên học.

---

## 5. Xử lý xung đột đồng bộ & Lệnh từ xa

- **Đồng bộ cấu hình có `configRevision`:** Mobile và Web chỉ cập nhật trường thay đổi, tăng `configRevision`. PC áp dụng xong gọi `AcknowledgeAppliedConfigAsync(configRevision, appliedAtUtc, error)` -> giao diện hiển thị chính xác trạng thái từng máy: **Đã áp dụng**, **Chờ đồng bộ**, **Lỗi áp dụng** hoặc **Chưa xác nhận** (PC < 3.3.0).
- **Chống chạy lặp & hết hạn lệnh (`DeviceCommand`):** Mỗi lệnh gắn `commandId` duy nhất và `expiresAt` (mặc định hết hạn ngắn cho lệnh tức thời như `SHUTDOWN`, `LOCK_NOW`). PC lưu danh sách `commandId` đã xử lý; lệnh đã quá `expiresAt` khi máy mở lại được đánh dấu `expired` và bỏ qua an toàn.
- **Tách biệt tài khoản & dọn cache:** Khi đăng xuất hoặc chuyển tài khoản gia đình, listener cấu hình dùng chung được hủy sạch và không hiển thị lại cache của tài khoản trước.
