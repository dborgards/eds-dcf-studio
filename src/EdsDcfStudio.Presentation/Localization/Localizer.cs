using System.Globalization;
using System.Resources;

namespace EdsDcfStudio.Presentation.Localization;

/// <summary>
/// <see cref="ILocalizer"/> over the <c>Strings*.resx</c> files in this folder; the plain-language
/// texts of the validation rules come from <c>RuleTexts*.resx</c> (ADR 0014).
/// </summary>
public sealed class Localizer : ILocalizer
{
    private static readonly ResourceManager Resources =
        new("EdsDcfStudio.Presentation.Localization.Strings", typeof(Localizer).Assembly);

    private static readonly ResourceManager RuleResources =
        new("EdsDcfStudio.Presentation.Localization.RuleTexts", typeof(Localizer).Assembly);

    private readonly CultureInfo _systemCulture;

    /// <summary>Creates a localizer that follows the current operating system UI culture.</summary>
    public Localizer()
        : this(CultureInfo.CurrentUICulture)
    {
    }

    /// <summary>Creates the localizer; it follows the system language until one is set.</summary>
    /// <param name="systemCulture">
    /// The operating system's UI culture. Captured once, because <see cref="SetLanguage"/> changes
    /// <see cref="CultureInfo.CurrentUICulture"/> and the original would otherwise be lost.
    /// </param>
    public Localizer(CultureInfo systemCulture)
    {
        ArgumentNullException.ThrowIfNull(systemCulture);
        _systemCulture = systemCulture;
        Language = AppLanguages.Resolve(systemCulture);
        FollowsSystem = true;
    }

    /// <summary>
    /// The application-wide instance. XAML markup extensions cannot take constructor arguments,
    /// so the view layer reads this; everything else gets its <see cref="ILocalizer"/> injected.
    /// The composition root sets it once at start-up.
    /// </summary>
    public static ILocalizer Current { get; set; } = new Localizer();

    /// <summary>The names of all resource keys, taken from the neutral (English) resources.</summary>
    public static IReadOnlyCollection<string> Keys { get; } = ReadKeys(CultureInfo.InvariantCulture);

    /// <inheritdoc />
    public AppLanguage Language { get; private set; }

    /// <inheritdoc />
    public CultureInfo Culture => Language.Culture;

    /// <inheritdoc />
    public bool FollowsSystem { get; private set; }

    /// <inheritdoc />
    public event EventHandler? LanguageChanged;

    /// <inheritdoc />
    public string this[string key] => Resources.GetString(key, Culture) ?? $"!{key}!";

    /// <inheritdoc />
    public string Format(string key, params object?[] args) => string.Format(Culture, this[key], args);

    /// <inheritdoc />
    public RuleText? FindRuleText(string? code, string? cause = null)
        => ReadRuleText(cause) ?? ReadRuleText(code);

    private RuleText? ReadRuleText(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        string? title = RuleResources.GetString(id + "_Title", Culture);
        string? explanation = RuleResources.GetString(id + "_Explanation", Culture);
        string? action = RuleResources.GetString(id + "_Action", Culture);
        return title is null || explanation is null || action is null ? null : new RuleText(title, explanation, action);
    }

    /// <inheritdoc />
    public void SetLanguage(string? tag)
    {
        AppLanguage? chosen = AppLanguages.Find(tag);
        AppLanguage next = chosen ?? AppLanguages.Resolve(_systemCulture);
        bool followsSystem = chosen is null;

        if (next == Language && followsSystem == FollowsSystem)
        {
            return;
        }

        Language = next;
        FollowsSystem = followsSystem;

        // Number and date formatting follow the UI language as well.
        CultureInfo.CurrentUICulture = next.Culture;
        CultureInfo.DefaultThreadCurrentUICulture = next.Culture;

        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Returns the keys of <c>RuleTexts</c> that have a value of their own in <paramref name="culture"/>.</summary>
    internal static IReadOnlyCollection<string> ReadRuleKeys(CultureInfo culture)
    {
        ResourceSet? set = RuleResources.GetResourceSet(culture, createIfNotExists: true, tryParents: false);
        return set is null
            ? []
            : [.. set.Cast<System.Collections.DictionaryEntry>().Select(e => (string)e.Key).Order(StringComparer.Ordinal)];
    }

    /// <summary>Returns the rule text of <paramref name="key"/> in <paramref name="culture"/> without falling back.</summary>
    internal static string? ReadRuleValue(string key, CultureInfo culture)
        => RuleResources.GetResourceSet(culture, createIfNotExists: true, tryParents: false)?.GetString(key);

    /// <summary>Returns the keys that have a value of their own in <paramref name="culture"/>.</summary>
    internal static IReadOnlyCollection<string> ReadKeys(CultureInfo culture)
    {
        ResourceSet? set = Resources.GetResourceSet(culture, createIfNotExists: true, tryParents: false);
        return set is null
            ? []
            : [.. set.Cast<System.Collections.DictionaryEntry>().Select(e => (string)e.Key).Order(StringComparer.Ordinal)];
    }

    /// <summary>Returns the text of <paramref name="key"/> in <paramref name="culture"/> without falling back.</summary>
    internal static string? ReadValue(string key, CultureInfo culture)
        => Resources.GetResourceSet(culture, createIfNotExists: true, tryParents: false)?.GetString(key);
}
