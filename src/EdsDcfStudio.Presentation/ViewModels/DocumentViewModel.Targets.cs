using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Compatibility;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Presentation.Localization;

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

    private IReadOnlyList<ImportFinding> _targetFindings = [];
    private int _targetPosition;

    /// <summary>The kind, position and evidence of the current document finding.</summary>
    [ObservableProperty]
    public partial string TargetFindingHeader { get; private set; } = string.Empty;

    /// <summary>The effect to look for and the next step for this address.</summary>
    [ObservableProperty]
    public partial string TargetFindingText { get; private set; } = string.Empty;

    /// <summary>The actual dictionary location, empty for a file-level check.</summary>
    [ObservableProperty]
    public partial string TargetFindingAddress { get; private set; } = string.Empty;

    /// <summary>Show the navigation controls only for multiple findings.</summary>
    public bool CanStepTargetFindings => _targetFindings.Count > 1;

    private ImportFinding? CurrentTargetFinding => _targetFindings.Count == 0 ? null : _targetFindings[_targetPosition];

    [RelayCommand]
    private void LocateTargetFinding()
    {
        if (CurrentTargetFinding is { Index: { } index } finding)
        {
            GoTo(index, finding.SubIndex);
        }
    }

    [RelayCommand]
    private void NextTargetFinding() => StepTargetFinding(1);

    [RelayCommand]
    private void PreviousTargetFinding() => StepTargetFinding(-1);

    private void StepTargetFinding(int step)
    {
        if (_targetFindings.Count > 1)
        {
            _targetPosition = (_targetPosition + step + _targetFindings.Count) % _targetFindings.Count;
            ShowTargetFinding();
        }
    }

    private void ShowTargetFinding()
    {
        if (CurrentTargetFinding is not { } finding)
        {
            TargetFindingHeader = string.Empty;
            TargetFindingAddress = string.Empty;
            TargetFindingText = _localizer["Target_NoFinding"];
            return;
        }

        string kind = finding.Kind switch
        {
            ImportFindingKind.Structure => _localizer["Target_Structure"],
            ImportFindingKind.Risk => _localizer["Target_Risk"],
            _ => _localizer["Target_Review"],
        };
        TargetFindingHeader = $"{_targetPosition + 1}/{_targetFindings.Count} · {kind} · {finding.Code} · {finding.Evidence}";
        TargetFindingAddress = finding.Index is { } index ? NodeIdText.Address(index, finding.SubIndex) : string.Empty;
        TargetFindingText = _localizer.Format("Target_" + finding.Code, finding.Detail);
    }

    partial void OnShowTargetCheckChanged(bool value) => RefreshTargetCheck();

    partial void OnSelectedImportTargetChanged(ImportTarget? value)
    {
        _targetFindings = [];
        RefreshTargetCheck();
    }

    private void RefreshTargetCheck()
    {
        if (!ShowTargetCheck || !CanCheckTargets || SelectedImportTarget is not { } target)
        {
            _targetFindings = [];
            _targetPosition = 0;
            OnPropertyChanged(nameof(CanStepTargetFindings));
            TargetFindingHeader = TargetFindingAddress = TargetFindingText = string.Empty;
            TargetAdvice = string.Empty;
            return;
        }

        TargetReport report = TargetCompatibility.Inspect(Document, target, HasUnsavedChanges);
        var previous = CurrentTargetFinding;
        _targetFindings = report.Findings;
        _targetPosition = 0;
        if (previous is not null)
        {
            for (int i = 0; i < _targetFindings.Count; i++)
            {
                // An edit may change the displayed widths or mapped target at the same slot.
                var candidate = _targetFindings[i];
                if (candidate.Code == previous.Code && candidate.Evidence == previous.Evidence
                    && candidate.Index == previous.Index && candidate.SubIndex == previous.SubIndex)
                {
                    _targetPosition = i;
                    break;
                }
            }
        }

        OnPropertyChanged(nameof(CanStepTargetFindings));
        ShowTargetFinding();
        TargetAdvice = DescribeEvidence(_localizer, target, report);
    }

    internal void OpenTargetIssue(ImportTarget target, ImportFinding finding)
    {
        SelectedImportTarget = target;
        ShowTargetCheck = true;
        for (int i = 0; i < _targetFindings.Count; i++)
        {
            if (_targetFindings[i] == finding)
            {
                _targetPosition = i;
                ShowTargetFinding();
                LocateTargetFinding();
                return;
            }
        }
    }

    internal static string DescribeEvidence(ILocalizer localizer, ImportTarget target, TargetReport report)
    {
        string scope = target.IsVendor ? "Target_Vendor" : report.Exact ? "Target_Exact" : "Target_Examples";
        List<string> blocks = [localizer[scope]];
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
            string heading = row.Id + " · " + localizer[key];
            blocks.Add(string.Join("\n", new[] { heading, row.Details, row.Sources }.Where(s => s.Length > 0)));
        }

        if (report.Evidence.Count == 0)
        {
            blocks.Add(localizer["Target_Unknown"]);
        }

        blocks.Add(TargetCompatibility.Source);
        return string.Join("\n\n", blocks);
    }
}
