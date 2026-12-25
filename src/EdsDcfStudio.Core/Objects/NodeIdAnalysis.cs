using System.Globalization;
using System.Numerics;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Core.Objects;

/// <summary>What is wrong with a <c>$NODEID</c> formula for some node-IDs.</summary>
public enum NodeIdProblemKind
{
    /// <summary>The formula has no result for any node-ID: it is not written as CiA 306 has it, or its data type is no integer.</summary>
    NotEvaluable,

    /// <summary>The data type cannot hold the result.</summary>
    OutOfRange,

    /// <summary>The value is outside <c>LowLimit</c> and <c>HighLimit</c>.</summary>
    OutsideLimits,

    /// <summary><c>LowLimit</c> is greater than <c>HighLimit</c>.</summary>
    LimitsReversed,

    /// <summary>The identifier of a COB-ID needs more than 11 bits, but the COB-ID does not say that it has 29.</summary>
    IdentifierTooLong,

    /// <summary>The identifier of a COB-ID is one CiA 301 keeps for other services.</summary>
    ReservedIdentifier,

    /// <summary>Another communication object of the same device has the same identifier.</summary>
    SameIdentifier,
}

/// <summary>One problem of a formula and the node-IDs it occurs with.</summary>
/// <param name="Kind">What is wrong.</param>
/// <param name="NodeIds">The node-IDs, ascending; never empty.</param>
/// <param name="Other">For <see cref="NodeIdProblemKind.SameIdentifier"/> the sub-object with the same identifier.</param>
public sealed record NodeIdProblem(NodeIdProblemKind Kind, IReadOnlyList<byte> NodeIds, (ushort Index, byte? SubIndex)? Other = null);

/// <summary>A value of the object dictionary that is a <c>$NODEID</c> formula.</summary>
/// <param name="Index">The index of the object.</param>
/// <param name="SubIndex">The sub-index; <see langword="null"/> for an object without sub-objects.</param>
/// <param name="Keyword">The key it is stored under, e.g. <c>DefaultValue</c>.</param>
/// <param name="DataType">The CiA 301 data type index; <see langword="null"/> when the entry has none.</param>
/// <param name="Expression">The formula as the file writes it.</param>
public sealed record NodeIdFormula(ushort Index, byte? SubIndex, string Keyword, ushort? DataType, string Expression)
{
    /// <summary>The result with a node-ID; <see langword="null"/> when there is none the data type can hold.</summary>
    public BigInteger? Evaluate(byte nodeId)
        => DataType is { } type && !ValueNotation.IsInteger(type) ? null : ValueNotation.ResolveNodeIdNumber(Expression.Trim(), DataType, nodeId);

    /// <summary>The result as text, decimal for a signed type and hexadecimal otherwise; <see langword="null"/> when there is none.</summary>
    public string? Describe(byte nodeId)
        => Evaluate(nodeId) is not { } number ? null
            : DataType is { } type && CanOpenDataType.IsSigned(type) ? number.ToString(CultureInfo.InvariantCulture)
            : "0x" + number.ToString("X", CultureInfo.InvariantCulture).TrimStart('0').PadLeft(1, '0');

    // The result increases with the node-ID. Subtraction is least likely to underflow at
    // the last node, addition least likely to overflow at the first.
    internal bool IsReadable
        => (DataType is not { } type || (ValueNotation.IsInteger(type) && type != CanOpenDataType.Boolean))
            && (ValueNotation.ResolveNodeIdNumber(Expression.Trim(), CanOpenDataType.Integer64, CommissioningInput.MaxNodeId)
                ?? ValueNotation.ResolveNodeIdNumber(Expression.Trim(), CanOpenDataType.Unsigned64, 1)) is not null;
}

/// <summary>A formula and what is wrong with it.</summary>
/// <param name="Formula">The formula.</param>
/// <param name="Problems">The problems; empty when it works for every node-ID.</param>
public sealed record NodeIdResult(NodeIdFormula Formula, IReadOnlyList<NodeIdProblem> Problems);

