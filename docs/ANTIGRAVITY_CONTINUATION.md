# HyperBoostX V3 — Antigravity continuation

Continue in https://github.com/jxxzy/hyperboostx-v3 from the current branch or merge the accompanying changes first. Read AGENTS.md, the master task and addendum, and the latest development and release status. Preserve the existing implementation and all history.

## First verification

1. Run Windows CI on the new commit. Verify scripts/verify_script_bytes.py, the full .NET suite, packaging and published UI smoke. Run 53212784422 passed packaging and the product gate, but the informational Stable audit stopped the job on expected external qualification status. The workflow now permits only that specific pending status for the audit step. Run 53213963309 passed packaging and product gate but UI smoke encountered an unavailable Windows preference. CI now records only explicit HBX-CAP-0001 preview rejections as unavailable. Run 53215435510 reached Repair UI checks but attempted a network preview while SFC was still busy. The smoke now waits for SFC completion. Run 53216703618 exposed a Privacy Center rollback failure for a non-boolean original DWORD. The registry action now restores the captured DWORD and has isolated regression tests. Run 53218849611 passed 395/395 tests and packaging, with 70/73 UI workflows verified and 3 unavailable on the runner. Screenshot capture was revised after visual review found clipping. Check the newest run and its UI evidence. Strict release smoke still requires all workflows to verify. Script hashes now use canonical LF bytes, and integration tests are serialized.
2. Run scripts/run-uiux-audit.ps1 and scripts/uat-full-suite.ps1 on Windows. Inspect actual screenshots at 100%, 125%, 150% and 200% DPI, in dark/light themes, at narrow and wide sizes. Check keyboard navigation, focus, clipped text, search and settings access when the header is compact.
3. Fix verified defects and add regression tests. Record exact commands, results and evidence. Cross-compilation on Linux cannot validate WPF rendering or Windows mutations.

## Continue implementation

- Resume P3 route-specific UI evidence and P4 endurance work from the current development checkpoint. Ensure every control executes its documented workflow and reports actual capability and failure states.
- Compare existing providers with WinUtil, LibreHardwareMonitor, PresentMon, PowerToys and NAudio. Reuse existing integrations where present. Check licenses and third-party notices before adapting source. Keep .NET 10/WPF, existing design and all features free.
- Give system changes typed ActionIds, preview, explicit consent, durable backup, verification and rollback. Exercise mutations only in isolated Windows test environments.
- Run the installer and portable lifecycle checks. Generate and verify SBOM, checksums and package manifest.

## External qualification

Track BLK-SIGN-001, BLK-ETW-002, BLK-VM-003, BLK-HW-004 and BLK-SOAK-005 separately. Run real tests when the required certificate, elevated DirectX session, disposable VM and hardware are available. Run the full 24–72 hour soak on a dedicated test machine. Preserve evidence and leave unavailable checks pending. Do not promote to FINAL STABLE until both gates pass. Do not publish a release without owner authorization.

## Handoff

Commit code, tests, documentation and evidence. Report the commit, Windows CI URL, test totals, package hashes, remaining blockers and the next executable task.
