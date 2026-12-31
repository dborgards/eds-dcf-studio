using System.Globalization;
using System.Text.RegularExpressions;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Mapping;

/// <summary>
/// The messages of a DBC file somebody else made, as far as they say how a frame is read. Nodes, texts,
/// value tables and attributes other than the cycle are passed over (docs/decisions/0064-compare-with-a-dbc-file.md).
/// </summary>
public sealed partial class DbcDatabase
{
    // A pseudo message, in which the editors keep signals that belong to none.
    private const string Orphans = "VECTOR__INDEPENDENT_SIG_MSG";

    private DbcDatabase(IReadOnlyList<DbcMessage> messages, int unreadable) => (Messages, UnreadableCount) = (messages, unreadable);

    /// <summary>The messages. Of several with one identifier the first one counts.</summary>
    public IReadOnlyList<DbcMessage> Messages { get; }

    /// <summary>How many messages and signals are not written as the format wants them, so that they are missing here.</summary>
    public int UnreadableCount { get; }

    /// <summary>Reads a file from disk.</summary>
    /// <param name="path">Where it is.</param>
    /// <exception cref="DeviceDocumentException">It cannot be read.</exception>
    public static async Task<DbcDatabase> OpenAsync(string path)
    {
        try
        {
            return Read(await File.ReadAllBytesAsync(path).ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new DeviceDocumentException(DeviceDocumentError.Unreadable, ex.Message, ex);
        }
    }

    /// <summary>Reads a file: UTF-8, or else Windows-1252.</summary>
    /// <param name="bytes">The file.</param>
    /// <exception cref="DeviceDocumentException">The bytes do not fit the byte-order mark.</exception>
    public static DbcDatabase Read(byte[] bytes) => Parse(SourceTextDecoder.Decode(bytes, isXml: false).Text);

    /// <summary>Reads the text of a file. One that is no DBC file has no messages.</summary>
    /// <param name="text">The text.</param>
    public static DbcDatabase Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<(uint Identifier, string Name, int Length, List<DbcSignal> Signals)> found = [];
        Dictionary<uint, uint> cycles = [];
        HashSet<(uint, string)> reals = [];
        uint defaultCycle = 0;
        int unreadable = 0;
        List<DbcSignal>? signals = null;
        foreach (string line in Statements(text))
        {
            if (line.StartsWith("BO_ ", StringComparison.Ordinal))
            {
                // The signals of one that cannot be read must not go to the message before it.
                signals = [];
                if (MessageLine().Match(line) is { Success: true } message
                    && uint.TryParse(message.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out uint identifier)
                    && int.TryParse(message.Groups[3].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int length))
                {
                    if (message.Groups[2].Value != Orphans)
                    {
                        found.Add((identifier, message.Groups[2].Value, length, signals));
                    }
                }
                else
                {
                    unreadable++;
                }
            }
            else if (line.StartsWith("SG_ ", StringComparison.Ordinal))
            {
                if (signals is not null && SignalOf(line) is { } signal)
                {
                    signals.Add(signal);
                }
                else
                {
                    unreadable++;
                }
            }
            else if (RealLine().Match(line) is { Success: true } real && Number(real.Groups[1]) is { } of)
            {
                reals.Add((of, real.Groups[2].Value));
            }
            else if (CycleLine().Match(line) is { Success: true } cycle && Number(cycle.Groups[1]) is { } sent && Number(cycle.Groups[2]) is { } time)
            {
                cycles[sent] = time;
            }
            else if (DefaultCycleLine().Match(line) is { Success: true } otherwise)
            {
                defaultCycle = Number(otherwise.Groups[1]) ?? 0;
            }
        }

        return new DbcDatabase(
            [
                .. found.DistinctBy(m => m.Identifier).Select(m => new DbcMessage(
                    m.Identifier, m.Name, m.Length,
                    [.. m.Signals.Select(s => reals.Contains((m.Identifier, s.Name)) ? s with { Kind = PdoValueKind.Real } : s)])
                {
                    Cycle = cycles.GetValueOrDefault(m.Identifier, defaultCycle) is > 0 and var time ? time : null,
                }),
            ],
            unreadable);
    }

