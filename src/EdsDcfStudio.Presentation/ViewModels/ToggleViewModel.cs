using CommunityToolkit.Mvvm.ComponentModel;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>A yes-or-no entry of a section of the file; setting it changes the document at once.</summary>
public abstract class ToggleViewModel : ObservableObject
{
    private readonly EditHistory _history;

    private protected ToggleViewModel(EditHistory history) => _history = history;

    /// <summary>The key as the file writes it, a protocol term that is never translated.</summary>
    public abstract string Keyword { get; }

    /// <summary>What the control says.</summary>
    public virtual string Label => Keyword;

    /// <summary>Whether the entry can be changed here.</summary>
    public bool CanEdit => _history.IsEditable;

    /// <summary>The value; setting another one is a change of the document, which can be undone.</summary>
    public bool IsChecked
    {
        get => Read();
        set
        {
            if (!CanEdit || value == IsChecked)
            {
                return;
            }

            string keyword = Keyword, section = SectionName;
            _history.Execute(new EditCommand(
                l => l.Format("Edit_Change", keyword, section),
                () => Write(value),
                () => Write(!value)));
        }
    }

    // The section as the description of a change names it.
    private protected abstract string SectionName { get; }

    private protected abstract bool Read();

    private protected abstract void Write(bool value);

    internal void Reload()
    {
        OnPropertyChanged(nameof(IsChecked));
        OnPropertyChanged(nameof(CanEdit));
    }
}
