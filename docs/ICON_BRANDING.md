# HyperBoostX V3 — Brand Icon & Multi-DPI Asset Specification

## Approved Source Asset
- **Owner Master Icon:** `HyperBoostX-V3-full-icon.ico` (6 lossless RGBA 32-bit frames: `256, 128, 64, 48, 32, 16 px`).
- **Design Integrity:** Shape, colors, composition, and transparent background are preserved verbatim without altering the owner-approved logo.

## Generated 10-Size Windows `.ico` & 9 PNG Brand Assets
- **Canonical 10-size `.ico`:** [`src/HyperBoostX.App/Assets/Brand/HyperBoostX-V3.ico`](../src/HyperBoostX.App/Assets/Brand/HyperBoostX-V3.ico) (byte-identical copies at [`src/HyperBoostX.App/Assets/HyperBoostX.ico`](../src/HyperBoostX.App/Assets/HyperBoostX.ico) and [`packaging/HyperBoostX.ico`](../packaging/HyperBoostX.ico))
- **Size & Hash:** `154,630` bytes · SHA-256 `61c62ef8d1ed168837d65f7e9ae34c18655fa81a3fb84dcbf30879d0828572d4`
- **Included ICO Frames (10 sizes, 32-bit RGBA):** `16, 20, 24, 32, 40, 48, 64, 96, 128, 256 px` (100%–200% Windows DPI coverage).
- **Exported PNG Assets (`src/HyperBoostX.App/Assets/Brand/`):**
  - `HyperBoostX-V3-1024.png` (`1024×1024`)
  - `HyperBoostX-V3-256.png` (`256×256`)
  - `HyperBoostX-V3-128.png` (`128×128`)
  - `HyperBoostX-V3-64.png` (`64×64`)
  - `HyperBoostX-V3-48.png` (`48×48`)
  - `HyperBoostX-V3-32.png` (`32×32`)
  - `HyperBoostX-V3-24.png` (`24×24`)
  - `HyperBoostX-V3-20.png` (`20×20`)
  - `HyperBoostX-V3-16.png` (`16×16`)

## Integration Bindings (Verified by Automated Tests & Validator)
1. **Desktop Executable (`HyperBoostX.exe`):** `<ApplicationIcon>Assets/Brand/HyperBoostX-V3.ico</ApplicationIcon>` in `src/HyperBoostX.App/HyperBoostX.App.csproj`.
2. **CLI Executable (`hbx.exe`):** `<ApplicationIcon>../HyperBoostX.App/Assets/HyperBoostX.ico</ApplicationIcon>` in `src/HyperBoostX.Cli/HyperBoostX.Cli.csproj`.
3. **Privileged Worker (`HyperBoostX.Worker.exe`):** `<ApplicationIcon>../HyperBoostX.App/Assets/HyperBoostX.ico</ApplicationIcon>` in `src/HyperBoostX.Worker/HyperBoostX.Worker.csproj`.
4. **WPF Window Title Bar, Taskbar, Alt+Tab & Header Logo:** `Icon="pack://application:,,,/HyperBoostX;component/Assets/HyperBoostX.ico"` and high-quality `<Image>` in `src/HyperBoostX.App/MainWindow.xaml`.
5. **Windows System Tray:** `Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath)` in `src/HyperBoostX.App/MainWindow.xaml.cs`.
6. **NSIS Installer, Uninstaller, Add/Remove Programs & Shortcuts:** `MUI_ICON`, `MUI_UNICON`, `DisplayIcon "$INSTDIR\HyperBoostX.exe,0"`, and explicit icon index on Desktop (`HyperBoostX v3.lnk`) and Start Menu (`HyperBoostX.lnk`, `Uninstall.lnk`) shortcuts in `packaging/installer.nsi`.
7. **Portable ZIP & Installer Payload:** Full `Assets/Brand/` bundle copied by `scripts/package.ps1`.
