# KidGuard v3.3.0 — Hướng dẫn Nâng cấp, Phục hồi Dữ liệu & Rollback

> Áp dụng cho đợt hoàn thiện `v3.3.0` (nhánh `fix/v3.3.0-final-audit`, `dataSchemaVersion = 2`).
> Mọi quy trình đều tuân thủ nguyên tắc: **không tự xóa dữ liệu cũ, không tự sinh `DeviceId` mới khi cấu hình hỏng, không cài đè nếu bản sao lưu chưa xác minh 100%.**

---

## 1. Quy trình nâng cấp an toàn (từ v3.2.5 / v3.2.6 / v3.2.7 hoặc cài đè cùng phiên bản)

### 1.1 Trên Windows PC Agent
1. Khi chạy bộ cài (`KidGuard_Setup_Public_v3.3.0.exe` hoặc bản nội bộ `KidGuard_Setup_v3.3.0.exe`), `PrepareToInstall` gọi `setup-actions.ps1 -Action PreInstall -InstallDir "{app}" -TargetVersion "3.3.0"` và **bắt buộc cả `ExecOk = True` lẫn `ResultCode = 0`**.
2. Trình tự chuẩn bị nâng cấp:
   - Ghi nhận trạng thái đang chạy của `KidGuardService` và `KidGuard.Tray`.
   - Gửi tín hiệu `Global\KidGuardTray_GracefulFlush` **khi `KidGuardService` vẫn đang chạy** (chờ tối đa 5 giây nhận `Global\KidGuardTray_GracefulFlushAck`) để Tray xả bộ đếm thông qua Named Pipe IPC.
   - Dừng êm `KidGuardService` và tiến trình còn sót.
   - Lập danh sách đầy đủ tệp nguồn trong `%ProgramData%\KidGuard` (`local_config.json`, `daily_stats.json`, `daily_stats.json.bak`, `kidstudy_rewards.json`, `approved_files.json`, `config_cache.json`, `runtime_state.json`, `offline_queue_*.json`, toàn bộ `history/` và `quarantine/` — **loại trừ hoàn toàn** `firebase-admin.json`, `cloud_session.dat`, `totp_secret.dat`, `uninstall_unlock.token`).
   - Sao chép sang `%ProgramData%\KidGuard_Backups\pre_upgrade_yyyyMMdd_HHmmss_fff` (có khóa ACL chỉ `SYSTEM` + `Administrators`), xác minh **100% số lượng tệp, kích thước byte và SHA-256 từng tệp**, ghi `backup_manifest.json` (`completed: true`) và `SHA256SUMS.txt`.
3. **Nếu bất kỳ lỗi nào xảy ra** (PowerShell không chạy được, ổ đĩa đầy, thiếu quyền, thư mục dữ liệu không truy cập được, thiếu 1 tệp hoặc sai SHA-256):
   - `PreInstall` tự khôi phục trạng thái hoạt động trước đó của `KidGuardService` và `KidGuard.Tray`.
   - Bộ cài **hủy cập nhật ngay lập tức** (không còn nhánh fallback ép dừng tiến trình rồi cài tiếp) và hiển thị đúng thông báo:
     > *"Không thể xác minh bản sao lưu dữ liệu. KidGuard đã dừng cập nhật để bảo vệ lịch sử sử dụng hiện tại."*
4. Sau khi ghi tệp mới và siết quyền NTFS (`history/` và `daily_stats.json*` chỉ `Users:RX`, `KidGuard_Backups` chỉ `SYSTEM + Administrators:F`), `Invoke-Install` tự chạy `PostUpgradeVerify` để đối chiếu `DeviceId`, đọc lại toàn bộ ngày trong `history/`, kiểm tra JSON thưởng/duyệt tệp và xác nhận Service chạy ổn định.

### 1.2 Trên Android Parent App
- Công thức `versionCode = buildNumber * 1000 + abiOffset`:
  - `3.3.0+20` ARM64: `versionCode = 20002`
  - `3.3.0+20` Universal: `versionCode = 20000`
- Đảm bảo cài đè trực tiếp không mất tài khoản, PIN hay TOTP từ mọi bản cũ (`v3.2.7` Universal `19`, ARM64 `2019`, x86_64 `4019`).
- **Quy tắc chống trùng mã build:** Nếu APK `20002` đã từng được cài đặt/phân phối (ví dụ bản thử nghiệm nội bộ), bản phát hành tiếp theo **bắt buộc tăng `androidBuildNumber` lên `21`** (`3.3.0+21` -> `21000` Universal / `21002` ARM64) đồng bộ qua `version.json` + `scripts/sync-version.ps1`.

