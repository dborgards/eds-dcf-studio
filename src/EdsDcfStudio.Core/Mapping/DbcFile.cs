using System.Globalization;
using System.Text;
using EdsDcfNet.Models;
using EdsDcfNet.PdoTesting;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Mapping;

/// <summary>Why a PDO is not in a DBC file.</summary>
public enum DbcOmission
{
    /// <summary>Bit 31 of its COB-ID says that it is not used.</summary>
    SwitchedOff,

    /// <summary>The file states no CAN identifier for it, or 0, which belongs to NMT.</summary>
    NoIdentifier,

    /// <summary>Another PDO of the device has the same identifier, and a DBC file has every identifier once.</summary>
    SameIdentifier,

    /// <summary>The places of its objects are not known: no mapping, a multiplexed one, or one that is incomplete or too long.</summary>
    NoLayout,
}

/// <summary>
/// The PDOs of a device as a CAN database (<c>.dbc</c>), with which a bus analyser shows the values in
/// their frames by name: a message for every PDO that is in use, a signal for every mapped object
/// (docs/decisions/0060-dbc-export.md).
/// </summary>
public sealed class DbcFile
{
    // What older tools read; the format itself has no limit in all versions.
    private const int MaxNameLength = 32;

    // The name DBC files have for a node nobody knows.
    private const string NoNode = "Vector__XXX";

    private const uint ExtendedMessage = 1u << 31;

    private readonly DeviceDocument _document;
    private readonly List<Message> _messages = [];
    private readonly string _node;

    /// <summary>Reads the PDOs of <paramref name="document"/>.</summary>
    /// <param name="document">The device.</param>
    /// <param name="nodeId">The node-ID its identifiers are calculated with, from 1 to 127; that of a commissioned DCF goes first.</param>
    /// <param name="tool">What writes the file, with its version.</param>
    public DbcFile(DeviceDocument document, byte nodeId, string tool)
    {
        ArgumentNullException.ThrowIfNull(document);
        _document = document;
        NodeId = NodeIdOf(document) ?? nodeId;
        string suffix = string.Create(CultureInfo.InvariantCulture, $"_{NodeId}");
        string? given = document.Commissioning?.NodeName;
        string name = string.IsNullOrWhiteSpace(given) ? document.DeviceInfo.ProductName : given;
        _node = Identifier(name, "Node", suffix);

        List<(Pdo Pdo, DbcOmission Reason)> omitted = [];
        HashSet<uint> identifiers = [];
        foreach (Pdo pdo in PdoReader.Read(document))
        {
            // With the node-ID also the flags are certain, which a formula can have.
            uint? cobId = pdo.CobId is { } stated ? ParameterValues.Resolve(stated.Raw, NodeId) : null;
            if (cobId >> 31 == 1)
            {
                omitted.Add((pdo, DbcOmission.SwitchedOff));
            }
            else if (Identifier(cobId) is not { } identifier)
            {
                omitted.Add((pdo, DbcOmission.NoIdentifier));
            }
            else if (PdoLayout.Of(document, pdo) is not { } layout)
            {
                omitted.Add((pdo, DbcOmission.NoLayout));
            }
            else if (!identifiers.Add(identifier))
            {
                omitted.Add((pdo, DbcOmission.SameIdentifier));
            }
            else
            {
                _messages.Add(new Message(identifier, Identifier(name, "Node", $"{suffix}_{NameOf(pdo)}"), layout));
            }
        }

        Omitted = omitted;
        Text = Write(tool);
    }

    /// <summary>The node-ID the identifiers are calculated with.</summary>
    public byte NodeId { get; }

    /// <summary>How many PDOs are in the file.</summary>
    public int MessageCount => _messages.Count;

    /// <summary>The PDOs that are not, with the reason. The comment of the file names them too.</summary>
    public IReadOnlyList<(Pdo Pdo, DbcOmission Reason)> Omitted { get; }

