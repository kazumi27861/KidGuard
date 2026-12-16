# KidGuard v3.0.0 — Hướng dẫn triển khai Cloudflare Worker FCM Relay (0đ)

Tài liệu này hướng dẫn từng bước triển khai **`kidguard-fcm-relay`** lên **Cloudflare Workers gói Miễn phí (Free tier: 100.000 lượt gọi/ngày, không cần thẻ tín dụng)** để ứng dụng PC công khai (`KidGuard_Setup_Public.exe`) **không bao giờ phải nhúng `firebase-admin.json`**.

---

## Kiến trúc bảo mật

```text
PC Agent (cloud_shared)
   │  Authorization: Bearer <Firebase ID Token>
   │  POST /send-push { title, body, data }
   ▼
Cloudflare Worker (kidguard-fcm-relay)
   ├─ 1. Xác thực idToken qua Firebase Auth REST -> lấy đúng uid
   ├─ 2. Giới hạn tần suất: tối đa 60 lượt / 10 phút / uid
   ├─ 3. Dùng secret FIREBASE_SERVICE_ACCOUNT_JSON ký JWT (Web Crypto) -> lấy OAuth2 access_token
   ├─ 4. Chỉ đọc parentFcmTokens từ families/{uid}/config/global
   └─ 5. Gửi FCM HTTP v1 (Android priority HIGH, channel kidguard_alerts) & tự xóa token hết hạn
```

- **Không có dependency npm** (`0` package ngoài -> cài đặt và deploy cực nhanh).
- **`firebase-admin.json` chỉ nằm trong Cloudflare Encrypted Secrets**, không có mặt trên GitHub hay máy người dùng cuối.

---

## Chuẩn bị

1. **Tài khoản Cloudflare miễn phí** tại [dash.cloudflare.com](https://dash.cloudflare.com/).
2. **Node.js >= 20** (kiểm tra bằng `node --version`).
3. **Dự án Firebase** đã bật:
   - **Authentication** (Email/Password)
   - **Cloud Firestore** (đã deploy `firestore.rules` bản v3.0.0)
   - **Cloud Messaging (FCM)**
4. Hai thông tin từ Firebase Console:
   - **`FIREBASE_WEB_API_KEY`**: Project Settings -> General -> *Web API Key* (`AIzaSy...`).
   - **`FIREBASE_SERVICE_ACCOUNT_JSON`**: Project Settings -> Service accounts -> *Generate new private key* (tệp JSON tải về, tuyệt đối **không** commit lên Git).

---

## Các bước triển khai

### Bước 1: Mở thư mục `cloud-relay` và chạy unit test

```powershell
cd cloud-relay
node --test test/worker.test.mjs
```

Đảm bảo toàn bộ unit test đều **PASS**.

### Bước 2: Đăng nhập Cloudflare Wrangler

```powershell
npx wrangler login
```

Trình duyệt sẽ mở trang xác nhận của Cloudflare. Nhấn **Allow** để cấp quyền cho Wrangler CLI.

### Bước 3: Nạp 2 Secret được mã hóa lên Cloudflare

> [!TIP]
> Trên Windows PowerShell, dán file JSON nhiều dòng trực tiếp vào prompt tương tác rất dễ bị ngắt dòng sớm. Hãy đọc thẳng từ tệp và truyền vào `stdin` như bên dưới để đảm bảo JSON nguyên vẹn, rồi **xóa bản sao tạm** nếu cần.

**1. Nạp Service Account JSON (`FIREBASE_SERVICE_ACCOUNT_JSON`):**

- Trên **Windows PowerShell**:
  ```powershell
  Get-Content -Raw "C:\duong-dan\toi\firebase-admin.json" | npx wrangler secret put FIREBASE_SERVICE_ACCOUNT_JSON
  ```
- Trên **macOS / Linux (bash/zsh)**:
  ```bash
  npx wrangler secret put FIREBASE_SERVICE_ACCOUNT_JSON < /duong/dan/firebase-admin.json
  ```

**2. Nạp Firebase Web API Key (`FIREBASE_WEB_API_KEY`):**

```powershell
npx wrangler secret put FIREBASE_WEB_API_KEY
```

Dán giá trị `AIzaSy...` khi được hỏi và nhấn Enter.

### Bước 4: Deploy Worker

```powershell
npx wrangler deploy
```

Wrangler sẽ tạo Worker miễn phí và in ra URL dạng:

```text
Published kidguard-fcm-relay
  https://kidguard-fcm-relay.<subdomain-cua-ban>.workers.dev
```

### Bước 5: Kiểm tra `/health`

Mở trình duyệt hoặc chạy PowerShell:

```powershell
Invoke-RestMethod "https://kidguard-fcm-relay.<subdomain-cua-ban>.workers.dev/health"
```

Kết quả chuẩn:

```json
{
  "ok": true,
  "service": "kidguard-fcm-relay",
  "version": "3.0.0"
}
```

### Bước 6: Gắn URL Relay vào KidGuard Cloud Config

Sao chép URL `https://kidguard-fcm-relay.<subdomain-cua-ban>.workers.dev` vào trường `"pushRelayUrl"` trong tệp `cloud-config.json` ở thư mục gốc repo (tạo từ `cloud-config.example.json`) và chạy:

```powershell
.\apply-cloud-config.ps1
```

> [!WARNING]
> Tuyệt đối không đặt nội dung `firebase-admin.json` (`private_key`) vào `cloud-config.json` hoặc bất kỳ tệp client nào.

---

## Kiểm tra local & theo dõi log

- **Chạy thử cục bộ**: tạo tệp `cloud-relay/.dev.vars` (đã được ignore bởi `.gitignore`) gồm `FIREBASE_WEB_API_KEY=...` và `FIREBASE_SERVICE_ACCOUNT_JSON={...}`, sau đó chạy `npx wrangler dev`.
- **Xem log realtime sau khi deploy**:
  ```powershell
  npx wrangler tail
  ```
- **Giới hạn gói Free Cloudflare**: 100.000 request/ngày, 10 ms CPU/request (JWT được ký bằng Web Crypto và OAuth2 access token được cache ~50 phút trong isolate nên mức dùng CPU thực tế rất thấp).
