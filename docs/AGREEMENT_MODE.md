# Agreement Mode Guide (`AGREEMENT_MODE.md`)

**Status:** Experimental — **OFF by default** (`experimentalAgreementMode = false`).

Agreement Mode is designed for families with older children (middle/high school) who want to transition from strict automated blocking toward transparent family agreements and constructive negotiation.

---

## How to Enable

1. Open **Tab 4 (Settings)** on the Android Parent App or iOS Web App PWA.
2. Scroll to **"Tính năng thử nghiệm (Mặc định tắt)"**.
3. Toggle on:
   - **`experimentalAuditOnlyMode`** (*Chế độ đồng hành mềm*): logs bypass events locally to `C:\ProgramData\KidGuard\bypass_events.jsonl` and sends alerts without hard-killing processes.
   - **`experimentalAgreementMode`** (*Agreement Mode — Thỏa thuận với con*): lets the child view today's quota/curfew/rules and send a polite adjustment proposal without needing the parent PIN.

---

## How Proposals & Anti-Spam Work

- **Proposal types:** `quota_adjust` (adjust daily limit), `bedtime_extend` (later curfew), or `allow_app` (request access to one app) with a short note (max 240 chars).
- **Parent decisions:** Parents review proposals on Tab 1 and can either **Accept 24h adjustment** (temporary override without altering the weekly schedule) or **Decline** with an explanation.
- **Server-side 15-minute cooldown:** Enforced via the Cloudflare Worker rate limiter (`checkAgreementCooldown` in `cloud-relay/src/index.js`, `AGREEMENT_COOLDOWN_MS = 15 * 60 * 1000`), completely independent of the Windows PC clock.

---

## Known Limitations (`healthy_stop.flag`)

In `experimentalAuditOnlyMode`, `BypassEventLogger` detects unexpected service stops using `C:\ProgramData\KidGuard\healthy_stop.flag`:
- On graceful stop, the service writes `healthy_stop.flag`.
- On startup, if the flag is missing while auto-start is configured, it logs `service_stopped` with `severity: "warn"`.
- **Known limitation:** This mechanism **cannot distinguish** between a child manually deleting `healthy_stop.flag` and an unexpected system crash or power loss — a small false-positive rate is intentionally accepted rather than relying on noisy Windows Event Logs.
