using CommunityToolkit.Mvvm.ComponentModel;
using EdsDcfStudio.Core.Compatibility;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Presentation.ViewModels;

public sealed partial class DocumentViewModel
{
    /// <summary>Import evidence is defined for EDS and DCF only.</summary>
    public bool CanCheckTargets => Document.Format is DeviceDescriptionFormat.Eds or DeviceDescriptionFormat.Dcf;

    /// <summary>The import paths in the bundled snapshot.</summary>
    public IReadOnlyList<ImportTarget> ImportTargets => TargetCompatibility.Targets;

    /// <summary>The target belongs to this tab.</summary>
    [ObservableProperty]
    public partial ImportTarget? SelectedImportTarget { get; set; } = TargetCompatibility.Targets[0];

    /// <summary>Defer dictionary inspection until the user expands the card.</summary>
    [ObservableProperty]
    public partial bool ShowTargetCheck { get; set; }

    /// <summary>The scope, reference cases and source of the selected profile.</summary>
    [ObservableProperty]
    public partial string TargetAdvice { get; private set; } = string.Empty;

    partial void OnShowTargetCheckChanged(bool value) => RefreshTargetCheck();

    partial void OnSelectedImportTargetChanged(ImportTarget? value) => RefreshTargetCheck();

    private void RefreshTargetCheck()
    {
        if (!ShowTargetCheck || !CanCheckTargets || SelectedImportTarget is not { } target)
        {
            TargetAdvice = string.Empty;
            return;
        }

        TargetReport report = TargetCompatibility.Inspect(Document, target, HasUnsavedChanges);
        string scope = target.IsVendor ? "Target_Vendor" : report.Exact ? "Target_Exact" : "Target_Examples";
        List<string> blocks = [_localizer[scope]];
        foreach (var row in report.Evidence)
        {
            string key = row.Status switch
            {
                "match" => "Target_Match",
                "partial" => "Target_Partial",
                "different" => "Target_Different",
                "import-error" => "Target_Failed",
                "documented" => "Target_Documented",
                "reported" => "Target_Reported",
                _ => "Target_Unknown",
            };
            string heading = row.Id + " · " + _localizer[key];
            blocks.Add(string.Join("\n", new[] { heading, row.Details, row.Sources }.Where(s => s.Length > 0)));
        }

        if (report.Evidence.Count == 0)
        {
            blocks.Add(_localizer["Target_Unknown"]);
        }

        blocks.Add(TargetCompatibility.Source);
        TargetAdvice = string.Join("\n\n", blocks);
    }
}
