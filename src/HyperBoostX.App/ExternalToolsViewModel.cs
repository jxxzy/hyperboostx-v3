using System.Collections.ObjectModel;
using System.Windows.Input;
using HyperBoostX.Core;
using HyperBoostX.Windows;

namespace HyperBoostX.App;

public sealed partial class ShellViewModel
{
    public bool IsExternalToolsSurface => IsSettings || IsTrustCenter;

    public string? ActiveExternalToolGroup => Title switch
    {
        "FPS & Frame Time" or "Stutter Analyzer" or "Benchmark Center" => "FPS",
        "Hardware Inventory" or "GPU Center" or "GPU AI Assistant" or "Hardware Vendor Center" or "Driver Health" => "Hardware",
        "Startup Manager" or "Boot Optimizer" => "Startup",
        "Process & Task Manager" or "CPU Optimization" => "Process",
        "Repair & Troubleshooting" or "Application Health" => "Repair",
        "Storage Center" or "Cleanup Center" or "Duplicate & Large Files" or "Drive Optimization" => "Storage",
        "Smart Memory Guard" => "Memory",
        _ => null
    };

    public bool HasRouteExternalTools => ActiveExternalToolGroup is not null && !IsExternalToolsSurface;

    private IReadOnlyList<ExternalToolObservation> _allExternalToolObservations = [];
    public ObservableCollection<ExternalToolObservation> ExternalTools { get; } = [];
    public ObservableCollection<ExternalToolObservation> RouteExternalTools { get; } = [];
    public ObservableCollection<DiagnosticReport> ImportedExternalReports { get; } = [];

