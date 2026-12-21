# Agreement Mode Guide (`AGREEMENT_MODE.md`)

**Status:** Experimental — **OFF by default** (`experimentalAgreementMode = false`).

Agreement Mode is designed for families with older children (middle/high school) who want to move from strict automated blocking toward transparent family agreements and constructive negotiation.

---

## How to Enable

1. Open **Tab 4 (Settings)** on the Android Parent App or iOS Web App PWA.
2. Scroll to **"Tính năng thử nghiệm (Mặc định tắt)"**.
3. Toggle on:
   - **`experimentalAuditOnlyMode`**: logs bypass events locally to `C:\ProgramData\KidGuard\bypass_events.jsonl` and alerts instead of hard-killing processes.
   - **`experimentalAgreementMode`**: shows **"🤝 Thỏa thuận & Quy định của con"** in `StatusWindow` on PC (no parent PIN required) and enables the **"Đề xuất thỏa thuận"** approval card on Tab 1 of Mobile & Web.

---

## 24h Override Semantics (Shared Across Mobile & Web)

| `requestType` | Description | `overrideUntil` Formula |
|---|---|---|
| `extend_screen_time` | Adjust daily screen-time limit | `now + 24h` |
| `extend_sleep_time` | Extend bedtime curfew | `now + 24h` |
| `open_one_app` | Temporarily allow one limited app | `23:59:59` local end-of-day (parent timezone) |

Rejecting a proposal supports an optional `rejectMessage` (max **200 characters**).

---

## Anti-Spam & Data Flow

- **Server-side 15-minute cooldown (per `familyUid`, NOT per `deviceId`):** Enforced by `POST /agreement-request` on the `cloud-relay/` Cloudflare Worker (`AGREEMENT_COOLDOWN_MS = 15 * 60 * 1000`, `429 Retry-After`). Prevents bypassing limits by switching devices.
- **Note on stateless Workers:** Without a KV/D1 binding in `wrangler.toml`, rate-limit and 60s `X-Idempotency-Key` state are kept in-memory (reset on cold start / across isolates). Bind KV or D1 for strict cross-isolate persistence.
- **Firestore rules:** `/families/{familyUid}/agreementRequests/{requestId}` is scoped strictly to `isFamilyOwner(familyUid)`.
- **PC Agent status:** `AgreementRequestViewModel` (`StatusWindow.xaml`) handles submission, 60s double-click lock, 500-char note counter, and `429` countdown. Obtaining a short-lived ID token from `KidGuard.Service` over the Named Pipe Proxy and showing a child-side toast for `rejectMessage` are tracked as **`TODO(P2)`**.

---

## Known Limitations (`healthy_stop.flag`)

In `experimentalAuditOnlyMode`, `BypassEventLogger` detects unexpected service stops using `C:\ProgramData\KidGuard\healthy_stop.flag`. It **cannot distinguish** between a child manually deleting the flag and an unexpected OS crash/power loss — a small false-positive rate is intentionally accepted over noisy Windows Event Logs.
