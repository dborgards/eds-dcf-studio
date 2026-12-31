using System.Globalization;
using System.Numerics;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Objects;

namespace EdsDcfStudio.Core.Documents;

/// <summary>What the user states about the node a configuration is for.</summary>
/// <param name="NodeId">The node-ID, 1 to 127.</param>
/// <param name="BitRate">The bit rate in kbit/s, one of <see cref="DcfFromEds.BitRates"/>.</param>
/// <param name="NodeName"><c>NodeName</c>; empty when the node has none.</param>
/// <param name="NetNumber"><c>NetNumber</c>; 0 when none was given.</param>
/// <param name="NetworkName"><c>NetworkName</c>; empty when the network has none.</param>
public sealed record DcfOptions(byte NodeId, ushort BitRate, string NodeName = "", uint NetNumber = 0, string NetworkName = "");

/// <summary>A configured value that follows a change of the node-ID.</summary>
/// <param name="Index">The index of the object.</param>
/// <param name="SubIndex">The sub-index; <see langword="null"/> for an object without sub-objects.</param>
/// <param name="Previous"><c>ParameterValue</c> as it was.</param>
/// <param name="Value"><c>ParameterValue</c> with the new node-ID, in the notation of <paramref name="Previous"/>.</param>
public sealed record FollowedValue(ushort Index, byte? SubIndex, string Previous, string Value);

/// <summary>
/// Derives the configuration of one node (DCF) from a device type description (EDS). EdsDcfNet
/// copies the dictionary; what it leaves open — the values of <c>$NODEID</c> expressions — is
/// filled in here, and what it invents for the commissioning is taken out again.
/// </summary>
public static class DcfFromEds
{
    /// <summary>The longest <c>NodeName</c> CiA 306 allows.</summary>
    public const int MaxNodeNameLength = 246;

    /// <summary>The longest <c>NetworkName</c> CiA 306 allows.</summary>
    public const int MaxNetworkNameLength = 243;

    private const string NodeIdMarker = "$NODEID";

    /// <summary>The bit rates EDS and DCF have a key for, in kbit/s.</summary>
    public static IReadOnlyList<ushort> BitRates { get; } = [10, 20, 50, 125, 250, 500, 800, 1000];

    /// <summary>The rates of <see cref="BitRates"/> the device says it supports; empty when it names none.</summary>
    /// <param name="supported">The <c>BaudRate_*</c> entries of <c>[DeviceInfo]</c>.</param>
    public static IReadOnlyList<ushort> SupportedBitRates(BaudRates supported)
    {
        ArgumentNullException.ThrowIfNull(supported);
        return [.. BitRates.Where(rate => rate switch
        {
            10 => supported.BaudRate10,
            20 => supported.BaudRate20,
            50 => supported.BaudRate50,
            125 => supported.BaudRate125,
            250 => supported.BaudRate250,
            500 => supported.BaudRate500,
            800 => supported.BaudRate800,
            _ => supported.BaudRate1000,
        })];
    }

    /// <summary>
    /// The rate offered first: 250 kbit/s when it is among <paramref name="offered"/> (or nothing
    /// is), otherwise the highest of them.
    /// </summary>
    public static ushort DefaultBitRate(IReadOnlyList<ushort> offered)
    {
        ArgumentNullException.ThrowIfNull(offered);
        return offered.Count == 0 || offered.Contains((ushort)250) ? (ushort)250 : offered.Max();
    }

