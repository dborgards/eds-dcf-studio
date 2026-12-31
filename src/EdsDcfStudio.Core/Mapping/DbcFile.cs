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

    /// <summary>Its identifier needs more than 11 bits, and bit 29 of its COB-ID does not say that the frame has 29.</summary>
    IdentifierTooLong,

    /// <summary>
    /// Another PDO has the same identifier, and a DBC file has every identifier once. An RPDO that receives
    /// the frame of another device is not left out: the device is a receiver of the message.
    /// </summary>
    SameIdentifier,

    /// <summary>The places of its objects are not known: no mapping, a multiplexed one, or one that is incomplete or too long.</summary>
    NoLayout,

    /// <summary>Another device of the network has the same node-ID.</summary>
    SameNodeId,
}

/// <summary>A PDO that is not in a DBC file.</summary>
/// <param name="FileName">The file of its device.</param>
/// <param name="Pdo">The PDO.</param>
/// <param name="Reason">Why.</param>
public sealed record DbcOmittedPdo(string FileName, Pdo Pdo, DbcOmission Reason);

/// <summary>
/// The PDOs of a device, or of all devices of a network, as a CAN database (<c>.dbc</c>), with which a bus analyser shows the values in
/// their frames by name: a message for every PDO that is in use, a signal for every mapped object
/// (docs/decisions/0060-dbc-export.md and 0061-dbc-of-a-network.md).
/// </summary>
public sealed class DbcFile
{
    // What older tools read; the format itself has no limit in all versions.
    private const int MaxNameLength = 32;

    // The name DBC files have for a node nobody knows.
    private const string NoNode = "Vector__XXX";

    // Not the nearest letter: that of a fullwidth quotation mark is a plain one, which ends a text.
    private static readonly Encoding Encoding = CodePagesEncodingProvider.Instance.GetEncoding(
        SourceTextDecoder.Windows1252.CodePage, new EncoderReplacementFallback("?"), DecoderFallback.ReplacementFallback)!;

    private readonly List<Message> _messages = [];
    private readonly List<Device> _devices = [];
    private readonly List<DbcOmittedPdo> _omitted = [];

    private DbcFile(IEnumerable<Device> devices)
    {
        List<(Device Device, Pdo Pdo, uint Identifier, PdoLayout Layout)> found = [];
        foreach (Device device in devices)
        {
            IReadOnlyList<Pdo> pdos = PdoReader.Read(device.Document, device.NodeId);
            if (_devices.Exists(d => d.NodeId == device.NodeId))
            {
                _omitted.AddRange(pdos.Select(p => new DbcOmittedPdo(device.File, p, DbcOmission.SameNodeId)));
                continue;
            }

            _devices.Add(device);
            foreach (Pdo pdo in pdos)
            {
                if (pdo.CobId is { IsSwitchedOff: true })
                {
                    Omit(device, pdo, DbcOmission.SwitchedOff);
                }
                else if (pdo.CobId is { IsTooLong: true })
                {
                    Omit(device, pdo, DbcOmission.IdentifierTooLong);
                }
                else if (Identifier(pdo.CobId) is not { } identifier)
                {
                    Omit(device, pdo, DbcOmission.NoIdentifier);
                }
                else if (PdoLayout.Of(device.Document, pdo) is not { } layout)
                {
                    Omit(device, pdo, DbcOmission.NoLayout);
                }
                else
                {
                    found.Add((device, pdo, identifier, layout));
                }
            }
        }

        // One frame on the bus is one message: that of its sender where the file has it.
        foreach (var frame in found.GroupBy(f => f.Identifier))
        {
            var (device, pdo, identifier, layout) = frame.FirstOrDefault(f => f.Pdo.Direction == PdoDirection.Transmit, frame.First());
            Message message = new(device, identifier, device.Named(NameOf(pdo)), layout);
            _messages.Add(message);
            HashSet<Device> takingPart = [device];
            foreach (var other in frame.Where(f => f.Pdo != pdo || f.Device != device))
            {
                if (other.Pdo.Direction == PdoDirection.Receive && takingPart.Add(other.Device))
                {
                    message.Receivers.Add((other.Device, other.Layout));
                }
                else
                {
                    Omit(other.Device, other.Pdo, DbcOmission.SameIdentifier);
                }
            }
        }
    }

