using System.Collections;
using System.Reflection;
using EdsDcfNet.Models;

namespace EdsDcfStudio.Core.Tests.Documents;

/// <summary>One property of two EdsDcfNet models that does not say the same.</summary>
/// <param name="Area">The property of the model it is under, such as <c>DeviceInfo</c>.</param>
/// <param name="Property">The property, or dictionary key, that differs.</param>
/// <param name="Section">For an entry of <c>AdditionalSections</c>, the section.</param>
/// <param name="Index">The object, for a difference within one.</param>
internal sealed record ModelDifference(string Area, string Property, string? Section, ushort? Index, string Path);

/// <summary>
/// Compares two models property by property, independently of the text comparison the conversion
/// report is made with, so that a test can ask whether the report accounts for every difference.
/// Absent and empty say the same, and the object lists are sets.
/// </summary>
internal static class ModelDifferences
{
    public static IReadOnlyList<ModelDifference> Between(object first, object second)
    {
        var differences = new List<ModelDifference>();
        Walk(first, second, new Position("", "", null, null, ""), differences);
        return differences;
    }

    private sealed record Position(string Area, string Property, string? Section, ushort? Index, string Path)
    {
        public Position Into(string name) => this with
        {
            Area = Area.Length == 0 ? name : Area,
            Property = name,
            Path = $"{Path}.{name}",
        };

        public ModelDifference Difference() => new(Area, Property, Section, Index, Path);
    }

    private static void Walk(object? first, object? second, Position at, List<ModelDifference> differences)
    {
        if (IsNothing(first) && IsNothing(second))
        {
            return;
        }

        if (first is null || second is null || first is string || first.GetType().IsPrimitive || first.GetType().IsEnum)
        {
            if (!Equals(first, second))
            {
                differences.Add(at.Difference());
            }

            return;
        }

        if (first is IEnumerable<KeyValuePair<string, string>> pairs)
        {
            var one = pairs.ToDictionary(p => p.Key, p => p.Value);
            var other = ((IEnumerable<KeyValuePair<string, string>>)second).ToDictionary(p => p.Key, p => p.Value);
            foreach (string key in one.Keys.Union(other.Keys))
            {
                Walk(one.GetValueOrDefault(key), other.GetValueOrDefault(key), at with { Property = key, Path = $"{at.Path}[{key}]" }, differences);
            }

            return;
        }

        if (first is IDictionary dictionary)
        {
            var other = (IDictionary)second;
            foreach (object key in dictionary.Keys.Cast<object>().Union(other.Keys.Cast<object>()))
            {
                Position entry = at with { Path = $"{at.Path}[{key}]" };
                if (at.Path == ".ObjectDictionary.Objects")
                {
                    entry = entry with { Index = (ushort)key };
                }
                else if (at.Path == ".AdditionalSections")
                {
                    entry = entry with { Section = (string)key };
                }

                Walk(dictionary.Contains(key) ? dictionary[key] : null, other.Contains(key) ? other[key] : null, entry, differences);
            }

            return;
        }

        if (first is IEnumerable items)
        {
            List<object> one = [.. items.Cast<object>()];
            List<object> other = [.. ((IEnumerable)second).Cast<object>()];
            if (at.Path.EndsWith("Objects", StringComparison.Ordinal) && one.Concat(other).All(i => i is ushort))
            {
                one.Sort();
                other.Sort();
            }

            if (one.Count != other.Count)
            {
                differences.Add(at.Difference());
                return;
            }

            for (int i = 0; i < one.Count; i++)
            {
                Walk(one[i], other[i], at with { Path = $"{at.Path}[{i}]" }, differences);
            }

            return;
        }

        foreach (PropertyInfo property in first.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetIndexParameters().Length == 0))
        {
            Walk(property.GetValue(first), property.GetValue(second), at.Into(property.Name), differences);
        }
    }

    private static bool IsNothing(object? value)
        => value is null or "" or Comments { Lines: 0, CommentLines.Count: 0, RemainingEntries.Count: 0 };
}
