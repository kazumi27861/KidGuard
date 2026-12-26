# 🐞 Vấn đề đã xác nhận, Hạng mục dang dở & Kế hoạch Kiểm thử Hồi quy

> Tài liệu ghi nhận trung thực hiện trạng mã nguồn `kazumi27861/KidGuard` (tính tới `v3.2.4`) để làm đầu vào cho bản ổn định **`v3.2.5`**.

---

## 1. Vấn đề kỹ thuật đã xác nhận (Confirmed Issues)

| Mức độ | Thành phần | Mô tả & Bằng chứng trong repo | Hướng xử lý đề xuất cho `v3.2.5` |
|---|---|---|---|
| **P1** | `pc-agent/` (`DeviceCommand`) | **Lệnh từ xa thiếu `expiresAt` & `executedAt`:** Nếu phụ huynh bấm `Khóa máy` hoặc `Tắt máy` lúc PC offline rồi hôm sau con mới bật máy, lệnh `PENDING` cũ có thể chạy trễ bất ngờ ngoài ý muốn. | Thêm `expiresAt` mặc định (ví dụ 15 phút với `LOCK_NOW`/`SHUTDOWN`) và ghi nhận `executedAt` / `expired` khi `KidGuard.Tray` xử lý. |
| **P1** | `mobile-app/` (`devices_screen.dart:444`) | **Gọi `watchDevices()` trực tiếp trong `build()`:** `DevicesScreen` có `Timer` gọi `setState()` mỗi 15s (hoặc 1s khi đếm ngược tắt máy), khiến `StreamBuilder` gắn lại stream liên tục. | Cache `_devicesStream` trong `initState()` và chỉ tạo lại khi `appGenerationNotifier` thay đổi. |
| **P1** | `.github/workflows/` | **Thiếu CI hợp nhất chạy trên mỗi Pull Request:** Hiện `build-release.yml` chỉ chạy Android + Worker khi đẩy tag `v*` / `workflow_dispatch`; chưa tự kiểm tra `pc-agent` (`--locked-mode`) và `web-app` trên PR. | Thêm workflow `ci.yml` chạy cả 4 thành phần trên `pull_request` và `push` vào `main`. |
| **P2** | `pc-agent/` (`Worker.cs:1612`, `LoginWindow.xaml.cs:369`) | **2 cảnh báo biên dịch `CS0162` (Unreachable code):** Do dùng `const bool IsInternalOnlyBuild` với nhánh `if` khi bật/tắt cờ `-p:KidGuardInternalBuild=true`. | Chuyển sang `static readonly bool` hoặc `#if !KIDGUARD_INTERNAL_ONLY` để đưa cả bản Public lẫn Nội bộ về **0 Warning**. |
| **P2** | `pc-agent/` | **Chưa có thông báo đẩy khi con Bật / Tắt máy:** Hiện phụ huynh chỉ nhận cảnh báo quá giờ / chặn web / tamper; chưa có tùy chọn báo lúc máy vừa mở (`PC_ONLINE`) hoặc tắt bình thường (`PC_OFFLINE`). | Thêm tùy chọn bật/tắt ở Tab 4 (`notifyPcPowerEvents`, mặc định tắt hoặc bật theo chọn lựa) + cooldown 10 phút chống spam khi reboot. |
| **P2** | `mobile-app/` (`build-release.yml:64`) | **Chưa bắt buộc ký Android Keystore cố định trên CI:** Nếu không cấu hình 4 secrets keystore, workflow rơi về debug signing. | Giữ tương thích hiện tại, bổ sung hướng dẫn & kiểm tra khi sẵn sàng cấu hình keystore cố định. |
| **P3** | `web-app/` (`vite build`) | **Chunk bundle lớn (>500 kB):** `firebase`, `recharts`, `html5-qrcode` đang gộp thành chunk lớn làm lần tải đầu trên 4G hơi chậm. | Tách chunk (`manualChunks` / dynamic import) khi tối ưu Web PWA. |

