using System.Globalization;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Comparison;

/// <summary>Compares two object dictionaries by index, sub-index and attribute.</summary>
internal sealed class ObjectComparison
{
    private readonly ObjectDictionary _left;
    private readonly ObjectDictionary _right;
    private readonly bool _xml;

    // Set when one side is a device type and the other a configuration.
    private readonly bool _mixed;
    private readonly bool _configurationIsLeft;
    private readonly byte? _nodeId;

    private ObjectComparison(DeviceDocument left, DeviceDocument right, bool xml)
    {
        _left = left.ObjectDictionary;
        _right = right.ObjectDictionary;
        _xml = xml;
        _mixed = (left.Configuration is null) != (right.Configuration is null);
        _configurationIsLeft = left.Configuration is not null;
        _nodeId = (left.Configuration is not null ? left : right).NodeId;
    }

    public static IEnumerable<ComparisonEntry> Compare(DeviceDocument left, DeviceDocument right, bool xml)
        => new ObjectComparison(left, right, xml).Compare(left.ObjectDictionary.Objects.Keys.Union(right.ObjectDictionary.Objects.Keys).Order());

    /// <summary>The differences of one object and its sub-objects.</summary>
    public static IEnumerable<ComparisonEntry> CompareObject(DeviceDocument left, DeviceDocument right, bool xml, ushort index)
        => left.ObjectDictionary.Objects.ContainsKey(index) || right.ObjectDictionary.Objects.ContainsKey(index)
            ? new ObjectComparison(left, right, xml).Compare([index])
            : [];

    private IEnumerable<ComparisonEntry> Compare(IEnumerable<ushort> indexes)
    {
        foreach (ushort index in indexes)
        {
            CanOpenObject? before = _left.Objects.GetValueOrDefault(index);
            CanOpenObject? after = _right.Objects.GetValueOrDefault(index);
            if (before is null || after is null)
            {
                CanOpenObject only = (after ?? before)!;
                yield return OneSided(after is not null, index, null, only.ParameterName, only.SubObjects.Count);
                continue;
            }

            List<AttributeDifference> attributes = [.. CompareObject(before, after)];
            if (attributes.Count > 0)
            {
                yield return new ComparisonEntry(DifferenceKind.Changed, index, null, after.ParameterName, DifferenceCategory.Structure, attributes);
            }

            foreach (byte subIndex in before.SubObjects.Keys.Union(after.SubObjects.Keys).Order())
            {
                CanOpenSubObject? first = before.SubObjects.GetValueOrDefault(subIndex);
                CanOpenSubObject? second = after.SubObjects.GetValueOrDefault(subIndex);
                if (first is null || second is null)
                {
                    yield return OneSided(second is not null, index, subIndex, (second ?? first)!.ParameterName, 0);
                    continue;
                }

                List<AttributeDifference> differences = [.. CompareSubObject(first, Limits(before, subIndex, first), second, Limits(after, subIndex, second))];
                if (differences.Count > 0)
                {
                    yield return new ComparisonEntry(DifferenceKind.Changed, index, subIndex, second.ParameterName, DifferenceCategory.Structure, differences);
                }
            }
        }
    }

    private static ComparisonEntry OneSided(bool added, ushort index, byte? subIndex, string name, int subObjects)
        => new(added ? DifferenceKind.Added : DifferenceKind.Removed, index, subIndex, name, DifferenceCategory.Structure, [], subObjects);

