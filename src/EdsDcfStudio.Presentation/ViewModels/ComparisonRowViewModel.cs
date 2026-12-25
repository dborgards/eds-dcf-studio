using CommunityToolkit.Mvvm.ComponentModel;
using EdsDcfNet.Compatibility;
using EdsDcfStudio.Core.Comparison;
using EdsDcfStudio.Core.Compatibility;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>One attribute of a comparison row: its name and what each side says.</summary>
/// <param name="Name">The key, as the file spells it, or a text for what has no key.</param>
/// <param name="Left">The left value; a dash when there is none.</param>
/// <param name="Right">The right value; a dash when there is none.</param>
/// <param name="Reason">What the difference means and for whom; empty when the comparison is not rated.</param>
public sealed record ComparedAttribute(string Name, string Left, string Right, string Reason = "")
{
    /// <summary><see langword="true"/> when <see cref="Reason"/> says something.</summary>
    public bool HasReason => Reason.Length > 0;
}

/// <summary>One row of a comparison: an object, a sub-object or another section that differs.</summary>
public sealed partial class ComparisonRowViewModel : ObservableObject
{
    private const string Nothing = "–";

    private static readonly CompatibilityAudience[] Audiences =
        [.. Enum.GetValues<CompatibilityAudience>().Where(a => a != CompatibilityAudience.None)];

    private readonly CompatibilityAssessment? _assessment;

    /// <summary>Creates the row.</summary>
    /// <param name="entry">What differs.</param>
    /// <param name="localizer">Renders the texts.</param>
    /// <param name="assessment">What the differences mean; <see langword="null"/> when that is not asked for.</param>
    public ComparisonRowViewModel(ComparisonEntry entry, ILocalizer localizer, CompatibilityAssessment? assessment = null)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(localizer);
        Entry = entry;
        _assessment = assessment;
        Impact = assessment?.ImpactOf(entry);
        ImpactText = string.Empty;
        ReasonText = string.Empty;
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

    /// <summary>What the difference means when the right document replaces the left one; <see langword="null"/> when that is not asked for.</summary>
    public CompatibilityImpact? Impact { get; }

    /// <summary><see langword="true"/> when the row is rated.</summary>
    public bool HasImpact => Impact is not null;

    /// <summary>Something that worked no longer works.</summary>
    public bool IsBreaking => Impact == CompatibilityImpact.Breaking;

    /// <summary>It depends on the use of the device whether the difference matters.</summary>
    public bool IsToReview => Impact == CompatibilityImpact.Review;

    /// <summary>The device can do more than before.</summary>
    public bool IsExtension => Impact == CompatibilityImpact.Extension;

    /// <summary>"Breaking", "To review", "Extension" or "Editorial"; empty when the row is not rated.</summary>
    [ObservableProperty]
    public partial string ImpactText { get; private set; }

    /// <summary>What it means that only one side has the entry; empty for a changed one, whose attributes say it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReason))]
    public partial string ReasonText { get; private set; }

    /// <summary><see langword="true"/> when <see cref="ReasonText"/> says something.</summary>
    public bool HasReason => ReasonText.Length > 0;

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
    public override string ToString() => SpokenText.Join([KindText, ImpactText, Address, Name, SubObjectsText, ReasonText, .. Attributes.SelectMany(a => new[] { $"{a.Name}: {a.Left} → {a.Right}", a.Reason })]);

    internal void Relocalize(ILocalizer localizer)
    {
        KindText = localizer[Entry.Kind switch
        {
            DifferenceKind.Added => "Compare_OnlyRight",
            DifferenceKind.Removed => "Compare_OnlyLeft",
            _ => "Compare_Changed",
        }];
        SubObjectsText = Entry.SubObjectCount > 0 ? localizer.Format("Compare_SubObjects", Entry.SubObjectCount) : string.Empty;
        ImpactText = Impact is { } impact ? localizer[$"Compat_Impact_{impact}"] : string.Empty;
        ReasonText = Entry.Attributes.Count == 0 ? Reason(null) : string.Empty;
        Attributes =
        [
            .. Entry.Attributes.Select(a => new ComparedAttribute(
                a.Name == AttributeDifference.ObjectList ? localizer["Compare_ObjectList"] : a.Name,
                a.Left.Length > 0 ? a.Left : Nothing,
                a.Right.Length > 0 ? a.Right : Nothing,
                Reason(a))),
        ];

        string Reason(AttributeDifference? attribute)
            => string.Join(' ', _assessment?.RulesFor(Entry, attribute).Select(rule => rule.Affected == CompatibilityAudience.None
                ? localizer[$"Compat_{rule.Id}"]
                : localizer.Format(
                    "Compat_Reason",
                    localizer[$"Compat_{rule.Id}"],
                    string.Join(", ", Audiences.Where(a => rule.Affected.HasFlag(a)).Select(a => localizer[$"Compat_Audience_{a}"])))) ?? []);
    }
}
