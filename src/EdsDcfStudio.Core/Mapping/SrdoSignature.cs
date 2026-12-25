using EdsDcfNet.Models;

namespace EdsDcfStudio.Core.Mapping;

/// <summary>
/// The safety configuration signature (0x13FF): a checksum over the parameters of each SRDO, which the
/// device calculates as well and compares (EN 50325-5; the terms and their order as in CiA 406-C,
/// Table 16). See docs/decisions/0040-srdo-view.md.
/// </summary>
public static class SrdoSignature
{
    /// <summary>The object with the signatures; the sub-index is the number of the SRDO.</summary>
    public const ushort Index = 0x13FF;

    /// <summary>CRC-16 with the polynomial x¹⁶ + x¹² + x⁵ + 1 and the start value 0.</summary>
    /// <param name="data">The bytes.</param>
    public static ushort Crc(IEnumerable<byte> data)
    {
        ArgumentNullException.ThrowIfNull(data);
        ushort crc = 0;
        foreach (byte value in data)
        {
            crc ^= (ushort)(value << 8);
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (ushort)((crc & 0x8000) != 0 ? (crc << 1) ^ 0x1021 : crc << 1);
            }
        }

        return crc;
    }

    internal static (ushort? Signature, IReadOnlyList<(ushort Index, byte SubIndex)> Missing) Calculate(
        ParameterValues values, CanOpenObject? communication, ushort communicationIndex, CanOpenObject? mapping, ushort mappingIndex)
    {
        List<byte> data = [];
        List<(ushort, byte)> missing = [];

        // The transmission type (sub-index 4) is not part of it.
        Append(communication, communicationIndex, 1, 1);
        Append(communication, communicationIndex, 2, 2);
        Append(communication, communicationIndex, 3, 1);
        Append(communication, communicationIndex, 5, 4);
        Append(communication, communicationIndex, 6, 4);
        uint count = Append(mapping, mappingIndex, 0, 1) ?? 0;
        for (byte entry = 1; entry <= count; entry++)
        {
            data.Add(entry);
            Append(mapping, mappingIndex, entry, 4);
        }

        return (missing.Count == 0 ? Crc(data) : null, missing);

        // The lowest byte first.
        uint? Append(CanOpenObject? holder, ushort index, byte subIndex, int bytes)
        {
            uint limit = subIndex == 0 ? SrdoReader.MaxEntries : uint.MaxValue >> (32 - (8 * bytes));
            if (values.Parameter(holder, subIndex)?.Number is not { } number || number > limit)
            {
                missing.Add((index, subIndex));
                return null;
            }

            for (int i = 0; i < bytes; i++)
            {
                data.Add((byte)(number >> (8 * i)));
            }

            return number;
        }
    }
}