    // SubNumber and CompactSubObj are not compared: they follow from the sub-objects, which are.
    private IEnumerable<AttributeDifference> CompareObject(CanOpenObject before, CanOpenObject after)
    {
        // An array stored with CompactSubObj states its elements' type, access and default itself;
        // written out, the elements do. The elements are compared either way.
        bool stored = (before.SubObjects.Count == 0 && after.SubObjects.Count == 0)
            || (before.CompactSubObj is > 0) == (after.CompactSubObj is > 0);

        return Differences(
        [
            Text("ParameterName", before.ParameterName, after.ParameterName),
            Structure(AttributeDifference.ObjectList, ListOf(_left, before.Index), ListOf(_right, after.Index)),
            Structure("ObjectType", ObjectDescriptions.ObjectType(before.ObjectType), ObjectDescriptions.ObjectType(after.ObjectType)),
            stored ? Structure("DataType", ObjectDescriptions.DataType(before.DataType), ObjectDescriptions.DataType(after.DataType)) : null,
            stored ? Structure("AccessType", ObjectDescriptions.Access(before.AccessType), ObjectDescriptions.Access(after.AccessType)) : null,
            stored ? Value("DefaultValue", before.DefaultValue, before.DataType, after.DefaultValue, after.DataType) : null,
            stored ? Value("LowLimit", before.LowLimit, before.DataType, after.LowLimit, after.DataType) : null,
            stored ? Value("HighLimit", before.HighLimit, before.DataType, after.HighLimit, after.DataType) : null,
            stored ? Mapping(before.PdoMapping, before.PdoMappingMode, after.PdoMapping, after.PdoMappingMode) : null,
            Configured(before.ParameterValue, before.DefaultValue, before.DataType, after.ParameterValue, after.DefaultValue, after.DataType),
            Structure(ObjectDescriptions.ObjFlagsKeyword, Flags(before.ObjFlags), Flags(after.ObjFlags)),
            Structure("ObjectLinks", Links(before.ObjectLinks), Links(after.ObjectLinks)),
            _mixed ? null : Text(ObjectDescriptions.DenotationKeyword, before.Denotation, after.Denotation),
            _mixed ? null : Exact(ObjectDescriptions.UploadFileKeyword, before.UploadFile, after.UploadFile, DifferenceCategory.Value),
            _mixed ? null : Exact(ObjectDescriptions.DownloadFileKeyword, before.DownloadFile, after.DownloadFile, DifferenceCategory.Value),
            _mixed ? null : Exact("ParamRefd", before.ParamRefd, after.ParamRefd, DifferenceCategory.Description),
            Structure("SRDOMapping", Stated(before.SrdoMapping, before.SrdoMappingSpecified), Stated(after.SrdoMapping, after.SrdoMappingSpecified)),
            Value("InvertedSRAD", before.InvertedSrad, null, after.InvertedSrad, null),
            _xml ? Structure("uniqueIDRef", before.UniqueIdRef, after.UniqueIdRef) : null,
            .. Remaining(before.RemainingEntries, after.RemainingEntries),
        ]);
    }

    // The limits of an element: its own, or those its array states for all elements when it is stored with
    // CompactSubObj. Written out, each element states them itself.
    internal static (string? Low, string? High) Limits(CanOpenObject owner, byte subIndex, CanOpenSubObject element)
    {
        bool shared = owner.CompactSubObj is > 0 && subIndex is not (0 or 0xFF);
        return (
            shared && string.IsNullOrEmpty(element.LowLimit) ? owner.LowLimit : element.LowLimit,
            shared && string.IsNullOrEmpty(element.HighLimit) ? owner.HighLimit : element.HighLimit);
    }

    private IEnumerable<AttributeDifference> CompareSubObject(
        CanOpenSubObject before, (string? Low, string? High) limitsBefore, CanOpenSubObject after, (string? Low, string? High) limitsAfter)
        => Differences(
        [
            Text("ParameterName", before.ParameterName, after.ParameterName),
            Structure("ObjectType", ObjectDescriptions.ObjectType(before.ObjectType), ObjectDescriptions.ObjectType(after.ObjectType)),
            Structure("DataType", ObjectDescriptions.DataType(before.DataType), ObjectDescriptions.DataType(after.DataType)),
            Structure("AccessType", ObjectDescriptions.Access(before.AccessType), ObjectDescriptions.Access(after.AccessType)),
            Value("DefaultValue", before.DefaultValue, before.DataType, after.DefaultValue, after.DataType),
            Value("LowLimit", limitsBefore.Low, before.DataType, limitsAfter.Low, after.DataType),
            Value("HighLimit", limitsBefore.High, before.DataType, limitsAfter.High, after.DataType),
            Mapping(before.PdoMapping, before.PdoMappingMode, after.PdoMapping, after.PdoMappingMode),
            Configured(before.ParameterValue, before.DefaultValue, before.DataType, after.ParameterValue, after.DefaultValue, after.DataType),
            Structure(ObjectDescriptions.ObjFlagsKeyword, Flags(before.ObjFlags), Flags(after.ObjFlags)),
            _mixed ? null : Text(ObjectDescriptions.DenotationKeyword, before.Denotation, after.Denotation),
            _mixed ? null : Exact("ParamRefd", before.ParamRefd, after.ParamRefd, DifferenceCategory.Description),
            Structure("SRDOMapping", Stated(before.SrdoMapping, before.SrdoMappingSpecified), Stated(after.SrdoMapping, after.SrdoMappingSpecified)),
            Value("InvertedSRAD", before.InvertedSrad, null, after.InvertedSrad, null),
            _xml ? Structure("uniqueIDRef", before.UniqueIdRef, after.UniqueIdRef) : null,
            .. Remaining(before.RemainingEntries, after.RemainingEntries),
        ]);

