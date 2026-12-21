using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// An attribute of an entry that is changed by choosing from a list: the object type or the data
/// type. The values are protocol terms and are never translated.
/// </summary>
public sealed class ChoiceFieldViewModel : EditableFieldViewModel
{
    private readonly ObjectEntryViewModel _entry;
    private readonly Action<ObjectEntryViewModel, ushort> _apply;
    private (string Name, ushort Code)[] _choices = [];

    internal ChoiceFieldViewModel(ObjectEntryViewModel entry, Action<ObjectEntryViewModel, ushort> apply, ILocalizer localizer)
        : base(localizer)
    {
        _entry = entry;
        _apply = apply;
    }

    /// <summary>What can be chosen, the current value included; empty when the value cannot be changed.</summary>
    public IReadOnlyList<string> Choices { get; private set; } = [];

    /// <summary>
    /// Takes one of <see cref="Choices"/> while the list is open: it closes and the change is made.
    /// Does nothing when the list is not open.
    /// </summary>
    public void Choose(string choice)
    {
        ArgumentNullException.ThrowIfNull(choice);
        if (IsEditing)
        {
            EditText = choice;
            Commit();
        }
    }

    internal void Reload(string? text, IEnumerable<(string Name, ushort Code)> choices)
    {
        _choices = [.. choices];
        Choices = [.. _choices.Select(c => c.Name)];
        Text = text;
        CanEdit = _choices.Length > 0;
        OnPropertyChanged(nameof(Choices));
        if (!CanEdit)
        {
            Cancel();
        }
    }

    private protected override bool CommitOtherEditors() => _entry.CommitEditing() && _entry.CommitOtherEditing();

    // Only what is in the list can be taken; leaving the list as it was opened changes nothing.
    private protected override Func<ILocalizer, string>? Check(string input, out string? value)
    {
        value = Array.Exists(_choices, c => c.Name == input) ? input : Text;
        return null;
    }

    private protected override void Apply(string? value)
    {
        if (Array.Find(_choices, c => c.Name == value) is { Name: not null } choice)
        {
            _apply(_entry, choice.Code);
        }
    }

    private protected override void OnEditingChanged() => _entry.RaiseEditingChanged();
}
