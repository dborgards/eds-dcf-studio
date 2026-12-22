using EdsDcfStudio.Core.Comparison;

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
        var compare = new CompareViewModel(Documents, _documents, _filePicker, _localizer, ShowComparedAsync);
        compare.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CompareViewModel.HasAnySide))
            {
                CloseDocumentCommand.NotifyCanExecuteChanged();
            }
        };
        return compare;
    }

    private void OnCompareViewChanged()
    {
        OnPropertyChanged(nameof(IsShowingCompare));
        if (IsShowingCompare)
        {
            _ = Compare.EnterAsync(ActiveDocument);
        }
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
