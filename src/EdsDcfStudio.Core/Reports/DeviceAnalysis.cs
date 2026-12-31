using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using EdsDcfNet.Models;
using EdsDcfNet.Parsers;
using EdsDcfNet.PdoTesting;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Reports;

public enum Assessment { Match, Mismatch, Missing, Unresolved, Disabled, Invalid, Conflict, Active, Unchecked }

public sealed record IdentityField(byte SubIndex, string Key, uint? Header, string? Raw, uint? Actual, Assessment Status)
{
    public string Address => $"0x1018:{SubIndex:X2}";
}

public sealed record Assignment(ushort Index, byte? SubIndex, string Service, string Direction, string? Raw,
    uint? Identifier, bool Extended, Assessment Status)
{
    public string Address => SubIndex is { } sub ? $"0x{Index:X4}:{sub:X2}" : $"0x{Index:X4}";
    public string CanId => Identifier is { } id ? "0x" + id.ToString(Extended ? "X8" : "X3", CultureInfo.InvariantCulture) : "—";
}

public sealed record PdoUsage(Pdo Pdo, Assessment Status, int Findings)
{
    public string Name => (Pdo.Direction == PdoDirection.Transmit ? "TPDO" : "RPDO") + Pdo.Number.ToString(CultureInfo.InvariantCulture);
    /// <summary>The status in words. That the PDO is switched off does not hide that its mapping is invalid, nor the other way round.</summary>
    internal string StatusText => Status == Assessment.Invalid && Pdo.CobId?.IsSwitchedOff == true ? "Invalid, switched off" : Status.ToString();
    public int Remaining => Pdo.FrameBits - Pdo.UsedBits;
    public double Percent => 100d * Pdo.UsedBits / Pdo.FrameBits;
    public ushort Index => Pdo.HasMapping ? Pdo.MappingIndex : Pdo.CommunicationIndex;
}

/// <summary>Facts shared by the device inspection, exported tables and supplier report.</summary>
public sealed class DeviceAnalysis
{
    public IReadOnlyList<IdentityField> Identity { get; }
    public IReadOnlyList<Assignment> Assignments { get; }
    public IReadOnlyList<PdoUsage> Pdos { get; }
    public IReadOnlyList<Srdo> Srdos { get; }
    public IReadOnlyList<NodeIdResult> Formulas { get; }
    public byte? NodeId { get; }

