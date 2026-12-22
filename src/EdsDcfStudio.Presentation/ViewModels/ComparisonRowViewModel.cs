using CommunityToolkit.Mvvm.ComponentModel;
using EdsDcfStudio.Core.Comparison;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>One attribute of a comparison row: its name and what each side says.</summary>
/// <param name="Name">The key, as the file spells it, or a text for what has no key.</param>
/// <param name="Left">The left value; a dash when there is none.</param>
/// <param name="Right">The right value; a dash when there is none.</param>
public sealed record ComparedAttribute(string Name, string Left, string Right);

/// <summary>One row of a comparison: an object, a sub-object or another section that differs.</summary>
public sealed partial class ComparisonRowViewModel : ObservableObject
{
    private const string Nothing = "–";

    /// <summary>Creates the row.</summary>
    /// <param name="entry">What differs.</param>
    /// <param name="localizer">Renders the texts.</param>
    public ComparisonRowViewModel(ComparisonEntry entry, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(localizer);
        Entry = entry;
        KindText = string.Empty;
        SubObjectsText = string.Empty;
        Attributes = [];
        Relocalize(localizer);
    }

    /// <summary>What the row shows.</summary>
    public ComparisonEntry Entry { get; }

    /// <summary><c>0x1018</c> or <c>0x1018:01</c>; empty for a section that is no object.</summary>
    public string Address => Entry.Address;

    /// <summary>The name of the object, or the section as the file spells it.</summary>
    public string Name => Entry.Name;

    /// <summary><see langword="true"/> for an object, which can be shown in its document.</summary>
    public bool IsObject => Entry.Index is not null;

    /// <summary>Only the right side has it.</summary>
    public bool IsAdded => Entry.Kind == DifferenceKind.Added;

    /// <summary>Only the left side has it.</summary>
    public bool IsRemoved => Entry.Kind == DifferenceKind.Removed;

    /// <summary>Both sides have it.</summary>
    public bool IsChanged => Entry.Kind == DifferenceKind.Changed;

    /// <summary>The left document can be brought into line with the right one here.</summary>
    [ObservableProperty]
    public partial bool CanTakeToLeft { get; internal set; }

    /// <summary>The right document can be brought into line with the left one here.</summary>
    [ObservableProperty]
    public partial bool CanTakeToRight { get; internal set; }

    /// <summary>"Only left", "Only right" or "Changed".</summary>
    [ObservableProperty]
    public partial string KindText { get; private set; }

    /// <summary>How many sub-objects come or go with the object; empty when none do.</summary>
    [ObservableProperty]
    public partial string SubObjectsText { get; private set; }

    /// <summary>The attributes that differ; empty for what is on one side only.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<ComparedAttribute> Attributes { get; private set; }

    /// <summary>What a screen reader says for the row.</summary>
    public override string ToString() => SpokenText.Join([KindText, Address, Name, SubObjectsText, .. Attributes.Select(a => $"{a.Name}: {a.Left} → {a.Right}")]);

    internal void Relocalize(ILocalizer localizer)
    {
        KindText = localizer[Entry.Kind switch
        {
            DifferenceKind.Added => "Compare_OnlyRight",
            DifferenceKind.Removed => "Compare_OnlyLeft",
            _ => "Compare_Changed",
        }];
        SubObjectsText = Entry.SubObjectCount > 0 ? localizer.Format("Compare_SubObjects", Entry.SubObjectCount) : string.Empty;
        Attributes =
        [
            .. Entry.Attributes.Select(a => new ComparedAttribute(
                a.Name == AttributeDifference.ObjectList ? localizer["Compare_ObjectList"] : a.Name,
                a.Left.Length > 0 ? a.Left : Nothing,
                a.Right.Length > 0 ? a.Right : Nothing)),
        ];
    }
}
