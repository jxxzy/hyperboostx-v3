using System.Globalization;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

/// <summary>
/// Native bounded storage space breakdown and fast local filename search (read-only equivalent
/// to WizTree / TreeSize / Everything without requiring external tools or modifying files).
/// </summary>
public static class NativeStorageAnalyzer
{
    public const int MaximumFiles = 100_000;
    public const int MaximumDepth = 12;

    public sealed record FolderSizeSummary(string Path, long Bytes, int FileCount);
    public sealed record FileSizeSummary(string Path, long Bytes);
    public sealed record ExtensionSizeSummary(string Extension, long Bytes, int FileCount);

    public sealed record StorageAnalysisResult(
        string RootPath,
        int FilesExamined,
        long TotalBytes,
        int Skipped,
        bool Truncated,
        IReadOnlyList<FolderSizeSummary> TopFolders,
        IReadOnlyList<FileSizeSummary> TopFiles,
        IReadOnlyList<ExtensionSizeSummary> TopExtensions,
        IReadOnlyList<FileSizeSummary> SearchMatches);

    public static Task<StorageAnalysisResult> AnalyzeFolderAsync(
        string rootPath,
        string? searchFilter,
        CancellationToken token) => Task.Run(() =>
    {
        var fullRoot = SafePaths.Local(rootPath);
        if (!Directory.Exists(fullRoot))
            throw new HbxException("HBX-STORAGE-0001: Target directory does not exist.");

        var folderTotals = new Dictionary<string, (long Bytes, int Count)>(StringComparer.OrdinalIgnoreCase);
        var extTotals = new Dictionary<string, (long Bytes, int Count)>(StringComparer.OrdinalIgnoreCase);
        var topFiles = new List<FileSizeSummary>();
        var matches = new List<FileSizeSummary>();
        var filter = (searchFilter ?? "").Trim();

        var queue = new Queue<(string Dir, int Depth)>();
        queue.Enqueue((fullRoot, 0));

        var filesExamined = 0;
        long totalBytes = 0;
        var skipped = 0;
        var truncated = false;

        while (queue.Count > 0)
        {
            token.ThrowIfCancellationRequested();
            var (dir, depth) = queue.Dequeue();

            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(dir); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { skipped++; continue; }

            var topBucket = ResolveTopLevelBucket(fullRoot, dir);
            foreach (var file in files)
            {
                token.ThrowIfCancellationRequested();
                if (filesExamined >= MaximumFiles) { truncated = true; break; }
                try
                {
                    var attrs = File.GetAttributes(file);
                    if ((attrs & FileAttributes.ReparsePoint) != 0) { skipped++; continue; }
                    var len = new FileInfo(file).Length;
                    filesExamined++;
                    totalBytes += len;

                    folderTotals.TryGetValue(topBucket, out var fCur);
                    folderTotals[topBucket] = (fCur.Bytes + len, fCur.Count + 1);

                    var ext = Path.GetExtension(file);
                    if (string.IsNullOrWhiteSpace(ext)) ext = "(no extension)";
                    extTotals.TryGetValue(ext, out var eCur);
                    extTotals[ext] = (eCur.Bytes + len, eCur.Count + 1);

                    if (topFiles.Count < 200 || len > topFiles[^1].Bytes)
                    {
                        topFiles.Add(new(file, len));
                        if (topFiles.Count > 250)
                            topFiles = topFiles.OrderByDescending(f => f.Bytes).Take(50).ToList();
                    }

                    if (filter.Length > 0 && matches.Count < 100 &&
                        Path.GetFileName(file).Contains(filter, StringComparison.OrdinalIgnoreCase))
                    {
                        matches.Add(new(file, len));
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { skipped++; }
            }

            if (truncated) break;
            if (depth >= MaximumDepth) continue;

            try
            {
                foreach (var sub in Directory.EnumerateDirectories(dir))
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) != 0) { skipped++; continue; }
                        queue.Enqueue((sub, depth + 1));
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { skipped++; }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { skipped++; }
        }

        return new StorageAnalysisResult(
            fullRoot,
            filesExamined,
            totalBytes,
            skipped,
            truncated,
            folderTotals.OrderByDescending(kv => kv.Value.Bytes).Take(15).Select(kv => new FolderSizeSummary(kv.Key, kv.Value.Bytes, kv.Value.Count)).ToArray(),
            topFiles.OrderByDescending(f => f.Bytes).Take(20).ToArray(),
            extTotals.OrderByDescending(kv => kv.Value.Bytes).Take(10).Select(kv => new ExtensionSizeSummary(kv.Key, kv.Value.Bytes, kv.Value.Count)).ToArray(),
            matches.OrderByDescending(m => m.Bytes).ToArray());
    }, token);

    public static DiagnosticReport ToReport(StorageAnalysisResult result)
    {
        var facts = new List<Fact>
        {
            new("Analyzed folder", ReportExport.Redact(result.RootPath), "NativeStorageAnalyzer", "Direct", "Available"),
            new("Total scanned", string.Create(CultureInfo.InvariantCulture, $"{result.FilesExamined:N0} file(s) · {result.TotalBytes / 1048576d:F2} MiB ({result.TotalBytes:N0} bytes)"), "Native filesystem scan (read-only)", "Measured", "Available"),
            new("Coverage", result.Truncated ? $"Truncated at {MaximumFiles:N0} files · skipped {result.Skipped:N0}" : $"Complete · skipped/reparse {result.Skipped:N0}", "NativeStorageAnalyzer", "Direct", result.Truncated ? "Limited" : "Available")
        };

        foreach (var folder in result.TopFolders.Take(10))
            facts.Add(new($"Top folder · {Path.GetFileName(folder.Path)}", string.Create(CultureInfo.InvariantCulture, $"{folder.Bytes / 1048576d:F2} MiB · {folder.FileCount:N0} file(s)"), ReportExport.Redact(folder.Path), "Calculated", "Available"));

        foreach (var ext in result.TopExtensions.Take(6))
            facts.Add(new($"Extension · {ext.Extension}", string.Create(CultureInfo.InvariantCulture, $"{ext.Bytes / 1048576d:F2} MiB · {ext.FileCount:N0} file(s)"), "NativeStorageAnalyzer", "Calculated", "Available"));

        foreach (var file in result.TopFiles.Take(8))
            facts.Add(new($"Large file · {Path.GetFileName(file.Path)}", string.Create(CultureInfo.InvariantCulture, $"{file.Bytes / 1048576d:F2} MiB"), ReportExport.Redact(file.Path), "Direct", "Available"));

        if (result.SearchMatches.Count > 0)
            facts.Add(new("Filename search matches", $"{result.SearchMatches.Count:N0} match(es): " + string.Join(", ", result.SearchMatches.Take(8).Select(m => Path.GetFileName(m.Path))), "NativeStorageAnalyzer", "Direct", "Available"));

        facts.Add(new("Safety policy", "Read-only analysis; zero files were deleted or moved.", "Safety Guard", "Guidance", "Available"));
        return new DiagnosticReport("Native Storage Analyzer", DateTimeOffset.UtcNow, facts, []);
    }

    private static string ResolveTopLevelBucket(string root, string currentDir)
    {
        if (string.Equals(root, currentDir, StringComparison.OrdinalIgnoreCase)) return root;
        var relative = Path.GetRelativePath(root, currentDir);
        var sep = relative.IndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]);
        var firstSegment = sep > 0 ? relative[..sep] : relative;
        return Path.Combine(root, firstSegment);
    }
}
