using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Comparison;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <content>Taking differences over from one side to the other (docs/decisions/0024-differences-taken-over-and-checked.md).</content>
public sealed partial class CompareViewModel
{
    // What was taken over, and what of it was taken back, the last one at the end. The changes are
    // in the histories of the documents; these lists say which of them were made here.
    private readonly List<(DocumentViewModel Document, EditCommand Command)> _taken = [];
    private readonly List<(DocumentViewModel Document, EditCommand Command)> _takenBack = [];

    /// <summary>
    /// <see langword="true"/> when the last difference that was taken over can be taken back: its
    /// document was not changed otherwise since.
    /// </summary>
    public bool CanUndo => _taken is [.., var last] && ReferenceEquals(last.Document.History.NextUndo, last.Command);

    /// <summary><see langword="true"/> when what <see cref="Undo"/> took back can be taken over again.</summary>
    public bool CanRedo => _takenBack is [.., var last] && ReferenceEquals(last.Document.History.NextRedo, last.Command);

    internal Func<ILocalizer, string>? UndoDescription => CanUndo ? _taken[^1].Command.Description : null;

    internal Func<ILocalizer, string>? RedoDescription => CanRedo ? _takenBack[^1].Command.Description : null;

    /// <summary>Brings the left document into line with the right one at the given row, or the chosen one.</summary>
    [RelayCommand]
    private Task TakeToLeftAsync(ComparisonRowViewModel? row)
        => (row ?? SelectedRow) is { CanTakeToLeft: true } chosen ? TakeOverAsync([chosen], toRight: false) : Task.CompletedTask;

    /// <summary>Brings the right document into line with the left one at the given row, or the chosen one.</summary>
    [RelayCommand]
    private Task TakeToRightAsync(ComparisonRowViewModel? row)
        => (row ?? SelectedRow) is { CanTakeToRight: true } chosen ? TakeOverAsync([chosen], toRight: true) : Task.CompletedTask;

