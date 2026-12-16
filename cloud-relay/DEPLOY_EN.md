# KidGuard v3.0.0 — Cloudflare Worker FCM Relay Deployment Guide (Zero Cost)

This guide walks through deploying **`kidguard-fcm-relay`** on the **Cloudflare Workers Free tier (100,000 requests/day, no credit card required)** so public PC builds (`KidGuard_Setup_Public.exe`) **never embed `firebase-admin.json`**.

---

## Security Architecture

```text
PC Agent (cloud_shared)
   │  Authorization: Bearer <Firebase ID Token>
   │  POST /send-push { title, body, data }
   ▼
Cloudflare Worker (kidguard-fcm-relay)
   ├─ 1. Verify idToken via Firebase Auth REST -> extract verified uid
   ├─ 2. Sliding-window rate limit: max 60 requests / 10 minutes / uid
   ├─ 3. Sign RS256 OAuth2 JWT with Web Crypto using FIREBASE_SERVICE_ACCOUNT_JSON
   ├─ 4. Read parentFcmTokens strictly from families/{uid}/config/global
   └─ 5. Send FCM HTTP v1 (Android HIGH priority, channel kidguard_alerts) & prune dead tokens
```

- **Zero npm dependencies**: pure Web Standards (`crypto.subtle`, `fetch`), instant cold starts.
- **`firebase-admin.json` lives only in Cloudflare encrypted secrets**, never in Git or distributed installers.

---

## Prerequisites

1. A free **Cloudflare** account at [dash.cloudflare.com](https://dash.cloudflare.com/).
2. **Node.js >= 20** (`node --version`).
3. A **Firebase** project with:
   - **Authentication** (Email/Password enabled)
   - **Cloud Firestore** (with KidGuard v3.0.0 `firestore.rules` deployed)
   - **Firebase Cloud Messaging (FCM)**
4. Two values from the Firebase Console:
   - **`FIREBASE_WEB_API_KEY`**: Project Settings -> General -> *Web API Key* (`AIzaSy...`).
   - **`FIREBASE_SERVICE_ACCOUNT_JSON`**: Project Settings -> Service accounts -> *Generate new private key* (never commit this JSON file to Git).

---

## Deployment Steps

### Step 1: Verify local unit tests

```powershell
cd cloud-relay
node --test test/worker.test.mjs
```

Confirm all tests pass before deploying.

### Step 2: Authenticate Wrangler with Cloudflare

```powershell
npx wrangler login
```

Approve access in the browser window that opens.

### Step 3: Upload the 2 Encrypted Worker Secrets

> [!TIP]
> On Windows, pasting multi-line JSON into an interactive terminal prompt can truncate on newlines. Pipe the file into `wrangler secret put` as shown below.

**1. Set `FIREBASE_SERVICE_ACCOUNT_JSON`:**

- **Windows PowerShell**:
  ```powershell
  Get-Content -Raw "C:\path\to\firebase-admin.json" | npx wrangler secret put FIREBASE_SERVICE_ACCOUNT_JSON
  ```
- **macOS / Linux (bash/zsh)**:
  ```bash
  npx wrangler secret put FIREBASE_SERVICE_ACCOUNT_JSON < /path/to/firebase-admin.json
  ```

**2. Set `FIREBASE_WEB_API_KEY`:**

```powershell
npx wrangler secret put FIREBASE_WEB_API_KEY
```

Paste your Firebase Web API key (`AIzaSy...`) when prompted.

### Step 4: Deploy to Cloudflare Workers

```powershell
npx wrangler deploy
```

Wrangler outputs your live Worker URL:

```text
Published kidguard-fcm-relay
  https://kidguard-fcm-relay.<your-subdomain>.workers.dev
```

### Step 5: Verify `/health`

```powershell
Invoke-RestMethod "https://kidguard-fcm-relay.<your-subdomain>.workers.dev/health"
```

Expected response:

```json
{
  "ok": true,
  "service": "kidguard-fcm-relay",
  "version": "3.0.0"
}
```

### Step 6: Wire the Relay URL into KidGuard

Copy `https://kidguard-fcm-relay.<your-subdomain>.workers.dev` into `"pushRelayUrl"` inside your root `cloud-config.json` (from `cloud-config.example.json`) and run:

```powershell
.\apply-cloud-config.ps1
```

> [!WARNING]
> Never place `firebase-admin.json` or its `private_key` into `cloud-config.json` or any client source file.

---

## Local Testing & Monitoring

- **Local dev**: create `cloud-relay/.dev.vars` (git-ignored) with `FIREBASE_WEB_API_KEY` and minified single-line `FIREBASE_SERVICE_ACCOUNT_JSON`, then run `npx wrangler dev`.
- **Live logs**:
  ```powershell
  npx wrangler tail
  ```
- **Free tier capacity**: 100,000 requests/day; Google OAuth2 access tokens are cached for ~50 minutes per Worker isolate, keeping outbound auth overhead and CPU time minimal.
