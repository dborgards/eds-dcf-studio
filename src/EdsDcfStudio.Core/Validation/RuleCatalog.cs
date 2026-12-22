using System.Diagnostics.CodeAnalysis;
using EdsDcfNet.Validation;

namespace EdsDcfStudio.Core.Validation;

/// <summary>
/// Looks up the rule behind a finding's code in EdsDcfNet's rule catalogue. The rule is the
/// library's own <see cref="ValidationRule"/> (ADR 0003): its title and the clause of the
/// standard it comes from are English and are shown as they are (ADR 0004).
/// </summary>
public static class RuleCatalog
{
    /// <summary>Finds the rule with the given code.</summary>
    /// <param name="code">The rule code of a finding, e.g. <c>OBJ005</c>; may be <see langword="null"/> for a finding without one.</param>
    /// <param name="rule">The rule, when the catalogue knows the code.</param>
    /// <returns><see langword="false"/> when <paramref name="code"/> is empty or no rule has it.</returns>
    public static bool TryGet(string? code, [NotNullWhen(true)] out ValidationRule? rule)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            rule = null;
            return false;
        }

        return CanOpenValidationRuleCatalog.TryGet(code, out rule);
    }

    /// <summary>The rule with the given code, or <see langword="null"/> when the catalogue does not know it.</summary>
    /// <param name="code">The rule code of a finding; may be <see langword="null"/>.</param>
    public static ValidationRule? Find(string? code) => TryGet(code, out ValidationRule? rule) ? rule : null;

    /// <summary>
    /// The ids of the causes the catalogue lists for a rule (<c>PRF004.cia408-resolution-reserved</c>);
    /// empty for a rule with a single cause, an unknown code or none.
    /// </summary>
    /// <param name="code">The rule code; may be <see langword="null"/>.</param>
    public static IReadOnlyList<string> CausesOf(string? code) => CanOpenValidationRuleCatalog.GetCauses(code ?? string.Empty);
}
