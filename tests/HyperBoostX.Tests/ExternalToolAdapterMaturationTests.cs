using System.IO;
using HyperBoostX.Core;
using HyperBoostX.Windows;
using Xunit;

namespace HyperBoostX.Tests;

public sealed class ExternalToolAdapterMaturationTests
{
    private static string TempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "HyperBoostX-adapter-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void CleanupDir(string dir)
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
    }

    [Fact]
    public void All21RegisteredToolsHaveDedicatedAdaptersAndIntegrationContracts()
    {
        var contracts = ExternalToolRegistry.IntegrationContracts();
        Assert.Equal(21, contracts.Count);
        Assert.All(contracts, contract =>
        {
            Assert.False(contract.MayBundle);
            Assert.NotEqual(AdapterCoverageStatus.DetectionOnly, contract.AdapterCoverage);
            Assert.NotEqual("None", contract.AdapterType);
            Assert.NotEqual("CompatibilityEvidenceAdapter", contract.AdapterType);
            Assert.False(string.IsNullOrWhiteSpace(contract.NativeEmbeddedEquivalent));
            Assert.NotEmpty(contract.SupportedFormats);
            Assert.NotEmpty(contract.MenuGroups);
            Assert.StartsWith("https://", contract.OfficialUrl, StringComparison.OrdinalIgnoreCase);

            var adapter = ExternalToolAdapterRegistry.For(contract.ToolId);
            Assert.NotNull(adapter);
        });

        var hwinfo = Assert.Single(contracts, c => c.ToolId == "hwinfo-sdk");
        Assert.Equal(AdapterCoverageStatus.LicenseBlocked, hwinfo.AdapterCoverage);
    }

    [Fact]
    public void SpecializedAdaptersParseDomainSpecificFieldsForAllRemainingTools()
    {
        var dir = TempDir();
        try
        {
            // 1. Windows Task Manager CSV snapshot
            var tm = Path.Combine(dir, "taskmgr.csv");
            File.WriteAllText(tm, "Name,PID,CPU,WorkingSetMB\nchrome.exe,1001,12.5,820\ngame.exe,2002,38.0,4200\n");
            var tmImport = ExternalEvidenceImporter.Import("windows-task-manager", tm);
            Assert.Contains(tmImport.Report.Facts, f => f.Name == "Snapshot processes" && f.Value == "2");
            Assert.Contains(tmImport.Report.Facts, f => f.Name == "Average process CPU");

            // 2. CPU-Z TXT
            var cpuz = Path.Combine(dir, "cpuz.txt");
            File.WriteAllText(cpuz, "Specification: AMD Ryzen 9 7950X3D\nNumber of cores: 16\nMainboard Model: X670E CARBON\nMemory Type: DDR5\nMemory Size: 64 GBytes\nDRAM Frequency: 3000.0 MHz\nCAS# latency (CL): 30\n");
            var cpuzImport = ExternalEvidenceImporter.Import("cpu-z", cpuz);
            Assert.Contains(cpuzImport.Report.Facts, f => f.Name == "CPU-Z · Processor" && f.Value.Contains("7950X3D"));
            Assert.Contains(cpuzImport.Report.Facts, f => f.Name == "CPU-Z · Memory type" && f.Value == "DDR5");

            // 3. GPU-Z CSV sensor log
            var gpuz = Path.Combine(dir, "gpuz.csv");
            File.WriteAllText(gpuz, "Date,GPU Clock [MHz],GPU Temperature [°C],GPU Load [%],Memory Used [MB],Board Power Draw [W]\n2026-01-01,2010,62.0,88,9200,310\n2026-01-01,2040,66.0,94,10400,340\n");
            var gpuzImport = ExternalEvidenceImporter.Import("gpu-z", gpuz);
            Assert.Contains(gpuzImport.Report.Facts, f => f.Name == "GPU-Z · GPU clock" && f.Value.Contains("2025"));
            Assert.Contains(gpuzImport.Report.Facts, f => f.Name == "GPU-Z · Peak VRAM used" && f.Value.Contains("10400"));

            // 4. CrystalDiskInfo TXT
            var cdi = Path.Combine(dir, "cdi.txt");
            File.WriteAllText(cdi, "Model : Samsung SSD 990 PRO 2TB\nInterface : NVM Express\nHealth Status : Good (99 %)\nTemperature : 41 C\nPower On Hours : 1240 hours\nPercentage Used : 1 %\n");
            var cdiImport = ExternalEvidenceImporter.Import("crystaldiskinfo", cdi);
            Assert.Contains(cdiImport.Report.Facts, f => f.Name == "CrystalDiskInfo · Drive model" && f.Value.Contains("990 PRO"));
            Assert.Contains(cdiImport.Report.Facts, f => f.Name == "CrystalDiskInfo · Health status" && f.Value.Contains("Good"));

            // 5. OCCT JSON
            var occt = Path.Combine(dir, "occt.json");
            File.WriteAllText(occt, """{"TestType":"CPU + RAM","Duration":"00:30:00","Errors":0,"MaxTemperature":"78 C","Result":"Passed"}""");
            var occtImport = ExternalEvidenceImporter.Import("occt", occt);
            Assert.Contains(occtImport.Report.Facts, f => f.Name == "OCCT · TestType" && f.Value == "CPU + RAM");
            Assert.Contains(occtImport.Report.Facts, f => f.Name == "OCCT · Errors" && f.Value == "0");

            // 6. LatencyMon TXT
            var lmon = Path.Combine(dir, "latencymon.txt");
            File.WriteAllText(lmon, "Highest ISR routine execution time: 18.2 us\nHighest DPC routine execution time: 245.5 us\nDriver with highest DPC: nvlddmkm.sys\nHard pagefault count: 4\n");
            var lmonImport = ExternalEvidenceImporter.Import("latencymon", lmon);
            Assert.Contains(lmonImport.Report.Facts, f => f.Name == "LatencyMon · Highest DPC execution" && f.Value.Contains("245.5"));
            Assert.Contains(lmonImport.Report.Facts, f => f.Name == "LatencyMon · Highest offender driver" && f.Value.Contains("nvlddmkm.sys"));

            // 7. WizTree / TreeSize / Everything CSV
            var wiz = Path.Combine(dir, "wiztree.csv");
            File.WriteAllText(wiz, "File Name,Size\nC:\\Games\\pak0.pak,524288000\nC:\\Games\\pak1.pak,262144000\n");
            var wizImport = ExternalEvidenceImporter.Import("wiztree", wiz);
            Assert.Contains(wizImport.Report.Facts, f => f.Name == "Entries scanned" && f.Value == "2");
            Assert.Contains(wizImport.Report.Facts, f => f.Name == "Largest items" && f.Value.Contains("pak0.pak"));

            // 8. FanControl JSON
            var fc = Path.Combine(dir, "fancontrol.json");
            File.WriteAllText(fc, """{"Main":{"Controls":[{"Name":"Pump"},{"Name":"Case"}],"FanCurves":[{"Name":"Quiet"}],"CustomSensors":[{"Name":"Mix"}]}}""");
            var fcImport = ExternalEvidenceImporter.Import("fancontrol", fc);
            Assert.Contains(fcImport.Report.Facts, f => f.Name == "Fan controls configured" && f.Value == "2");
            Assert.Contains(fcImport.Report.Facts, f => f.Name == "Cooling safety policy");

            // 9. MemTest86 TXT
            var mt = Path.Combine(dir, "memtest86.txt");
            File.WriteAllText(mt, "Result: PASS\nPasses: 4\nTotal Errors: 0\nRAM: 65536 MB DDR5\n");
            var mtImport = ExternalEvidenceImporter.Import("memtest86", mt);
            Assert.Contains(mtImport.Report.Facts, f => f.Name == "MemTest86 · Result" && f.Value == "PASS");
            Assert.Contains(mtImport.Report.Facts, f => f.Name == "MemTest86 · Errors detected" && f.Value == "0");

            // 10. MSI Afterburner HML
            var ab = Path.Combine(dir, "afterburner.hml");
            File.WriteAllText(ab, "00,header\n02,Timestamp,Framerate,Frametime,GPU usage,GPU temperature,CPU usage\n80,00:01,120.0,8.33,95,67,42\n80,00:02,118.0,8.47,97,69,44\n");
            var abImport = ExternalEvidenceImporter.Import("msi-afterburner", ab);
            Assert.Contains(abImport.Report.Facts, f => f.Name == "Average FPS" && f.Value == "119.00");
            Assert.Contains(abImport.Report.Facts, f => f.Name == "GPU temperature" && f.Value.Contains("69.0"));

            // 11. WPR/WPA ETL
            var etl = Path.Combine(dir, "boot-trace.etl");
            File.WriteAllBytes(etl, [0x45, 0x54, 0x4C, 0x01, 0x00, 0x01, 0x02, 0x03]);
            var wprImport = ExternalEvidenceImporter.Import("wpr", etl);
            Assert.Contains(wprImport.Report.Facts, f => f.Name == "Trace category hint" && f.Value.Contains("Boot"));
        }
        finally { CleanupDir(dir); }
    }

    [Fact]
    public void ImporterRejectsEmptyCorruptUnsafePathsAndDetectsDuplicateImports()
    {
        var dir = TempDir();
        try
        {
            var empty = Path.Combine(dir, "empty.txt");
            File.WriteAllText(empty, "   \r\n");
            Assert.Throws<HbxException>(() => ExternalEvidenceImporter.Import("cpu-z", empty));

            var wrongExt = Path.Combine(dir, "payload.exe");
            File.WriteAllText(wrongExt, "MZ");
            Assert.Throws<HbxException>(() => ExternalEvidenceImporter.Import("cpu-z", wrongExt));

            Assert.Throws<HbxException>(() => ExternalEvidenceImporter.Import("cpu-z", @"\\server\share\cpuz.txt"));

            var valid = Path.Combine(dir, "valid.txt");
            File.WriteAllText(valid, "Result: PASS\nPasses: 2\nErrors: 0\n");
            var imported = ExternalEvidenceImporter.Import("memtest86", valid);

            var rt = new Runtime(dir);
            var store = new ExternalToolConfigStore(rt.Documents);
            Assert.False(store.HasDuplicateImport("memtest86", imported.Sha256));
            store.RecordImport(imported);
            Assert.True(store.HasDuplicateImport("memtest86", imported.Sha256));
        }
        finally { CleanupDir(dir); }
    }

    [Fact]
    public void DetectionFindsNestedToolWithinBoundedDepthAndParsesDisplayIcon()
    {
        var dir = TempDir();
        try
        {
            var nested = Path.Combine(dir, "VendorTool", "bin");
            Directory.CreateDirectory(nested);
            var exe = Path.Combine(nested, "MyTestTool.exe");
            File.WriteAllText(exe, "stub");

            var found = ExternalToolDetection.Find([dir], ["MyTestTool.exe"], CancellationToken.None);
            Assert.Equal(Path.GetFullPath(exe), found);

            // Beyond depth 2 must not be traversed
            var tooDeep = Path.Combine(dir, "a", "b", "c");
            Directory.CreateDirectory(tooDeep);
            var deepExe = Path.Combine(tooDeep, "DeepOnly.exe");
            File.WriteAllText(deepExe, "stub");
            Assert.Null(ExternalToolDetection.Find([dir], ["DeepOnly.exe"], CancellationToken.None));

            // DisplayIcon extraction
            var iconDir = ExternalToolDetection.ExtractDirectoryFromDisplayIcon($"\"{exe}\",0");
            Assert.Equal(Path.GetFullPath(nested), iconDir);
            Assert.Null(ExternalToolDetection.ExtractDirectoryFromDisplayIcon(@"\\unc\share\app.exe,0"));
        }
        finally { CleanupDir(dir); }
    }
}