    /// <summary>The file.</summary>
    public string Text { get; }

    /// <summary>The file as it is stored: in Windows-1252, which the tools expect, with <c>?</c> for what that does not have.</summary>
    public byte[] ToBytes() => SourceTextDecoder.Windows1252.GetBytes(Text);

    /// <summary>The node-ID a document has itself; <see langword="null"/> when it has to be asked for.</summary>
    /// <param name="document">The device.</param>
    public static byte? NodeIdOf(DeviceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return ParameterValues.Of(document).NodeId;
    }

    // As a DBC file has it: bit 31 marks 29 bits.
    private static uint? Identifier(uint? cobId)
    {
        if (cobId is not { } value)
        {
            return null;
        }

        bool isExtended = (value & (1u << 29)) != 0;
        uint identifier = value & (isExtended ? 0x1FFFFFFFu : 0x7FFu);
        return identifier == 0 ? null : identifier | (isExtended ? ExtendedMessage : 0);
    }

    private static string NameOf(Pdo pdo)
        => string.Create(CultureInfo.InvariantCulture, $"{(pdo.Direction == PdoDirection.Receive ? "RPDO" : "TPDO")}{pdo.Number}");

    private string Write(string tool)
    {
        var text = new StringBuilder();
        Line("VERSION \"\"");
        Line();
        Line("NS_ :");
        Line();
        Line("BS_:");
        Line();
        Line($"BU_: {_node}");
        foreach (Message message in _messages)
        {
            bool isSent = message.Layout.Pdo.Direction == PdoDirection.Transmit;
            Line();
            Line($"BO_ {message.Identifier} {message.Name}: {message.Layout.Length} {(isSent ? _node : NoNode)}");
            foreach (PdoSignal signal in message.Signals)
            {
                (decimal factor, decimal offset, string unit) = Scaling(signal);

                // Little-endian, so the first bit is where the signal starts. Without limits: [0|0].
                string sign = signal.Kind is PdoValueKind.Signed or PdoValueKind.Real ? "-" : "+";
                Line($" SG_ {SignalName(signal)} : {signal.StartBit}|{signal.BitLength}@1{sign} ({PdoScaling.Write(factor)},{PdoScaling.Write(offset)}) [0|0] \"{Quoted(unit)}\" {(isSent ? NoNode : _node)}");
            }
        }

        Line();
        Line($"CM_ \"{string.Join("\r\n", Comment(tool).Select(Quoted))}\";");
        foreach (Message message in _messages)
        {
            foreach (PdoSignal signal in message.Signals)
            {
                Line($"CM_ SG_ {message.Identifier} {SignalName(signal)} \"{Quoted($"{signal.Address} {FullName(signal)}".TrimEnd())}\";");
            }
        }

        Line("BA_DEF_ BO_ \"GenMsgCycleTime\" INT 0 65535;");
        Line("BA_DEF_DEF_ \"GenMsgCycleTime\" 0;");
        foreach (Message message in _messages)
        {
            if (Cycle(message.Layout.Pdo) is { } cycle)
            {
                Line($"BA_ \"GenMsgCycleTime\" BO_ {message.Identifier} {cycle};");
            }
        }

        foreach (Message message in _messages)
        {
            foreach (PdoSignal signal in message.Signals.Where(s => s.Kind == PdoValueKind.Real))
            {
                Line($"SIG_VALTYPE_ {message.Identifier} {SignalName(signal)} : {(signal.BitLength == 32 ? 1 : 2)};");
            }
        }

        return text.ToString();

        void Line(string line = "") => text.Append(line).Append("\r\n");
    }

