using System.Globalization;

namespace EdsDcfStudio.Presentation.Localization;

/// <summary>A UI language the application ships translations for.</summary>
/// <param name="Tag">IETF language tag; also the suffix of the <c>Strings.&lt;tag&gt;.resx</c> file.</param>
/// <param name="NativeName">The language's name in that language, as shown in the selector.</param>
public sealed record AppLanguage(string Tag, string NativeName)
{
    /// <summary>The culture used to look up resources and format numbers.</summary>
    public CultureInfo Culture { get; } = CultureInfo.GetCultureInfo(Tag);
}

/// <summary>The languages the application is translated into.</summary>
public static class AppLanguages
{
    /// <summary>English: the neutral language and the fallback for everything untranslated.</summary>
    public static AppLanguage Default { get; } = new("en", "English");

    /// <summary>All shipped languages, in the order the selector lists them.</summary>
    public static IReadOnlyList<AppLanguage> All { get; } =
    [
        Default,
        new("de", "Deutsch"),
        new("fr", "Français"),
        new("es", "Español"),
        new("it", "Italiano"),
        new("zh-Hans", "简体中文"),
        new("ko", "한국어"),
        new("ja", "日本語"),
    ];

    /// <summary>Finds a shipped language by its tag (case-insensitive).</summary>
    public static AppLanguage? Find(string? tag)
        => tag is null ? null : All.FirstOrDefault(l => string.Equals(l.Tag, tag, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Picks the shipped language that best fits <paramref name="culture"/> — typically the
    /// operating system's UI culture: <c>de-AT</c> resolves to German, <c>zh-CN</c> to Simplified
    /// Chinese, anything without a translation to English.
    /// </summary>
    public static AppLanguage Resolve(CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);

        for (CultureInfo current = culture; !string.IsNullOrEmpty(current.Name); current = current.Parent)
        {
            if (Find(current.Name) is { } match)
            {
                return match;
            }
        }

        // zh-Hant and its regions have no parent in common with zh-Hans below "zh". Until a
        // Traditional Chinese translation exists, Simplified is closer than English.
        return culture.TwoLetterISOLanguageName == "zh" ? Find("zh-Hans")! : Default;
    }
}
