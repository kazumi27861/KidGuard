# Hướng dẫn triển khai KidGuard Web App (PWA) miễn phí 0đ có HTTPS

KidGuard Web App (`web-app/`) là ứng dụng web dành cho phụ huynh dùng **iPhone (iOS 16.4+), iPad, Android hoặc trình duyệt máy tính**, đồng bộ thời gian thực với máy tính Windows của bé và tương thích 100% với app Android hiện tại.

> [!TIP]
> **Dùng ngay không cần tự triển khai:** Bản Web App PWA cộng đồng chính thức đã được triển khai sẵn HTTPS trên Cloudflare Pages tại **https://kidguard.pages.dev** (đã cấu hình sẵn `webAppId`, `vapidKey` cho Web Push và `WEB_APP_URL` trên Cloud Relay). Phụ huynh dùng iPhone chỉ cần mở link trên bằng **Safari → Thêm vào Màn hình chính** (xem Mục 4 bên dưới). Các bước ở Mục 1–3 bên dưới chỉ dành cho Maintainer hoặc người tự dựng hạ tầng riêng.

> **Yêu cầu bắt buộc (khi tự deploy):** Để đăng nhập Firebase và bật **Thông báo đẩy (Web Push)** trên iPhone/trình duyệt, Web App **phải chạy trên HTTPS**. Hai cách triển khai bên dưới đều **miễn phí 0đ** và cấp chứng chỉ HTTPS tự động.

---

## 1. Chọn 1 trong 2 cách triển khai HTTPS miễn phí 0đ

### Cách 1 (Khuyên dùng): Cloudflare Pages

Cloudflare Pages kết nối trực tiếp với kho GitHub, tự động build mỗi khi push code và có tốc độ truy cập tại Việt Nam rất nhanh.

