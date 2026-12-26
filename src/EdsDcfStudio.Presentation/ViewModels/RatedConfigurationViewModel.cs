using CommunityToolkit.Mvvm.ComponentModel;
using EdsDcfNet.Compatibility;
using EdsDcfStudio.Core.Compatibility;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// Whom the differences are rated for: a machine whose configuration (DCF or XDC) was added, or, without
/// a file, any use of the device.
/// </summary>
public sealed partial class RatedConfigurationViewModel : ObservableObject
{
    private ConfigurationRating? _rating;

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
    internal CompatibilityAssessment? Assessment => _rating?.Assessment;

    /// <summary>What a screen reader says, and what the list is searched for by typing.</summary>
    public override string ToString() => SpokenText.Join([Title, VerdictText]);

    internal int Count(CompatibilityImpact impact) => _rating?.Counts.GetValueOrDefault(impact) ?? 0;

    /// <summary>What a report says about the configuration; <see langword="null"/> when there is no file or it was not looked at yet.</summary>
    internal RatedConfiguration? ForReport()
        => Path is { } path && _rating is { } rating
            ? new RatedConfiguration(path, rating.Assessment, rating.ReadError, rating.IsOfOtherDevice, rating.HasUnsavedChanges)
            : null;

    internal void Set(ConfigurationRating rating, ILocalizer localizer)
    {
        _rating = rating;
        Relocalize(localizer);
    }

    /// <summary>The verdict with the number of differences of each rating, or why there is none.</summary>
    internal string Summary(ILocalizer localizer)
    {
        if (_rating?.Error is { } error)
        {
            return error(localizer);
        }

        string verdict = localizer[Count(CompatibilityImpact.Breaking) > 0 ? "Compat_NotCompatible" : Count(CompatibilityImpact.Review) > 0 ? "Compat_ReviewNeeded" : "Compat_Compatible"];
        string summary = localizer.Format("Compat_Summary", verdict, Count(CompatibilityImpact.Breaking), Count(CompatibilityImpact.Review), Count(CompatibilityImpact.Extension), Count(CompatibilityImpact.Editorial));
        return _rating is { IsOfOtherDevice: true } ? $"{summary} {localizer["Compat_OtherDevice"]}" : summary;
    }

    internal void Relocalize(ILocalizer localizer)
    {
        Title = Path is null ? localizer["Compat_AnyUse"] : System.IO.Path.GetFileName(Path);
        IsBreaking = _rating?.Error is not null || Count(CompatibilityImpact.Breaking) > 0;
        IsToReview = !IsBreaking && Count(CompatibilityImpact.Review) > 0;
        VerdictText = _rating?.Error?.Invoke(localizer)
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
/// <param name="ReadError">Why the file could not be read, for the reports, which are English.</param>
/// <param name="HasUnsavedChanges">Whether the ratings are for changes that are not in the file.</param>
internal sealed record ConfigurationRating(
    CompatibilityAssessment? Assessment,
    IReadOnlyDictionary<CompatibilityImpact, int> Counts,
    bool IsOfOtherDevice = false,
    Func<ILocalizer, string>? Error = null,
    string? ReadError = null,
    bool HasUnsavedChanges = false);
