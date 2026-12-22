using System.Text.RegularExpressions;
using System.Xml;
using EdsDcfNet.Exceptions;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Comparison;

/// <summary>
/// Takes over what an EDS or DCF says outside its objects. The keys are changed in the text the
/// library writes for the target, which is read again; the section's part of what was read then
/// takes the place of the target's. No key needs to be known here that way.
/// </summary>
internal static partial class SectionTakeOver
{
    // [DeviceComissioning] says which node the file is for, and the modules and tools come in several
    // sections that belong together.
    [GeneratedRegex(@"^\[(DeviceComissioning|SupportedModules|ConnectedModules|M\d+.*|Tools|Tool\d+)\]$", RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture)]
    private static partial Regex NotOffered();

    public static bool IsOffered(ComparisonEntry entry, DeviceDescriptionFormat target)
        => target.IsIni()
            && entry.Name.StartsWith('[')
            && !NotOffered().IsMatch(entry.Name)
            && (entry.Kind != DifferenceKind.Changed || entry.Attributes.Any(a => HasPlace(entry.Name, a.Name)));

    // The name of the file is that of the target, whatever the other file is called.
    private static bool HasPlace(string section, string key)
        => !(Is(section, "[FileInfo]") && Is(key, "FileName"));

    /// <summary>The change of <paramref name="target"/>; <see langword="null"/> when there is none that can be made.</summary>
    /// <param name="target">An EDS or DCF.</param>
    /// <param name="source">The other document, an EDS or DCF as well.</param>
    /// <param name="entry">A difference that is offered.</param>
    public static (Action Apply, Action Revert)? Prepare(DeviceDocument target, DeviceDocument source, ComparisonEntry entry)
    {
        string before = FormatConversion.WriteCanonical(target);
        Dictionary<string, string>? theirs = ConversionComparison.ParseIni(FormatConversion.WriteCanonical(source)).GetValueOrDefault(entry.Name[1..^1]);
        if (Merge(before, theirs, entry) is not { } merged)
        {
            return null;
        }

        DeviceDocument read;
        try
        {
            read = FormatConversion.Read(merged, target.FileName, target.Format);
        }
        catch (Exception ex) when (ex is ModelValidationException or EdsParseException or XmlException or FormatException)
        {
            return null;
        }

        (Action Apply, Action Revert) swap = Swap(target, read, entry.Name[1..^1]);
        swap.Apply();
        try
        {
            // Nothing else may have changed on the way through the text.
            string after = FormatConversion.WriteCanonical(target);
            return !Says(before, after) && Says(merged, after) ? swap : null;
        }
        catch (DeviceDocumentException)
        {
            return null;
        }
        finally
        {
            swap.Revert();
        }
    }

    private static bool Says(string text, string other) => ConversionComparison.Compare(text, other, isIni: true).Count == 0;

    private static bool Is(string name, string other) => name.Equals(other, StringComparison.OrdinalIgnoreCase);

    // The target's text with the section as the source has it, or with the keys that differ.
    private static string? Merge(string text, Dictionary<string, string>? theirs, ComparisonEntry entry)
    {
        List<string> lines = [.. text.ReplaceLineEndings("\n").Split('\n')];
        int start = lines.FindIndex(l => Is(l.Trim(), entry.Name));
        if (start < 0)
        {
            return theirs is null || entry.Kind == DifferenceKind.Changed
                ? null
                : string.Join('\n', [.. lines, entry.Name, .. theirs.Select(e => $"{e.Key}={e.Value}"), string.Empty]);
        }

        int next = lines.FindIndex(start + 1, l => l.TrimStart().StartsWith('['));
        int end = next < 0 ? lines.Count : next;
        if (theirs is null || entry.Kind != DifferenceKind.Changed)
        {
            if (theirs is not null || entry.Kind == DifferenceKind.Changed)
            {
                return null;
            }

            lines.RemoveRange(start, end - start);
            return string.Join('\n', lines);
        }

        List<string> section = lines[(start + 1)..end];
        foreach (string key in entry.Attributes.Select(a => a.Name).Where(key => HasPlace(entry.Name, key)))
        {
            int at = section.FindIndex(l => l.IndexOf('=', StringComparison.Ordinal) is > 0 and var equals && Is(l[..equals].Trim(), key));
            if (at >= 0)
            {
                section.RemoveAt(at);
            }

            if (theirs.TryGetValue(key, out string? value))
            {
                section.Insert(at >= 0 ? at : 0, $"{key}={value}");
            }
        }

        lines.RemoveRange(start + 1, end - start - 1);
        lines.InsertRange(start + 1, section);
        return string.Join('\n', lines);
    }

    private static (Action Apply, Action Revert) Swap(DeviceDocument target, DeviceDocument read, string section)
        => section.ToUpperInvariant() switch
        {
            "FILEINFO" => Exchange(target.FileInfo, read.FileInfo, value => Set(target, d => d.FileInfo = value, c => c.FileInfo = value)),
            "DEVICEINFO" => Exchange(target.DeviceInfo, read.DeviceInfo, value => Set(target, d => d.DeviceInfo = value, c => c.DeviceInfo = value)),
            "COMMENTS" => Exchange(target.Comments, read.Comments, value => Set(target, d => d.Comments = value, c => c.Comments = value)),
            "DYNAMICCHANNELS" => Exchange(target.DynamicChannels, read.DynamicChannels, value => Set(target, d => d.DynamicChannels = value, c => c.DynamicChannels = value)),
            "DUMMYUSAGE" => ExchangeEntries(target.ObjectDictionary.DummyUsage, read.ObjectDictionary.DummyUsage),
            _ => ExchangeEntries(SectionsOf(target), SectionsOf(read)),
        };

    private static Dictionary<string, Dictionary<string, string>> SectionsOf(DeviceDocument document)
        => document.DataSheet?.AdditionalSections ?? document.Configuration!.AdditionalSections;

    private static void Set(DeviceDocument document, Action<ElectronicDataSheet> dataSheet, Action<DeviceConfigurationFile> configuration)
    {
        if (document.DataSheet is { } sheet)
        {
            dataSheet(sheet);
        }
        else
        {
            configuration(document.Configuration!);
        }
    }

    private static (Action Apply, Action Revert) Exchange<T>(T before, T after, Action<T> set) => (() => set(after), () => set(before));

    // The dictionary belongs to the model and stays; its entries, and their order, are exchanged.
    private static (Action Apply, Action Revert) ExchangeEntries<TKey, TValue>(Dictionary<TKey, TValue> entries, Dictionary<TKey, TValue> other)
        where TKey : notnull
    {
        KeyValuePair<TKey, TValue>[] before = [.. entries];
        KeyValuePair<TKey, TValue>[] after = [.. other];
        return (() => Fill(after), () => Fill(before));

        void Fill(KeyValuePair<TKey, TValue>[] with)
        {
            entries.Clear();
            foreach ((TKey key, TValue value) in with)
            {
                entries.Add(key, value);
            }
        }
    }
}
