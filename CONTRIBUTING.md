# Contributing to KidGuard

Thank you for helping make KidGuard safer and more helpful for families!

## Repository Layout
- `pc-agent/` — Windows Service & Tray (C# / .NET 8)
- `mobile-app/` — Android Parent App (Flutter / Dart)
- `web-app/` — iPhone/iPad & Desktop PWA (React / TypeScript / Vite)
- `cloud-relay/` — Cloudflare Worker FCM & Web Push Relay (JavaScript)
- `firestore.rules` — Tenant-isolated Firestore security rules

## Development & Verification
- **PC Agent:** `dotnet test pc-agent/KidGuard.sln`
- **Mobile App:** `cd mobile-app && flutter analyze && flutter test`
- **Web App:** `cd web-app && npm test && npm run build`
- **Cloud Relay:** `cd cloud-relay && npm test`

> **Static Analysis Note:** CodeQL không hỗ trợ Dart. `mobile-app/` dùng `flutter analyze` + `dart analyze` làm lớp SAST thay thế.

## Security & Privacy Rules
- Never commit secrets (`firebase-admin.json`, `cloud-config.json`, `google-services.json`, `.pfx`, `.snk`, `.env*`).
- Never introduce screenshots, webcam/microphone capture, or global keyboard/mouse hooks.
- Report vulnerabilities privately via GitHub Security Advisories (see [`SECURITY.md`](SECURITY.md)).
