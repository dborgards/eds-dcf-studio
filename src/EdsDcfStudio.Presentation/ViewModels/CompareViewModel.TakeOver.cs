using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Comparison;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;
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
        => (row ?? SelectedRow) is { CanTakeToLeft: true } chosen ? TakeOverAsync(chosen, toRight: false) : Task.CompletedTask;

    /// <summary>Brings the right document into line with the left one at the given row, or the chosen one.</summary>
    [RelayCommand]
    private Task TakeToRightAsync(ComparisonRowViewModel? row)
        => (row ?? SelectedRow) is { CanTakeToRight: true } chosen ? TakeOverAsync(chosen, toRight: true) : Task.CompletedTask;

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

    private async Task TakeOverAsync(ComparisonRowViewModel row, bool toRight)
    {
        if ((toRight ? Right : Left) is not { } target || (toRight ? Left : Right) is not { } source || row.Entry.Index is not { } index)
        {
            return;
        }

        int position = Rows.IndexOf(row);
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

            if (!document.History.IsEditable || TakeOver.Prepare(document.Document, other, row.Entry, _documents.GetPendingText) is not { } change)
            {
                _report(l => l.Format("Status_NotTakenOver", row.Address, document.Title));
                return;
            }

            _taken.Add((document, document.TakeOver(change, new EntryAddress(index, row.Entry.SubIndex), from)));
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

        static bool CanChange(CompareSourceViewModel side, DeviceDescriptionFormat format)
            => side.Document is { } open ? open.History.IsEditable : format.IsIni();
    }
}
