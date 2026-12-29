# Third-Party Notices

This build uses Microsoft's .NET 10 runtime, WPF, `Microsoft.Data.Sqlite` (8.0.28), `System.Management` (8.0.0), `System.Diagnostics.EventLog` (8.0.1), `System.CodeDom` (8.0.0), and `System.Security.Cryptography.ProtectedData` (8.0.0). These components are distributed under their respective Microsoft/.NET license terms (primarily MIT). Runtime LICENSE and ThirdPartyNotices files supplied by the self-contained publish are included in the payload when provided by the SDK.

`SQLitePCLRaw` (2.1.13) is licensed under Apache-2.0; SQLite is in the public domain. See [`dist/SBOM.cdx.json`](dist/SBOM.cdx.json) and [`docs/THIRD_PARTY_NOTICES.md`](docs/THIRD_PARTY_NOTICES.md) for the full dependency and external-tool integration matrix.

All **21** external tool integrations (`PresentMon`, `CapFrameX`, `AMD OCAT`, `NVIDIA FrameView`, `MSI Afterburner/RTSS`, `HWiNFO SDK`, `CPU-Z`, `GPU-Z`, `CrystalDiskInfo`, `FanControl`, `Autoruns`, `Process Explorer`, `Windows Task Manager`, `WPR`, `WPA`, `LatencyMon`, `WizTree`, `TreeSize`, `Everything`, `MemTest86`, `OCCT`) are **not bundled** (`MayBundle = false`). They operate solely through local detection, consented evidence import, and official handoff links. See [`docs/LICENSE_MATRIX.md`](docs/LICENSE_MATRIX.md) and [`docs/third-party/permissions/README.md`](docs/third-party/permissions/README.md).

Source references:
- https://github.com/dotnet/runtime/blob/main/LICENSE.TXT
- https://github.com/dotnet/wpf/blob/main/LICENSE.TXT
- https://github.com/dotnet/efcore/blob/main/LICENSE.txt
- https://github.com/ericsink/SQLitePCL.raw/blob/master/LICENSE.TXT
- https://www.sqlite.org/copyright.html
- https://nsis.sourceforge.io/License

NVIDIA, AMD, Intel, Microsoft, MSI, ASUS, Corsair, NZXT, Lian Li, Logitech, Razer, Gigabyte, and other detected vendor names identify compatibility or installed products. No official partnership is asserted.