---

## 2. Tính năng thử nghiệm & Hạng mục `TODO` còn lại trong mã nguồn

1. **`AgreementRequestViewModel.cs:21` (`TODO(P2)`):** Thiếu banner/toast phản hồi riêng phía màn hình con khi phụ huynh đồng ý hoặc từ chối Đề xuất thỏa thuận gia đình (`experimentalAgreementMode`).
2. **`StatusWindow.xaml.cs:239` (`TODO(P2)`):** Lấy Firebase ID token ngắn hạn qua `KidGuard.Service` Named Pipe Proxy thay vì đọc cache khi gửi đề xuất từ cửa sổ Trạng thái.
3. **`experimentalAuditOnlyMode` & `experimentalAgreementMode`:** Cả 2 đều đang mặc định `false`, chưa mở rộng UI chính thức cho tới `v3.3.0`.
4. **Hỗ trợ thiết bị con Android Tablet & Android TV:** Hiện mới ở giai đoạn nghiên cứu kiến trúc (`Device Owner` qua ADB / `VpnService`), chưa có mã nguồn.

---

## 3. Khoảng trống kiểm thử hồi quy (Missing Regression Tests) & Kế hoạch kiểm thử `v3.2.5`

### Các mảng hiện chưa có test tự động
- `ActivityMonitor`: kiểm thử riêng nhánh `YouTube Shorts` không được miễn trừ là "YouTube học tập" khi bật Giờ học bài.
- `FirebaseConfigService`: unit test cho `resolveStartupSource(internalSelfHostedOnly: true)` khi `SharedPreferences` bị lưu nhầm `cloud_shared`.
- `FirebaseProxyPipeServer`: unit test cho nhánh fallback 8s và tự gắn lại listener khi `ListenerTask.IsCompleted`.
- `firestore.rules`: bộ test bằng **Firebase Emulator Suite** xác minh cô lập `/families/{uid}` (hiện bị `BLOCKED` do máy dev chưa cài `firebase` CLI).
- Cài đặt / gỡ cài đặt Windows thực tế (`.iss` + `setup-actions.ps1`): test kịch bản nâng cấp đè, **Mở khóa bảo trì 15 phút**, khôi phục DNS về DHCP, và xóa sạch `KidGuardSystemWatchdog`.

### Checklist kiểm thử hồi quy trước khi đóng gói `v3.2.5`
1. **Unit & Build tự động (4/4 nền tảng):** `dotnet test` (0 fail, 0 warning), `dotnet build --locked-mode`, `flutter analyze && flutter test`, `web-app` `npm test && npm run build`, `cloud-relay` `npm test`.
2. **Kiểm thử thủ công trên Windows Sandbox / máy thật:**
   - Cài mới bản Public (`cloud_shared` 0-JSON) & bản Nội bộ (`self_hosted` khóa cứng): kiểm tra **không tự ý đổi DNS tĩnh** lúc chưa bật lọc web.
   - Mở `https://www.facebook.com/reel/...` trên Edge & Chrome → `StatusWindow` hiện `msedge [Facebook Reels]` và bộ đếm chạy đúng.
   - Đổi DNS IPv4 (`1.1.1.1`) hoặc IPv6 (`2606:4700:4700::1111`) bằng Admin CMD → tự khôi phục về `127.0.0.1` / `::1` trong **<= 3 giây**.
   - Bấm **Khóa máy** & **Nhắn tin** từ Android khi PC đang mở → phản hồi `<= 10s` (`cloud_shared`) hoặc `<= 8s` (`self_hosted`).
   - Bấm **Mở khóa bảo vệ 15 phút** bằng TOTP/PIN → gỡ cài đặt sạch sẽ, DNS tự trả về DHCP, task `KidGuardSystemWatchdog` bị xóa sạch.