    /// <summary>The PDOs of one device.</summary>
    /// <param name="document">The device.</param>
    /// <param name="nodeId">The node-ID its identifiers are calculated with, from 1 to 127; that of a commissioned DCF goes first.</param>
    /// <param name="tool">What writes the file, with its version.</param>
    public static DbcFile Of(DeviceDocument document, byte nodeId, string tool)
    {
        ArgumentNullException.ThrowIfNull(document);
        DbcFile file = new([new Device(document.FileName, document, NodeIdOf(document) ?? nodeId)]);
        file.Text = file.Write(FormattableString.Invariant($"PDOs of {document.FileName}, node-ID {file._devices[0].NodeId}, written by {tool}."));
        return file;
    }

    /// <summary>The PDOs of all devices of a network. Of several devices with one node-ID the first one counts.</summary>
    /// <param name="documents">The configurations, each with what its file is called. One without a node-ID is not part of a network.</param>
    /// <param name="name">What the network is called.</param>
    /// <param name="tool">What writes the file, with its version.</param>
    public static DbcFile OfNetwork(IEnumerable<(string File, DeviceDocument Document)> documents, string name, string tool)
    {
        ArgumentNullException.ThrowIfNull(documents);
        DbcFile file = new(from item in documents
                           let nodeId = NodeIdOf(item.Document)
                           where nodeId is not null
                           select new Device(item.File, item.Document, nodeId.Value));
        file.Text = file.Write($"PDOs of the network {name}, written by {tool}.");
        return file;
    }

    /// <summary>How many PDOs are in the file, as a message or as the receiver of one.</summary>
    public int PdoCount => _messages.Sum(m => 1 + m.Receivers.Count);

    /// <summary>The messages, each with its PDO and its objects.</summary>
    public IReadOnlyList<DbcMessage> Messages
        => [.. _messages.Select(m => new DbcMessage(m.Identifier, m.Name, m.Layout.Length, [.. m.Signals.Select(s => SignalOf(m.Device, s))])
        {
            Cycle = CycleOf(m.Layout.Pdo),
            Pdo = m.Layout.Pdo,
        })];

    /// <summary>The PDOs that are not, with the reason. The comment of the file names them too.</summary>
    public IReadOnlyList<DbcOmittedPdo> Omitted => _omitted;

    /// <summary>The file.</summary>
    public string Text { get; private set; } = string.Empty;

    /// <summary>The file as it is stored: in Windows-1252, which the tools expect, with <c>?</c> for what that does not have.</summary>
    public byte[] ToBytes() => Encoding.GetBytes(Text);

    /// <summary>The node-ID a document has itself; <see langword="null"/> when it has to be asked for.</summary>
    /// <param name="document">The device.</param>
    public static byte? NodeIdOf(DeviceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return ParameterValues.Of(document).NodeId;
    }

    private void Omit(Device device, Pdo pdo, DbcOmission reason) => _omitted.Add(new DbcOmittedPdo(device.File, pdo, reason));

    // As a DBC file has it: bit 31 marks 29 bits.
    internal static uint? Identifier(PdoCobId? cobId)
        => cobId is { Identifier: > 0 and var identifier } ? identifier | (cobId.IsExtended ? DbcMessage.ExtendedMark : 0) : null;

    private static string NameOf(Pdo pdo)
        => string.Create(CultureInfo.InvariantCulture, $"{(pdo.Direction == PdoDirection.Receive ? "RPDO" : "TPDO")}{pdo.Number}");

