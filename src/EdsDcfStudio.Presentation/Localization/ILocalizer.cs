using System.Globalization;

namespace EdsDcfStudio.Presentation.Localization;

/// <summary>Looks up UI text in the current language and lets the language change at run time.</summary>
public interface ILocalizer
{
    /// <summary>The language text is currently returned in.</summary>
    AppLanguage Language { get; }

    /// <summary>The culture of <see cref="Language"/>.</summary>
    CultureInfo Culture { get; }

    /// <summary>
    /// <see langword="true"/> while the language follows the operating system rather than an
    /// explicit choice.
    /// </summary>
    bool FollowsSystem { get; }

    /// <summary>Returns the text for <paramref name="key"/>, or <c>!key!</c> if there is none.</summary>
    string this[string key] { get; }

    /// <summary>Returns the text for <paramref name="key"/> with <paramref name="args"/> filled in.</summary>
    string Format(string key, params object?[] args);

    /// <summary>
    /// Returns the plain-language texts of the validation rule <paramref name="code"/> in the
    /// current language, or <see langword="null"/> when the studio has no text for that code
    /// (an unknown code, or none).
    /// </summary>
    /// <param name="code">The rule code of the finding.</param>
    /// <param name="cause">
    /// The id of the finding's exact cause. When the studio has texts of its own for it they are
    /// returned, else those of the code.
    /// </param>
    RuleText? FindRuleText(string? code, string? cause = null);

    /// <summary>
    /// Switches the language. <see langword="null"/> (or an unknown tag) follows the operating
    /// system's UI language again.
    /// </summary>
    void SetLanguage(string? tag);

    /// <summary>Raised after the language changed; every text must be looked up again.</summary>
    event EventHandler? LanguageChanged;
}
