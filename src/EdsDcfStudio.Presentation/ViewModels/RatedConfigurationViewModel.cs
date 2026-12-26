using CommunityToolkit.Mvvm.ComponentModel;
using EdsDcfNet.Compatibility;
using EdsDcfStudio.Core.Compatibility;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// Whom the differences are rated for: a machine whose configuration (DCF or XDC) was added, or, without
/// a file, any use of the device.
/// </summary>
public sealed partial class RatedConfigurationViewModel : ObservableObject
{
    private Func<ILocalizer, string>? _error;
    private IReadOnlyDictionary<CompatibilityImpact, int> _counts = new Dictionary<CompatibilityImpact, int>();

    /// <summary>Creates the entry.</summary>
    /// <param name="path">The full path of the configuration; <see langword="null"/> for any use of the device.</param>
    /// <param name="localizer">Renders the texts.</param>
    internal RatedConfigurationViewModel(string? path, ILocalizer localizer)
    {
        Path = path;
        Title = string.Empty;
        VerdictText = string.Empty;
        Relocalize(localizer);
    }

    /// <summary>The full path of the configuration; <see langword="null"/> for any use of the device.</summary>
    public string? Path { get; }

    /// <summary><see langword="true"/> for a configuration, which can be removed again.</summary>
    public bool IsFile => Path is not null;

    /// <summary>The file name, or a text for any use of the device.</summary>
    [ObservableProperty]
    public partial string Title { get; private set; }

    /// <summary>What it comes to, in a few words; why there is no rating when the file cannot be used.</summary>
    [ObservableProperty]
    public partial string VerdictText { get; private set; }

    /// <summary>A difference breaks something, or the file cannot be used.</summary>
    [ObservableProperty]
    public partial bool IsBreaking { get; private set; }

    /// <summary>Nothing breaks, but there are differences to review.</summary>
    [ObservableProperty]
    public partial bool IsToReview { get; private set; }

    /// <summary>The ratings; <see langword="null"/> when there are none.</summary>
    internal CompatibilityAssessment? Assessment { get; private set; }

    /// <summary>The configuration says that it is of another vendor or product than the left file.</summary>
    internal bool IsOfOtherDevice { get; private set; }

    /// <summary>What a screen reader says, and what the list is searched for by typing.</summary>
    public override string ToString() => SpokenText.Join([Title, VerdictText]);

    internal int Count(CompatibilityImpact impact) => _counts.GetValueOrDefault(impact);

    internal void Set(ConfigurationRating rating, ILocalizer localizer)
    {
        (Assessment, _error, IsOfOtherDevice, _counts) = (rating.Assessment, rating.Error, rating.IsOfOtherDevice, rating.Counts);
        Relocalize(localizer);
    }

    /// <summary>The verdict with the number of differences of each rating, or why there is none.</summary>
    internal string Summary(ILocalizer localizer)
    {
        if (_error is not null)
        {
            return _error(localizer);
        }

        string verdict = localizer[Count(CompatibilityImpact.Breaking) > 0 ? "Compat_NotCompatible" : Count(CompatibilityImpact.Review) > 0 ? "Compat_ReviewNeeded" : "Compat_Compatible"];
        string summary = localizer.Format("Compat_Summary", verdict, Count(CompatibilityImpact.Breaking), Count(CompatibilityImpact.Review), Count(CompatibilityImpact.Extension), Count(CompatibilityImpact.Editorial));
        return IsOfOtherDevice ? $"{summary} {localizer["Compat_OtherDevice"]}" : summary;
    }

    internal void Relocalize(ILocalizer localizer)
    {
        Title = Path is null ? localizer["Compat_AnyUse"] : System.IO.Path.GetFileName(Path);
        IsBreaking = _error is not null || Count(CompatibilityImpact.Breaking) > 0;
        IsToReview = !IsBreaking && Count(CompatibilityImpact.Review) > 0;
        VerdictText = _error?.Invoke(localizer)
            ?? (IsBreaking || IsToReview
                ? string.Join(" · ", new[] { CompatibilityImpact.Breaking, CompatibilityImpact.Review }.Where(i => Count(i) > 0).Select(i => $"{localizer[$"Compat_Impact_{i}"]}: {Count(i)}"))
                : localizer["Compat_Compatible"]);
    }
}

/// <summary>What the differences mean for one configuration.</summary>
/// <param name="Assessment">The ratings; <see langword="null"/> when the file cannot be used.</param>
/// <param name="Counts">How many differences have each rating.</param>
/// <param name="IsOfOtherDevice">Whether the configuration is of another vendor or product.</param>
/// <param name="Error">Why the file cannot be used.</param>
internal sealed record ConfigurationRating(
    CompatibilityAssessment? Assessment,
    IReadOnlyDictionary<CompatibilityImpact, int> Counts,
    bool IsOfOtherDevice = false,
    Func<ILocalizer, string>? Error = null);