    private string Write(string title)
    {
        var text = new StringBuilder();
        Line("VERSION \"\"");
        Line();
        Line("NS_ :");
        Line();
        Line("BS_:");
        Line();
        Line($"BU_: {string.Join(' ', _devices.Select(d => d.Node))}");
        foreach (Message message in _messages)
        {
            bool isSent = message.Layout.Pdo.Direction == PdoDirection.Transmit;
            Line();
            Line($"BO_ {message.Identifier} {message.Name}: {message.Layout.Length} {(isSent ? message.Device.Node : NoNode)}");
            foreach (PdoSignal signal in message.Signals)
            {
                DbcSignal written = SignalOf(message.Device, signal);
                string sign = signal.Kind is PdoValueKind.Signed or PdoValueKind.Real ? "-" : "+";
                Line($" SG_ {written.Name} : {written.StartBit}|{written.BitLength}@1{sign} ({PdoScaling.Write(written.Factor)},{PdoScaling.Write(written.Offset)}) [{PdoScaling.Write(written.Low)}|{PdoScaling.Write(written.High)}] \"{Quoted(written.Unit)}\" {string.Join(',', message.ReceiversOf(signal).DefaultIfEmpty(NoNode))}");
            }
        }

        Line();
        Line($"CM_ \"{string.Join("\r\n", Comment(title).Select(Quoted))}\";");
        foreach (Device device in _devices)
        {
            Line($"CM_ BU_ {device.Node} \"{Quoted(device.File)}\";");
        }

        foreach (Message message in _messages)
        {
            if (message.Receivers.Count > 0)
            {
                Line($"CM_ BO_ {message.Identifier} \"Received as {string.Join(", ", message.Receivers.Select(r => $"{NameOf(r.Layout.Pdo)} of {r.Device.Node}"))}.\";");
            }

            foreach (PdoSignal signal in message.Signals)
            {
                Line($"CM_ SG_ {message.Identifier} {SignalName(message.Device.Document, signal)} \"{Quoted($"{signal.Address} {FullName(message.Device.Document, signal)}".TrimEnd())}\";");
            }
        }

        Line("BA_DEF_ BO_ \"GenMsgCycleTime\" INT 0 65535;");
        Line("BA_DEF_DEF_ \"GenMsgCycleTime\" 0;");
        foreach ((uint identifier, uint? cycle) in _messages.Select(m => (m.Identifier, CycleOf(m.Layout.Pdo))).Where(m => m.Item2 is not null))
        {
            Line($"BA_ \"GenMsgCycleTime\" BO_ {identifier} {cycle};");
        }

        foreach (Message message in _messages)
        {
            foreach (PdoSignal signal in message.Signals.Where(s => s.Kind == PdoValueKind.Real))
            {
                Line($"SIG_VALTYPE_ {message.Identifier} {SignalName(message.Device.Document, signal)} : {(signal.BitLength == 32 ? 1 : 2)};");
            }
        }

        return text.ToString();

        void Line(string line = "") => text.Append(line).Append("\r\n");
    }

    private IEnumerable<string> Comment(string title)
    {
        yield return title;
        foreach (string file in _omitted.Where(o => o.Reason == DbcOmission.SameNodeId).Select(o => o.FileName).Distinct())
        {
            yield return $"Without {file}: another device has the same node-ID.";
        }

        foreach ((string file, Pdo pdo, DbcOmission reason) in _omitted.Where(o => o.Reason != DbcOmission.SameNodeId))
        {
            yield return $"Without {NameOf(pdo)}{(_devices.Count > 1 ? " of " + file : string.Empty)}: " + reason switch
            {
                DbcOmission.SwitchedOff => "it is switched off.",
                DbcOmission.NoIdentifier => "it has no CAN identifier.",
                DbcOmission.IdentifierTooLong => "its CAN identifier does not fit a frame with 11 bits.",
                DbcOmission.SameIdentifier => "another PDO has the same CAN identifier.",
                _ => "it has no complete mapping of up to 64 bits.",
            };
        }
    }

    // The event timer makes a cycle of what is sent on an event. For an RPDO it is a time limit.
    internal static uint? CycleOf(Pdo pdo)
        => pdo is { Direction: PdoDirection.Transmit, TransmissionType.Number: 254 or 255, EventTimer.Number: > 0 and <= ushort.MaxValue and var time } ? time : null;

    // CANopen is little-endian, so the first bit is where the signal starts.
    private static DbcSignal SignalOf(Device device, PdoSignal signal)
    {
        (decimal factor, decimal offset, string unit) = Scaling(signal);
        (decimal low, decimal high) = Range(device, signal, factor, offset);
        return new DbcSignal(SignalName(device.Document, signal), signal.StartBit, signal.BitLength, false, signal.Kind, factor, offset, low, high, unit)
        {
            HasScaling = signal.Scaling is { IsReadable: true } scaling && (scaling.IsStated || scaling.Source is not null),
            Object = signal,
            Label = FullName(device.Document, signal),
        };
    }

    // CiA 311 adds before it multiplies, a DBC file afterwards.
    private static (decimal Factor, decimal Offset, string Unit) Scaling(PdoSignal signal)
    {
        if (signal.Scaling is not { IsReadable: true } scaling)
        {
            return (1, 0, string.Empty);
        }

        try
        {
            return (scaling.Multiplier, scaling.Offset * scaling.Multiplier, Spelled(scaling.UnitIn("en")));
        }
        catch (OverflowException)
        {
            return (1, 0, string.Empty);
        }
    }

