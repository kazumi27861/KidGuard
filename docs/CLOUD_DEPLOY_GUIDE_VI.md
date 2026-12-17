# ☁️ Checklist Go-Live 5 Phút cho Maintainer — KidGuard v3.0.x (Cloud 0-JSON)

[🏠 Trang chủ (README)](../README.md) | [📘 Hướng dẫn sử dụng (VI)](USER_GUIDE_VI.md) | [⚡ Chi tiết Cloudflare Worker Relay](../cloud-relay/DEPLOY_VI.md)

Tài liệu này là checklist thực chiến giúp **Maintainer (chủ dự án)** triển khai hệ thống phụ trợ **Cloud Gia Đình ("Dùng ngay — 0 file JSON")** hoàn toàn **0 đồng** trên **Firebase Spark + Cloudflare Workers Free** và đóng gói bộ cài công khai **`v3.0.x`** không chứa bất kỳ khóa quản trị (`firebase-admin.json`) nào.

---

## Kiến trúc vận hành Cloud v3.0.x (Tóm tắt)

- **Cô lập dữ liệu theo từng gia đình:** Mọi gia đình đăng ký bằng Email/Mật khẩu được cấp `familyUid` riêng từ Firebase Auth và chỉ đọc/ghi được nhánh `/families/{familyUid}/...` theo [`firestore.rules`](../firestore.rules). Chế độ Tự chủ (`self_hosted`) cũ ở nhánh gốc (`/config/global`, `/devices/...`, `/blocked_logs/...`) vẫn hoạt động song song.
- **Bảo mật 0 khóa trên máy người dùng:** PC Agent không dùng `firebase-admin.json` ở chế độ Cloud; phiên đăng nhập được mã hóa bằng **Windows DPAPI (`DataProtectionScope.LocalMachine`)** trong `cloud_session.dat`. Thông báo đẩy FCM đi qua **Cloudflare Worker (`kidguard-fcm-relay`)** xác thực Firebase ID Token trước khi dùng secret gửi FCM HTTP v1.

---

## Checklist 5 Bước Go-Live (~5 phút)

### Bước 1: Tạo dự án Firebase Spark mới & Deploy `firestore.rules`

> [!IMPORTANT]
> Hãy tạo **1 dự án Firebase Spark mới riêng biệt** (ví dụ `kidguard-cloud-v3`) để tách bạch hoàn toàn với dữ liệu gia đình cá nhân của bạn.

