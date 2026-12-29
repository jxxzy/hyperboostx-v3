using System.Collections.ObjectModel;
using System.Windows.Input;
using HyperBoostX.Core;
using HyperBoostX.Windows;

namespace HyperBoostX.App;

public sealed partial class ShellViewModel
{
    public bool IsExternalToolsSurface => IsSettings || IsTrustCenter;
    public ObservableCollection<ExternalToolObservation> ExternalTools { get; } = [];
    public ExternalToolObservation? SelectedExternalTool { get; set; }
    public ICommand DetectExternalToolsCommand { get; private set; } = null!;

    private void InitializeExternalTools()
    {
        DetectExternalToolsCommand = new Command(() => Run(async token =>
        {
            ExternalTools.Clear();
            foreach (var tool in await ExternalToolDetection.DetectAsync(token)) ExternalTools.Add(tool);
            Status = $"External tools inspected: {ExternalTools.Count} allowlisted definitions. No executable was downloaded or launched.";
        }), () => !Busy && IsExternalToolsSurface);
    }
}