    // LowLimit and HighLimit as engineering values, which a DBC file states. Without them, or without one of the
    // ends: [0|0], which means that there is no range.
    private static (decimal Low, decimal High) Range(Device device, PdoSignal signal, decimal factor, decimal offset)
    {
        if (signal.Kind == PdoValueKind.Bits)
        {
            return (0, 0);
        }

        // It has a data type, so its object is there.
        CanOpenObject holder = device.Document.ObjectDictionary.Objects[signal.Index];
        (string? lowLimit, string? highLimit) = holder.SubObjects.TryGetValue(signal.SubIndex, out CanOpenSubObject? sub)
            ? (sub.LowLimit, sub.HighLimit)
            : (holder.LowLimit, holder.HighLimit);
        if (ObjectStructure.IsCompact(holder) && signal.SubIndex is not (0 or 0xFF))
        {
            // The library does not hand the limits of the object to its elements.
            lowLimit = string.IsNullOrEmpty(lowLimit) ? holder.LowLimit : lowLimit;
            highLimit = string.IsNullOrEmpty(highLimit) ? holder.HighLimit : highLimit;
        }

        return ValueLimits.Of(signal.DataType, lowLimit, highLimit, device.NodeId)?.EndsIn(signal.BitLength, factor, offset) ?? (0, 0);
    }

    // The address makes the name unique, and the same whatever else is mapped.
    private static string SignalName(DeviceDocument document, PdoSignal signal)
    {
        (string holder, string? sub) = NamesOf(document, signal);
        string name = sub is null || sub.StartsWith(holder, StringComparison.OrdinalIgnoreCase) ? sub ?? holder : $"{holder} {sub}";
        string again = signal.Occurrence == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"_{signal.Occurrence + 1}");
        return Identifier(name, "Object", string.Create(CultureInfo.InvariantCulture, $"_{signal.Index:X4}_{signal.SubIndex:X2}{again}"));
    }

    private static string FullName(DeviceDocument document, PdoSignal signal)
    {
        (string holder, string? sub) = NamesOf(document, signal);
        return string.IsNullOrWhiteSpace(sub) ? holder : $"{holder} / {sub}";
    }

    private static (string Holder, string? Sub) NamesOf(DeviceDocument document, PdoSignal signal)
    {
        CanOpenObject? holder = document.ObjectDictionary.Objects.GetValueOrDefault(signal.Index);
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
    // Windows-1252 has no omega, and of the two letters for micro only one.
    private static string Spelled(string unit)
        => unit.Replace("\u03A9", "Ohm", StringComparison.Ordinal).Replace("\u2126", "Ohm", StringComparison.Ordinal).Replace('\u03BC', '\u00B5');

    // Whether the unit in a DBC file is that of the device, also as an export writes it with the letters it has.
    internal static bool IsSameUnit(string unit, string inFile)
        => Spelled(inFile).Trim() is var there
            && (Spelled(unit).Trim() == there || Encoding.GetString(Encoding.GetBytes(Quoted(Spelled(unit)))).Trim() == there);

    private static string Quoted(string text)
        => string.Concat(text.Select(c => c switch { '"' => '\'', '\\' => '/', _ when char.IsControl(c) => ' ', _ => c }));

    // A device with the node-ID in its name, so that every name is there once.
    private sealed class Device
    {
        private readonly string _name;

        public Device(string file, DeviceDocument document, byte nodeId)
        {
            (File, Document, NodeId) = (file, document, nodeId);
            string? given = document.Commissioning?.NodeName;
            _name = string.IsNullOrWhiteSpace(given) ? document.DeviceInfo.ProductName : given;
            Node = Named(null);
        }

        public string File { get; }

        public DeviceDocument Document { get; }

        public byte NodeId { get; }

        public string Node { get; }

        public string Named(string? pdo)
            => Identifier(_name, "Node", string.Create(CultureInfo.InvariantCulture, $"_{NodeId}{(pdo is null ? null : "_" + pdo)}"));
    }

    // The frame as Device sends it, or as it receives it when nobody in the file sends it.
    private sealed record Message(Device Device, uint Identifier, string Name, PdoLayout Layout)
    {
        public List<(Device Device, PdoLayout Layout)> Receivers { get; } = [];

        public IEnumerable<PdoSignal> Signals => Layout.Signals.Where(s => !s.IsGap);

        // Who maps at least one bit of the signal to an object.
        public IEnumerable<string> ReceiversOf(PdoSignal signal)
            => (Layout.Pdo.Direction == PdoDirection.Receive ? [Device.Node] : Array.Empty<string>())
                .Concat(Receivers.Where(r => r.Layout.Signals.Any(s => !s.IsGap && s.StartBit < signal.StartBit + signal.BitLength && signal.StartBit < s.StartBit + s.BitLength)).Select(r => r.Device.Node));
    }
}
