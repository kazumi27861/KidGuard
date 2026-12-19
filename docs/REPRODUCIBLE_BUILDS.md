# Reproducible Builds & Sigstore Cosign Verification

KidGuard publishes **4 verification layers** so users and security reviewers can verify release integrity end-to-end:

1. **`reproducibility-manifest.json`** — Verifies that the core `.NET` binaries (`KidGuard.Service.exe`, `KidGuard.Tray.exe`, and managed `.dll` outputs) built from the exact same tagged commit match bit-for-bit across two independent Windows runners (`build-1` and `build-2`).
2. **`SHA256SUMS.txt`** — Checksums all distributed release assets, including the final installers `KidGuard_Setup_Public.exe` and `KidGuard-Parent-Public.apk`.
3. **Sigstore Cosign Keyless Bundles (`*.sigstore.json`)** — Cryptographically signs all release assets (`.exe`, `.apk`, `SHA256SUMS.txt`, and `reproducibility-manifest.json`) using GitHub Actions OIDC identity.
4. **Full Public Source** — All 4 stacks (`pc-agent/`, `mobile-app/`, `web-app/`, `cloud-relay/`) are publicly auditable in this repository.

---

## 1. Verify Checksums with PowerShell (`SHA256SUMS.txt`)

```powershell
Get-FileHash .\KidGuard_Setup_Public.exe -Algorithm SHA256
Get-FileHash .\KidGuard-Parent-Public.apk -Algorithm SHA256
```

Compare the 64-character hex hash (case-insensitive) with `SHA256SUMS.txt` on the matching GitHub Release page.

---

## 2. Verify Sigstore Cosign Signature (Keyless)

```bash
cosign verify-blob \
  --bundle KidGuard_Setup_Public.exe.sigstore.json \
  --certificate-identity-regexp="^https://github\.com/kazumi27861/KidGuard/\.github/workflows/release-verify-and-sign\.yml@refs/tags/v[0-9]+\.[0-9]+\.[0-9]+$" \
  --certificate-oidc-issuer="https://token.actions.githubusercontent.com" \
  KidGuard_Setup_Public.exe
```

This strictly accepts signatures produced by the official workflow `release-verify-and-sign.yml` on SemVer tags (`vX.Y.Z`) inside `kazumi27861/KidGuard`.

---

## 3. Reproduce the Core PC Binaries Locally

```powershell
git checkout v3.1.0
.\scripts\build-reproducible.ps1 -OutputDir dist -Configuration Release
```

Compare `dist\reproducibility-manifest.json` against the `reproducibility-manifest.json` asset uploaded to the GitHub Release.

---

## Known Limitations

- NuGet restore chưa deterministic hoàn toàn nếu repo chưa có `packages.lock.json` (PRE-CHECK 1.6 xác nhận hiện có `0` file `packages.lock.json`). Đề xuất: chạy `dotnet restore --use-lock-file` một lần và commit `packages.lock.json` ở sprint sau.
- Workflow `release-verify-and-sign.yml` chỉ ký keyless thành công khi được trigger từ sự kiện `release` hoặc `workflow_dispatch` trên ref là tag `v*` (không chạy từ `main`).
- Path trong `reproducibility-manifest.json` được chuẩn hóa POSIX (`/` thay vì `\`) để so sánh cross-platform giữa Windows runner và Ubuntu runner.
- `reproducibility-manifest.json` kiểm chứng các nhị phân `.NET` biên dịch từ mã nguồn, trong khi `SHA256SUMS.txt` và Cosign ký/xác thực toàn bộ tệp phát hành (bao gồm `KidGuard_Setup_Public.exe` và `KidGuard-Parent-Public.apk`).