    private static IEnumerable<AttributeDifference> Differences(IEnumerable<AttributeDifference?> candidates) => candidates.OfType<AttributeDifference>();

    // Absent and empty say the same.
    private static AttributeDifference? Exact(string name, string? before, string? after, DifferenceCategory category)
    {
        string first = before?.Trim() ?? string.Empty;
        string second = after?.Trim() ?? string.Empty;
        return string.Equals(first, second, StringComparison.Ordinal) ? null : new AttributeDifference(name, first, second, category);
    }

    private static AttributeDifference? Text(string name, string? before, string? after) => Exact(name, before, after, DifferenceCategory.Description);

    private static AttributeDifference? Structure(string name, string? before, string? after) => Exact(name, before, after, DifferenceCategory.Structure);

    private static AttributeDifference? Value(string name, string? before, ushort? typeBefore, string? after, ushort? typeAfter)
        => Exact(name, before, after, DifferenceCategory.Value) is { } difference && !ComparedValue.AreEqual(difference.Left, typeBefore, difference.Right, typeAfter)
            ? difference
            : null;

    // XML says more about the mapping (optional, default, TPDO, RPDO) than the yes or no of an EDS.
    private AttributeDifference? Mapping(bool before, PdoMappingMode modeBefore, bool after, PdoMappingMode modeAfter)
        => _xml && modeBefore != modeAfter
            ? Structure("PDOMapping", modeBefore.ToString(), modeAfter.ToString())
            : Structure("PDOMapping", Flag(before), Flag(after));

    // Between a device type and a configuration the question is what was configured differently from
    // the default. A value that is the default, evaluated for the node, is none.
    private AttributeDifference? Configured(string? before, string? defaultBefore, ushort? typeBefore, string? after, string? defaultAfter, ushort? typeAfter)
    {
        if (!_mixed)
        {
            return Value("ParameterValue", before, typeBefore, after, typeAfter);
        }

        (string? configured, ushort? type) = _configurationIsLeft ? (before, typeBefore) : (after, typeAfter);

        // A device type can state a ParameterValue too; it then is what a node starts with.
        (string? standard, ushort? standardType) = _configurationIsLeft
            ? (string.IsNullOrWhiteSpace(after) ? defaultAfter : after, typeAfter)
            : (string.IsNullOrWhiteSpace(before) ? defaultBefore : before, typeBefore);
        if (string.IsNullOrWhiteSpace(configured) || ComparedValue.IsValueFor(configured, type, standard, standardType, _nodeId))
        {
            return null;
        }

        return _configurationIsLeft
            ? Value("ParameterValue", configured, type, standard, standardType)
            : Value("ParameterValue", standard, standardType, configured, type);
    }

    /// <summary>
    /// Whether <paramref name="key"/> is one only a configuration has. The library keeps it as an
    /// entry it does not interpret when a device type states it.
    /// </summary>
    internal static bool IsOfConfiguration(string key)
        => key.Equals(ObjectDescriptions.DenotationKeyword, StringComparison.OrdinalIgnoreCase)
            || key.Equals(ObjectDescriptions.UploadFileKeyword, StringComparison.OrdinalIgnoreCase)
            || key.Equals(ObjectDescriptions.DownloadFileKeyword, StringComparison.OrdinalIgnoreCase)
            || key.Equals("ParamRefd", StringComparison.OrdinalIgnoreCase);

    private IEnumerable<AttributeDifference?> Remaining(IEnumerable<KeyValuePair<string, string>> before, IEnumerable<KeyValuePair<string, string>> after)
    {
        Dictionary<string, string> first = ByKey(before);
        Dictionary<string, string> second = ByKey(after);
        return first.Keys.Union(second.Keys, StringComparer.OrdinalIgnoreCase)
            .Where(key => !_mixed || !IsOfConfiguration(key))
            .Select(key => Structure(key, first.GetValueOrDefault(key), second.GetValueOrDefault(key)));

        static Dictionary<string, string> ByKey(IEnumerable<KeyValuePair<string, string>> entries)
        {
            var byKey = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach ((string key, string value) in entries)
            {
                byKey[key] = value;
            }

            return byKey;
        }
    }