    // The lines outside of texts. A comment goes over several, and one of them can begin like a message.
    private static IEnumerable<string> Statements(string text)
    {
        bool isInText = false;
        foreach (string line in text.Split('\n'))
        {
            bool begins = !isInText;
            isInText = EndsInText(line, isInText);
            if (begins)
            {
                // A tab separates like a space.
                yield return line.Replace('\t', ' ').Trim();
            }
        }
    }

    // \" is a quotation mark in the text, and \\ a backslash. At the end of a statement it closes the text all the same:
    // a path such as "C:\bus\"; may stand there as it is.
    private static bool EndsInText(string line, bool isInText)
    {
        for (int i = 0; i < line.Length; i++)
        {
            ReadOnlySpan<char> rest = line.AsSpan(i);
            if (isInText && (rest.StartsWith(@"\\") || (rest.StartsWith("\\\"") && rest[2..].Trim() is not ";")))
            {
                i++;
            }
            else if (line[i] == '"')
            {
                isInText = !isInText;
            }
        }

        return isInText;
    }

    private static DbcSignal? SignalOf(string line)
    {
        // Without a match the groups are empty.
        GroupCollection parts = SignalLine().Match(line).Groups;
        if (Number(parts[3]) is not { } start || start >= 512
            || Number(parts[4]) is not { } length || length is 0 or > 64
            || !TryReadDecimal(parts[7], out decimal factor) || !TryReadDecimal(parts[8], out decimal offset))
        {
            return null;
        }

        // The ends of a REAL are often larger than what is calculated with here.
        bool hasRange = TryReadDecimal(parts[9], out decimal low) & TryReadDecimal(parts[10], out decimal high);
        return new DbcSignal(
            parts[1].Value, (int)start, (int)length, parts[5].Value == "0", parts[6].Value == "-" ? PdoValueKind.Signed : PdoValueKind.Unsigned,
            factor, offset, hasRange ? low : 0, hasRange ? high : 0, Escaped().Replace(parts[11].Value, "$1").Trim())
        {
            // "M" alone is the signal that selects, which is in every frame.
            IsMultiplexed = parts[2].Value.StartsWith('m'),
        };
    }

    private static uint? Number(Group group)
        => uint.TryParse(group.Value, NumberStyles.None, CultureInfo.InvariantCulture, out uint number) ? number : null;

    private static bool TryReadDecimal(Group group, out decimal number)
        => decimal.TryParse(group.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out number);

    [GeneratedRegex(@"\\([\\""])")]
    private static partial Regex Escaped();

    [GeneratedRegex(@"^BO_ +([0-9]+) +(\w+) *: *([0-9]+)")]
    private static partial Regex MessageLine();

    [GeneratedRegex(@"^SG_ +(\w+)(?: +(M|m[0-9]+M?))? *: *([0-9]+)\|([0-9]+)@([01])([+-]) *\( *([^,() ]+) *, *([^,() ]+) *\) *\[ *([^|\[\] ]*) *\| *([^|\[\] ]*) *\] *""((?:\\""|[^""])*)""")]
    private static partial Regex SignalLine();

    [GeneratedRegex(@"^SIG_VALTYPE_ +([0-9]+) +(\w+) *:? *[12] *;")]
    private static partial Regex RealLine();

    [GeneratedRegex(@"^BA_ +""GenMsgCycleTime"" +BO_ +([0-9]+) +([0-9]+)")]
    private static partial Regex CycleLine();

    [GeneratedRegex(@"^BA_DEF_DEF_ +""GenMsgCycleTime"" +([0-9]+)")]
    private static partial Regex DefaultCycleLine();
}
