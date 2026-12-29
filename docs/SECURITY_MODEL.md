# HyperBoostX V3 — Security & Safety Model

This document summarizes the implemented security boundaries in HyperBoostX V3. For the full threat analysis see [`SECURITY_THREAT_MODEL.md`](SECURITY_THREAT_MODEL.md) and [`SAFETY_CONTRACT.md`](SAFETY_CONTRACT.md).

## 1. Privilege & Execution Boundaries
- **Least Privilege Default:** `HyperBoostX.exe` and `hbx.exe` run `asInvoker` (standard user). All read-only diagnostics operate without Administrator elevation.
- **Allowlisted Typed ActionId Engine:** Only **37** compiled, typed `ActionId` entries in `Runtime.Engine` may mutate Windows state. Zero arbitrary shell, PowerShell, registry-write, or script-runner endpoints exist (including through AI, plugins, CLI, or IPC).
- **Isolated Elevated Worker (`HyperBoostX.Worker.exe`):** Elevated actions route through ephemeral **ECDH P-256** key exchange over a user-SID DACL named pipe with HMAC-SHA256 authentication, PID/Session/SID/Account identity validation, 256-bit nonce replay protection, 2-minute timestamp expiry, and strict ActionId allowlist dispatch.

## 2. Mandatory Mutation Lifecycle
Every mutation traverses: **Read Current State -> Preview Token -> Explicit User Consent -> DPAPI Encrypted Backup -> Apply -> Read-Back Verification -> SQLite Journal Evidence -> Conflict-Aware Rollback & Crash Recovery**.

## 3. Target Protection & Prohibited Actions
- **Protected Processes (`SafetyGuard.ProtectedProcess` + `ProcessControlGuard`):** System, security (Defender/LSA), anti-cheat (Vanguard/EAC/BattlEye/FACEIT), cross-session, PID <= 4, self-process, and cooling/fan/pump processes cannot be priority-changed, suspended, or terminated. PID + UTC `StartTime` verification prevents PID reuse.
- **Protected Services & Tasks:** Windows boot, security, networking, login, accessibility, driver, and recovery services/tasks are hard-blocked.
- **No Raw Uninstall Strings / No Silent Deletion:** Debloat classifies Essential/Protected/Optional apps and delegates removal to `ms-settings:appsfeatures`; cleanup uses SHA-256 verified quarantine with restore.
- **Fail-Closed Plugins & VST3:** Plugin manifests and VST3 directories are inspected strictly read-only; untrusted DLLs/assemblies are never loaded or executed.
- **No Silent Downloads / No GPL Contamination:** Zero automatic downloads; OBS Studio GPL-2.0 source is excluded; `StreamingProvider` rejects GPL FFmpeg builds (`--enable-gpl`).

## 4. Cryptography, Secrets & Privacy
- **DPAPI CurrentUser Protection:** All backups, snapshots, notifications, profiles, and BYOK API keys are encrypted locally with Windows DPAPI (`ProtectedData`).
- **Log & Report Redaction:** `ReportExport.Redact` / `Sanitize` strips user paths, secrets, and tokens prior to export or consented AI/webhook use.
- **SQLite Integrity:** Journal verifies `PRAGMA quick_check` on self-check and Trust Center audit, supports one-click backup, and reconciles interrupted transactions on startup.
