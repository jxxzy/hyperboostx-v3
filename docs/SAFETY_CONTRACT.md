# Safety contract

The runtime registry currently contains **70 typed reversible ActionIds** (61 current-user + 9 elevated-only Worker actions including protected-target-aware Windows service/scheduled-task/XML-restore lifecycle actions), alongside an allowlisted, SHA-256-verified **61-script PowerShell 5.1 backend** (`SecureScriptRunner`) that forbids arbitrary `-Command`, `Invoke-Expression`, or `cmd /c` execution. Registry paths are not input parameters. Power GUIDs must be enumerated on the PC. Startup names and commands are screened for security, driver, anti-cheat and hardware-control indicators. The normal desktop path remains least-privilege; actions requiring elevation are not promoted to verified production behavior without worker/UAC evidence.

Normal mutations are blocked on unsupported Windows builds, Safe Mode, RDP, detected domain management and detected MDM enrollment. These are conservative checks, not a complete enterprise policy detector. Rollback remains available when its adapter/target checks pass.

No process termination, user-file cleanup, service disabling, Defender/firewall disabling, BIOS/firmware access, voltage changes, overclocking, arbitrary scripts, network resets or unsolicited camera/microphone capture are implemented.

The diagnostic tools list is fixed. Handoffs launch a known Windows binary or settings URI; they do not claim verification of work performed externally.

SafePaths rejects UNC/device paths, alternate streams, traversal outside managed roots, and existing reparse points in path ancestry. Atomic recovery files use exclusive creation, write-through, flush and rename. The typed worker validates SID/session, nonce/replay, frame bounds, schema and ActionId allowlist independently, but the same-user process/filesystem race and cross-elevation qualification are not eliminated by these checks.