    private ExternalToolObservation? _selectedExternalTool;
    public ExternalToolObservation? SelectedExternalTool
    {
        get => _selectedExternalTool;
        set
        {
            if (_selectedExternalTool == value) return;
            _selectedExternalTool = value;
            Notify();
            Notify(nameof(SelectedExternalToolDetail));
            Notify(nameof(SelectedExternalToolPrivacy));
            Notify(nameof(SelectedExternalToolLicense));
            Notify(nameof(SelectedExternalToolFallback));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private ExternalToolObservation? _selectedRouteExternalTool;
    public ExternalToolObservation? SelectedRouteExternalTool
    {
        get => _selectedRouteExternalTool;
        set
        {
            if (_selectedRouteExternalTool == value) return;
            _selectedRouteExternalTool = value;
            Notify();
            Notify(nameof(SelectedRouteExternalToolFormatsSummary));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private DiagnosticReport? _compareEvidenceFirst;
    public DiagnosticReport? CompareEvidenceFirst
    {
        get => _compareEvidenceFirst;
        set { _compareEvidenceFirst = value; Notify(); CommandManager.InvalidateRequerySuggested(); }
    }

    private DiagnosticReport? _compareEvidenceSecond;
    public DiagnosticReport? CompareEvidenceSecond
    {
        get => _compareEvidenceSecond;
        set { _compareEvidenceSecond = value; Notify(); CommandManager.InvalidateRequerySuggested(); }
    }

    public string SelectedExternalToolDetail => SelectedExternalTool is {} t
        ? $"{t.Name} ({t.Publisher}) · Status: {t.Status} · Version: {t.Version}\n" +
          $"Signature: {t.SignatureStatus}\n" +
          $"SHA-256: {(string.IsNullOrEmpty(t.Sha256) ? "Not detected locally" : t.Sha256)}\n" +
          $"Capabilities: {t.CapabilitiesDisplay} · Formats: {t.SupportedFormatsDisplay}\n" +
          $"Official site: {t.OfficialUrl}"
        : "Select an external tool to inspect version, signature, hash, license, privacy boundary, and HyperBoostX fallback.";

    public string SelectedExternalToolPrivacy => SelectedExternalTool?.PrivacyNotice ?? "";
    public string SelectedExternalToolLicense => SelectedExternalTool is {} t ? $"{t.LicenseStatus} (Bundling allowed: No)" : "";
    public string SelectedExternalToolFallback => SelectedExternalTool?.FallbackNativeFeature ?? "";

    public ICommand DetectExternalToolsCommand { get; private set; } = null!;
    public ICommand ImportExternalEvidenceCommand { get; private set; } = null!;
    public ICommand OpenExternalToolWebsiteCommand { get; private set; } = null!;
    public ICommand OpenExternalToolAppCommand { get; private set; } = null!;
    public ICommand RemoveExternalToolCommand { get; private set; } = null!;
    public ICommand RestoreRemovedExternalToolsCommand { get; private set; } = null!;
    public ICommand CompareExternalReportsCommand { get; private set; } = null!;
    public ICommand ImportRouteExternalEvidenceCommand { get; private set; } = null!;
    public ICommand OpenRouteExternalToolWebsiteCommand { get; private set; } = null!;
    public ICommand OpenRouteExternalToolAppCommand { get; private set; } = null!;
    public ICommand OpenExternalToolsSettingsCommand { get; private set; } = null!;

    private void InitializeExternalTools()
    {
        DetectExternalToolsCommand = new Command(() => Run(async token =>
        {
            var removed = Runtime.ExternalTools.RemovedIds();
            _allExternalToolObservations = await ExternalToolDetection.DetectAsync(removed, token);
            RefreshExternalToolsCollections();
            RefreshImportedExternalReports();
            Status = $"External tools inspected: {ExternalTools.Count} active ({_allExternalToolObservations.Count(o => o.Status == "Detected" && !o.Removed)} detected). No executable was downloaded or launched.";
        }), () => !Busy && IsExternalToolsSurface);

        ImportExternalEvidenceCommand = new Command(() => Run(_ => ImportEvidenceFor(SelectedExternalTool)),
            () => !Busy && IsExternalToolsSurface && SelectedExternalTool is { SupportedFormats.Count: > 0 });

        OpenExternalToolWebsiteCommand = new Command(() => OpenWebsiteFor(SelectedExternalTool),
            () => !Busy && IsExternalToolsSurface && SelectedExternalTool is not null);

        OpenExternalToolAppCommand = new Command(() => OpenAppForWithConsent(SelectedExternalTool),
            () => !Busy && IsExternalToolsSurface && SelectedExternalTool is { DetectedPath.Length: > 0 });

        RemoveExternalToolCommand = new Command(() =>
        {
            if (SelectedExternalTool is not {} tool) return;
            if (!Confirm($"Remove '{tool.Name}' from HyperBoostX external integrations?\n\nThis only hides the integration record in HyperBoostX; it does not uninstall the application or delete imported reports.", "Remove external integration"))
                return;
            Runtime.ExternalTools.RemoveIntegration(tool.ToolId);
            RefreshExternalToolsCollections();
            Status = $"Removed '{tool.Name}' from external integrations. Use 'Restore removed' to bring it back.";
        }, () => !Busy && IsExternalToolsSurface && SelectedExternalTool is not null);

        RestoreRemovedExternalToolsCommand = new Command(() => Run(async token =>
        {
            Runtime.ExternalTools.RestoreAll();
            _allExternalToolObservations = await ExternalToolDetection.DetectAsync(Runtime.ExternalTools.RemovedIds(), token);
            RefreshExternalToolsCollections();
            Status = $"Restored all {ExternalTools.Count} allowlisted external tool integrations.";
        }), () => !Busy && IsExternalToolsSurface);

        CompareExternalReportsCommand = new Command(() => Run(_ =>
        {
            if (CompareEvidenceFirst is null || CompareEvidenceSecond is null) return Task.CompletedTask;
            var diff = EvidenceComparisonService.Compare(CompareEvidenceFirst, CompareEvidenceSecond);
            Runtime.Journal.SaveReport(diff);
            Show(diff);
            Status = "Cross-provider evidence comparison generated without modifying original reports.";
            return Task.CompletedTask;
        }), () => !Busy && IsExternalToolsSurface && CompareEvidenceFirst is not null && CompareEvidenceSecond is not null);

        ImportRouteExternalEvidenceCommand = new Command(() => Run(_ => ImportEvidenceFor(SelectedRouteExternalTool)),
            () => !Busy && HasRouteExternalTools && SelectedRouteExternalTool is { SupportedFormats.Count: > 0 });

        OpenRouteExternalToolWebsiteCommand = new Command(() => OpenWebsiteFor(SelectedRouteExternalTool),
            () => !Busy && HasRouteExternalTools && SelectedRouteExternalTool is not null);

        OpenRouteExternalToolAppCommand = new Command(() => OpenAppForWithConsent(SelectedRouteExternalTool),
            () => !Busy && HasRouteExternalTools && SelectedRouteExternalTool is { DetectedPath.Length: > 0 });

        OpenExternalToolsSettingsCommand = new Command(() => Navigate("Trust Center"), () => !Busy);
    }

    private Task ImportEvidenceFor(ExternalToolObservation? tool)
    {
        if (tool is null) throw new HbxException("Select a supported external tool before importing evidence.");
        var definition = ExternalToolRegistry.For(tool.ToolId);
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = $"Import {definition.Name} evidence",
            Filter = "Evidence files|*.csv;*.json;*.txt;*.log;*.etl;*.html;*.xml;*.hml|All files|*.*",
            CheckFileExists = true
        };
        if (dialog.ShowDialog() != true) return Task.CompletedTask;
        var imported = ExternalEvidenceImporter.Import(tool.ToolId, dialog.FileName);
        Runtime.ExternalTools.RecordImport(imported);
        Runtime.Journal.SaveReport(imported.Report);
        RefreshImportedExternalReports();
        Show(imported.Report);
        Status = $"Imported {imported.Format} evidence from {definition.Name}; SHA-256 {imported.Sha256[..12]}…";
        return Task.CompletedTask;
    }

    private void OpenWebsiteFor(ExternalToolObservation? tool)
    {
        if (tool is null) return;
        try
        {
            ExternalToolLauncher.OpenOfficialWebsite(tool.ToolId);
            Status = $"Opened official HTTPS website for {tool.Name}.";
        }
        catch (Exception ex) { Status = ReportExport.Redact(ex.Message); }
    }

    private void OpenAppForWithConsent(ExternalToolObservation? tool)
    {
        if (tool is null || string.IsNullOrWhiteSpace(tool.DetectedPath)) return;
        if (!Confirm($"Launch external application '{tool.Name}'?\n\nPath: {tool.DetectedPath}\nPublisher: {tool.Publisher}\nVersion: {tool.Version}\nSignature: {tool.SignatureStatus}\n\nHyperBoostX does not control external applications, inject DLLs, or guarantee third-party behavior.", "Launch external application"))
            return;
        try
        {
            ExternalToolLauncher.OpenApplication(tool, userConsented: true);
            Status = $"Launched {tool.Name} with explicit user consent.";
        }
        catch (Exception ex) { Status = ReportExport.Redact(ex.Message); }
    }

    private void RefreshExternalToolsCollections()
    {
        var removed = Runtime.ExternalTools.RemovedIds();
        var prevId = SelectedExternalTool?.ToolId;

        ExternalTools.Clear();
        foreach (var obs in _allExternalToolObservations.Where(o => !removed.Contains(o.ToolId)))
            ExternalTools.Add(obs);
        SelectedExternalTool = ExternalTools.FirstOrDefault(o => o.ToolId == prevId) ?? ExternalTools.FirstOrDefault();

        RefreshRouteExternalTools();
    }

    private void RefreshRouteExternalTools()
    {
        var group = ActiveExternalToolGroup;
        var prevRouteId = SelectedRouteExternalTool?.ToolId;
        RouteExternalTools.Clear();
        if (group is null) { SelectedRouteExternalTool = null; return; }

        var removed = Runtime.ExternalTools.RemovedIds();
        var source = _allExternalToolObservations.Count > 0
            ? _allExternalToolObservations
            : ExternalToolRegistry.Definitions.Select(d => new ExternalToolObservation(
                d.ToolId, d.Name, d.Publisher,
                string.Equals(d.LicenseStatus, "License Required", StringComparison.OrdinalIgnoreCase) ? "License Required" : "Missing",
                "", "Unknown", "", d.LicenseStatus, d.Capabilities, d.SupportedFormats,
                d.OfficialUrl, DateTimeOffset.UtcNow, "ExternalToolRegistry (run Detect in Trust Center to scan locally)",
                "Not checked", d.PrivacyNotice, d.FallbackNativeFeature, d.MenuGroups, removed.Contains(d.ToolId)));

        foreach (var obs in source.Where(o => !removed.Contains(o.ToolId) && (o.MenuGroups?.Contains(group, StringComparer.OrdinalIgnoreCase) ?? false)))
            RouteExternalTools.Add(obs);
        SelectedRouteExternalTool = RouteExternalTools.FirstOrDefault(o => o.ToolId == prevRouteId) ?? RouteExternalTools.FirstOrDefault();
    }

    private void RefreshImportedExternalReports()
    {
        ImportedExternalReports.Clear();
        foreach (var report in Runtime.Journal.Reports().Where(r =>
                     r.Center.StartsWith("External Evidence", StringComparison.OrdinalIgnoreCase) ||
                     r.Center is "Stutter Analyzer" or "FPS & Frame Time" or "Hardware Inventory" or "GPU Center"))
            ImportedExternalReports.Add(report);
        CompareEvidenceFirst = ImportedExternalReports.FirstOrDefault();
        CompareEvidenceSecond = ImportedExternalReports.Skip(1).FirstOrDefault() ?? CompareEvidenceFirst;
    }

    private void LoadExternalToolsPage()
    {
        if (IsExternalToolsSurface) RefreshImportedExternalReports();
        RefreshRouteExternalTools();
        Notify(nameof(ActiveExternalToolGroup));
        Notify(nameof(HasRouteExternalTools));
    }
}
