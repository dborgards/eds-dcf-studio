using CommunityToolkit.Mvvm.ComponentModel;
using EdsDcfStudio.Core.Migration;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>One row of the migration: a parameter, and what becomes of it.</summary>
public sealed partial class MigrationRowViewModel : ObservableObject
{
    private const string Nothing = "–";

    private MigrationDecision? _decision;

    /// <summary>Creates the row.</summary>
    /// <param name="item">The parameter.</param>
    /// <param name="decision">What was decided about it; <see langword="null"/> for nothing yet.</param>
    /// <param name="localizer">Renders the texts.</param>
    public MigrationRowViewModel(MigrationItem item, MigrationDecision? decision, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(localizer);
        Item = item;
        _decision = decision;
        OutcomeText = string.Empty;
        ReasonText = string.Empty;
        DecisionText = string.Empty;
        Relocalize(localizer);
    }

    /// <summary>The parameter.</summary>
    public MigrationItem Item { get; }

    /// <summary><c>0x2100:01</c>; for one that moved also where it is now.</summary>
    public string Address => Item.Address;

    /// <summary>The name of the parameter.</summary>
    public string Name => Item.Name;

    /// <summary>The value the node has now.</summary>
    public string OldValue => Item.OldValue ?? Nothing;

    /// <summary>The default of the new version.</summary>
    public string NewDefault => Item.NewDefault ?? Nothing;

    /// <summary>The value in the new configuration; a question mark while that is to be decided.</summary>
    public string NewValue => IsOpen ? "?" : Item.NewValue(_decision) ?? Nothing;

    /// <summary>Whether somebody still has to decide.</summary>
    public bool IsOpen => Item.NeedsDecision && _decision is null;

    /// <summary>Whether somebody decided.</summary>
    public bool IsDecided => Item.NeedsDecision && _decision is not null;

    /// <summary>Whether the value the node has is lost.</summary>
    public bool IsLost => Item.IsLost;

    /// <summary>What becomes of the parameter, in words.</summary>
    [ObservableProperty]
    public partial string OutcomeText { get; private set; }

    /// <summary>What the old version, the data types or the limits say about it; empty when that adds nothing.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReason))]
    public partial string ReasonText { get; private set; }

    /// <summary>Whether <see cref="ReasonText"/> says something.</summary>
    public bool HasReason => ReasonText.Length > 0;

    /// <summary>What was decided; empty where nothing is to be decided.</summary>
    [ObservableProperty]
    public partial string DecisionText { get; private set; }

    /// <summary>What a screen reader says for the row.</summary>
    public override string ToString() => SpokenText.Join(OutcomeText, Address, Name, ReasonText, $"{OldValue} → {NewValue}", DecisionText);

    internal void Decide(MigrationDecision? decision, ILocalizer localizer)
    {
        _decision = decision;
        OnPropertyChanged(nameof(NewValue));
        OnPropertyChanged(nameof(IsOpen));
        OnPropertyChanged(nameof(IsDecided));
        Relocalize(localizer);
    }

    internal void Relocalize(ILocalizer localizer)
    {
        OutcomeText = localizer[$"Migrate_{Item.Outcome}"];
        ReasonText = Item switch
        {
            { Range: { } range } => localizer.Format("Migrate_ReasonRange", range),
            { Outcome: MigrationOutcome.DataTypeChanged } => $"{ObjectDescriptions.DataType(Item.OldType)} → {ObjectDescriptions.DataType(Item.NewType)}",
            { Outcome: MigrationOutcome.DefaultChanged } => localizer.Format("Migrate_ReasonDefault", Item.OldDefault!, NewDefault),
            { Rule.Note: { Length: > 0 } note } => note,
            _ => string.Empty,
        };
        DecisionText = !Item.NeedsDecision ? string.Empty : localizer[_decision?.Choice switch
        {
            null => "Migrate_Open",
            MigrationChoice.Keep => "Migrate_Kept",
            MigrationChoice.NewDefault => "Migrate_DefaultTaken",
            _ => "Migrate_OtherTaken",
        }];
    }
}
