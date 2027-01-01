# KidGuard v3.3.0 — Danh sách Kiểm tra Phát hành (Release Checklist — Final Audit)

> **Trạng thái nhánh `fix/v3.3.0-final-audit`:** Đã hoàn tất sửa lỗi P0/P1/P2 và chạy đạt toàn bộ kiểm thử tự động (gồm cả **Firebase Firestore Emulator**). **CHƯA ĐỦ ĐIỀU KIỆN PHÁT HÀNH STABLE** cho đến khi hoàn tất vòng kiểm thử phần cứng thật bên dưới và được rà soát độc lập phê duyệt.

---

## 1. Điều kiện bắt buộc đã ĐẠT trên nhánh `fix/v3.3.0-final-audit`

- [x] **P0-01:** `KidGuard_Setup.iss` kiểm tra cả `ExecOk` và `ResultCode = 0`, xóa hoàn toàn nhánh fallback không an toàn, hiện thông báo tiếng Việt chuẩn, khôi phục Service/Tray khi hủy.
- [x] **P0-02:** `setup-actions.ps1` lập danh sách nguồn không dùng `SilentlyContinue`, tạo `pre_upgrade_yyyyMMdd_HHmmss_fff`, ghi `backup_manifest.json` (`completed: true`), xác minh 100% số lượng + kích thước + SHA-256, loại trừ credential Firebase/DPAPI, không xóa backup cũ.
- [x] **P0-01..P0-03 (PC Final Polish):** `DailyStatsManager` hàng đợi `_pendingFinalizedDays` qua `protectedWriter` IPC ngoài `_stateLock` & chỉ phát `GracefulFlushAck` khi lưu xong; `KidGuard_Setup.iss` xóa bỏ chép đè mù `local_config.ota.bak` + chạy `PostUpgradeVerify` sau cài đặt; `setup-actions.ps1` chặn sinh `DeviceId` mới trong mọi tình huống nâng cấp (`missing`, `corrupt`, `missing_prop`, `null`, `empty`, `whitespace`, `bad_schema` -> `exit 11`).
- [x] **UI Tối giản One UI / M3:** Tái thiết kế tab `Bảo vệ` & `Cài đặt` đồng bộ Android/Web với `AdaptiveFourTabBar` (`Tài khoản`, `Bảo mật`, `Dữ liệu`, `Hệ thống`), vai trò `Bố`/`Mẹ`/`Ông`/`Bà`/`Tùy chỉnh...` (giữ nguyên dữ liệu cũ `"Phụ huynh"`), loại bỏ 7 ô chặn nhanh cồng kềnh & `Rev #...`.
- [x] **P1-05:** Kênh `FirebasePipeOp.PersistProtectedHistory` do `KidGuard.Service` (`SYSTEM`) xác thực & ghi nguyên tử; thu hồi hoàn toàn `Users:M` khỏi `history/` và `daily_stats.json*`; khóa `KidGuard_Backups` chỉ `SYSTEM + Administrators:F`; kiểm tra `$LASTEXITCODE == 0` mọi lệnh `icacls`.
- [x] **P1-06:** Tách `firestore.cloud-shared.rules` (chặn root path + cách ly gia đình) & `firestore.self-hosted.rules` (tương thích nâng cấp + khóa `ownerUid`/`authorizedParentUids`) + `firestore.rules` hợp nhất; **PASS 3/3 bộ kiểm thử trên Firebase Firestore Emulator thật**.
- [x] **P2-07 & P2-09 & P2-10:** Sửa tràn ngang `RulesScreen.tsx` (`minmax(min(100%, 10rem), 1fr)`), Flutter `textScale`, gỡ `skipWaiting()` vô điều kiện trong SW, tách `firebase-messaging` lazy (`26.98 kB`) & giảm `firebase-firestore` `693 kB -> 550.68 kB` (không tăng `chunkSizeWarningLimit`).
- [x] **Kiểm thử tự động:** PC Public `195/195`, PC Internal `195/195`, Flutter Analyze `0 lỗi`, Flutter Test `98/98`, Web Vitest `63/63`, Web Build `OK`, Cloud Relay `21/21`, Firestore Emulator `3/3`, `sync-version.ps1 -Check` `9/9`.

---

## 2. Việc CÒN THIẾU trước khi merge `main` & phát hành Stable

- [ ] **Rà soát độc lập nhánh `fix/v3.3.0-final-audit`** trên `kazumi27861/KidGuard`.
- [ ] **Kiểm tra mã build Android (`versionCode`):** Nếu phát hành bản APK mới chứa bản vá này cho điện thoại đã từng cài bản nội bộ `3.3.0+20` (`versionCode = 20002`), tăng `androidBuildNumber` trong `version.json` từ `20` lên `21` (`3.3.0+21` -> `21000` Universal / `21002` ARM64), chạy `scripts/sync-version.ps1` và kiểm tra lại bằng `aapt2 dump badging`. Không tái sử dụng mã build `20002`.
- [ ] **Thử nâng cấp Windows thực tế (máy thử nghiệm tách khỏi máy gia đình):**
  - Cài đè `.exe` từ `3.2.5`, `3.2.6`, `3.2.7` -> `3.3.0`.
  - Đăng nhập Standard User: xác nhận không xóa được `C:\ProgramData\KidGuard\history` và không mở/sửa được `C:\ProgramData\KidGuard_Backups`, trong khi `KidGuard.Tray` vẫn ghi nhận thời gian sử dụng bình thường qua Service IPC.
  - Thử tình huống đĩa đầy (VHD nhỏ) xác nhận `PreInstall` hủy sạch và khôi phục Service/Tray.
- [ ] **Thử Android thật & Benchmark:** Cài đè APK từ `versionCode 2019`, chạy `scripts/benchmark-android-device.ps1` (10 lần mở nguội, PSS RAM sau 50 lần chuyển tab), kiểm tra chữ `150%–200%` sáng/tối.
- [ ] **Thử Web PWA trực quan:** Kiểm tra `320px..1440px` × `100%..200%` trên Chromium & Safari iPhone PWA, xác nhận `scrollWidth <= clientWidth` và giữ phiên đăng nhập khi cập nhật SW.
- [ ] **Triển khai theo thứ tự tương thích ngược (khi đã duyệt Stable):**
  1. Deploy đúng file rules theo dự án: `firestore.cloud-shared.rules` cho dự án Cloud Shared, `firestore.self-hosted.rules` (hoặc `firestore.rules`) cho dự án Self-Hosted sau khi xác nhận `ownerUid`.
  2. Thí điểm 1 PC có sao lưu trước qua 1 vòng đổi ngày `00:00`.
  3. Phát hành Web PWA & Android APK (ký keystore release chính thức, kèm SHA256SUMS).
  4. Nâng cấp các PC còn lại (tách biệt tuyệt đối kênh Public và Private).
