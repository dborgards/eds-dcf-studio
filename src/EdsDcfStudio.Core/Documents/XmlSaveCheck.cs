using System.Collections;
using System.Globalization;
using System.Reflection;

namespace EdsDcfStudio.Core.Documents;

/// <summary>
/// Compares the model that was to be written with the one read back from the updated XML text.
/// <c>UpdateString</c> of EdsDcfNet checks its own result against what its writer writes, so a
/// value the writer ignores is left out without an error; this finds it, and the save is refused
/// instead of losing it.
/// </summary>
internal static class XmlSaveCheck
{
    /// <summary>
    /// The places at which <paramref name="read"/> says something else than <paramref name="model"/>,
    /// each with what the model says there. Absent and empty say the same; the object lists are sets.
    /// </summary>
    public static IReadOnlySet<string> Differences(object model, object read)
    {
        var differences = new HashSet<string>(StringComparer.Ordinal);
        Walk(model, read, string.Empty, differences);
        return differences;
    }

    /// <summary>How <see cref="Differences"/> states that the model says <paramref name="value"/> at <paramref name="path"/>.</summary>
    public static string Difference(string path, object? value) => string.Create(CultureInfo.InvariantCulture, $"{path} = {value}");

    private static void Walk(object? model, object? read, string path, HashSet<string> differences)
    {
        if (IsNothing(model) && IsNothing(read))
        {
            return;
        }

        if (model is null || read is null || model is string || model.GetType().IsPrimitive || model.GetType().IsEnum)
        {
            if (!Equals(model, read))
            {
                differences.Add(Difference(path, model));
            }

            return;
        }

        if (model is IDictionary dictionary)
        {
            var other = (IDictionary)read;
            foreach (object key in dictionary.Keys.Cast<object>().Union(other.Keys.Cast<object>()))
            {
                Walk(
                    dictionary.Contains(key) ? dictionary[key] : null,
                    other.Contains(key) ? other[key] : null,
                    string.Create(CultureInfo.InvariantCulture, $"{path}[{key}]"),
                    differences);
            }

            return;
        }

        if (model is IEnumerable items)
        {
            List<object> one = [.. items.Cast<object>()];
            List<object> two = [.. ((IEnumerable)read).Cast<object>()];
            if (path.EndsWith("Objects", StringComparison.Ordinal) && one.Concat(two).All(i => i is ushort))
            {
                one.Sort();
                two.Sort();
            }

            if (one.Count != two.Count)
            {
                // With the entries themselves: the same number of other entries is another difference.
                differences.Add(string.Create(CultureInfo.InvariantCulture, $"{path} ({one.Count} entries: {Describe(one)})"));
                return;
            }

            for (int i = 0; i < one.Count; i++)
            {
                Walk(one[i], two[i], string.Create(CultureInfo.InvariantCulture, $"{path}[{i}]"), differences);
            }

            return;
        }

        foreach (PropertyInfo property in model.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetIndexParameters().Length == 0))
        {
            Walk(property.GetValue(model), property.GetValue(read), $"{path}.{property.Name}", differences);
        }
    }

    private static string Describe(object? value) => value switch
    {
        null => string.Empty,
        string text => text,
        _ when value.GetType().IsPrimitive || value.GetType().IsEnum => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty,
        IDictionary dictionary => "{" + string.Join(", ", dictionary.Keys.Cast<object>().Select(k => $"{Describe(k)}: {Describe(dictionary[k])}")) + "}",
        IEnumerable items => "[" + string.Join(", ", items.Cast<object>().Select(Describe)) + "]",
        _ => "{" + string.Join(", ", value.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetIndexParameters().Length == 0)
            .Select(p => (p.Name, Value: p.GetValue(value)))
            .Where(p => !IsNothing(p.Value))
            .Select(p => $"{p.Name}: {Describe(p.Value)}")) + "}",
    };

    private static bool IsNothing(object? value)
        => value is null or "" or ICollection { Count: 0 };
}
