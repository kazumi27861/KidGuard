# KidGuard v3.3.0 — Kết quả Kiểm thử Hồi quy (`KG-330-01` .. `KG-330-35`)

> Báo cáo trung thực kết quả thực thi thực tế trên nhánh `fix/v3.3.0-final-audit`.
> Phân biệt tuyệt đối giữa **PASS tự động**, **PASS trên thiết bị thật**, **FAIL**, **BLOCKED** và **Chưa kiểm thử**.

---

## 1. Tổng hợp các bộ kiểm thử tự động đã chạy thực tế

| Bộ kiểm thử | Lệnh thực thi | Đạt (PASS) | Thất bại (FAIL) | Bỏ qua (SKIP) | Ghi chú |
|---|---|---:|---:|---:|---|
| **PC Agent — PUBLIC** | `dotnet test pc-agent\KidGuard.sln -c Release -p:KidGuardInternalOnly=false` | **195** | 0 | 0 | Gồm `V330DataPreservationTests` + `V330FinalAuditTests` |
| **PC Agent — INTERNAL** | `dotnet test pc-agent\KidGuard.sln -c Release -p:KidGuardInternalOnly=true` | **195** | 0 | 0 | Gồm `KidStudyAiControlTests` + `V330FinalAuditTests` |
| **Android — Static Analysis** | `flutter analyze --no-pub` (trong `mobile-app/`) | **0 issues** | 0 | 0 | Sạch hoàn toàn |
| **Android — Unit & Widget** | `flutter test` (trong `mobile-app/`) | **98** | 0 | 0 | Tăng từ 97 -> 98 bài |
| **Web PWA — Vitest** | `npm.cmd test` (trong `web-app/`, 9 tệp) | **63** | 0 | 0 | Tăng từ 60 -> 63 bài |
| **Web PWA — Build & Bundle** | `npm.cmd run build` (`tsc -b && vite build`) | **OK** | 0 | 0 | `firebase-firestore` giảm `693 kB -> 550.68 kB`, `firebase-messaging` lazy `26.98 kB` |
| **Cloudflare Worker Relay** | `node --test cloud-relay/test/*.mjs` | **21** | 0 | 0 | Giữ nguyên 21/21 PASS |
| **Firebase Firestore Emulator** | `scripts\test-firestore-rules-emulator.ps1` (`firebase-tools@14`, JDK 21) | **3/3 bộ** (28 assertions) | 0 | 0 | Chạy thực tế trên Emulator cho cả `firestore.cloud-shared.rules`, `firestore.self-hosted.rules`, `firestore.rules` |
| **Version Sync Check** | `scripts\sync-version.ps1 -Check` | **9/9 tệp** | 0 | 0 | Khớp `3.3.0` / `3.3.0+20` |

---

## 2. Bảng đối chiếu chi tiết 35 ca kiểm thử (`KG-330-01` .. `KG-330-35`)

