using System.Globalization;
using System.Text.RegularExpressions;

namespace EdsDcfStudio.Core.Mapping;

/// <summary>Why a text is not read as a CAN frame.</summary>
public enum CanFrameError
{
    /// <summary>It was read.</summary>
    None,

    /// <summary>There is no text.</summary>
    Empty,

    /// <summary>It is neither bytes nor a line of a trace in a known format.</summary>
    Unreadable,

    /// <summary>It has more than eight bytes, as a CAN FD frame can.</summary>
    TooLong,

    /// <summary>It has fewer bytes than the length it states.</summary>
    Incomplete,

    /// <summary>It is a remote frame, which carries no data.</summary>
    Remote,
}

/// <summary>A classic CAN data frame, read from what tools write: bytes alone, or a line of a trace.</summary>
/// <param name="Identifier">The CAN identifier; <see langword="null"/> when the text has bytes only.</param>
/// <param name="IsExtended">Whether the identifier has 29 bits.</param>
/// <param name="Data">Up to eight bytes.</param>
public sealed partial record CanFrame(uint? Identifier, bool IsExtended, IReadOnlyList<byte> Data)
{
    /// <summary>How many bytes a classic CAN frame carries at most.</summary>
    public const int MaxLength = 8;

    private const uint LargestBaseIdentifier = 0x7FF;
    private const uint LargestIdentifier = 0x1FFFFFFF;

    /// <summary>
    /// Reads a frame. Known are bytes in hexadecimal (<c>01 02 0A</c>, <c>01020A</c>,
    /// <c>0x01, 0x02</c>), <c>181#01020A</c> and the output of candump, and the lines of PCAN-View
    /// (<c>.trc</c>) and of Vector tools (<c>.asc</c>, with hexadecimal numbers). Of several lines the
    /// first one that is a frame counts.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="frame">The frame; <see langword="null"/> when there is none.</param>
    /// <returns>Why there is no frame, for the first line that nearly is one.</returns>
    public static CanFrameError TryParse(string? text, out CanFrame? frame)
    {
        frame = null;
        CanFrameError error = CanFrameError.Empty;
        foreach (string line in (text ?? string.Empty).Split(['\r', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            CanFrameError found = ParseLine(line, out frame);
            if (found == CanFrameError.None)
            {
                return found;
            }

            error = error is CanFrameError.Empty or CanFrameError.Unreadable ? found : error;
        }

        return error;
    }

    /// <summary><c>01 02 0A</c>, as traces write the bytes.</summary>
    /// <param name="data">The bytes.</param>
    public static string Write(IEnumerable<byte> data)
        => string.Join(' ', data.Select(b => b.ToString("X2", CultureInfo.InvariantCulture)));

    private static CanFrameError ParseLine(string line, out CanFrame? frame)
    {
        frame = null;
        if (Log().Match(line) is { Success: true } log)
        {
            string data = log.Groups["data"].Value.Replace(".", string.Empty, StringComparison.Ordinal);
            return data.StartsWith('#') ? CanFrameError.TooLong
                : data.StartsWith("R", StringComparison.OrdinalIgnoreCase) ? CanFrameError.Remote
                : data.Length % 2 != 0 ? CanFrameError.Incomplete
                : Create(log.Groups["id"].Value, extended: false, [.. data.Chunk(2).Select(c => new string(c))], out frame);
        }

        Regex[] formats = [Dump(), IdentifierFirst(), DirectionFirst()];
        foreach (Regex format in formats)
        {
            if (format.Match(line) is not { Success: true } match)
            {
                continue;
            }

            string rest = match.Groups["data"].Value.Trim();
            int count = int.Parse(match.Groups["count"].Value, CultureInfo.InvariantCulture);
            if (match.Groups["remote"].Success || rest.StartsWith("remote", StringComparison.OrdinalIgnoreCase) || rest.StartsWith("RTR", StringComparison.Ordinal))
            {
                return CanFrameError.Remote;
            }

            if (count > MaxLength)
            {
                return CanFrameError.TooLong;
            }

            // Tools write more behind the bytes: the characters they stand for, or times.
            string[] bytes = [.. rest.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Take(count)];
            return bytes.Length < count || !bytes.All(IsByte)
                ? CanFrameError.Incomplete
                : Create(match.Groups["id"].Value, match.Groups["extended"].Length > 0, bytes, out frame);
        }

        return ParseBytes(line, out frame);
    }

    private static CanFrameError ParseBytes(string line, out CanFrame? frame)
    {
        frame = null;
        string[] parts =
        [
            .. line.Split([' ', '\t', ',', ';', '-', ':'], StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? p[2..] : p),
        ];
        if (parts is [{ Length: > 2 } joined] && joined.All(char.IsAsciiHexDigit))
        {
            return joined.Length % 2 != 0
                ? CanFrameError.Incomplete
                : Create(null, extended: false, [.. joined.Chunk(2).Select(c => new string(c))], out frame);
        }

        // An identifier before the bytes can be told by its length.
        string? identifier = parts is [{ Length: 3 or 8 } first, _, ..] && first.All(char.IsAsciiHexDigit) ? first : null;
        string[] bytes = identifier is null ? parts : parts[1..];
        return bytes.Length == 0 || !bytes.All(IsByte)
            ? CanFrameError.Unreadable
            : Create(identifier, extended: false, bytes, out frame);
    }

    private static CanFrameError Create(string? identifier, bool extended, string[] bytes, out CanFrame? frame)
    {
        frame = null;
        if (bytes.Length > MaxLength)
        {
            return CanFrameError.TooLong;
        }

        uint? number = null;
        if (identifier is not null)
        {
            number = uint.Parse(identifier, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
            extended |= identifier.Length == 8 || number > LargestBaseIdentifier;
            if (number > LargestIdentifier)
            {
                return CanFrameError.Unreadable;
            }
        }

        frame = new CanFrame(number, extended, [.. bytes.Select(b => byte.Parse(b, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture))]);
        return CanFrameError.None;
    }

    private static bool IsByte(string text) => text.Length is 1 or 2 && text.All(char.IsAsciiHexDigit);

    // candump -L: (1436509052.249713) can0 181#0102
    [GeneratedRegex(@"(?:^|\s)(?<id>[0-9A-F]{3,8})#(?<data>#.*|R.*|[0-9A-F.]*)(?:\s|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Log();

    // candump: can0  181   [8]  01 02 …
    [GeneratedRegex(@"(?:^|\s)(?<id>[0-9A-F]{3,8})\s+\[(?<count>[0-9]{1,2})\](?<data>.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Dump();

    // Vector ASC: 0.0234 1 181 Rx d 8 01 02 …, an x behind an identifier of 29 bits;
    // PCAN 2.x: 1 1059.9 DT 0181 Rx 8 01 02 …, or with "Rx -  8"
    [GeneratedRegex(@"(?:^|\s)(?<id>[0-9A-F]{1,8})(?<extended>x?)\s+(?:Rx|Tx)\s+(?:(?:d|-|(?<remote>r))\s+)?(?<count>[0-9]{1,2})(?=\s|$)(?<data>.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex IdentifierFirst();

    // PCAN 1.x: 1) 1059.9 Rx 0181 8 01 02 …
    [GeneratedRegex(@"\s(?:Rx|Tx)\s+(?<id>[0-9A-F]{4,8})\s+(?:-\s+)?(?<count>[0-9]{1,2})(?=\s|$)(?<data>.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DirectionFirst();
}
