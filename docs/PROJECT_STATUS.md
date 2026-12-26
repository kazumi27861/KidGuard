# 📊 Trạng thái Dự án & Sẵn sàng Phát hành (`PROJECT_STATUS`)

> **Cập nhật lần cuối:** 2026-12-26 (trên commit `f5bbc35`, chuẩn bị cho `v3.2.5`)  
> **Nguyên tắc dự án:** Miễn phí cho gia đình & giáo dục (`LICENSE`), công khai 100% mã nguồn, **0 ảnh chụp màn hình / 0 keylogger / 0 theo dõi ngầm**, giữ song song 2 chế độ **Cloud Gia Đình (`cloud_shared`)** và **Tự chủ Firebase riêng (`self_hosted`)**.

---

## 1. Phiên bản & Tính năng hiện có (Baseline đã kiểm chứng)

| Thành phần | Công nghệ | Phiên bản hiện tại | Vai trò chính |
|---|---|---|---|
| **PC Agent** (`pc-agent/`) | C# / .NET 8 (Windows Service `SYSTEM` + WPF Tray) | **`v3.2.4`** | Đếm giờ chơi (`20p` liên tục / `20p` nghỉ / `60p` ngày thường), đọc URL video ngắn chỉ trong RAM qua UIA (`Facebook Reels/Watch`, `Instagram Reels`, `TikTok`, `YouTube Shorts`), lọc DNS 4 lớp + SafeSearch + YouTube Restricted, chống lách DNS IPv4/IPv6 mỗi 3s, chặn file lạ `DownloadGuard` SHA-256, mã TOTP 6 số offline, chống tắt 4 lớp quyền `SYSTEM`, tự phục hồi gRPC commands (fallback 8s). |
| **Android Parent App** (`mobile-app/`) | Flutter / Material 3 | **`v3.2.0+15`** | Quản lý 4 Tab (Tổng quan, Lịch sử, Quy tắc, Cài đặt), duyệt 1 chạm SHA-256, mã TOTP 6 số offline, khóa sinh trắc học/PIN, hỗ trợ bản Public 0-JSON (`cloud_shared`) & bản Nội bộ khóa cứng (`KIDGUARD_INTERNAL_ONLY`). |
| **Web App PWA** (`web-app/`) | React + TypeScript + Vite | **`v3.2.0`** (`https://kidguard.pages.dev`) | PWA cho iPhone/iPad (iOS 16.4+ Web Push, Add to Home Screen), khóa PIN 4 số, đồng bộ 4 Tab với Android, hỗ trợ cả `cloud_shared` & `self_hosted` (Safari QR / JSON). |
| **Push Relay** (`cloud-relay/`) | Cloudflare Worker (JS zero-deps) | **`v3.2.0`** | Xác thực Firebase ID Token, rate-limit `60 req / 10 phút / gia đình`, gửi FCM HTTP v1 + Web Push, dọn token chết, xử lý `agreement-request` (cooldown 15 phút). |
| **Bảo mật dữ liệu** (`firestore.rules`) | Cloud Firestore Security Rules | Đồng bộ `v3.2.x` | Cô lập tuyệt đối từng gia đình (`/families/{familyUid}/...` với `request.auth.uid == familyUid`). |

### Tính năng thử nghiệm (Mặc định `false`)
- `experimentalAuditOnlyMode`: Ghi log audit cục bộ (`bypass_events.jsonl`, `healthy_stop.flag`).
- `experimentalAgreementMode`: Thỏa thuận gia đình (`docs/AGREEMENT_MODE.md`, `AgreementRequestViewModel.cs`), cooldown 15 phút phía `cloud-relay/`.

---

## 2. Kết quả kiểm thử thực tế (Phase 2 — Môi trường Windows dev cục bộ)

