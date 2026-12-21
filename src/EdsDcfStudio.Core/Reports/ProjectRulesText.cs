using System.Globalization;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Core.Reports;

/// <summary>How the reports word the project configuration. English, like everything in a report.</summary>
internal static class ProjectRulesText
{
    /// <summary>The value of the "Project configuration" fact of a report.</summary>
    internal static string Describe(ProjectRules rules)
        => rules.Status switch
        {
            ProjectRulesStatus.Applied => string.Create(
                CultureInfo.InvariantCulture,
                $"{rules.ConfigurationPath} (applied, {RuleCount(rules.Changes.Count)} changed for this file{(rules.IsExcluded ? ", excludes this file" : string.Empty)})"),
            ProjectRulesStatus.Invalid => $"{rules.ConfigurationPath} (invalid, not applied: {rules.Error})",
            _ => "none found",
        };

    /// <summary>The rule changes as <c>VAL005=none, INI003=error</c>; empty for none.</summary>
    internal static string Changes(ProjectRules rules) => string.Join(", ", rules.Changes.Select(c => $"{c.Code}={c.SettingName}"));

    internal static string RuleCount(int count)
        => string.Create(CultureInfo.InvariantCulture, $"{count} {(count == 1 ? "rule" : "rules")}");

    /// <summary>The status name the JSON shape uses: <c>none</c>, <c>applied</c> or <c>invalid</c>.</summary>
    internal static string StatusName(ProjectRulesStatus status) => status switch
    {
        ProjectRulesStatus.Applied => "applied",
        ProjectRulesStatus.Invalid => "invalid",
        _ => "none",
    };
}
