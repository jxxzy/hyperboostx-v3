# Commands to Close the 5 External Qualification Blockers

Run these commands **in order** once the required external resources (production CA certificate, clean Windows VM, elevated DirectX game host, physical AMD/Intel/Laptop devices, and 72-hour soak window) are available. Never commit private keys, `.pfx` files, passwords, or signing tokens.

---

## 1. Close `BLK-SIGN-001` (Production CA Authenticode Signing)

Prerequisite: Production OV/EV Code Signing certificate installed in `Cert:\CurrentUser\My` or `Cert:\LocalMachine\My` (self-signed certificates are automatically rejected by `scripts/package.ps1`).

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package.ps1 `
  -CertificateThumbprint "<YOUR_CA_CERT_THUMBPRINT>" `
  -TimestampServer "https://timestamp.digicert.com" `
  -RequireSigned
```

Outputs automatically generated in `evidence/BLK-SIGN-001/`:
- `signing-command.txt` (thumbprint redacted)
- `signature-report.txt`
- `certificate-chain.txt`
- `require-signed-result.txt` (`hbx.exe verify-signed --require-signed` exit code `0`)
- `checksums.txt`

---

## 2. Close `BLK-VM-003` (Clean Disposable Windows 10/11 VM)

Prerequisite: Fresh Windows 10/11 VM snapshot with the signed `dist\HyperBoostX-v3-Setup-x64.exe` copied in. **Never run on owner's production host.**

```powershell
Set-ExecutionPolicy Bypass -Scope Process -Force
Unblock-File .\scripts\run-vm-qualification.ps1
.\scripts\run-vm-qualification.ps1 -ConfirmDisposableVm -RequireSigned
```

Optional upgrade test from a previous release installer:
```powershell
.\scripts\run-vm-qualification.ps1 -ConfirmDisposableVm -RequireSigned -PreviousInstallerPath ".\HyperBoostX-v3-Setup-prev.exe"
```

Outputs in `evidence/BLK-VM-003/`: `transcript.log`, `windows-event-log.json`, `authenticode.json`, `vm-qualification-summary.json`, CLI diagnostic JSONs. Copy `evidence/BLK-VM-003/` back before deleting the VM.

---

## 3. Close `BLK-ETW-002` (Elevated Live DirectX Game Capture)

Prerequisite: Elevated **Administrator** PowerShell while a legally installed DirectX game is actively rendering frames.

```powershell
# Run in an Administrator PowerShell window:
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\run-etw-qualification.ps1 `
  -ProcessName "<RealGameExecutableName>" `
  -Seconds 15 `
  -CaptureEtl
```

Outputs in `evidence/BLK-ETW-002/` and `docs/evidence/etw/`: `presentmon.csv`, `dxgi-capture.etl`, `capture-metadata.json`, `parsed-metrics.json`.

---

## 4. Close `BLK-HW-004` (Physical AMD, Intel Arc & Laptop AC/Battery Matrix)

Run on each physical device at **DPI 125%, 150%, and 200%** using the signed build (plus Narrator/NVDA manual pass):

```powershell
# On physical AMD Radeon machine:
.\scripts\run-hardware-matrix.ps1 -DeviceKey "amd-radeon" -PowerMode AC -DpiPercent 125 -ScreenReaderAttestation BothPass -RunUiSmoke
.\scripts\run-hardware-matrix.ps1 -DeviceKey "amd-radeon-dpi150" -PowerMode AC -DpiPercent 150 -ScreenReaderAttestation BothPass -RunUiSmoke
.\scripts\run-hardware-matrix.ps1 -DeviceKey "amd-radeon-dpi200" -PowerMode AC -DpiPercent 200 -ScreenReaderAttestation BothPass -RunUiSmoke

# On physical Intel Arc machine:
.\scripts\run-hardware-matrix.ps1 -DeviceKey "intel-arc" -PowerMode AC -DpiPercent 125 -ScreenReaderAttestation BothPass -RunUiSmoke

# On physical Laptop (AC and Battery):
.\scripts\run-hardware-matrix.ps1 -DeviceKey "laptop-ac" -PowerMode AC -DpiPercent 150 -ScreenReaderAttestation BothPass -RunUiSmoke
.\scripts\run-hardware-matrix.ps1 -DeviceKey "laptop-battery" -PowerMode Battery -DpiPercent 150 -ScreenReaderAttestation BothPass -RunUiSmoke
```

Copy every device folder into `evidence/BLK-HW-004/`.

---

## 5. Close `BLK-SOAK-005` (72-Hour Continuous Signed Build Soak)

Prerequisite: Disable Windows sleep/hibernate temporarily; run on the final **signed** build.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\soak-test.ps1 -Hours 72
```

Outputs in `evidence/BLK-SOAK-005/`: `soak-telemetry.csv`, `soak-summary.json`, `soak-transcript.log`.

---

## 6. Re-Verify Final Stable Closure Gate

After all 5 evidence folders are populated with real artifacts:

```powershell
python .\scripts\verify_closure_evidence.py
python .\scripts\validate_release_gates.py
```

`evidence/closure-manifest.json` will flip `"final_stable": true` and verdict to **`FINAL STABLE — READY TO PUBLISH`** **ONLY** when every single verifier check passes programmatically across all 5 blockers.
