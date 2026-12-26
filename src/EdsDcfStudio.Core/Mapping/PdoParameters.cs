using System.Globalization;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfNet.PdoTesting;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Mapping;

/// <summary>
/// Creates the communication and the mapping parameter of PDOs a device does not have yet, as
/// CiA 301 defines them. Nothing is mapped into a new PDO.
/// </summary>
public static class PdoParameters
{
    /// <summary>The most PDOs a device can have in one direction.</summary>
    public const int MaxPerDirection = 512;

    /// <summary>
    /// How many entries a new mapping parameter has: enough for eight objects of one byte each.
    /// </summary>
    public const int MappingEntries = 8;

    // CiA 301, generic pre-defined connection set: only the first four PDOs of a direction have an
    // identifier of their own.
    private const int WithIdentifier = 4;
    private const ushort MappingOffset = 0x200;

    /// <summary>
    /// Raises the number of PDOs of one direction: gives the device those behind the first
    /// <paramref name="existing"/>. The ones it states to have are not completed, whichever
    /// parameters of them the file has, and a PDO with one of the two parameters stays as it is.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="direction">Whether the device receives or sends them.</param>
    /// <param name="existing">How many PDOs the device states to have.</param>
    /// <param name="count">How many PDOs there are afterwards, up to <see cref="MaxPerDirection"/>.</param>
    public static void Raise(DeviceDocument document, PdoDirection direction, int existing, int count)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentOutOfRangeException.ThrowIfNegative(existing);
        if (count > existing)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan(count, MaxPerDirection);
        }

        int first = direction == PdoDirection.Receive ? 0x1400 : 0x1800;
        for (int number = existing + 1; number <= count; number++)
        {
            var communicationIndex = (ushort)(first + number - 1);
            var mappingIndex = (ushort)(communicationIndex + MappingOffset);
            if (document.ObjectDictionary.Objects.ContainsKey(communicationIndex) || document.ObjectDictionary.Objects.ContainsKey(mappingIndex))
            {
                continue;
            }

            ObjectStructure.AddObject(document, Communication(communicationIndex, direction, number)).Apply();
            ObjectStructure.AddObject(document, Mapping(mappingIndex, direction, number)).Apply();
        }
    }

    // The default COB-ID: that of the pre-defined connection set, or "not used" (bit 31) where the
    // set has none, so that no two PDOs of a network start with the same identifier.
    private static string CobId(PdoDirection direction, int number)
        => number <= WithIdentifier
            ? string.Create(CultureInfo.InvariantCulture, $"$NODEID+0x{(direction == PdoDirection.Receive ? 0x200 : 0x180) + ((number - 1) * 0x100):X}")
            : "0x80000000";

    private static CanOpenObject Communication(ushort index, PdoDirection direction, int number)
    {
        CanOpenObject parameter = Record(index, $"{Name(direction, number)} communication parameter");
        Add(parameter, 1, "COB-ID", CanOpenDataType.Unsigned32, AccessType.ReadWrite, CobId(direction, number));
        Add(parameter, 2, "Transmission type", CanOpenDataType.Unsigned8, AccessType.ReadWrite, "255");
        if (direction == PdoDirection.Transmit)
        {
            Add(parameter, 3, "Inhibit time", CanOpenDataType.Unsigned16, AccessType.ReadWrite, "0");
            Add(parameter, 5, "Event timer", CanOpenDataType.Unsigned16, AccessType.ReadWrite, "0");
        }

        Finish(parameter, ObjectStructure.SubZeroName, AccessType.ReadOnly, parameter.SubObjects.Keys.Max());
        return parameter;
    }

    private static CanOpenObject Mapping(ushort index, PdoDirection direction, int number)
    {
        CanOpenObject parameter = Record(index, $"{Name(direction, number)} mapping parameter");
        for (byte entry = 1; entry <= MappingEntries; entry++)
        {
            Add(parameter, entry, $"Mapped object {entry}", CanOpenDataType.Unsigned32, AccessType.ReadWrite, "0x00000000");
        }

        // Sub-index 0 counts the entries in use, not the ones there are.
        Finish(parameter, "Number of mapped objects", AccessType.ReadWrite, 0);
        return parameter;
    }

    private static string Name(PdoDirection direction, int number)
        => string.Create(CultureInfo.InvariantCulture, $"{(direction == PdoDirection.Receive ? "RPDO" : "TPDO")} {number}");

    private static CanOpenObject Record(ushort index, string name)
        => new() { Index = index, ParameterName = name, ObjectType = CanOpenObjectType.Record };

    private static void Finish(CanOpenObject parameter, string name, AccessType access, byte value)
    {
        Add(parameter, 0, name, CanOpenDataType.Unsigned8, access, value.ToString(CultureInfo.InvariantCulture));
        parameter.SubNumber = (byte)parameter.SubObjects.Count;
    }

    private static void Add(CanOpenObject parameter, byte subIndex, string name, ushort dataType, AccessType access, string value)
        => parameter.SubObjects[subIndex] = new CanOpenSubObject
        {
            SubIndex = subIndex,
            ParameterName = name,
            ObjectType = CanOpenObjectType.Var,
            DataType = dataType,
            AccessType = access,
            DefaultValue = value,
        };
}
