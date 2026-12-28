# Kết quả Kiểm thử Hiệu năng & Nâng cấp Thiết bị Thật — KidGuard v3.2.7 RC

## 1. Kết quả đo thực tế trên **Xiaomi 12X (`2112123AG`, Android 13, SDK 33)**

- **Thiết bị đã đo:** Xiaomi 12X (`psyche_global`, Serial `23ab1bf8`, ABIs `arm64-v8a,armeabi-v7a,armeabi`, màn hình 120Hz).
- **Kênh thử nghiệm:** Public (`KidGuard-Parent-Public-v3.2.7-arm64.apk`, 28.51 MB, `versionName=3.2.7`, `versionCode=2019`).
- **Kiểm chứng nâng cấp giữ dữ liệu (`adb install -r`):** Nâng cấp trực tiếp từ `v3.2.6` (`versionCode=2018`, chữ ký `[3ae4311]`) lên `v3.2.7` (`versionCode=2019`) → **`Performing Streamed Install -> Success`**.

### Bảng so sánh Trước ↔ Sau tối ưu GPU/CPU trên cùng máy Xiaomi 12X

| Chỉ số đo thực tế (`scripts/benchmark-android-device.ps1`) | Lần đo #1 (trước khi gỡ `PulsingStatusDot` 120fps & `BackdropFilter`) | Lần đo #2 (sau khi gỡ `PulsingStatusDot`, `BackdropFilter`, `Opacity Tween`, giảm timer về 15s) | Thay đổi |
| :--- | :---: | :---: | :--- |
| **CPU khi không thao tác (`top -b -n 2`, sau 10s đứng yên)** | **`33.3% – 34.6%`** (`TIME+` tăng liên tục) | **`0.0% – 0.0%`** (`TIME+` đứng im `0:06.12`) | **Giảm triệt để từ 34.6% → 0.0%** |
| **Cold startup (10 lần — trung vị / chậm nhất)** | `492 ms` / `1117 ms` | **`386.5 ms` / `678 ms`** | **Nhanh hơn 21.4% (đạt sâu dưới mục tiêu < 2000 ms)** |
| **Warm startup (10 lần — trung vị / chậm nhất)** | `69 ms` / `99 ms` | **`60 ms` / `65 ms`** | **Nhanh hơn 13.0%** |
| **PSS RAM trên Trang chủ (`dumpsys meminfo`)** | `164.9 MB` | `188.46 MB` | *Phân tích `meminfo`: Java Heap chỉ `6.0 MB`, Native Heap `20.6 MB`, phần lớn là Graphics/EGL (`72.7 MB`) của Flutter trên màn hình 120Hz* |
| **PSS RAM sau 50 lần chuyển tab** | `215.78 MB` (+50.88 MB) | `231.93 MB` (+43.47 MB) | Giảm độ dốc RAM khi đổi tab; còn cần theo dõi thêm trên máy RAM thấp |

### Dữ liệu thô Lần đo #2 (`2026-12-28 16:45`, SHA256 `aeb4e1af55b2b7681febae305258175aff915b786856cbc2f67827f5ea396604`)
- **10 lần Cold startup (ms):** `678, 438, 544, 367, 392, 363, 384, 376, 389, 366`
- **10 lần Warm startup (ms):** `65, 65, 58, 61, 60, 59, 56, 60, 58, 64`
- **`top -b -n 2` sau 10 giây không thao tác:** `24015 u0_a323 ... S  0.0  2.8  0:06.12 com.kidguard.parent` (cả 2 mẫu liên tiếp đều **`0.0% CPU`**).

---

## 2. Hạng mục còn lại cần người dùng xác nhận trực tiếp trên điện thoại / thiết bị khác

| Hạng mục | Trạng thái | Ghi chú |
| :--- | :---: | :--- |
| Nâng cấp giữ dữ liệu từ `v3.2.6 (2018)` → `v3.2.7 (2019)` (Public ARM64) | ✅ **ĐẠT** | Đã cài đè thành công trên Xiaomi 12X |
| Đo Cold/Warm startup, PSS RAM, Idle CPU trên Xiaomi 12X | ✅ **ĐẠT** | Cold 386.5 ms, Warm 60 ms, Idle CPU **0.0%** |
| Đo trên Samsung Galaxy S23 Ultra (`SM-S918U1`, Android 17) & máy cấu hình thấp | ⏳ Chưa gắn máy | Dùng lại `scripts/benchmark-android-device.ps1` khi gắn máy |
| Nâng cấp trực tiếp từ `v3.2.5` (giữ tài khoản, PIN, TOTP, liên kết PC) | ⏳ Cần thử tay | Cài đè `KidGuard-Parent-Public-v3.2.7-arm64.apk` lên máy đang ở `v3.2.5` |
| FCM foreground / background / killed state | ⏳ Cần thử tay | Bấm gửi cảnh báo từ PC ở cả 3 trạng thái app |
| Offline TOTP 6 số, Quét mã QR (`mobile_scanner`), Sinh trắc học (`local_auth`) | ⏳ Cần thử tay | Kiểm tra sau khi bật nén R8 trên điện thoại |
