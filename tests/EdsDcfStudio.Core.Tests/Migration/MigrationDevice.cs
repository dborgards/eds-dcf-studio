using System.Globalization;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Migration;

namespace EdsDcfStudio.Core.Tests.Migration;

/// <summary>A version of a device made for one test.</summary>
internal sealed class MigrationDevice
{
    public const ushort U8 = CanOpenDataType.Unsigned8, U16 = CanOpenDataType.Unsigned16, U32 = CanOpenDataType.Unsigned32,
        I8 = CanOpenDataType.Integer8, I16 = CanOpenDataType.Integer16, Real = CanOpenDataType.Real32, Real64 = CanOpenDataType.Real64, Text = CanOpenDataType.VisibleString;

    public ElectronicDataSheet Sheet { get; } = new();

    public MigrationDevice Var(ushort index, ushort? type, string? value, AccessType access = AccessType.ReadWrite, string? low = null, string? high = null, bool mappable = false)
    {
        Sheet.ObjectDictionary.Objects[index] = new CanOpenObject
        {
            Index = index,
            ParameterName = $"P{index:X4}",
            ObjectType = CanOpenObjectType.Var,
            DataType = type,
            AccessType = access,
            DefaultValue = value,
            LowLimit = low,
            HighLimit = high,
            PdoMapping = mappable,
        };
        (index is >= 0x2000 and < 0x6000 ? Sheet.ObjectDictionary.ManufacturerObjects : Sheet.ObjectDictionary.OptionalObjects).Add(index);
        return this;
    }

    public MigrationDevice Record(ushort index, params (byte Sub, ushort Type, string? Value, AccessType Access)[] subs)
    {
        Var(index, null, null);
        CanOpenObject record = Sheet.ObjectDictionary.Objects[index];
        record.ObjectType = CanOpenObjectType.Record;
        foreach ((byte sub, ushort type, string? value, AccessType access) in subs)
        {
            record.SubObjects[sub] = new CanOpenSubObject
            {
                SubIndex = sub,
                ParameterName = $"S{sub}",
                ObjectType = CanOpenObjectType.Var,
                DataType = type,
                AccessType = access,
                DefaultValue = value,
                PdoMapping = true,
            };
        }

        record.SubNumber = (byte)subs.Length;
        return this;
    }

    /// <summary>A mapping parameter whose first entries are in use.</summary>
    public MigrationDevice Mapping(ushort index, params string[] entries)
        => Record(index,
        [
            (0, U8, entries.Length.ToString(CultureInfo.InvariantCulture), AccessType.ReadWrite),
            .. entries.Select((e, i) => ((byte)(i + 1), U32, e, AccessType.ReadWrite)),
        ]);

    public DeviceDocument Eds(string name = "device.eds") => DeviceDocument.ForNewDataSheet(name, Sheet);

    /// <summary>The configuration of node 5, with configured values by address.</summary>
    public DeviceDocument Dcf(params (string Address, string Value)[] values)
    {
        DeviceDocument dcf = new DeviceDocumentService().CreateConfiguration(Eds(), new DcfOptions(5, 250, "Valve"));
        foreach ((string address, string value) in values)
        {
            Set(dcf, address, value);
        }

        return DeviceDocument.ForNewConfiguration("machine.dcf", dcf.Configuration!);
    }

    public static void Set(DeviceDocument dcf, string address, string value)
    {
        ParameterAddress at = At(address);
        CanOpenObject entry = dcf.ObjectDictionary.Objects[at.Index];
        if (entry.SubObjects.Count == 0)
        {
            entry.ParameterValue = value;
        }
        else
        {
            entry.SubObjects[at.SubIndex].ParameterValue = value;
        }
    }

    public static string? Get(DeviceDocument dcf, string address)
    {
        ParameterAddress at = At(address);
        CanOpenObject entry = dcf.ObjectDictionary.Objects[at.Index];
        return entry.SubObjects.Count == 0 ? entry.ParameterValue : entry.SubObjects[at.SubIndex].ParameterValue;
    }

    public static ParameterAddress At(string text) => ParameterAddress.TryParse(text, out ParameterAddress address) ? address : throw new ArgumentException(text);

    public static MigrationRule Rule(string from, string? to = null, decimal? factor = null, decimal? offset = null, params (string From, string To)[] values)
        => new(At(from), to is null ? null : At(to), factor, offset, [.. values.Select(v => new ValueReplacement(v.From, v.To))]);
}