    public DeviceAnalysis(DeviceDocument document, ValidationReport validation, bool modified = false)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(validation);
        var values = ParameterValues.Of(document);
        NodeId = NodeOf(values);
        Srdos = SrdoReader.Read(document);
        Identity = [.. ReadIdentity(document, values, modified)];
        Assignments = Rate(ReadAssignments(document, values, NodeId, Srdos));
        Pdos = [.. PdoReader.Read(document).Select(p => Usage(p, validation))];
        Formulas = NodeIdAnalysis.Analyze(document.ObjectDictionary);
    }

    /// <summary>The identity in <c>[DeviceInfo]</c> against object 0x1018, as the analysis compares it.</summary>
    /// <param name="document">The document as it is now.</param>
    /// <param name="modified">Whether it has changed since its source was read.</param>
    public static IReadOnlyList<IdentityField> IdentityOf(DeviceDocument document, bool modified)
    {
        ArgumentNullException.ThrowIfNull(document);
        return [.. ReadIdentity(document, ParameterValues.Of(document), modified)];
    }

    /// <summary>The CAN identifiers the device uses, by identifier, as the analysis lists them.</summary>
    /// <param name="document">The document as it is now.</param>
    public static IReadOnlyList<Assignment> AssignmentsOf(DeviceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var values = ParameterValues.Of(document);
        return Rate(ReadAssignments(document, values, NodeOf(values), SrdoReader.Read(document)));
    }

    private static byte? NodeOf(ParameterValues values) => values.NodeId is <= 127 ? values.NodeId : null;

    // Two producers of one identifier are a conflict.
    private static Assignment[] Rate(IEnumerable<Assignment> assignments)
    {
        Assignment[] entries = [.. assignments];
        var collisions = entries.Where(a => a.Status == Assessment.Active && a.Direction.Contains("TX", StringComparison.Ordinal))
            .GroupBy(a => (a.Identifier, a.Extended)).Where(g => g.Count() > 1).SelectMany(g => g).ToHashSet();
        return [.. entries.Select(a => collisions.Contains(a) ? a with { Status = Assessment.Conflict } : a)
            .OrderBy(a => a.Identifier ?? uint.MaxValue).ThenBy(a => a.Extended).ThenBy(a => a.Index)];
    }

    private static PdoUsage Usage(Pdo pdo, ValidationReport validation)
    {
        string mapping = ObjectDescriptions.Index(pdo.MappingIndex);
        string communication = ObjectDescriptions.Index(pdo.CommunicationIndex);
        int findings = validation.Findings.Count(f => f.Location.Contains(mapping, StringComparison.OrdinalIgnoreCase)
            || f.Location.Contains(communication, StringComparison.OrdinalIgnoreCase));
        return new(pdo, MappingStatus(pdo), findings);
    }

    private static Assessment MappingStatus(Pdo pdo)
    {
        if (pdo.State == PdoMappingState.Invalid || (pdo.State == PdoMappingState.Mapped && !PdoLayout.HasFrame(pdo)))
        {
            return Assessment.Invalid;
        }

        if (pdo.CobId?.IsSwitchedOff == true || pdo.State == PdoMappingState.Off)
        {
            return Assessment.Disabled;
        }

        return pdo.State == PdoMappingState.Mapped && pdo.CobId is not null ? Assessment.Active : Assessment.Unchecked;
    }

    private static IEnumerable<IdentityField> ReadIdentity(DeviceDocument document, ParameterValues values, bool modified)
    {
        DeviceInfo info = document.DeviceInfo;
        var source = document.Format.IsIni() && document.SourceText is { Length: > 0 } text
            ? IniParser.ParseString(text, text.Length) : null;
        XElement? xml = null;
        var identity = document.ObjectDictionary.Objects.GetValueOrDefault((ushort)0x1018);
        (string Key, uint? Value)[] fields =
        [
            ("VendorNumber", info.VendorNumber), ("ProductNumber", info.ProductNumber),
            ("RevisionNumber", info.RevisionNumber), ("SerialNumber", null),
        ];
        for (byte sub = 1; sub <= fields.Length; sub++)
        {
            var (key, header) = fields[sub - 1];
            if (source is not null && sub < 4)
            {
                string? field = source.GetValueOrDefault("DeviceInfo")?.GetValueOrDefault(key);
                // The reader represents an absent key as zero. An unrelated edit must not
                // turn that placeholder into evidence of an explicitly declared zero.
                uint? original = field is null ? null : ParameterValues.Resolve(field, null);
                if (!modified || (original is null && header == 0))
                {
                    header = original;
                }
            }

            // The model does not say either whether an XML file states a zero, or no number at all.
            if (!document.Format.IsIni() && header == 0 && sub < 4 && !StatesNumber(xml ??= ReadXmlIdentity(document.SourceText), sub))
            {
                header = null;
            }

            string? raw = values.Raw(identity, sub);
            uint? actual = raw is null ? null : ParameterValues.Resolve(raw, values.NodeId);
            Assessment state = raw is null ? Assessment.Missing : actual is null ? Assessment.Unresolved
                : header is null ? sub == 4 ? Assessment.Unchecked : Assessment.Missing : header == actual ? Assessment.Match : Assessment.Mismatch;
            yield return new(sub, key, header, raw, actual, state);
        }
    }

    // It stands near the start, so the objects need not be read again. Without a text nothing is stated.
    private static XElement ReadXmlIdentity(string? text)
    {
        if (text is { Length: > 0 })
        {
            using var reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "DeviceIdentity")
                {
                    return (XElement)XNode.ReadFrom(reader);
                }
            }
        }

        return new XElement("DeviceIdentity");
    }

    // As the library reads them: the first two are hexadecimal, and the revision is the only firmware version.
    private static bool StatesNumber(XElement identity, byte sub)
    {
        IEnumerable<XElement> Named(string name) => identity.Elements().Where(e => e.Name.LocalName == name);
        return sub switch
        {
            1 => Named("vendorID").FirstOrDefault()?.Value.Trim() is { Length: > 0 },
            2 => Named("productID").FirstOrDefault()?.Value.Trim() is { Length: > 0 },
            _ => Named("version").Where(v => v.Attribute("versionType")?.Value.Trim() == "FW").ToArray() is [var only]
                && uint.TryParse(only.Value, NumberStyles.None, CultureInfo.InvariantCulture, out _),
        };
    }

    // Retain just the rows for folder scans, without the model or per-device formula analysis.
    internal static Assignment[] NetworkRows(DeviceDocument document, byte node)
        => [.. ReadAssignments(document, ParameterValues.Of(document), node, SrdoReader.Read(document))];

    private static IEnumerable<Assignment> ReadAssignments(DeviceDocument document, ParameterValues values,
        byte? node, IReadOnlyList<Srdo> srdos)
    {
        foreach (var obj in document.ObjectDictionary.Objects.Values)
        {
            ushort index = obj.Index;
            if (CobId.IsAt(index, null))
            {
                yield return Decode(index, null, values.Raw(obj), node);
            }

            foreach (var sub in obj.SubObjects.Keys.Where(s => s != 0 && CobId.IsAt(index, s)).Order())
            {
                yield return Decode(index, sub, values.Raw(obj, sub), node);
            }
        }

        foreach (var srdo in srdos.Where(s => s.HasCommunication))
        {
            foreach (byte sub in new byte[] { 5, 6 })
            {
                string? raw = (sub == 5 ? srdo.PlainCobId : srdo.InvertedCobId)?.Raw;
                uint? id = raw is null ? null : ParameterValues.Resolve(raw, node);
                string direction = srdo.Direction switch { SrdoDirection.Transmit => "TX", SrdoDirection.Receive => "RX", _ => "—" };
                Assessment state = srdo.Direction switch
                {
                    SrdoDirection.Off => Assessment.Disabled,
                    _ when raw is null => Assessment.Missing,
                    _ when id is null => Assessment.Unresolved,
                    _ when id > 0x7FF => Assessment.Invalid,
                    SrdoDirection.Unknown => Assessment.Unchecked,
                    _ => Assessment.Active,
                };
                yield return new(srdo.CommunicationIndex, sub, "SRDO", direction, raw, id, false, state);
            }
        }
    }

    private static Assignment Decode(ushort index, byte? sub, string? raw, byte? node)
    {
        string service = index switch
        {
            0x1005 => "SYNC",
            0x1012 => "TIME",
            0x1014 => "EMCY",
            <= 0x12FF => "SDO",
            <= 0x15FF => "RPDO",
            _ => "TPDO",
        };
        uint? resolved = raw is null ? null : ParameterValues.Resolve(raw, node);
        uint? flags = ParameterValues.CobIdFlags(raw, node, resolved);
        bool extended = (flags & (1u << 29)) > 0;
        var parsed = CobId.Read(index, sub ?? 0, resolved ?? flags, node ?? 1);
        string direction = index switch
        {
            0x1012 when (flags & 0xC0000000) == 0xC0000000 => "TX/RX",
            0x1005 or 0x1012 => flags is null ? "—" : (flags & 0x40000000) > 0 ? "TX" : "RX",
            0x1014 => "TX",
            <= 0x127F => sub == 2 ? "TX" : "RX",
            <= 0x12FF => sub == 1 ? "TX" : "RX",
            _ => index >= 0x1800 ? "TX" : "RX",
        };
        Assessment state = parsed switch
        {
            _ when raw is null => Assessment.Missing,
            null when flags is not null => Assessment.Disabled,
            _ when resolved is null => Assessment.Unresolved,
            { IsTooLong: true } => Assessment.Invalid,
            _ => Assessment.Active,
        };
        return new(index, sub, service, direction, raw, resolved & 0x1FFFFFFFu, extended, state);
    }
}