| Mã ca | Kịch bản kiểm thử | Trạng thái | Bằng chứng / Ghi chú trung thực |
|---|---|---|---|
| **KG-330-01** | Nâng cấp `3.2.5` -> `3.3.0` | **PASS tự động** *(Chưa kiểm thử máy Windows thật)* | `V330FinalAuditTests.KG330_01_To_04_*("3.2.5")` chạy thật `setup-actions.ps1` trên thư mục cô lập; cần thử bộ cài `.exe` trên máy Windows thử nghiệm. |
| **KG-330-02** | Nâng cấp `3.2.6` -> `3.3.0` | **PASS tự động** *(Chưa kiểm thử máy Windows thật)* | `V330FinalAuditTests.KG330_01_To_04_*("3.2.6")`. |
| **KG-330-03** | Nâng cấp `3.2.7` -> `3.3.0` | **PASS tự động** *(Chưa kiểm thử máy Windows thật)* | `V330FinalAuditTests.KG330_01_To_04_*("3.2.7")`. |
| **KG-330-04** | Cài đè lại cùng phiên bản `3.3.0` | **PASS tự động** *(Chưa kiểm thử máy Windows thật)* | `V330FinalAuditTests.KG330_01_To_04_*("3.3.0")`. |
| **KG-330-05** | Backup thiếu một tệp | **PASS tự động** | `V330FinalAuditTests.KG330_05_And_06_*` xóa 1 tệp -> `VerifyBackup` từ chối (exit != 0). |
| **KG-330-06** | Backup sai SHA-256 | **PASS tự động** | `V330FinalAuditTests.KG330_05_And_06_*` sửa 1 byte -> `VerifyBackup` từ chối. |
| **KG-330-07** | Ổ đĩa đầy khi backup | **Chưa kiểm thử** *(không có phân vùng đĩa đầy giả lập trên máy phát triển)* | Đường lỗi `File.Copy` / kiểm tra kích thước / `catch -> Restore-PreviousRuntimeState -> exit 10` đã cài đặt; cần thử trên VHD nhỏ (VD: 5 MB) trên máy Windows thử nghiệm. |
| **KG-330-08** | PowerShell không khởi chạy được | **PASS tự động (kiểm tra cấu trúc script)** *(Chưa kiểm thử runtime `.exe`)* | `V330FinalAuditTests.KG330_08_And_09_*` xác nhận `KidGuard_Setup.iss` kiểm tra `(not ExecOk) or (ResultCode <> 0)` và đã gỡ bỏ hoàn toàn fallback `sc/taskkill`. |
| **KG-330-09** | `PreInstall` trả mã lỗi khác `10` | **PASS tự động (kiểm tra cấu trúc script)** *(Chưa kiểm thử runtime `.exe`)* | Điều kiện `ResultCode <> 0` chặn mọi mã lỗi khác 0. |
| **KG-330-10** | `local_config.json` bị hỏng | **PASS tự động** | `V330FinalAuditTests.KG330_10_32_33_*` xác nhận khôi phục đúng `DeviceId` từ backup đã xác minh, không sinh GUID mới. |
| **KG-330-11** | `daily_stats.json` bị hỏng | **PASS tự động** | `V330DataPreservationTests.P0_Scenario4_*` cách ly tệp hỏng vào `quarantine/` và giữ nguyên kho bền vững. |
| **KG-330-12** | Mất điện trong quá trình ghi dữ liệu | **PASS tự động** | `V330FinalAuditTests.KG330_12_15_16_18_19_34_*` (tệp `.tmp` cắt cụt không làm hỏng dữ liệu chính). |
| **KG-330-13** | Khởi động lại máy lúc `23:59` | **PASS tự động** | `V330DataPreservationTests.P0_Scenario1_*` (4.500s, 7 chặn, 12p thưởng được giữ nguyên). |
| **KG-330-14** | Chuyển ngày qua `00:00` | **PASS tự động** | `V330DataPreservationTests.P0_Scenario1_*` chốt ngày cũ trước khi khởi tạo ngày mới `00:01`. |
| **KG-330-15** | Máy ngủ qua đêm | **PASS tự động** | `V330FinalAuditTests.KG330_12_15_16_18_19_34_*`. |
| **KG-330-16** | Mất Internet 72 giờ rồi kết nối lại | **PASS tự động** | `V330DataPreservationTests.P0_Scenario3_*` + `V330FinalAuditTests.KG330_12_15_16_18_19_34_*`. |
| **KG-330-17** | Lịch sử 365 ngày | **PASS tự động** | `V330DataPreservationTests.P0_Scenario5And6_*` kiểm chứng đủ mốc `1, 7, 8, 14, 15, 30, 90, 365` ngày. |
| **KG-330-18** | Đồng bộ lặp lại 100 lần | **PASS tự động** | `V330FinalAuditTests.KG330_12_15_16_18_19_34_*` (100 vòng `HydrateFromCloud` không lệch giây). |
| **KG-330-19** | Không nhân đôi phút thưởng | **PASS tự động** | `V330FinalAuditTests.KG330_12_15_16_18_19_34_*` + `KidStudyIntegrationTests`. |
| **KG-330-20** | Không thay đổi `DeviceId` | **PASS tự động** | `V330FinalAuditTests.KG330_01_To_04_*` & `KG330_10_32_33_*` (`PostUpgradeVerify` đối chiếu trực tiếp). |
| **KG-330-21** | Standard User không xóa được lịch sử | **PASS tự động** *(Chưa kiểm thử bằng phiên Standard User thật trên Windows)* | `V330FinalAuditTests.KG330_21_And_22_*`: Service IPC chặn hạ điểm/giả mạo; `setup-actions.ps1` đã xóa `Users:M` và áp `Users:RX` trên `history/` + `daily_stats.json*`. |
| **KG-330-22** | Standard User không sửa được backup | **PASS tự động** *(Chưa kiểm thử bằng phiên Standard User thật trên Windows)* | `setup-actions.ps1` áp `Invoke-CheckedIcacls` chỉ `SYSTEM + Administrators:F` trên `KidGuard_Backups` (không cấp quyền cho `Users`). |
| **KG-330-23** | Cloud Shared cách ly hai gia đình | **PASS tự động (Firestore Emulator thật)** | `scripts/firestore-rules-tests/rules.test.mjs` chặn toàn bộ read/list/write/delete/batch chéo gia đình + chặn root paths + chặn spoof `familyUid`/ngày sai. |
| **KG-330-24** | Self Hosted kiểm tra quyền chủ sở hữu | **PASS tự động (Firestore Emulator thật)** | `scripts/firestore-rules-tests/rules.test.mjs`: cho nâng cấp legacy -> claim `ownerUid` -> cho co-parent sửa quy tắc nhưng chặn chiếm quyền `ownerUid` -> chặn tài khoản lạ cùng dự án. |
| **KG-330-25** | Android cài đè từ `versionCode 2019` | **PASS tự động (công thức)** *(Chưa kiểm thử cài đè trên điện thoại thật)* | `v330_parity_and_history_test.dart` xác nhận `20002 > 2019` và `20000 > 4019`; `aapt2` bản build trước đã xác minh `versionCode='20002'`. |
| **KG-330-26** | Web PWA cập nhật giữ phiên đăng nhập | **PASS tự động** *(Chưa kiểm thử live trên Chrome/Safari iOS)* | `web-app/src/__tests__/v330.test.ts` + `sw.test.ts`: không còn `skipWaiting()` vô điều kiện trong `install`, bảo toàn Auth/IndexedDB. |
| **KG-330-27** | Màn hình `390px` chữ `150%` không tràn | **PASS tự động (kiểm tra layout nguồn)** *(Chưa đo DOM trực tiếp trên Chromium/Safari thật)* | `web-app/src/__tests__/v330.test.ts`: thay `grid-cols-2` bằng `minmax(min(100%, 10rem), 1fr)` + `min-w-0` + `flex-wrap`; Flutter thêm `textScale <= 1.35`. |
| **KG-330-28** | PC `3.2.7` và PC `3.3.0` chạy song song | **PASS tự động** *(Chưa thử 2 PC live song song)* | `v330_parity_and_history_test.dart` kiểm chứng `pc_legacy_327` (`unconfirmed`) và `pc_modern_330` (`applied`) đồng thời. |
| **KG-330-29** | Android và Web cập nhật chính sách hai chiều | **PASS tự động (hợp đồng dữ liệu)** *(Chưa chạy live 2 thiết bị)* | `v330_parity_and_history_test.dart` + `web-app/src/__tests__/v330.test.ts` khớp 100% trường & enum. |
| **KG-330-30** | Chính sách chung áp dụng đúng cho nhiều máy | **PASS tự động** | `V330DataPreservationTests` + `V31CoreTests` + `v330_parity_and_history_test.dart`. |
| **KG-330-31** | Đăng xuất và chuyển tài khoản không lộ dữ liệu | **PASS tự động** | `web-app/src/__tests__/v330.test.ts` (`FirestorePathProvider` tách phạm vi) + `KIDGUARD_CLEAR_SW_SENSITIVE_STATE` + Flutter `v30_cloud_test.dart`. |
| **KG-330-32** | Phục hồi dữ liệu từ backup đã xác minh | **PASS tự động** | `V330FinalAuditTests.KG330_10_32_33_*` (`RestoreBackup` khôi phục đúng file & SHA-256). |
| **KG-330-33** | Nâng cấp liên tiếp nhiều lần | **PASS tự động** | `V330FinalAuditTests.KG330_10_32_33_*` (3 lần liên tiếp tạo 3 thư mục `pre_upgrade_*` riêng biệt, không xóa backup cũ). |
| **KG-330-34** | Reset bộ đếm hợp lệ không làm mất lịch sử ngày cũ | **PASS tự động** | `V330FinalAuditTests.KG330_12_15_16_18_19_34_*` (`isAuthorizedParentReset = true` giữ nguyên ngày `2026-12-27`). |
| **KG-330-35** | Thống kê Android, Web và PC thống nhất | **PASS tự động (schema & parser)** *(Chưa đối chiếu trực quan 3 thiết bị thật)* | Chung schema `dailyStats/{date}` (`activeSeconds`, `blockedCount`, `rewardMinutes`, `appUsage`) trên cả 3 nền tảng. |

