namespace EdsDcfStudio.Presentation.Localization;

/// <summary>The studio's own plain-language texts for one validation rule.</summary>
/// <param name="Title">A short statement of what is wrong.</param>
/// <param name="Explanation">Why it matters and what the finding means.</param>
/// <param name="Action">What the user can do about it.</param>
public sealed record RuleText(string Title, string Explanation, string Action);
