# HyperBoostX V3 — Secure PowerShell/CMD Backend Security Model

## Architecture Overview

HyperBoostX V3 strictly separates UI/approval orchestration from privileged or Windows API/COM/CLI operations through a closed, allowlisted script adapter pipeline:

```text
HyperBoostX UI / ShellViewModel
  → IFeatureWorkflow (ActionEngineFeatureWorkflow)
  → SecureScriptRunner
      ├── ActionId allowlist (ScriptAllowlistCatalog: 61 fixed scripts)
      ├── Fixed canonical relative path (scripts/backend/*.ps1; zero arbitrary paths)
      ├── Reparse point / symlink / junction rejection
      ├── Protected-location check for elevated scripts (rejects %TEMP%, %LOCALAPPDATA%, Downloads, Desktop)
      ├── Typed parameter allowlist + NUL/length validation (zero powershell -Command or cmd /c)
      ├── Explicit UserConsented=true check for all mutating scripts
      ├── Live SHA-256 verification of _common.ps1 & target script vs docs/registry/script-backend-manifest.json
      ├── Authenticode signature check (RequireSignedScripts in production signing policy)
      ├── Bounded ProcessStartInfo.ArgumentList (-NoProfile -NonInteractive -File ...)
      ├── Strict timeout + CancellationToken + process-tree termination & cleanup
      ├── Strict JSON stdout parsing + stderr diagnostics + Before/After verification
      └── Redacted transaction evidence JSON (evidence/transactions/<txnId>.json)
```

## Standardized Exit Codes (`ScriptExitCode`)

| Code | Name | Meaning |
|---:|---|---|
| `0` | `Success` | Operation completed cleanly and passed read-back verification. |
| `10` | `InvalidInput` | Rejected malformed target, unlisted parameter key, invalid JSON, or duplicate/replayed TransactionId. |
| `20` | `Unsupported` | Windows provider, WMI/COM class, or optional feature unavailable on host OS. |
| `30` | `PermissionRequired` | Script requires Administrator elevation (explicit UAC) and host session is standard user. |
| `40` | `Timeout` | Script exceeded bounded timeout or caller CancellationToken; process tree terminated cleanly. |
| `50` | `VerificationFailed` | Post-action read-back verification failed or script emitted invalid/empty JSON stdout. |
| `60` | `RollbackFailed` | Quarantine/database/service rollback failed integrity check and aborted safely. |
| `70` | `ProtectedTarget` | Target is protected (Windows Core, Defender/Security, anti-cheat, cooling, Store shell, `.exe/.dll/.sys`, OS folder). |
| `80` | `ScriptIntegrityFailed` | Missing script, SHA-256 manifest mismatch, reparse point, tampered Authenticode, or user-writable elevated script path. |
| `90` | `UnauthorizedAction` | Unlisted ActionId or mutating script invoked without explicit `UserConsented=true`. |

## Prohibited Execution Patterns (Hard-Enforced & Tested)

- **ZERO** `powershell.exe -Command $userInput`
- **ZERO** `cmd.exe /c $userInput`
- **ZERO** execution of arbitrary user-supplied `.ps1`, `.bat`, `.exe`, or uninstall command strings
- **ZERO** deletion of `.exe`, `.dll`, `.sys`, or files inside `C:\Windows`, `Program Files`, `ProgramData`, or reparse points
- **ZERO** background PowerShell polling loops (all script invocations are user/workflow on-demand)