    private static string ListOf(ObjectDictionary dictionary, ushort index)
        => dictionary.MandatoryObjects.Contains(index) ? "MandatoryObjects"
            : dictionary.OptionalObjects.Contains(index) ? "OptionalObjects"
            : dictionary.ManufacturerObjects.Contains(index) ? "ManufacturerObjects"
            : string.Empty;

    private static string Links(List<ushort> links) => string.Join(", ", links.Select(ObjectDescriptions.Index));

    // No flags and a flags entry of 0 say the same.
    private static string Flags(uint flags) => flags == 0 ? string.Empty : ObjectDescriptions.ObjFlags(flags);

    private static string Flag(bool value) => value ? "1" : "0";

    // Without the key an object may be mapped into an SRDO, with a 0 it must not.
    private static string? Stated(bool value, bool isSpecified) => value || isSpecified ? Flag(value) : null;
}

/// <summary>Whether two values of a file are the same, however they are written.</summary>
internal static class ComparedValue
{
    // Two node-IDs tell the parts of a $NODEID expression apart: a + b·n is the same for both only
    // when a and b are.
    private const byte FirstNodeId = 1;
    private const byte SecondNodeId = 127;
    private const string NodeIdMarker = "$NODEID";

    public static bool AreEqual(string left, ushort? leftType, string right, ushort? rightType)
    {
        if (string.Equals(left, right, StringComparison.Ordinal))
        {
            return true;
        }

        if (!IsNumber(leftType) || !IsNumber(rightType))
        {
            // Two literals are compared as they are written, also of types with another precision. A bit
            // pattern is the number the device has.
            return IsReal(leftType) && IsReal(rightType)
                && (ValueNotation.IsRealPattern(left) == ValueNotation.IsRealPattern(right) && leftType != rightType
                    ? ValueNotation.ReadReal(left, ValueNotation.IsRealPattern(left) ? leftType : CanOpenDataType.Real64) is { } first
                        && ValueNotation.ReadReal(right, ValueNotation.IsRealPattern(right) ? rightType : CanOpenDataType.Real64) is { } second && first.Equals(second)
                    : ValueNotation.ReadReal(left, leftType) is { } one && ValueNotation.ReadReal(right, rightType) is { } other && one.Equals(other));
        }

        if (HasNodeId(left) && HasNodeId(right))
        {
            return Same(ValueNotation.ResolveNodeIdNumber(left, leftType, FirstNodeId), ValueNotation.ResolveNodeIdNumber(right, rightType, FirstNodeId))
                && Same(ValueNotation.ResolveNodeIdNumber(left, leftType, SecondNodeId), ValueNotation.ResolveNodeIdNumber(right, rightType, SecondNodeId));
        }

        return Same(ValueNotation.ReadInteger(left, leftType), ValueNotation.ReadInteger(right, rightType));
    }

    /// <summary>Whether <paramref name="configured"/> is what <paramref name="standard"/> gives for the node.</summary>
    public static bool IsValueFor(string configured, ushort? type, string? standard, ushort? standardType, byte? nodeId)
    {
        if (string.IsNullOrWhiteSpace(standard))
        {
            return false;
        }

        string value = configured.Trim();
        string text = standard.Trim();
        return AreEqual(value, type, text, standardType)
            || (nodeId is { } id && IsNumber(type) && IsNumber(standardType) && HasNodeId(text) && !HasNodeId(value)
                && Same(ValueNotation.ReadInteger(value, type), ValueNotation.ResolveNodeIdNumber(text, standardType, id)));
    }

    private static bool Same<T>(T? left, T? right)
        where T : struct, IEquatable<T>
        => left is { } first && right is { } second && first.Equals(second);

    private static bool HasNodeId(string text) => text.Contains(NodeIdMarker, StringComparison.OrdinalIgnoreCase);

    // An entry without a data type is read as the number it looks like, as the details show it.
    private static bool IsNumber(ushort? type) => type is not { } known || ValueNotation.IsInteger(known);

    private static bool IsReal(ushort? type) => type is CanOpenDataType.Real32 or CanOpenDataType.Real64;
}