    private IEnumerable<string> Comment(string tool)
    {
        yield return FormattableString.Invariant($"PDOs of {_document.FileName}, node-ID {NodeId}, written by {tool}.");
        foreach ((Pdo pdo, DbcOmission reason) in Omitted)
        {
            yield return $"Without {NameOf(pdo)}: " + reason switch
            {
                DbcOmission.SwitchedOff => "it is switched off.",
                DbcOmission.NoIdentifier => "it has no CAN identifier.",
                DbcOmission.SameIdentifier => "another PDO has the same CAN identifier.",
                _ => "it has no complete mapping of up to 64 bits.",
            };
        }
    }

    // The event timer makes a cycle of what is sent on an event. For an RPDO it is a time limit.
    private static uint? Cycle(Pdo pdo)
        => pdo is { Direction: PdoDirection.Transmit, TransmissionType.Number: 254 or 255, EventTimer.Number: > 0 and <= ushort.MaxValue and var time } ? time : null;

    // CiA 311 adds before it multiplies, a DBC file afterwards.
    private static (decimal Factor, decimal Offset, string Unit) Scaling(PdoSignal signal)
    {
        if (signal.Scaling is not { IsReadable: true } scaling)
        {
            return (1, 0, string.Empty);
        }

        try
        {
            // Windows-1252 has no letter for it.
            return (scaling.Multiplier, scaling.Offset * scaling.Multiplier, scaling.UnitIn("en").Replace("Ω", "Ohm", StringComparison.Ordinal));
        }
        catch (OverflowException)
        {
            return (1, 0, string.Empty);
        }
    }

    // The address makes the name unique, and the same whatever else is mapped.
    private string SignalName(PdoSignal signal)
    {
        (string holder, string? sub) = NamesOf(signal);
        string name = sub is null || sub.StartsWith(holder, StringComparison.OrdinalIgnoreCase) ? sub ?? holder : $"{holder} {sub}";
        string again = signal.Occurrence == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"_{signal.Occurrence + 1}");
        return Identifier(name, "Object", string.Create(CultureInfo.InvariantCulture, $"_{signal.Index:X4}_{signal.SubIndex:X2}{again}"));
    }

    private string FullName(PdoSignal signal)
    {
        (string holder, string? sub) = NamesOf(signal);
        return string.IsNullOrWhiteSpace(sub) ? holder : $"{holder} / {sub}";
    }

    private (string Holder, string? Sub) NamesOf(PdoSignal signal)
    {
        CanOpenObject? holder = _document.ObjectDictionary.Objects.GetValueOrDefault(signal.Index);
        return (holder?.ParameterName ?? string.Empty, holder?.SubObjects.GetValueOrDefault(signal.SubIndex)?.ParameterName);
    }

    // A name of a DBC file is one of C: letters without accents, digits and underscores, and no digit first.
    private static string Identifier(string name, string otherwise, string suffix)
    {
        var letters = new StringBuilder();
        foreach (char letter in name.Replace("ß", "ss", StringComparison.Ordinal).Normalize(NormalizationForm.FormD))
        {
            if (char.IsAsciiLetterOrDigit(letter))
            {
                letters.Append(letter);
            }
            else if (CharUnicodeInfo.GetUnicodeCategory(letter) != UnicodeCategory.NonSpacingMark && letters.Length > 0 && letters[^1] != '_')
            {
                letters.Append('_');
            }
        }

        string plain = letters.ToString().TrimEnd('_');
        plain = plain.Length == 0 ? otherwise : char.IsAsciiDigit(plain[0]) ? "_" + plain : plain;
        return plain[..Math.Min(plain.Length, MaxNameLength - suffix.Length)].TrimEnd('_') + suffix;
    }

    // A text of a DBC file ends at the next quotation mark, and some tools read a backslash as an escape.
    private static string Quoted(string text)
        => string.Concat(text.Select(c => c switch { '"' => '\'', '\\' => '/', _ when char.IsControl(c) => ' ', _ => c }));

    private sealed record Message(uint Identifier, string Name, PdoLayout Layout)
    {
        public IEnumerable<PdoSignal> Signals => Layout.Signals.Where(s => !s.IsGap);
    }
}
