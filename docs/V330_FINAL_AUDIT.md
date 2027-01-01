# KidGuard v3.3.0 — Hoàn thiện Giao diện Tối giản & Bảo toàn Dữ liệu (Final Audit Addendum)

- **Repository nội bộ:** `kazumi27861/KidGuard`
- **Branch:** `fix/v3.3.0-final-audit`
- **Commit gốc đợt này:** `90e11cc`
- **Phiên bản mục tiêu:** `v3.3.0` (`AssemblyVersion = 3.3.0.0`, `Web = 3.3.0`, `Android = 3.3.0+20`; lưu ý tăng lên **`+21` / ARM64 `21002`** khi đóng gói APK cài đè mới cho người đã cài build 20).

---

## 1. 3 lỗi P0 trên PC Agent đã xử lý triệt để

| Mã | Vị trí trước sửa (`90e11cc`) | Giải pháp đã triển khai |
|---|---|---|
| **P0-01** | `DailyStatsManager.cs` (`EnsureCurrentDateLocked`) gọi thẳng `PersistDayToDurableStoreLocked` (bỏ qua `_protectedWriter` IPC) và bỏ qua giá trị trả về `false`; `App.xaml.cs` phát `GracefulFlushAck` dù ghi lỗi. | Chụp bản ghi chốt ngày `_pendingFinalizedDays` **trước** khi reset bộ đếm ngày mới; thực thi ghi IPC/đĩa **ngoài `_stateLock`** qua `FlushPendingFinalizedDays()`; không xóa ngày khỏi hàng đợi cho tới khi lưu thực sự trả `true`; `GracefulFlushAck` chỉ được phát khi `PendingFinalizedDaysCount == 0 && LastDiskError == null`. Đã kiểm chứng qua `PC01_02_03_MidnightRolloverQueuesClosingDayWhenServiceDown_AndFlushesOnceWhenBack`. |
| **P0-02** | `KidGuard_Setup.iss` sao lưu mù `local_config.json` ra `local_config.ota.bak` khi `WizardSilent` rồi chép đè ngược lại sau `Install`. | Xóa hoàn toàn `HasLocalConfigBackup` / `LocalConfigBackupPath` / `RestoreLocalConfigAfterSilentUpgrade()`; tập trung khôi phục xác thực trong `setup-actions.ps1`; thêm `CheckInstallNotAborted` cho `[Run]` và chạy `PostUpgradeVerify` tại `CurStepChanged(ssDone)` báo lỗi rõ ràng nếu xác minh hậu nâng cấp chưa đạt. |
| **P0-03** | `setup-actions.ps1` vẫn có nhánh tạo `[Guid]::NewGuid()` khi nâng cấp nếu `local_config.json` biến mất, thiếu `DeviceId`, `DeviceId` null/rỗng/khoảng trắng hoặc sai schema JSON. | Xác định `$isUpgrade` theo 4 tín hiệu (tệp cấu hình, `daily_stats.json*`/`history/`, thư mục backup `pre_upgrade_*`, service/binary cũ); kiểm tra `Test-IsValidConfigSchema` chặt chẽ; **chỉ** sinh GUID mới khi chắc chắn cài mới hoàn toàn; mọi trường hợp nâng cấp không khôi phục được từ backup đã xác minh đều dừng an toàn với **`exit 11`**. Đã kiểm chứng cả 7 biến thể `PC04_To_08_UpgradeWithInvalidOrMissingConfig_NeverGeneratesNewDeviceId`. |

---

## 2. Đối chiếu giao diện trước & sau (One UI / Material 3)

### Tab Bảo vệ (`rules_screen.dart` & `RulesScreen.tsx`)
- **Đã loại bỏ khỏi màn hình chính:** khối banner lớn, `Rev #...`, 3 chip mẫu luôn mở, khối 7 ô lớn *Chặn nhanh theo Dịch vụ (1 chạm)* và mô tả kỹ thuật dài.
- **Bố cục mới gọn gàng (2–3 nhóm `SettingsGroup`):**
  1. `Chế độ bảo vệ` (`Cơ bản` / `Nghiêm ngặt` / `Tùy chỉnh` -> Bottom Sheet có xác nhận)
  2. `Nội dung độc hại` (công tắc thực tế đang hỗ trợ: `SafeSearch`, `Chế độ hạn chế YouTube`)
  3. `YouTube` (`Cho phép` / `Chỉ học tập` / `Chặn`)
  4. `Trò chơi` (`Cho phép` / `Theo hạn mức` / `Chặn theo danh sách`, hiển thị rõ `Theo hạn mức · N dịch vụ bị chặn` khi Roblox/Steam bị chặn riêng; không lặp ở nơi khác)
  5. `Trợ lý AI` (`Cho phép` / `Chặn khi học` / `Chặn khi làm bài` / `Chặn các dịch vụ AI đã liệt kê` — không chặn nhầm KidStudy)
  6. `Mạng xã hội` (`Chặn X/4` -> sheet `TikTok`, `Facebook`, `Discord`, `Twitch`)
  7. `Website và từ khóa`, `Ứng dụng`, `Danh sách ngoại lệ`, `Lịch sử chặn`.

### Tab Cài đặt (`settings_screen.dart` & `SettingsScreen.tsx`)
- **4 tab con cố định (`AdaptiveFourTabBar`):** `Tài khoản`, `Bảo mật`, `Dữ liệu` *(đổi từ "Hạn mức & Sao lưu")*, `Hệ thống`. Icon phía trên, nhãn phía dưới, tự chuyển **2×2** khi màn hình hẹp hoặc chữ lớn (`>= 1.3x` / `minmax(min(100%, 4.6rem), 1fr)`), không vuốt ngang.
- **Tài khoản:** Email, `Tên hiển thị` (`Bố`, `Mẹ`, `Ông`, `Bà`, `Tùy chỉnh...` — bỏ `Phụ huynh` khỏi lựa chọn mới nhưng giữ nguyên dữ liệu cũ đã lưu là `Phụ huynh`), `Giao diện` (`Sáng`, `Tối`, `Theo hệ thống`), `Đăng xuất` (có xác nhận).
- **Hệ thống (Web):** Bỏ badge phiên bản trùng trên header.

---

## 3. Component tái sử dụng mới
- **Flutter:** `mobile-app/lib/widgets/compact_settings_widgets.dart` (`CompactSectionHeader`, `SettingsGroup`, `SettingsRow`, `SettingsSwitchRow`, `SettingsSelectionOption`, `showSettingsSelectionSheet`, `AdaptiveFourTabBar`).
- **Web React:** `web-app/src/components/CompactSettings.tsx` (`CompactSectionHeader`, `SettingsGroup`, `SettingsRow`, `SettingsSwitchRow`, `SelectionSheet`, `AdaptiveFourTabBar`).

---

## 4. Hạng mục chưa kiểm thử trên thiết bị thật & Rủi ro còn lại
- Chưa đo trực tiếp bằng ADB trên điện thoại Android thật (`adb devices` trống), chưa chụp ảnh trực quan trước/sau bằng Chromium/Safari iPhone PWA và chưa chạy cài đè `.exe` trên máy Windows Standard User tách biệt.
- Bản build Web sau tối giản gọn hơn: `RulesScreen` **`25.42 kB -> 23.94 kB`**, `SettingsScreen` **`53.72 kB -> 51.40 kB`**, `CompactSettings` `5.75 kB`, `firebase-firestore` giữ ở `550.68 kB` (`165.14 kB` gzip).
- **Trạng thái phát hành:** Chưa merge vào `main`, chưa tạo Release/tag, chưa deploy Firebase production.
