namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// Composes what a screen reader says for a row of a list. Such a row is made of several texts, marks and
/// colours; its view model says them as one sentence, from <see cref="object.ToString"/>, which is where the
/// UI framework looks for the name of an item (ADR 0030).
/// </summary>
internal static class SpokenText
{
    /// <summary>The parts that say something, separated by commas.</summary>
    public static string Join(params IEnumerable<string?> parts) => string.Join(", ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
}