    /// <summary>
    /// The rows that are chosen in the list, which tells when that changes. With more than one,
    /// "several" means these; otherwise all rows the filter lets through.
    /// </summary>
    public IReadOnlyList<ComparisonRowViewModel> SelectedRows
    {
        get;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            field = value;
            OnPropertyChanged();
            UpdateSeveral();
        }
    } = [];

    /// <summary>What the commands for several rows take over: "Selected: 3" or "All shown: 17".</summary>
    [ObservableProperty]
    public partial string TakeSeveralText { get; private set; } = string.Empty;

    /// <summary>One of several rows can be taken over into the left document.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanTakeSeveral))]
    [NotifyCanExecuteChangedFor(nameof(TakeSeveralToLeftCommand))]
    public partial bool CanTakeSeveralToLeft { get; private set; }

    /// <summary>One of several rows can be taken over into the right document.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanTakeSeveral))]
    [NotifyCanExecuteChangedFor(nameof(TakeSeveralToRightCommand))]
    public partial bool CanTakeSeveralToRight { get; private set; }

    /// <summary>Several rows can be taken over in one direction at least.</summary>
    public bool CanTakeSeveral => CanTakeSeveralToLeft || CanTakeSeveralToRight;

    private IReadOnlyList<ComparisonRowViewModel> Several => SelectedRows.Count > 1 ? SelectedRows : Rows;

    /// <summary>Brings the left document into line with the right one at the chosen rows, or at all that show, in one step.</summary>
    [RelayCommand(CanExecute = nameof(CanTakeSeveralToLeft))]
    private Task TakeSeveralToLeftAsync() => TakeOverAsync([.. Several.Where(r => r.CanTakeToLeft)], toRight: false);

    /// <summary>Brings the right document into line with the left one at the chosen rows, or at all that show, in one step.</summary>
    [RelayCommand(CanExecute = nameof(CanTakeSeveralToRight))]
    private Task TakeSeveralToRightAsync() => TakeOverAsync([.. Several.Where(r => r.CanTakeToRight)], toRight: true);

    private void UpdateSeveral()
    {
        CanTakeSeveralToLeft = Several.Count > 1 && Several.Any(r => r.CanTakeToLeft);
        CanTakeSeveralToRight = Several.Count > 1 && Several.Any(r => r.CanTakeToRight);
        TakeSeveralText = RenderTakeSeveral();
    }

    private string RenderTakeSeveral()
        => _localizer.Format(SelectedRows.Count > 1 ? "Compare_TakeSelected" : "Compare_TakeAll", Several.Count);

    /// <summary>Takes the last take-over back, in the document it was made in.</summary>
    internal void Undo()
    {
        if (CanUndo)
        {
            (DocumentViewModel Document, EditCommand Command) last = _taken[^1];
            _taken.RemoveAt(_taken.Count - 1);
            _takenBack.Add(last);
            last.Document.Undo();
            AfterChange();
        }
    }

    /// <summary>Makes the last take-over that was taken back again.</summary>
    internal void Redo()
    {
        if (CanRedo)
        {
            (DocumentViewModel Document, EditCommand Command) last = _takenBack[^1];
            _takenBack.RemoveAt(_takenBack.Count - 1);
            _taken.Add(last);
            last.Document.Redo();
            AfterChange();
        }
    }

    private async Task TakeOverAsync(IReadOnlyList<ComparisonRowViewModel> rows, bool toRight)
    {
        if ((toRight ? Right : Left) is not { } target || (toRight ? Left : Right) is not { } source || rows.Count == 0)
        {
            return;
        }

        int position = rows.Min(Rows.IndexOf);
        ComparisonEntry[] entries = [.. rows.Select(r => r.Entry)];
        string from = source.Title;
        try
        {
            // A file is changed as every document is: opened, with its history, and saved by the user.
            if ((target.Document ?? await _edit(target.Path)) is not { } document)
            {
                return; // The status line has the reason.
            }

            DeviceDocument other = await source.ReadAsync();
            if (!document.CommitEditing())
            {
                // Another field may have been stored before this one was refused.
                _report(l => l.Format("Status_TakeOverTyped", document.Title));
                await AfterChange();
                return;
            }

            if (!document.History.IsEditable || TakeOver.Prepare(document.Document, other, entries, _documents.GetPendingText) is not { Taken.Count: > 0 } change)
            {
                string what = entries[0].Index is null ? entries[0].Name : entries[0].Address;
                _report(entries.Length == 1
                    ? l => l.Format("Status_NotTakenOver", what, document.Title)
                    : l => l.Format("Status_NoneTakenOver", document.Title));
                return;
            }

            _taken.Add((document, document.TakeOver(change, from)));
            _takenBack.Clear();
        }
        catch (DeviceDocumentException)
        {
            // The other file cannot be read any more; the comparison says so.
        }

        await AfterChange();
        if (SelectedRow is null && Rows.Count > 0)
        {
            SelectedRow = Rows[Math.Clamp(position, 0, Rows.Count - 1)];
        }
    }

    private Task AfterChange()
    {
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        return CompareAsync();
    }

    private void ForgetClosedDocuments()
    {
        int forgotten = _taken.RemoveAll(t => !_open.Contains(t.Document)) + _takenBack.RemoveAll(t => !_open.Contains(t.Document));
        if (forgotten > 0)
        {
            OnPropertyChanged(nameof(CanUndo));
            OnPropertyChanged(nameof(CanRedo));
        }
    }

    // What each row offers depends on the documents as well: a file that is not open can be
    // changed when it can be opened for editing, an opened XDD or XDC cannot.
    private void UpdateOffers()
    {
        if (_compared is not var (left, right))
        {
            return;
        }

        bool toLeft = Left is { } first && CanChange(first, left.Format);
        bool toRight = Right is { } second && CanChange(second, right.Format);
        foreach (ComparisonRowViewModel row in Rows)
        {
            row.CanTakeToLeft = toLeft && TakeOver.IsOffered(row.Entry, right.Format, left.Format);
            row.CanTakeToRight = toRight && TakeOver.IsOffered(row.Entry, left.Format, right.Format);
        }

        UpdateSeveral();

        static bool CanChange(CompareSourceViewModel side, DeviceDescriptionFormat format)
            => side.Document is { } open ? open.History.IsEditable : format.IsIni();
    }
}