    /// <summary>
    /// The configuration of the node <paramref name="options"/> describe.
    /// <paramref name="dataSheet"/> is not changed. <c>[FileInfo]</c> keeps the description,
    /// version and revision of the EDS; the caller records the new file's name and time stamps.
    /// </summary>
    /// <param name="dataSheet">The device type description.</param>
    /// <param name="lastEds">The file name of the EDS (<c>LastEDS</c>); empty when it has none.</param>
    /// <param name="options">The node.</param>
    /// <exception cref="ArgumentOutOfRangeException">The node-ID or the bit rate is out of range.</exception>
    public static DeviceConfigurationFile Convert(ElectronicDataSheet dataSheet, string lastEds, DcfOptions options)
    {
        ArgumentNullException.ThrowIfNull(dataSheet);
        ArgumentNullException.ThrowIfNull(lastEds);
        ArgumentNullException.ThrowIfNull(options);
        if (!BitRates.Contains(options.BitRate))
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.BitRate, "Not a bit rate of CiA 306.");
        }

        // The library refuses a node-ID outside 1 to 127.
        DeviceConfigurationFile dcf = CanOpenFile.Eds.ConvertToDcf(dataSheet, options.NodeId, DateTime.UnixEpoch, options.BitRate, options.NodeName.Trim());

        // The library names a network nobody named.
        dcf.DeviceCommissioning.NetNumber = options.NetNumber;
        dcf.DeviceCommissioning.NetworkName = options.NetworkName.Trim();

        // The library rewrites these; a configuration describes the same device as its EDS does.
        dcf.FileInfo.Description = dataSheet.FileInfo.Description;
        dcf.FileInfo.FileVersion = dataSheet.FileInfo.FileVersion;
        dcf.FileInfo.FileRevision = dataSheet.FileInfo.FileRevision;
        dcf.FileInfo.LastEds = lastEds;

        Configure(dcf, options.NodeId);
        return dcf;
    }

    /// <summary>
    /// The configured values that change with the node-ID: those of entries whose
    /// <c>DefaultValue</c> is a <c>$NODEID</c> expression and whose <c>ParameterValue</c> is the
    /// number that expression gives with <paramref name="oldNodeId"/> — what <see cref="Convert"/>
    /// filled in and nobody has changed since. A value that is different, or an expression itself,
    /// is the user's and is left out. <paramref name="dcf"/> is not changed.
    /// </summary>
    /// <param name="dcf">The configuration as it is before the node-ID changes.</param>
    /// <param name="oldNodeId">The node-ID it has; without one (0) nothing has been evaluated and nothing follows.</param>
    /// <param name="newNodeId">The node-ID it is given.</param>
    public static IReadOnlyList<FollowedValue> FollowNodeId(DeviceConfigurationFile dcf, byte oldNodeId, byte newNodeId)
    {
        ArgumentNullException.ThrowIfNull(dcf);
        List<FollowedValue> followed = [];
        if (oldNodeId == 0 || oldNodeId == newNodeId)
        {
            return followed;
        }

        foreach (CanOpenObject entry in dcf.ObjectDictionary.Objects.Values)
        {
            if (entry.SubObjects.Count == 0)
            {
                Add(entry.Index, null, entry.ParameterValue, entry.DefaultValue, entry.DataType);
                continue;
            }

            foreach (CanOpenSubObject sub in entry.SubObjects.Values)
            {
                Add(entry.Index, sub.SubIndex, sub.ParameterValue, sub.DefaultValue, sub.DataType);
            }
        }

        return followed;

        void Add(ushort index, byte? subIndex, string? configured, string? defaultValue, ushort? dataType)
        {
            if (configured is not null
                && Number(defaultValue, dataType, oldNodeId) is { } before
                && ValueNotation.ReadInteger(configured, dataType) == before
                && Number(defaultValue, dataType, newNodeId) is { } after
                && after != before)
            {
                followed.Add(new FollowedValue(index, subIndex, configured, ValueNotation.WriteLike(after, configured, dataType)));
            }
        }
    }

    // The library copies $NODEID expressions as they are. The configured value is what the node
    // gets; DefaultValue keeps its spelling, as CiA 306 has it.
    private static void Configure(DeviceConfigurationFile dcf, byte nodeId)
    {
        foreach (CanOpenObject entry in dcf.ObjectDictionary.Objects.Values)
        {
            // Nobody confirmed the new configuration, whatever the EDS has there. Its default stays as it states it.
            if (entry.Index == SrdoSignature.ConfirmationIndex)
            {
                entry.ParameterValue = null;
                foreach (CanOpenSubObject sub in entry.SubObjects.Values)
                {
                    sub.ParameterValue = null;
                }

                continue;
            }

            if (entry.SubObjects.Count == 0)
            {
                if (Evaluate(entry.ParameterValue, entry.DefaultValue, entry.DataType, nodeId) is { } value)
                {
                    entry.ParameterValue = value;
                }

                continue;
            }

            foreach ((CanOpenSubObject sub, string value) in entry.SubObjects.Values
                .Select(sub => (sub, Value: Evaluate(sub.ParameterValue, sub.DefaultValue, sub.DataType, nodeId)))
                .Where(pair => pair.Value is not null)
                .Select(pair => (pair.sub, pair.Value!)))
            {
                sub.ParameterValue = value;
            }
        }
    }

    /// <summary>
    /// What a node is configured with for an entry of its device type: the value the type states,
    /// or its default, with <c>$NODEID</c> evaluated where the node-ID is known.
    /// </summary>
    internal static string? ConfiguredValue(string? configured, string? defaultValue, ushort? dataType, byte nodeId)
        => (nodeId > 0 ? Evaluate(configured, defaultValue, dataType, nodeId) : null)
            ?? (string.IsNullOrWhiteSpace(configured) ? defaultValue : configured);

    // The text the node's value is filled in with, or null when there is nothing to fill in.
    private static string? Evaluate(string? configured, string? defaultValue, ushort? dataType, byte nodeId)
    {
        if (Number(string.IsNullOrWhiteSpace(configured) ? defaultValue : configured, dataType, nodeId) is not { } number)
        {
            return null;
        }

        // Hexadecimal, as COB-IDs are read; a signed type would take the digits as a bit pattern.
        bool signed = dataType is { } declared && (CanOpenDataType.IsSigned(declared) || declared == CanOpenDataType.Boolean);
        return signed || number < BigInteger.Zero
            ? number.ToString(CultureInfo.InvariantCulture)
            : "0x" + number.ToString("X", CultureInfo.InvariantCulture).TrimStart('0').PadLeft(1, '0');
    }

    // The number a $NODEID expression stands for, or null: no expression, or one that cannot be
    // evaluated for this data type (validation says so).
    private static BigInteger? Number(string? expression, ushort? dataType, byte nodeId)
        => expression is null
            || !expression.Contains(NodeIdMarker, StringComparison.OrdinalIgnoreCase)
            || dataType is { } type && !ValueNotation.IsInteger(type)
                ? null
                : ValueNotation.ResolveNodeIdNumber(expression.Trim(), dataType, nodeId);
}
