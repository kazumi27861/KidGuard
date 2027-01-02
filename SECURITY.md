# Security Policy (`SECURITY.md`)

## Supported Versions

| Version | Supported |
|---|---|
| `3.3.x` | ✅ Supported (security & bug fixes) |
| `3.2.x` | ⚠️ Security fixes only — please upgrade to `3.3.x` |
| `< 3.2.0` | ❌ End of life — please upgrade to `3.3.x` |

---

## 1. What KidGuard DOES NOT Do

KidGuard is built to help families manage screen time and filter harmful content **without surveilling children**. KidGuard explicitly does **NOT**:

- Capture screenshots, screen recordings, webcam video, or microphone audio.
- Install a keylogger or any global keyboard/mouse hook.
- Read personal messages, emails, chat logs, passwords, or private documents.
- Track GPS location or physical movements.
- Upload full browsing histories to the cloud — only active app names (or short-video platform labels such as `Facebook Reels` / `YouTube Shorts` classified strictly in RAM via Windows UI Automation without saving or sending full URLs), screen-time durations, and **blocked** domain/file events are synced.
- Bundle any hidden telemetry, analytics SDKs, or advertising trackers.
- Require closed-source cloud servers — every family's data is strictly isolated under `/families/{uid}/...` in `cloud_shared` mode, or stored 100% inside the family's own Firebase Spark project in `self_hosted` mode.

---

## 2. Data Flow Architecture

```mermaid
flowchart LR
    subgraph PC["Windows PC (pc-agent/)"]
        LOCAL["Local-only state<br/>• cloud_session.dat (DPAPI CurrentUser / SYSTEM-only ACL)<br/>• totp_secret.dat (DPAPI CurrentUser / SYSTEM-only ACL)<br/>• Local DNS filter & SafeSearch<br/>• daily_stats.json / offline queues"]
        SVC["KidGuard.Service (NT AUTHORITY\\SYSTEM)"]
        TRAY["KidGuard.Tray (asInvoker)"]
        SVC <-->|"Named Pipe Proxy"| TRAY
        LOCAL --- SVC
    end

    subgraph GH["GitHub Releases"]
        OTA["Release Binary + SHA256SUMS.txt<br/>(Cosign keyless signed)"]
    end

    subgraph CLOUD["Firebase Spark (cloud_shared or self_hosted)"]
        FS[("Cloud Firestore<br/>• config/global<br/>• devices/{id} (app name, time, rules)<br/>• blocked_logs (blocked domain/file only)")]
    end

    subgraph RELAY["Cloudflare Worker (cloud-relay/)"]
        WK["FCM HTTP v1 + Web Push Relay<br/>• Verifies Firebase ID token<br/>• Rate-limited (60 req / 10m / family)"]
    end

    subgraph PARENT["Parent Devices"]
        MOB["Android App (mobile-app/)"]
        WEB["iOS/Desktop PWA (web-app/)"]
    end

    GH -.->|"OTA autoUpdatePc (HTTPS + SHA-256)"| SVC
    SVC -->|"Minimal synced events"| FS
    SVC -->|"Bearer ID token (cloud_shared)"| WK
    WK -->|"Push alerts"| MOB
    WK -->|"Web Push"| WEB
    FS <-->|"Firestore Security Rules"| MOB
    FS <-->|"Firestore Security Rules"| WEB
```

- **Local-only on PC:** Session tokens (`cloud_session.dat`) and TOTP secrets (`totp_secret.dat`) are encrypted with **Windows DPAPI `DataProtectionScope.CurrentUser`** under the `NT AUTHORITY\SYSTEM` profile and restricted via NTFS ACL exclusively to `SYSTEM` (revoking `BUILTIN\Administrators` and `BUILTIN\Users`). Legacy `<= v3.2.0` files encrypted with `LocalMachine` migrate automatically on first read. `KidGuard.Tray.exe` never reads these `.dat` files directly; all auth goes through the Named Pipe Proxy.
- **Minimal cloud sync:** Only active app name, screen-time counters, parent-configured rules/schedules, approval requests (with file SHA-256 hash when applicable), and blocked-event records cross into Firestore.

### Trust Boundary: `cloud_shared` vs `self_hosted`
- **`cloud_shared`:** The shared Firebase project (`kidguard-cloud-31680`) and Cloudflare Worker (`kidguard-fcm-relay`) are operated by the project maintainer. While `firestore.rules` strictly isolates families from one another (`request.auth.uid == familyUid`), the Firebase project administrator technically retains console access to the shared backend.
- **`self_hosted`:** Families requiring zero third-party operator trust should choose `self_hosted` mode using their own Firebase Spark project.

---

## 3. Threat Model

