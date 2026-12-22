using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// A text of the document that is shown and, where the document can be edited, changed in place:
/// <see cref="BeginEdit"/> opens the text box, <see cref="Commit"/> checks what was typed and makes
/// the change, <see cref="Cancel"/> drops it. At most one such text box is open in a document.
/// </summary>
public abstract partial class EditableFieldViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;

    // How the message under the text box is written; kept so that it follows a language change.
    private Func<ILocalizer, string>? _error;

    private protected EditableFieldViewModel(ILocalizer localizer) => _localizer = localizer;

    /// <summary>The value as the file writes it; <see langword="null"/> or empty when there is none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasText))]
    [NotifyPropertyChangedFor(nameof(IsVisible))]
    public partial string? Text { get; private protected set; }

    /// <summary>The value in another notation, shown beside it; <see langword="null"/> when there is none.</summary>
    [ObservableProperty]
    public partial string? Other { get; private protected set; }

    /// <summary><see langword="true"/> when there is a value.</summary>
    public bool HasText => !string.IsNullOrEmpty(Text);

    /// <summary>Whether the value can be edited here.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVisible))]
    public partial bool CanEdit { get; private protected set; }

    /// <summary>Whether there is something to show: a value, or the possibility to enter one.</summary>
    public virtual bool IsVisible => HasText || CanEdit;

    /// <summary><see langword="true"/> while the text box is open.</summary>
    [ObservableProperty]
    public partial bool IsEditing { get; private set; }

    partial void OnIsEditingChanged(bool value) => OnEditingChanged();

    // True while the open text box holds something else than the value: closing it unapplied would lose that.
    internal bool HasTypedText => IsEditing && !string.Equals(EditText, Text ?? string.Empty, StringComparison.Ordinal);

    /// <summary>What the text box holds.</summary>
    [ObservableProperty]
    public partial string EditText { get; set; } = string.Empty;

    /// <summary>The message under the text box when the text was refused; empty otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string ErrorText { get; private set; } = string.Empty;

    /// <summary><see langword="true"/> while the text box shows a message.</summary>
    public bool HasError => ErrorText.Length > 0;

    /// <summary>Opens the text box with the current value. Does nothing when the value cannot be edited.</summary>
    [RelayCommand]
    public void BeginEdit()
    {
        // One text box at a time: another one is applied first, and one whose text is invalid keeps the turn.
        if (!CanEdit || IsEditing || !CommitOtherEditors())
        {
            return;
        }

        EditText = Text ?? string.Empty;
        SetError(null);
        IsEditing = true;
    }

    /// <summary>
    /// Checks the text and makes the change. A text that is invalid keeps the text box open with a
    /// message; one that is the value already closes it without a history entry.
    /// </summary>
    /// <returns><see langword="true"/> when the text box was closed.</returns>
    public bool Commit()
    {
        if (!IsEditing)
        {
            return true;
        }

        if (Check(EditText, out string? value) is { } error)
        {
            SetError(error);
            return false;
        }

        IsEditing = false;
        SetError(null);
        if (IsChange(value))
        {
            Apply(value);
        }

        return true;
    }

    [RelayCommand]
    private void CommitText() => Commit();

    /// <summary>Closes the text box and drops what was typed.</summary>
    [RelayCommand]
    public void Cancel()
    {
        IsEditing = false;
        SetError(null);
    }

    internal void Relocalize() => SetError(_error);

    // Applies the text box that is open elsewhere; false when it stays open.
    private protected abstract bool CommitOtherEditors();

    // The recipe of the message that refuses the input, or null and the value to store.
    private protected abstract Func<ILocalizer, string>? Check(string input, out string? value);

    private protected virtual bool IsChange(string? value)
        => !string.Equals(value ?? string.Empty, Text ?? string.Empty, StringComparison.Ordinal);

    // Changes the model through the history.
    private protected abstract void Apply(string? value);

    private protected abstract void OnEditingChanged();

    private void SetError(Func<ILocalizer, string>? error)
    {
        _error = error;
        ErrorText = error?.Invoke(_localizer) ?? string.Empty;
    }
}
