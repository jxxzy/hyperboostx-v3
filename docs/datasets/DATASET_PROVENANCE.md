# Owner Actual Benchmark Dataset Provenance

Downloaded verbatim from owner's Google Drive (`greensento@gmail.com`) and SHA-256 verified on 2026-12-29:

| File | Google Drive File ID | Size (Bytes) | SHA-256 |
|---|---|---:|---|
| [`HyperBoostX_Dataset_Aktual.csv`](HyperBoostX_Dataset_Aktual.csv) | `1WyrXawiBOLfflG3e0RcOyB9AizA-ZWlo` | 621 | `76AF2E7DBC17F2367C4255962B20559E9CFF9383595FBCC0BE34484374A5581D` |
| [`HyperBoostX_Dataset_Aktual.xlsx`](HyperBoostX_Dataset_Aktual.xlsx) | `1hh9odbXci-b913KKaFATK9VNiWrZ_Ti9` | 17,642 | `C7885EE35578ACF5D290EE9D8EC9F2D08178EABD175A9BA8C6DF606B36F3161C` |

## Dataset Schema & Summary (`HyperBoostX_Dataset_Aktual.csv`)
8 A/B comparison rows across 30 source documents (5 rows/document):
- **Idle RAM**: `4.3 GB` (A - Windows default) vs `3.62 GB` (B - HyperBoostX)
- **Idle CPU**: `3.6 %` (A - Windows default) vs `2.6 %` (B - HyperBoostX)
- **Active processes**: `153` (A - Windows default) vs `133` (B - HyperBoostX)
- **Boot time**: `38.8 seconds` (A - Windows default) vs `30.6 seconds` (B - HyperBoostX)

Verified by automated integration test `EmbeddedSdkProvidersTests.OwnerActualDatasetAnd365ReferenceSignoffVerifySha256AndParseCleanly`.