| Actor / Scenario | Protected by KidGuard? | Scope & Honest Limitations |
|---|---|---|
| **Everyday child (Standard Windows user)** | ✅ **Strong** | DNS/SafeSearch filtering, DoH/Incognito policies, DownloadGuard SHA-256 blocking, VPN process shielding, PIN/TOTP-protected uninstall shield. |
| **Tech-savvy child (attempts Task Manager End Task, VPN, alternate browsers, clock rollback, or reading `.dat` files on a single-Administrator PC)** | ✅ **Strong (4-layer `SYSTEM` anti-tamper + `SYSTEM`-only DPAPI)** | Uses **only lawful Windows APIs** (`NT AUTHORITY\SYSTEM`, no rootkit, no DLL injection, no Task Manager hiding, no `DisableTaskMgr`): (1) `KidGuardService` launches `KidGuard.Tray.exe` directly via `WTSQueryUserToken`/`CreateProcessAsUser` (hidden from Startup Apps), (2) Service & Process DACLs deny Stop/Terminate/Delete to `BUILTIN\Administrators` until parent PIN/TOTP maintenance unlock or SHA-256 OTA update, (3) 3-tier recovery: **4s Tray Watchdog** (60s FCM alert cooldown), **1s Service Recovery** (`restart/1000`), and **`KidGuardSystemWatchdog`** (`SYSTEM`, every 2m), and (4) `SYSTEM`-only DPAPI (`CurrentUser`) + ACL on `cloud_session.dat` / `totp_secret.dat`. **Honest limit:** an Administrator with advanced skills who manually elevates to `NT AUTHORITY\SYSTEM` (e.g., `PsExec -s`) or boots into **Windows Safe Mode** can still bypass or remove user-mode services. |
| **Shoulder-surfing static parent PIN** | ✅ **Strong (with TOTP)** | Weak default PINs (e.g. `1234`, `0000`, `1111`) are rejected on new setup. Enable **"One-time code only on PC"** to require offline RFC 6238 6-digit TOTP codes rotating every 15 minutes. |
| **OTA Auto-Update (`autoUpdatePc`)** | ⚠️ **Moderate (SHA-256 over HTTPS)** | `KidGuard.Service` (`SYSTEM`) downloads the installer and `SHA256SUMS.txt` from GitHub Releases over HTTPS and verifies the SHA-256 digest before silently updating. **Honest limit:** both the binary and `SHA256SUMS.txt` come from the same GitHub repository/account, so this trusts GitHub account security. Future direction: pin Cosign/Ed25519 signature verification directly inside the updater. |
| **External malware masquerading as downloaded installer/script** | ✅ **Strong** | `DownloadGuard` blocks untrusted `.exe`/`.msi`/script launches from `Downloads` and USB unless approved with exact **SHA-256** verification. |
| **Bypassing Wi-Fi / OS boot outside Windows** | ❌ **Out of scope** | Cannot stop booting from an external USB OS without BIOS password + BitLocker, or using an unmanaged phone/4G hotspot. See `docs/ROUTER_SETUP.md` for optional home-network DNS hardening. |

---

## 4. Reporting a Vulnerability

If you discover a security vulnerability in KidGuard, please report it **privately** rather than opening a public issue:

- **Primary channel:** GitHub Private Vulnerability Reporting / Security Advisory on `kazumi27861/KidGuard` (**Security → Advisories → Report a vulnerability**).
- **Response target:** Initial acknowledgment within **72 hours**.

Please include steps to reproduce, affected component/version, and potential impact. Do not include live family credentials or private keys in reports.

---

## 5. Full Source Transparency & Binary Verification

All **4 core components** of KidGuard are publicly auditable in this repository:

- `pc-agent/` — Windows Service & Tray Agent (C# / .NET 8)
- `mobile-app/` — Android Parent App (Flutter / Dart)
- `web-app/` — iPhone/iPad & Desktop PWA (React / TypeScript / Vite)
- `cloud-relay/` — Push Notification Relay (Cloudflare Worker / JavaScript)

Security & integrity verification for published releases:
- **`SHA256SUMS.txt`:** Included with every GitHub Release for manual verification via `Get-FileHash`.
- **Reproducible Builds & Sigstore Cosign:** See [`docs/REPRODUCIBLE_BUILDS.md`](docs/REPRODUCIBLE_BUILDS.md).
- **Firestore isolation:** Publicly auditable in [`firestore.rules`](firestore.rules).
- **Emergency network recovery:** Source-available script at [`tools/Restore-DNS.bat`](tools/Restore-DNS.bat).

---

## 6. Experimental Features (Default Off)

Both experimental modes default to `false` and do not alter default enforcement when disabled:
- `experimentalAuditOnlyMode`: local JSONL audit trail (`bypass_events.jsonl`, `healthy_stop.flag`) with known crash/manual-deletion false-positive trade-off.
- `experimentalAgreementMode`: family agreement proposals with 15-minute server-side cooldown enforced in `cloud-relay/` (see [`docs/AGREEMENT_MODE.md`](docs/AGREEMENT_MODE.md)).
