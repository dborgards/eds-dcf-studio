using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <content>The reports about the whole device (docs/decisions/0052-device-analysis.md).</content>
public sealed partial class MainWindowViewModel
{
    // The state of the document in front, checked now. The reports are in English, whatever the interface speaks.
    internal DeviceReview? CreateReview()
    {
        if (!CanWorkOnDocument || ActiveDocument is not { } tab || !tab.CommitEditing())
        {
            return null;
        }

        // The EDS or the project configuration may have come or changed since the last check, without the
        // document taking part: the report names what it was checked against now.
        tab.Validate();
        DateTimeOffset when = _time.GetUtcNow();
        ValidationReport validation = tab.CreateReport(_about.Version, when);
        var english = new Localizer(CultureInfo.GetCultureInfo("en"));
        TargetMatrix? targets = tab.CanCheckTargets
            ? TargetMatrix.Create(tab.Document, tab.HasUnsavedChanges, _about.Version, when, f => english.Format("Target_" + f.Code, f.Detail))
            : null;
        return new DeviceReview(tab.Document, validation, tab.HasUnsavedChanges, targets, finding => english.FindRuleText(finding.Code)?.Action);
    }

    /// <summary>Writes a report about the device in front, in the format the chosen file's extension names.</summary>
    /// <param name="kind">Which report.</param>
    [RelayCommand(CanExecute = nameof(CanExportReview))]
    private async Task ExportReviewAsync(ReviewExport kind)
    {
        // Made before the dialog opens: what is written is what the user saw.
        if (CreateReview() is not { } review)
        {
            return;
        }

        IReadOnlyList<ReportFormat> formats = kind switch
        {
            ReviewExport.Identifiers => [ReportFormat.Csv, ReportFormat.Json, ReportFormat.Pdf],
            ReviewExport.Archive => [ReportFormat.Json],
            _ => [ReportFormat.Pdf, ReportFormat.Html, ReportFormat.Markdown],
        };
        string name = Path.GetFileNameWithoutExtension(ActiveDocument!.Title) + "-" + kind.ToString().ToLowerInvariant();
        if (await _filePicker.PickReportLocationAsync(name, formats) is { } path)
        {
            await WriteReportAsync(
                path,
                formats,
                "Status_ReportFormatUnknown",
                () => review,
                (r, format) => r.Render(kind, format),
                r => r.Document(kind),
                r => r.Analysis.Assignments.Count);
        }
    }

    private bool CanExportReview(ReviewExport kind) => CanWorkOnDocument;
}