/// <summary>
/// Evaluates the <c>$NODEID</c> formulas of a device description for every node-ID a node can have.
/// The formulas themselves are evaluated by EdsDcfNet.
/// </summary>
/// <remarks>
/// It judges the device type: in a configuration the number a <c>ParameterValue</c> holds belongs to
/// one node-ID and takes no part, a formula there does.
/// </remarks>
public static class NodeIdAnalysis
{
    private const string NodeIdMarker = "$NODEID";
    private const string DefaultValue = "DefaultValue";
    private const string ParameterValue = "ParameterValue";
    private const string LowLimit = "LowLimit";
    private const string HighLimit = "HighLimit";

    private static readonly byte[] AllNodeIds = [.. Enumerable.Range(1, CommissioningInput.MaxNodeId).Select(id => (byte)id)];

    /// <summary>
    /// The values that are <c>$NODEID</c> formulas, by index and sub-index. The text of an entry
    /// that holds text or data (strings, DOMAIN, …) is no formula.
    /// </summary>
    public static IReadOnlyList<NodeIdFormula> Formulas(ObjectDictionary dictionary)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        return [.. Entries(dictionary).SelectMany(e => e.Formulas)];
    }

    /// <summary>The formulas that have no result with <paramref name="nodeId"/>.</summary>
    /// <param name="dictionary">The object dictionary.</param>
    /// <param name="nodeId">The node-ID, 1 to 127.</param>
    public static IReadOnlyList<NodeIdFormula> Unresolved(ObjectDictionary dictionary, byte nodeId)
        => [.. Formulas(dictionary).Where(f => f.Evaluate(nodeId) is null)];

    /// <summary>Evaluates every formula of <paramref name="dictionary"/> for the node-IDs 1 to 127.</summary>
    public static IReadOnlyList<NodeIdResult> Analyze(ObjectDictionary dictionary)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        Entry[] entries = [.. Entries(dictionary)];
        ILookup<NodeIdFormula, NodeIdProblem> identifiers = Identifiers(entries).ToLookup(p => p.Formula, p => p.Problem);
        return [.. entries.SelectMany(entry => entry.Formulas.Select(formula => new NodeIdResult(
            formula,
            [.. OwnProblems(entry, formula), .. identifiers[formula]])))];
    }

    private static IEnumerable<NodeIdProblem> OwnProblems(Entry entry, NodeIdFormula formula)
    {
        if (!formula.IsReadable)
        {
            yield return new NodeIdProblem(NodeIdProblemKind.NotEvaluable, AllNodeIds);
            yield break;
        }

        if (Where(id => formula.Evaluate(id) is null) is { Length: > 0 } outOfRange)
        {
            yield return new NodeIdProblem(NodeIdProblemKind.OutOfRange, outOfRange);
        }

        // A problem between the values of an entry is told once: at the value, or at the first limit
        // when only the limits are formulas.
        bool isLimit = formula.Keyword is LowLimit or HighLimit;
        if (isLimit && !ReferenceEquals(formula, entry.Formulas.First(f => f.Keyword is LowLimit or HighLimit)))
        {
            yield break;
        }

        if (isLimit && Where(id => entry.Number(LowLimit, id) > entry.Number(HighLimit, id)) is { Length: > 0 } reversed)
        {
            yield return new NodeIdProblem(NodeIdProblemKind.LimitsReversed, reversed);
        }

        string keyword = isLimit ? DefaultValue : formula.Keyword;
        if (isLimit && entry.Formulas.Any(f => f.Keyword == DefaultValue))
        {
            yield break;
        }

        if (Where(id => entry.Number(keyword, id) is not null
            && ValueLimits.Of(entry.DataType, entry.Raw(LowLimit), entry.Raw(HighLimit), id)?.Allows(entry.Raw(keyword)) == false) is { Length: > 0 } outside)
        {
            yield return new NodeIdProblem(NodeIdProblemKind.OutsideLimits, outside);
        }
    }

    private static byte[] Where(Func<byte, bool> isProblem) => [.. AllNodeIds.Where(isProblem)];

    private static IEnumerable<(NodeIdFormula Formula, NodeIdProblem Problem)> Identifiers(IReadOnlyList<Entry> entries)
    {
        Entry[] cobIds = [.. entries.Where(e => CobId.IsAt(e.Index, e.SubIndex))];

        // Without a formula nothing depends on the node-ID.
        if (cobIds.All(e => e.Formulas.Count == 0))
        {
            return [];
        }

        // The device type as it is, and with the formulas a configuration puts in the place of its defaults.
        (Entry Entry, string Keyword, NodeIdFormula? Formula)[] defaults = [.. cobIds.Select(e => (e, DefaultValue, e.Formula(DefaultValue)))];
        (Entry Entry, string Keyword, NodeIdFormula? Formula)[] configured =
            [.. cobIds.Select(e => e.Formula(ParameterValue) is { } formula ? (e, ParameterValue, formula) : (e, DefaultValue, e.Formula(DefaultValue)))];
        Dictionary<(NodeIdFormula, NodeIdProblemKind, (ushort, byte?)?), SortedSet<byte>> found = [];
        FindProblems(defaults);
        if (configured.Any(c => c.Keyword == ParameterValue))
        {
            FindProblems(configured);
        }

        return found.Select(f => (f.Key.Item1, new NodeIdProblem(f.Key.Item2, [.. f.Value], f.Key.Item3)));

        void FindProblems((Entry Entry, string Keyword, NodeIdFormula? Formula)[] places)
        {
            foreach (byte nodeId in AllNodeIds)
            {
                var used = places
                    .Select(p => (p.Entry, p.Formula, CobId: CobId.Read(p.Entry.Index, p.Entry.SubIndex ?? 0, p.Entry.Number(p.Keyword, nodeId), nodeId)))
                    .Where(p => p.CobId is not null)
                    .Select(p => (p.Entry, p.Formula, CobId: p.CobId!.Value))
                    .ToArray();
                foreach (var (_, formula, cobId) in used.Where(u => u.Formula is not null))
                {
                    if (cobId.IsTooLong)
                    {
                        Add(formula!, NodeIdProblemKind.IdentifierTooLong, null, nodeId);
                    }
                    else if (cobId.IsReserved)
                    {
                        Add(formula!, NodeIdProblemKind.ReservedIdentifier, null, nodeId);
                    }
                }

                foreach (var same in used.Where(u => !u.CobId.IsTooLong).GroupBy(u => (u.CobId.Identifier, u.CobId.IsExtended)).Select(g => g.ToArray()).Where(g => g.Length > 1))
                {
                    foreach (var one in same.Where(s => s.Formula is not null))
                    {
                        // Two objects may listen to the same frame; a device must not send it in two meanings.
                        var others = same.Where(o => !ReferenceEquals(o.Entry, one.Entry) && (o.CobId.IsSent || one.CobId.IsSent)).ToArray();
                        if (others.Length > 0)
                        {
                            Add(one.Formula!, NodeIdProblemKind.SameIdentifier, (others[0].Entry.Index, others[0].Entry.SubIndex), nodeId);
                        }
                    }
                }
            }
        }

        void Add(NodeIdFormula formula, NodeIdProblemKind kind, (ushort, byte?)? other, byte nodeId)
        {
            if (!found.TryGetValue((formula, kind, other), out SortedSet<byte>? nodeIds))
            {
                found[(formula, kind, other)] = nodeIds = [];
            }

            nodeIds.Add(nodeId);
        }
    }

    private static IEnumerable<Entry> Entries(ObjectDictionary dictionary)
    {
        foreach (CanOpenObject entry in dictionary.Objects.Values.OrderBy(o => o.Index))
        {
            if (entry.SubObjects.Count == 0)
            {
                yield return new Entry(entry.Index, null, entry.DataType, entry.DefaultValue, entry.ParameterValue, entry.LowLimit, entry.HighLimit);
                continue;
            }

            foreach (CanOpenSubObject sub in entry.SubObjects.Values.OrderBy(s => s.SubIndex))
            {
                yield return new Entry(entry.Index, sub.SubIndex, sub.DataType, sub.DefaultValue, sub.ParameterValue, sub.LowLimit, sub.HighLimit);
            }
        }
    }

    // The values of one object or sub-object.
    private sealed class Entry
    {
        private readonly Dictionary<string, string?> _values;

        public Entry(ushort index, byte? subIndex, ushort? dataType, string? defaultValue, string? parameterValue, string? lowLimit, string? highLimit)
        {
            (Index, SubIndex, DataType) = (index, subIndex, dataType);
            _values = new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                [DefaultValue] = defaultValue,
                [ParameterValue] = parameterValue,
                [LowLimit] = lowLimit,
                [HighLimit] = highLimit,
            };
            bool holdsNumbers = dataType is not { } type || ValueNotation.IsInteger(type) || type is CanOpenDataType.Real32 or CanOpenDataType.Real64;
            Formulas = holdsNumbers
                ? [.. _values.Where(v => v.Value?.Contains(NodeIdMarker, StringComparison.OrdinalIgnoreCase) == true)
                    .Select(v => new NodeIdFormula(index, subIndex, v.Key, dataType, v.Value!))]
                : [];
        }

        public ushort Index { get; }

        public byte? SubIndex { get; }

        public ushort? DataType { get; }

        public IReadOnlyList<NodeIdFormula> Formulas { get; }

        public NodeIdFormula? Formula(string keyword) => Formulas.FirstOrDefault(f => f.Keyword == keyword);

        public string? Raw(string keyword) => _values[keyword];

        // The value as a number: of a formula its result, of a literal the literal.
        public BigInteger? Number(string keyword, byte nodeId)
            => Formula(keyword) is { } formula
                ? formula.Evaluate(nodeId)
                : ValueNotation.ReadInteger(Raw(keyword), DataType);
    }

    // A COB-ID parameter as CiA 301 lays it out: the identifier in the lower bits, flags above it.
    private readonly record struct CobId(uint Identifier, bool IsExtended, bool IsTooLong, bool IsReserved, bool IsSent)
    {
        private const uint Bit31 = 1u << 31;
        private const uint Bit30 = 1u << 30;
        private const uint Bit29 = 1u << 29;
        private const uint ExtendedIdentifier = 0x1FFFFFFF;
        private const uint BaseIdentifier = 0x7FF;

        // SYNC, TIME, EMCY, the SDO servers and clients and the PDOs.
        public static bool IsAt(ushort index, byte? subIndex) => index switch
        {
            0x1005 or 0x1012 or 0x1014 => subIndex is null or 0,
            >= 0x1200 and <= 0x12FF => subIndex is 1 or 2,
            (>= 0x1400 and <= 0x15FF) or (>= 0x1800 and <= 0x19FF) => subIndex is 1,
            _ => false,
        };

        // Null without a value, and for a communication object that is switched off.
        public static CobId? Read(ushort index, byte subIndex, BigInteger? value, byte nodeId)
        {
            if (value is not { } number || number < 0 || number > uint.MaxValue)
            {
                return null;
            }

            var raw = (uint)number;
            bool isUsed = index switch
            {
                // SYNC has no such flag. TIME says separately whether it is received and sent.
                0x1005 => true,
                0x1012 => (raw & (Bit31 | Bit30)) != 0,
                _ => (raw & Bit31) == 0,
            };
            if (!isUsed)
            {
                return null;
            }

            bool isSent = index switch
            {
                0x1005 or 0x1012 => (raw & Bit30) != 0,
                0x1014 => true,
                <= 0x127F => subIndex == 2,
                <= 0x12FF => subIndex == 1,
                _ => index >= 0x1800,
            };
            bool isExtended = (raw & Bit29) != 0;
            uint identifier = raw & ExtendedIdentifier;
            return new CobId(
                identifier,
                isExtended,
                !isExtended && identifier > BaseIdentifier,
                !isExtended && IsRestricted(index, subIndex, identifier, nodeId),
                isSent);
        }

        // CiA 301, restricted CAN-IDs. Those of the default SDO are allowed in their own direction:
        // 0x600 + node-ID to the server, 0x580 + node-ID from it.
        private static bool IsRestricted(ushort index, byte subIndex, uint identifier, byte nodeId) => identifier switch
        {
            <= 0x07F or (>= 0x101 and <= 0x180) => true,
            >= 0x581 and <= 0x5FF => subIndex != 2 || !IsDefaultSdo(index, identifier - 0x580, nodeId),
            >= 0x601 and <= 0x67F => subIndex != 1 || !IsDefaultSdo(index, identifier - 0x600, nodeId),
            (>= 0x6E0 and <= 0x6FF) or (>= 0x701 and <= 0x7FF) => true,
            _ => false,
        };

        // The first server uses the identifiers of its own node, a client those of the node it talks to.
        private static bool IsDefaultSdo(ushort index, uint serverNodeId, byte nodeId)
            => index is 0x1200 ? serverNodeId == nodeId : index is >= 0x1280 and <= 0x12FF;
    }
}
