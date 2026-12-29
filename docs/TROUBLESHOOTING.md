# HyperBoostX V3 — Troubleshooting & Recovery Guide

## 1. Emergency CLI Recovery (`hbx.exe`)
If the GUI cannot open, run the bundled CLI from the installation folder (`%LOCALAPPDATA%\Programs\HyperBoostX-v3\hbx.exe`) under the **same Windows user account** that applied the change:

```powershell
.\hbx.exe self-check
.\hbx.exe history
.\hbx.exe verify <change-id>
.\hbx.exe rollback <change-id> --yes
.\hbx.exe rollback-session <session-id> --yes
.\hbx.exe gaming-restore --yes
```

## 2. Common Status Codes
- **`ConflictDetected`**: Another application or Windows Update changed the setting after HyperBoostX applied it. HyperBoostX refuses to blindly overwrite external changes. Review the current value in **Restore & Rollback** or Windows Settings.
- **`HBX-SAFE-0003` / `0004` / `0005` / `0006`**: Safety Guard blocked changes because Windows is in Safe Mode, a Remote Desktop session, a managed domain, or MDM enrollment. Read-only diagnostics and recovery remain available.
- **`HBX-WORKER-UAC-CANCELLED`**: You declined the Windows Administrator (UAC) prompt. No change was applied.
- **`Unavailable` on GPU / SMART / Battery sensors**: Your hardware, driver, or standard user privilege does not expose that provider. HyperBoostX displays `Unavailable` instead of fabricating numbers.

## 3. Database or Configuration Recovery
- Local data path: `%LOCALAPPDATA%\HyperBoostX\v3`
- If `hyperboostx.db` becomes corrupted, HyperBoostX preserves the damaged file and reconstructs recovery state from the separate DPAPI-encrypted intent records on startup.
- Use **Settings → Reset preferences** to reset appearance/language/goal without deleting recovery history or modifying Windows settings.
- Do not copy DPAPI-encrypted recovery files to a different Windows user account or PC; DPAPI `CurrentUser` decryption is bound to the originating Windows user profile.
