# Verified Evidence Log — 2026-12-27

## Build Environment
- OS: Windows 10/11 x64 (`DESKTOP-UD7LSSE`)
- GPU observed: NVIDIA GeForce RTX 3090 Ti (Driver `32.0.16.2147`, live `nvidia-smi.exe` available)
- Toolchain: .NET SDK `8.0.428`, NSIS `3.13`, Python 3.15
- Code Signing Certificate: None installed (`NotSigned`)

## Observed Results
1. **Dependency Vulnerability Scan**: `dotnet list HyperBoostX.sln package --vulnerable --include-transitive` -> 0 vulnerable packages across `Core`, `Windows`, `App`, `Cli`, `Worker`, `Tests`.
2. **Test Suite**: `dotnet test HyperBoostX.sln -c Release --no-restore --nologo --logger "trx;LogFileName=full-release.trx"` -> **230 passed, 0 failed, 0 skipped** (18 s). Artifact: `artifacts/test-results/full-release.trx` and `artifacts/test-results/core.trx`.
3. **WPF Binding & Responsive Viewport Render**: `RenderTests.AllPagesRenderWithoutBindingErrors` -> 73/73 routes + `360x800`, `390x844`, `768x1024`, `1366x768`, `1920x1080` PNGs rendered in `artifacts/wpf-render/` with empty `binding-errors.txt`.
4. **Installer Lifecycle & Installed UI Smoke**: `scripts/installer-smoke.ps1` -> **5/5 PASS**:
   - Fresh install: PASS (Exit 0)
   - Same-version repair: PASS (Exit 0)
   - Uninstall registration quoting: PASS
   - Installed UI (`scripts/ui-smoke.ps1` on installed `HyperBoostX.exe`): PASS (73/73 routes, Settings export/import/reset/restart, Single-instance duplicate activation & distinct data-dir isolation, Exit 0)
   - Silent uninstall / preserve unrelated file and app data: PASS
   - Artifact: `artifacts/installer-smoke.json`
5. **Live Hardware & Portable Runtime Checks**:
   - `hbx.exe scan GPU`: RTX 3090 Ti, 37% utilization, 1227 / 24564 MiB VRAM, 1365 MHz clock, 42 °C (`NVIDIA nvidia-smi`, `Measured`), DirectX Shader Cache 1810.6 MiB, NVIDIA DXCache 36.9 MiB.
   - `hbx.exe benchmark memory`: `14793.5 MiB/s` (`HBX-MEM-1`, `Measured`).
   - `hbx.exe dns-benchmark example.com`: Executed RFC-1035 UDP/53 probes cleanly and reported `Unavailable` honestly where UDP/53 timed out.
6. **Authenticode Verification**: `Get-AuthenticodeSignature` confirmed `NotSigned` on `HyperBoostX-v3-Setup-x64.exe`, `HyperBoostX.exe`, `HyperBoostX.Worker.exe`, `hbx.exe`.
7. **Stable Gate**: `python scripts/validate_stable_gate.py` -> Exit 1 (`118 IMPLEMENTED_VERIFIED`, `3934 mandatory requirements not IMPLEMENTED_VERIFIED`).
