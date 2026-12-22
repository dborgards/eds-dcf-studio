using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Comparison;
using EdsDcfStudio.Core.Reports;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>The comparison view (docs/decisions/0023-comparison-by-meaning.md).</summary>
public sealed partial class MainWindowViewModel
{
    /// <summary>The comparison of two device descriptions; there is one, and it keeps its sides while another view is in front.</summary>
    public CompareViewModel Compare { get; }

    /// <summary><see langword="true"/> while the comparison is in front.</summary>
    public bool IsShowingCompare => ActiveView == ShellView.Compare;

    /// <summary>Tooltip of the rail's compare button: its name and the shortcut.</summary>
    public string CompareRailTooltip => $"{_localizer["Rail_Compare"]} ({ShortcutText.Command("3")})";

    private CompareViewModel CreateCompare()
    {
        var compare = new CompareViewModel(Documents, _documents, _filePicker, _localizer, ShowComparedAsync, OpenBehindCompareAsync, SetStatus);
        compare.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CompareViewModel.HasAnySide))
            {
                CloseDocumentCommand.NotifyCanExecuteChanged();
            }
            else if (e.PropertyName == nameof(CompareViewModel.HasResult))
            {
                ExportCompareReportCommand.NotifyCanExecuteChanged();
            }
            else if (e.PropertyName is nameof(CompareViewModel.CanUndo) or nameof(CompareViewModel.CanRedo))
            {
                RaiseEditStateChanged();
            }
        };
        return compare;
    }

    private void OnCompareViewChanged()
    {
        OnPropertyChanged(nameof(IsShowingCompare));
        ExportCompareReportCommand.NotifyCanExecuteChanged();
        if (IsShowingCompare)
        {
            _ = Compare.EnterAsync(ActiveDocument);
        }
    }

    /// <summary>
    /// Writes the differences that show as a report, in HTML or Markdown as the chosen file's
    /// extension says. The report names what the filter leaves out.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanExportCompareReport))]
    private async Task ExportCompareReportAsync()
    {
        // Made before the dialog opens: what is written is what the user saw.
        if (!IsShowingCompare || Compare.CreateReport(_about.Version, _time.GetUtcNow()) is not { } report)
        {
            return;
        }

        string name = $"{Path.GetFileNameWithoutExtension(report.Left.FileName)}-{Path.GetFileNameWithoutExtension(report.Right.FileName)}-comparison";
        if (await _filePicker.PickReportLocationAsync(name, ComparisonReportFormats.All) is { } path)
        {
            await WriteReportAsync(
                path,
                ComparisonReportFormats.All,
                "Status_CompareReportFormatUnknown",
                format => (ComparisonReportFormats.Render(report, format), report.Entries.Count));
        }
    }

    private bool CanExportCompareReport() => IsShowingCompare && Compare.HasResult;

    // Opens a compared file so that it can be changed; the comparison stays in front.
    private async Task<DocumentViewModel?> OpenBehindCompareAsync(string path)
    {
        bool opened = await OpenFileAsync(path);
        ActiveView = ShellView.Compare;
        return opened ? FindOpen(Path.GetFullPath(path)) : null;
    }

    // Shows an object of a compared document in the documents view; a file that is not open is opened.
    private async Task ShowComparedAsync(CompareSourceViewModel source, ComparisonEntry entry)
    {
        if (source.Document is { } open && Documents.Contains(open))
        {
            Activate(open);
        }
        else if (!await OpenFileAsync(source.Path))
        {
            return;
        }

        if (entry.Index is { } index)
        {
            ActiveDocument?.GoTo(index, entry.SubIndex);
        }
    }
}