---

## 3. Các kiểm thử thiết bị thật chưa thực hiện (cần chạy trước khi phát hành Stable)

- **Windows thử nghiệm (tách khỏi máy gia đình):** Chạy cài đè thực tế bộ cài `.exe` từ `3.2.5/3.2.6/3.2.7` -> `3.3.0`; kiểm tra đăng nhập tài khoản Standard User cố xóa `C:\ProgramData\KidGuard\history` và `C:\ProgramData\KidGuard_Backups` (phải bị Windows từ chối `Access Denied`), trong khi `KidGuard.Tray` vẫn ghi lịch sử thành công qua `KidGuardService`; kiểm tra ổ đĩa đầy (VHD nhỏ) buộc `PreInstall` hủy và khôi phục Service/Tray.
- **Android thật (`adb devices` hiện trống):** Cài đè APK đúng chữ ký từ `versionCode 2019`, chạy `scripts/benchmark-android-device.ps1` (10 lần mở nguội, PSS RAM sau 50 lần chuyển tab), kiểm tra chữ lớn `150%–200%` sáng/tối.
- **Trình duyệt & Safari iPhone PWA:** Đo `document.documentElement.scrollWidth <= window.innerWidth` ở `320..1440px` × `100%..200%`, chụp ảnh sáng/tối, kiểm tra cập nhật Service Worker trên Safari iOS không mất phiên đăng nhập.