### 1.3 Trên Web PWA
- Service Worker (`firebase-messaging-sw.js`) **không** gọi `self.skipWaiting()` vô điều kiện trong `install` để tránh vòng lặp reload hoặc mất dữ liệu đang nhập.
- Chỉ xóa các cache tài nguyên tĩnh cũ bắt đầu bằng `kidguard-static-` khác `kidguard-static-v3.3.0`; giữ nguyên Firebase Auth persistence và IndexedDB (`kidguard_sw_db`).
- Khi phụ huynh chủ động đăng xuất, gửi `KIDGUARD_CLEAR_SW_SENSITIVE_STATE` để dọn cấu hình nhạy cảm trong SW.

---

## 2. Hướng dẫn phục hồi dữ liệu từ bản sao lưu đã xác minh

### 2.1 Xác minh tính toàn vẹn một bản sao lưu trước khi dùng
Mở PowerShell với quyền **Administrator**:
```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "C:\Program Files\KidGuard\setup-actions.ps1" `
  -Action VerifyBackup `
  -BackupDir "C:\ProgramData\KidGuard_Backups\pre_upgrade_YYYYMMDD_HHMMSS_FFF"
```
Chỉ sử dụng bản sao lưu khi lệnh in `BACKUP_VERIFIED=OK` và thoát mã `0` (xác nhận `backup_manifest.json` có `completed = true` và khớp 100% SHA-256 từng tệp).

### 2.2 Phục hồi dữ liệu về `%ProgramData%\KidGuard`
1. Dừng `KidGuardService` và `KidGuard.Tray` (bằng quyền Administrator).
2. Chạy lệnh phục hồi có kiểm chứng SHA-256:
```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "C:\Program Files\KidGuard\setup-actions.ps1" `
  -Action RestoreBackup `
  -BackupDir "C:\ProgramData\KidGuard_Backups\pre_upgrade_YYYYMMDD_HHMMSS_FFF"
```
3. Kiểm tra lại tính toàn vẹn và `DeviceId`:
```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "C:\Program Files\KidGuard\setup-actions.ps1" `
  -Action PostUpgradeVerify
```
4. Khởi động lại `KidGuardService` (`Start-Service KidGuardService`).

### 2.3 Phục hồi lịch sử trên Android / Web PWA
- Mở **Cài đặt -> Sao lưu và khôi phục -> Sao lưu lịch sử** (tách biệt hoàn toàn với **Sao lưu cấu hình**).
- Luôn xem trước phạm vi (`familyUid`, `deviceId`, khoảng ngày, số bản ghi trùng/xung đột) trước khi xác nhận khôi phục.
- Hệ thống chặn tuyệt đối nhập nhầm bản sao lưu của gia đình khác; nếu khôi phục cho máy bị đổi ID trong cùng gia đình, phụ huynh phải xác nhận thủ công.

---

## 3. Hướng dẫn Rollback phiên bản

| Thành phần | Cách Rollback an toàn | Ảnh hưởng dữ liệu |
|---|---|---|
| **Windows PC Agent (`3.3.0 -> 3.2.7`)** | Chạy bộ cài `v3.2.7` với quyền Administrator (hoặc phục hồi từ bản sao lưu `pre_upgrade_*` nếu cần). Lưu ý: vì v3.3.0 siết `history/` chỉ `Users:RX`, nếu quay về bản `3.2.7` cũ (chưa có Service IPC ghi lịch sử), bộ cài `3.2.7` tự áp lại ACL tương thích của nó; các tệp ngày trong `history/` và nhánh Cloud `dailyStats/` **vẫn được giữ nguyên vẹn**. | Không mất ngày cũ hay ngày mới phát sinh sau nâng cấp. |
| **Firestore Rules (`Self-Hosted` / `Cloud Shared`)** | Khôi phục bản `firestore.rules` cũ hơn từ Git (`git checkout <sha> -- firestore.rules`) và deploy lại qua Firebase CLI/Console. Trong chế độ Self-Hosted, nếu phụ huynh cần đặt lại quyền sở hữu `ownerUid` / `authorizedParentUids`, chỉnh trực tiếp tài liệu `config/global` qua **Firebase Console** hoặc Admin SDK. | Không ảnh hưởng dữ liệu trong `devices/` hay `dailyStats/`. |
| **Web PWA** | Redeploy thư mục build tĩnh phiên bản trước lên Cloudflare Pages / Hosting. | Không xóa IndexedDB hay phiên đăng nhập. |
| **Android Parent App** | Do Android không cho hạ `versionCode` tại chỗ, để quay lui hoặc vá nhanh cho người dùng đã cài `20002`, xuất bản bản sửa với `androidBuildNumber` cao hơn (`+21` -> `21002`/`21000`), không tái sử dụng `+20`. | Giữ nguyên cấu hình, PIN và TOTP. |
