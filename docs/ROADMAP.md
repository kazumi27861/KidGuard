# 🗺️ Lộ trình Phát triển KidGuard (`ROADMAP`)

> Giữ vững cam kết cốt lõi: **Miễn phí cho gia đình & giáo dục • 100% mã nguồn công khai • 0 ảnh chụp màn hình / 0 keylogger • Hỗ trợ song song Cloud Gia Đình & Tự chủ Firebase riêng**.

---

## Tổng quan các cột mốc

| Phiên bản | Chủ đề chính | Trạng thái |
|---|---|---|
| **`v3.2.4`** | Tự phục hồi gRPC commands, chống lách DNS IPv4/IPv6 3s, đếm video ngắn UIA, mặc định `20p / 20p / 60p` | ✅ Đã phát hành |
| **`v3.2.5`** | **Ổn định, Độ tin cậy, Quyền riêng tư & Dễ bảo trì** | 🎯 Tiếp theo (Đang chuẩn bị) |
| **`v3.3.0`** | Chế độ Thỏa thuận Gia đình (`Agreement Mode`) & Đơn giản hóa cài đặt ban đầu | 📋 Kế hoạch |
| **`v3.4.0`** | Quản lý gia đình nhiều phụ huynh (Multi-parent roles, phân quyền & nhật ký thao tác) | 📋 Kế hoạch |
| **`v3.5.0`** | Nhiệm vụ học tập & Phút thưởng tự động (Tasks & Rewards) | 📋 Kế hoạch |
| **`v3.6.0`** | Thống kê bảo vệ quyền riêng tư & Tối ưu chi phí/hạn mức Cloud (Cloudflare D1/Workers tùy chọn) | 📋 Kế hoạch |
| **`v4.0.0`** | Quản lý đa thiết bị gia đình (Mở rộng `Child Agent` sang Android Tablet & Android TV / Google TV) | 🔭 Tầm nhìn |

---

## Chi tiết kế hoạch `v3.2.5` (Stability & Reliability)

### Đề xuất thay đổi theo tệp (Proposed File-by-File Plan)

| Ưu tiên | Tệp dự kiến sửa / thêm | Nội dung thay đổi | Ước lượng |
|---|---|---|---|
| **P0** | `pc-agent/KidGuard.Shared/Models/DeviceCommand.cs`, `FirebaseBridge.cs`, `App.xaml.cs` | Thêm `expiresAt` (tránh thực thi lệnh `LOCK_NOW`/`SHUTDOWN` quá hạn từ ngày hôm trước) và ghi nhận `executedAt` / trạng thái `EXPIRED` cho lệnh từ xa. | ~0.5 ngày |
| **P0** | `mobile-app/lib/screens/devices_screen.dart` | Cache `_devicesStream` trong `initState()` (tạo lại khi `appGenerationNotifier` đổi) thay vì gọi `watchDevices()` trong `build()`. | ~0.2 ngày |
| **P1** | `.github/workflows/ci.yml` *(tệp mới)* | CI hợp nhất kiểm tra cả 4 thành phần (`pc-agent` `--locked-mode`, `mobile-app`, `web-app`, `cloud-relay`) trên mọi PR vào `main`. | ~0.3 ngày |
| **P1** | `pc-agent/KidGuard.Service/Worker.cs`, `LoginWindow.xaml.cs` | Khử 2 cảnh báo `CS0162` trên cả bản Public và Nội bộ (**0 Warning**). | ~0.1 ngày |
| **P1** | `pc-agent/KidGuard.Tests/`, `mobile-app/test/` | Bổ sung unit test cho `YouTube Shorts` trong Giờ học bài, `internalSelfHostedOnly` startup routing, và command expiration. | ~0.5 ngày |
| **P2** | `pc-agent/`, `mobile-app/`, `web-app/` | Thêm tùy chọn thông báo đẩy khi con **Bật / Tắt máy** (kèm cooldown 10 phút và công tắc bật/tắt trong Tab 4). | ~0.5 ngày |
| **P2** | `pc-agent/` (Diagnostic Export) | Tiện ích xuất gói chẩn đoán cục bộ chỉ gồm log kỹ thuật, tự động lọc sạch mọi token/secret/URL. | ~0.3 ngày |

### Tiêu chí nghiệm thu `v3.2.5` (Acceptance Criteria)
1. **100% PASS** toàn bộ test tự động trên cả 4 thành phần (`pc-agent` 0 warning, `mobile-app` 0 issues, `web-app` build sạch, `cloud-relay` pass) và `scripts/build-reproducible.ps1` pass `--locked-mode`.
2. Lệnh `LOCK_NOW` / `SHUTDOWN` quá hạn không tự kích hoạt lại khi máy tính bật vào ngày hôm sau; lệnh hợp lệ phản hồi đúng trên cả `cloud_shared` và `self_hosted`.
3. Tab 1 Android (`DevicesScreen`) không nháy khung chờ khi `Timer` cập nhật bộ đếm mỗi 15s / 1s.
4. Giữ nguyên tương thích ngược 100% cho gia đình đang dùng `v3.2.0`–`v3.2.4` (không mất liên kết, không mất PIN/TOTP, không cần cài lại từ đầu).
5. Bản Public không chứa bất kỳ credential nội bộ nào và đi kèm `SHA256SUMS.txt`.

---

## Định hướng các bản lớn tiếp theo (`v3.3.0` → `v4.0.0`)

- **`v3.3.0` — Agreement Mode & Onboarding gọn nhẹ:** Hoàn thiện luồng con gửi đề xuất thỏa thuận & toast phản hồi (`AgreementRequestViewModel.cs`), rút gọn bước thiết lập lần đầu cho phụ huynh mới.
- **`v3.4.0` — Multi-parent Family Management:** Phân tách rõ vai trò Bố / Mẹ / Người giám hộ, nhật ký ai đã duyệt/thay đổi quy tắc, đồng bộ thông báo đa thiết bị phụ huynh.
- **`v3.5.0` — Tasks & Rewards:** Bố mẹ giao việc nhà / bài tập trên app → con hoàn thành để tích phút thưởng vào Ngân hàng phút thưởng sẵn có.
- **`v3.6.0` — Privacy Analytics & Cloud Optimization:** Thống kê xu hướng sử dụng theo tuần không lưu lịch sử web nhạy cảm; tùy chọn backend Cloudflare D1 + Workers / SSE để phục vụ quy mô cộng đồng lớn với chi phí ~0đ.
- **`v4.0.0` — Cross-Device Family Management:** Mở rộng `Child Agent` sang **Android Tablet** và **Android TV / Google TV** (hỗ trợ chống gỡ bằng `Device Owner` qua ADB + `Device Admin` fallback, `UsageStatsManager`, lọc DNS cục bộ qua `VpnService`, màn hình khóa D-Pad cho TV).