| Bộ kiểm thử | Lệnh đã chạy | Kết quả thực tế | Ghi chú |
|---|---|---|---|
| **PC Agent (.NET 8 xUnit)** | `dotnet test pc-agent/KidGuard.Tests/KidGuard.Tests.csproj --no-restore` | **170 / 170 PASS** (0 fail, 0 skip) | Có 1 cảnh báo `CS0162` ở `Worker.cs:1612`. |
| **Web App PWA (Vitest + TS Build)** | `npm test -- --run && npm run build` | **58 / 58 PASS**, build **0 lỗi** | Có cảnh báo chunk > 500 kB của Vite (`firebase`, `recharts`, `html5-qrcode`). |
| **Cloudflare Worker (Node test)** | `node --test test/worker.test.mjs test/agreement_rate_limit.test.mjs test/agreement_request.test.mjs` | **21 / 21 PASS** (0 fail) | Chạy offline mock `fetch`/WebCrypto. |
| **Android Parent (Flutter)** | `flutter analyze && flutter test` | **62 / 62 PASS** (`flutter analyze`: 0 issues) | Không chạy được integration test trên thiết bị thật từ CLI này. |
| **Firebase Emulator / Rules tests** | `Get-Command firebase` | **BLOCKED / SKIPPED** | Máy dev chưa cài `firebase` CLI & Emulator Suite. |

---

## 3. Tính tương thích phiên bản & Di trú người dùng hiện tại

- **Tương thích ngược giữa phiên bản:**
  - PC `v3.2.4` dùng chung schema Firestore với Android `v3.2.0+15`, Web App `v3.2.0`, và `cloud-relay` `v3.2.0`.
  - Gia đình cũ nâng cấp từ `<= v3.2.0` tự động di trú file `cloud_session.dat` / `totp_secret.dat` từ `DPAPI LocalMachine` sang `DPAPI CurrentUser` (`SYSTEM`-only ACL) ngay lần đọc đầu tiên (`CloudSessionStore.cs`, `TotpSecretStore.cs`).
  - Gia đình cũ vẫn đang dùng mã PIN yếu (`1234`) không bị khóa đột ngột mà được nhắc đổi trong Tab 4; gia đình tạo mới bị từ chối mã PIN yếu.
  - Hạn mức mặc định mới `20p chơi / 20p nghỉ / 60p ngày thường` áp dụng cho **cấu hình tạo mới**; gia đình đã lưu cấu hình cũ (`30/15`) trong Firestore sẽ giữ nguyên cho tới khi tự chỉnh lại.

---

## 4. Kế hoạch Chất lượng Phát hành (Release Readiness — hướng tới `v3.2.5`)

1. **CI hợp nhất 4 thành phần:** Bổ sung workflow GitHub Actions chạy đồng thời `dotnet test` + `--locked-mode` (`pc-agent`), `flutter analyze && flutter test` (`mobile-app`), `npm test && npm run build` (`web-app`), `npm test` (`cloud-relay`) trên mỗi PR vào `main`. *(Hiện tại `.github/workflows/build-release.yml` mới chạy Android + Worker khi đẩy tag `v*` hoặc dispatch.)*
2. **Kiểm tra Artifact Public trước khi phát hành:** Tự động kiểm tra bản Public không chứa `firebase-admin.json`, `google-services.json` nội bộ, `.pfx` hay secret; sinh và đối chiếu `SHA256SUMS.txt` + ký Sigstore Cosign (`release-verify-and-sign.yml`).
3. **Ký Android Keystore chính thức (lộ trình):** `.github/workflows/build-release.yml` đã hỗ trợ tùy chọn `ANDROID_KEYSTORE_B64`; khi cần phân phối Play Store hoặc cập nhật đè mượt giữa các máy build khác nhau, bổ sung 4 GitHub Secrets để ký cố định.
4. **Hồi phục khi OTA ngắt quãng & Sao lưu cấu hình:** Đảm bảo cửa sổ bảo trì 5 phút + `healthy_stop.flag` tự khóa lại DACL `SYSTEM` nếu bộ cài OTA bị hủy giữa chừng; giữ cơ chế xuất/nhập `.json` ở Tab 4 luôn lọc bỏ secret (`parentTotpSecret`, `parentPinHash`, `parentFcmTokens`).
5. **Xác nhận & hết hạn lệnh từ xa (`v3.2.5`):** Bổ sung `expiresAt` (tránh lệnh `SHUTDOWN`/`LOCK_NOW` cũ từ hôm trước chạy lại khi máy vừa bật) và `acknowledgedAt` / `executedAt` để App Phụ huynh báo rõ máy đã nhận lệnh hay chưa.
6. **Chẩn đoán bảo vệ quyền riêng tư:** Lệnh xuất gói chẩn đoán cục bộ chỉ gom log kỹ thuật (`tray_startup.log`, `autoupdate.log`, trạng thái DNS/Service) — tuyệt đối không kèm token, session `.dat`, hay lịch sử duyệt web.
