using System.Globalization;
using System.Text.RegularExpressions;

namespace EdsDcfStudio.Core.Objects;

/// <summary>
/// A pattern that gives several objects their names: <c>Axis 1 {name}</c> puts a text in front of
/// each, <c>Setpoint {n}</c> numbers them.
/// </summary>
public static partial class NamePattern
{
    /// <summary>Stands for the name an object has.</summary>
    public const string OldName = "{name}";

    /// <summary>Stands for the number of the object among those that are named, from 1.</summary>
    public const string Number = "{n}";

    /// <summary>The name the pattern gives an object. Any other text in braces stays as it is.</summary>
    /// <param name="pattern">The pattern.</param>
    /// <param name="name">The name the object has.</param>
    /// <param name="number">The number of the object.</param>
    public static string Name(string pattern, string name, int number)
    {
        ArgumentNullException.ThrowIfNull(pattern);

        // In one pass, so that a name with a marker in it is taken as it is.
        return Markers().Replace(pattern, m => m.Value == Number ? number.ToString(CultureInfo.InvariantCulture) : name);
    }

    [GeneratedRegex(@"\{(name|n)\}", RegexOptions.CultureInvariant)]
    private static partial Regex Markers();
}