1. Đăng nhập [Cloudflare Dashboard](https://dash.cloudflare.com/) → chọn **Workers & Pages** → **Create** → tab **Pages** → **Connect to Git**.
2. Chọn kho lưu trữ GitHub chứa dự án **KidGuard**.
3. Điền cấu hình build như sau:
   - **Production branch:** `main`
   - **Root directory (Advanced / Path):** `web-app`
   - **Build command:** `npm run build`
   - **Build output directory:** `dist`
4. Bấm **Save and Deploy**. Sau khoảng 1–2 phút, bạn sẽ nhận được đường dẫn HTTPS dạng:
   ```text
   https://<ten-du-an>.pages.dev
   ```
   *(Cloudflare Pages tự hỗ trợ SPA fallback khi có `index.html` ở thư mục `dist`, hoặc có thể gắn tên miền riêng miễn phí ngay trong mục Custom domains.)*

---

### Cách 2: Firebase Hosting

Phù hợp nếu bạn muốn quản lý Web App chung ngay trong dự án Firebase hiện tại.

1. Cài Firebase CLI (nếu chưa có) và build Web App:
   ```powershell
   npm install -g firebase-tools
   firebase login
   Set-Location .\web-app
   npm install
   npm run build
   ```
2. Khởi tạo Hosting trong thư mục `web-app` (hoặc thư mục gốc dự án):
   ```powershell
   firebase init hosting
   ```
   Chọn các tùy chọn sau khi được hỏi:
   - **Project:** Chọn dự án Firebase KidGuard của bạn.
   - **Public directory:** `dist` *(nếu chạy trong `web-app/`, hoặc `web-app/dist` nếu chạy ở thư mục gốc)*.
   - **Configure as a single-page app (rewrite all urls to /index.html)?** Chọn **Yes** (`** -> /index.html`).
   - **Overwrite `dist/index.html`?** Chọn **No**.
3. Đẩy lên Firebase Hosting:
   ```powershell
   firebase deploy --only hosting
   ```
4. Bạn sẽ nhận được đường dẫn HTTPS miễn phí:
   ```text
   https://<project-id>.web.app
   ```

---

## 2. Bước bắt buộc: Thêm tên miền vào Firebase Authorized domains

Nếu bỏ qua bước này, đăng nhập Google / Email trên Web App sẽ báo lỗi `auth/unauthorized-domain`.

1. Mở [Firebase Console](https://console.firebase.google.com/) → chọn dự án KidGuard của bạn.
2. Vào **Authentication** → tab **Settings** → mục **Authorized domains**.
3. Bấm **Add domain** và thêm tên miền Web App vừa triển khai (chỉ nhập tên miền, không có `https://`), ví dụ:
   - `kidguard-web.pages.dev` *(nếu dùng Cloudflare Pages)*
   - hoặc `<project-id>.web.app` *(nếu dùng Firebase Hosting)*
   - hoặc tên miền riêng của bạn (nếu có).

---

## 3. Bật Thông báo đẩy (Web Push) cho iPhone & trình duyệt

Để Web App nhận thông báo tức thì khi bé truy cập trang web bị chặn hoặc xin thêm giờ:

### Bước 3.1: Lấy `webAppId` và `VAPID Key` trên Firebase Console
1. **Lấy `webAppId`:**
   - Vào **Project settings** (biểu tượng bánh răng) → tab **General** → kéo xuống mục **Your apps**.
   - Nếu chưa có Web App, bấm biểu tượng **`</>` (Add Web app)**, đặt tên (ví dụ `KidGuard Web`) rồi đăng ký.
   - Sao chép giá trị `appId` của Web App (dạng `1:xxxx:web:yyyy`).
2. **Lấy `VAPID Key` (Web Push certificate):**
   - Trong **Project settings**, chuyển sang tab **Cloud Messaging**.
   - Kéo xuống mục **Web configuration** → **Web Push certificates** → bấm **Generate key pair**.
   - Sao chép chuỗi **Key pair** (còn gọi là VAPID public key).

### Bước 3.2: Nạp vào cấu hình Web App
- **Cách A (cho quản trị viên phát hành dùng chung — Cloud Shared):**
  1. Mở tệp `cloud-config.json` ở thư mục gốc (tạo từ `cloud-config.example.json` nếu chưa có) và điền hai trường:
     ```json
     "webAppId": "1:xxxx:web:yyyy",
     "vapidKey": "Bxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx"
     ```
  2. Chạy lệnh đồng bộ riêng cho Web App (không đụng tới PC Agent hay Android App):
     ```powershell
     .\apply-cloud-config.ps1 -WebOnly
     ```
  3. Build lại / push lên Git để Cloudflare Pages (hoặc `firebase deploy --only hosting`) cập nhật `web-app/src/config/cloudDefaults.ts`.
- **Cách B (nhập trực tiếp trên trình duyệt):**
  - Mở Web App → vào **Tab 4 (Cài đặt)** → nhập trực tiếp `webAppId` và `VAPID Key` rồi lưu.

### Bước 3.3 (Khuyên dùng): Đặt biến `WEB_APP_URL` trên Cloudflare Worker `cloud-relay/`
Để khi phụ huynh **bấm vào thông báo đẩy** sẽ mở thẳng đúng địa chỉ Web App HTTPS:
1. Vào **Cloudflare Dashboard** → **Workers & Pages** → chọn Worker `kidguard-fcm-relay` → **Settings** → **Variables and Secrets** → thêm biến môi trường dạng Plaintext:
   - **Name:** `WEB_APP_URL`
   - **Value:** `https://<ten-mien-web-app-cua-ban>` *(bắt buộc bắt đầu bằng `https://`)*
2. Hoặc cấu hình qua CLI trong `cloud-relay/` rồi deploy lại Worker (`npx wrangler deploy`).

---

## 4. Hướng dẫn cài đặt & bật thông báo trên iPhone (iOS 16.4+)

Apple chỉ cho phép Web Push trên iPhone khi ứng dụng web được **cài ra Màn hình chính từ trình duyệt Safari**:

1. Mở đường dẫn HTTPS của KidGuard Web App bằng trình duyệt **Safari** trên iPhone *(không dùng Chrome hoặc trình duyệt trong Zalo/Facebook)*.
2. Bấm nút **Chia sẻ (Share)** — biểu tượng hình vuông có mũi tên hướng lên ở thanh dưới cùng.
3. Kéo xuống và chọn **Thêm vào Màn hình chính (Add to Home Screen)** → bấm **Thêm (Add)**.
4. Quay ra Màn hình chính của iPhone và **mở KidGuard từ biểu tượng vừa cài** *(chạy ở chế độ toàn màn hình PWA)*.
5. Đăng nhập tài khoản phụ huynh → chuyển sang **Tab 4 (Cài đặt)** → bấm **Bật Thông báo đẩy** và chọn **Cho phép (Allow)** khi iOS hỏi quyền thông báo.

> **Lưu ý:** Nếu bạn đã bật thông báo trên Android và giờ bật thêm trên iPhone, cả hai thiết bị đều nhận được cảnh báo song song vì mỗi thiết bị tự đăng ký một token riêng trong `parentFcmTokens`.