1. Mở [Firebase Console](https://console.firebase.google.com/) → **Add project** → đặt tên dự án mới → **Create project**.
2. **Bật Authentication (Email/Password):**
   - Vào **Build → Authentication → Get started → Sign-in method** → bật **Email/Password** → **Save**.
   - *(Lưu ý: Không cần tạo sẵn user — phụ huynh sẽ tự bấm "Tạo tài khoản mới" ngay trên App Android hoặc PC).*
3. **Tạo Cloud Firestore:**
   - Vào **Build → Firestore Database → Create database** → chọn khu vực **`asia-southeast1` (Singapore)** → **Start in production mode** → **Create**.
4. **Dán & Publish Security Rules v3.0.0:**
   - Vào **Firestore Database → Rules**.
   - Sao chép toàn bộ nội dung tệp [`firestore.rules`](../firestore.rules) (hỗ trợ cả đa gia đình `/families/{familyUid}/...` lẫn chế độ Tự chủ `/config/global`) dán vào khung Rules và bấm **Publish**.

---

### Bước 2: Lấy 4 mã client công khai (`com.kidguard.parent`) & 1 Service Account JSON

1. **Lấy 4 mã client công khai (và `storageBucket` tùy chọn):**
   - Trong Firebase Console, bấm bánh răng **⚙️ → Project settings → tab General**.
   - Tại mục **Web API Key**, sao chép **`apiKey`** (`AIzaSy...`).
   - Cuộn xuống mục **Your apps** → bấm biểu tượng **Android** → nhập chính xác Package Name: **`com.kidguard.parent`** → **Register app** → tải tạm tệp `google-services.json` về máy tính (chỉ để lấy mã công khai, **không** commit tệp này).
   - Mở `google-services.json` vừa tải để lấy các giá trị công khai sau:
     - `projectId` ← `project_info.project_id`
     - `messagingSenderId` ← `project_info.project_number`
     - `storageBucket` ← `project_info.storage_bucket` *(tùy chọn)*
     - `appId` ← `client[0].client_info.mobilesdk_app_id`
     - `apiKey` ← `client[0].api_key[0].current_key` *(khớp Web API Key)*
2. **Tải 1 tệp Service Account JSON (chỉ dùng cho Cloudflare Secret):**
   - Vẫn ở **Project settings (⚙️)** → chuyển sang tab **Service accounts**.
   - Bấm **Generate new private key → Generate key** để tải tệp `...-firebase-adminsdk-...json`.
   - ⚠️ **CẢNH BÁO:** Tệp này **CHỈ** nạp vào Cloudflare Encrypted Secrets ở Bước 3. **TUYỆT ĐỐI KHÔNG** nhúng vào `cloud-config.json`, App Android, bộ cài Public PC hay commit lên Git!

---

### Bước 3: Triển khai `cloud-relay/` lên Cloudflare Workers Free (0đ)

Gói miễn phí của Cloudflare Workers hỗ trợ **100.000 lượt gọi/ngày** (không cần thẻ tín dụng), đủ phục vụ hàng nghìn gia đình. Xem hướng dẫn đầy đủ tại [`cloud-relay/DEPLOY_VI.md`](../cloud-relay/DEPLOY_VI.md).

Chạy các lệnh sau từ thư mục gốc repo:

```powershell
# 0. Kiểm tra unit test của Worker (Node.js >= 20)
node --test cloud-relay\test\worker.test.mjs

# 1. Chuyển vào thư mục Worker và đăng nhập Cloudflare
cd cloud-relay
npx wrangler login

# 2. Nạp Service Account JSON vào Encrypted Secret (pipe từ file để không bị lỗi xuống dòng)
Get-Content -Raw "C:\duong-dan\toi\firebase-admin.json" | npx wrangler secret put FIREBASE_SERVICE_ACCOUNT_JSON

# 3. Nạp Firebase Web API Key (dán chuỗi AIzaSy... khi được hỏi)
npx wrangler secret put FIREBASE_WEB_API_KEY

# 4. Triển khai Worker lên Cloudflare
npx wrangler deploy
```

Sau khi deploy xong, Wrangler sẽ in ra URL Worker (dạng `https://kidguard-fcm-relay.<subdomain>.workers.dev`). Kiểm tra nhanh endpoint `/health`:

```powershell
Invoke-RestMethod "https://kidguard-fcm-relay.<subdomain>.workers.dev/health"
# Kết quả chuẩn: {"ok":true,"service":"kidguard-fcm-relay","version":"3.0.0"}
cd ..
```

---

### Bước 4: Tạo `cloud-config.json` & chạy `.\apply-cloud-config.ps1`

1. Sao chép [`cloud-config.example.json`](../cloud-config.example.json) thành `cloud-config.json` ở thư mục gốc repo *(tệp `cloud-config.json` đã được khóa trong `.gitignore` để không bao giờ bị đẩy nhầm lên Git)*:
   ```powershell
   Copy-Item .\cloud-config.example.json .\cloud-config.json
   ```
2. Mở `cloud-config.json` và điền **5 giá trị công khai** từ Bước 2 + **`pushRelayUrl`** từ Bước 3:
   ```json
   {
     "projectId": "kidguard-cloud-v3",
     "apiKey": "AIzaSy...",
     "appId": "1:123456789012:android:abcdef...",
     "messagingSenderId": "123456789012",
     "storageBucket": "kidguard-cloud-v3.firebasestorage.app",
     "pushRelayUrl": "https://kidguard-fcm-relay.<subdomain>.workers.dev"
   }
   ```
3. Kiểm tra thử (`-DryRun`) rồi áp dụng một chạm vào cả PC và Android:
   ```powershell
   .\apply-cloud-config.ps1 -DryRun
   .\apply-cloud-config.ps1
   ```
   - Script sẽ tự động kiểm tra hợp lệ, **chặn cứng** nếu phát hiện trường bí mật (`private_key`, `client_email`, `service_account`), và cập nhật đồng thời:
     - `pc-agent\KidGuard.Shared\Constants\CloudDefaults.cs`
     - `mobile-app\lib\config\cloud_defaults.dart`

---

### Bước 5: Kiểm thử 3 Stack, Build Bản Public & Phát hành Release `v3.0.0`

1. **Chạy toàn bộ cổng kiểm thử trước khi đóng gói:**
   ```powershell
   # PC Agent (.NET 8)
   C:\Users\Admin\.dotnet\dotnet.exe build pc-agent\KidGuard.sln -c Release --no-incremental
   C:\Users\Admin\.dotnet\dotnet.exe test pc-agent\KidGuard.Tests\KidGuard.Tests.csproj --verbosity normal

   # Mobile App (Flutter)
   Push-Location mobile-app
   C:\Users\Admin\flutter\bin\flutter.bat analyze --no-pub
   C:\Users\Admin\flutter\bin\flutter.bat test
   Pop-Location

   # Cloudflare Worker (Node.js)
   node --test cloud-relay\test\worker.test.mjs
   ```

2. **Build bản phát hành PC & Android Public:**
   ```powershell
   # 1. Chạy script build tổng (publish PC .NET 8 single-file + build KidGuard-Parent-Public.apk với KIDGUARD_PUBLIC_BUILD=1)
   .\build-release.bat

   # 2. Biên dịch bộ cài PC Public (0 file firebase-admin.json nhúng bên trong) -> releases\PC\KidGuard_Setup_Public.exe
   & "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" /DPUBLIC_BUILD pc-agent\installer\KidGuard_Setup.iss
   ```
   *(Lưu ý: Đảm bảo không có tệp `google-services.json` trong `mobile-app\android\app\` khi phát hành bản APK Public, hoặc dùng cờ `KIDGUARD_PUBLIC_BUILD=1` như `build-release.bat` đã cấu hình sẵn).*

3. **Tạo `SHA256SUMS.txt` chuẩn cho hệ thống OTA:**
   ```powershell
   $exeHash = (Get-FileHash .\releases\PC\KidGuard_Setup_Public.exe -Algorithm SHA256).Hash.ToLowerInvariant()
   $apkHash = (Get-FileHash .\releases\Android\KidGuard-Parent-Public.apk -Algorithm SHA256).Hash.ToLowerInvariant()
   $sums = "$exeHash  KidGuard_Setup_Public.exe`n$apkHash  KidGuard-Parent-Public.apk`n"
   [System.IO.File]::WriteAllText((Resolve-Path .\releases).Path + "\SHA256SUMS.txt", $sums, (New-Object System.Text.UTF8Encoding($false)))
   Get-Content .\releases\SHA256SUMS.txt
   ```

4. **Phát hành GitHub Release (ví dụ `v3.0.3`):**
   - Kiểm tra lần cuối: `KidGuard_Setup_Public.exe` và `KidGuard-Parent-Public.apk` tuyệt đối **không** chứa `firebase-adminsdk` hay `BEGIN PRIVATE KEY`.
   - Tạo tag & Release (ví dụ **`v3.0.3`**) trên GitHub, chỉ đính kèm **3 tệp công khai**:
     1. `releases\PC\KidGuard_Setup_Public.exe`
     2. `releases\Android\KidGuard-Parent-Public.apk`
     3. `releases\SHA256SUMS.txt`
   - *(Mẹo cho Maintainer)*: Nếu không muốn giữ mã client công khai (`projectId`, `apiKey`...) của dự án Cloud cộng đồng trong lịch sử Git công khai, bạn có thể giữ `CloudDefaults.cs` và `cloud_defaults.dart` ở trạng thái rỗng trên Git, chỉ chạy `.\apply-cloud-config.ps1` ngay trước bước `build-release.bat`, rồi khôi phục lại file mặc định sau khi xuất Release. Nếu muốn GitHub Actions build tự động bản Cloud dùng chung, hãy đảm bảo `cloud-config.json` vẫn không bị commit.
