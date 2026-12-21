using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>One entry of a section of the file (<c>[FileInfo]</c>, <c>[DeviceInfo]</c>) as the overview edits it.</summary>
public abstract class SectionFieldViewModel : EditableFieldViewModel
{
    private protected SectionFieldViewModel(CardFields owner, ILocalizer localizer)
        : base(localizer)
        => Owner = owner;

    /// <summary>The key as the file writes it, a protocol term that is never translated.</summary>
    public abstract string Keyword { get; }

    /// <summary><see langword="true"/> for an entry that is prose, which the view sets in the text face.</summary>
    public virtual bool IsFreeText => false;

    private protected CardFields Owner { get; }

    // The section as the description of a change names it.
    private protected abstract string SectionName { get; }

    // The value as the card shows it.
    private protected abstract string? Read();

    // What sets the value in the model, and what puts the previous one back.
    private protected abstract (Action Apply, Action Revert) Change(string? value);

    internal void Reload()
    {
        Text = Read();
        CanEdit = Owner.History.IsEditable;
        if (!CanEdit)
        {
            Cancel();
        }
    }

    private protected sealed override bool CommitOtherEditors() => Owner.CommitOtherEditing();

    private protected sealed override void Apply(string? value)
    {
        (Action apply, Action revert) = Change(value);
        string keyword = Keyword, section = SectionName;
        Owner.History.Execute(new EditCommand(l => l.Format("Edit_Change", keyword, section), apply, revert));
    }

    private protected sealed override void OnEditingChanged() => Owner.RaiseEditingChanged();
}
