# HyperBoostX V3 — Installation Guide (Windows 10 / 11 x64)

## System Requirements
- Windows 10 (Build 19045 or newer) or Windows 11, 64-bit (x64)
- Standard Windows user account (per-user installation; no permanent Administrator service is installed)
- No .NET SDK, Python, or Node.js installation required (runtime is self-contained)

## Option A: Standard Installer (Recommended for Members)
1. Download `HyperBoostX-v3-Setup-x64.exe` and `SHA256SUMS.txt`.
2. Optional integrity check in PowerShell:
   ```powershell
   Get-FileHash .\HyperBoostX-v3-Setup-x64.exe -Algorithm SHA256
   ```
   Confirm the hash matches `SHA256SUMS.txt`.
3. Double-click `HyperBoostX-v3-Setup-x64.exe`.
   - **SmartScreen Notice (Unsigned Build)**: Until signed with an EV/OV Authenticode certificate, Windows Defender SmartScreen may show *"Windows protected your PC"*. Verify the SHA-256 checksum before clicking **More info → Run anyway**.
4. Follow the installer wizard (installs per-user to `%LOCALAPPDATA%\Programs\HyperBoostX-v3`).
5. Launch **HyperBoostX v3** from the Start Menu or Desktop shortcut.

## Option B: Portable Package
1. Download `HyperBoostX-v3-Portable-x64.zip` and verify its SHA-256 against `SHA256SUMS.txt`.
2. Extract the archive to a local folder (e.g., `C:\Tools\HyperBoostX`).
3. Run `HyperBoostX.exe`.

## First-Run Safety Guarantees
- No Windows configuration is modified during installation or on first launch.
- Every system change displays a before/after preview, risk explanation, and requires explicit approval.
- All reversible changes are backed up with Windows DPAPI (`CurrentUser`) under `%LOCALAPPDATA%\HyperBoostX\v3`.

## Uninstall & Recovery
- Before uninstalling, open **Restore & Rollback** inside HyperBoostX (or run `hbx.exe history` / `hbx.exe rollback <change-id> --yes`) if you want to revert managed changes.
- Uninstall via **Windows Settings → Apps → Installed apps → HyperBoostX v3**, or the Start Menu **Uninstall** shortcut.
- Uninstalling removes application binaries and shortcuts while preserving your Windows configuration and `%LOCALAPPDATA%\HyperBoostX\v3` recovery journal so rollback remains possible if you reinstall.
