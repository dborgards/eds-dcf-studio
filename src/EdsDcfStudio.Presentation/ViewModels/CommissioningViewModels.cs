using System.Globalization;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>The texts and numbers of <c>[DeviceComissioning]</c> that can be edited; the bit rate is chosen from a list.</summary>
public enum CommissioningField
{
    /// <summary><c>NodeID</c>: 1 to 127.</summary>
    NodeId,

    /// <summary><c>NodeName</c>.</summary>
    NodeName,

    /// <summary><c>NetworkName</c>.</summary>
    NetworkName,

    /// <summary><c>NetNumber</c>: UNSIGNED32.</summary>
    NetNumber,

    /// <summary><c>LSS_SerialNumber</c>: UNSIGNED32, or none. CiA 311 has no place for it.</summary>
    LssSerialNumber,
}

/// <summary>
/// One entry of a DCF's <c>[DeviceComissioning]</c> section as the overview edits it: in the device
/// card or in the card of the commissioning. A text that is left as it was is never refused, so
/// that opening the editor changes nothing, whatever the file holds.
/// </summary>
public sealed class CommissioningFieldViewModel : SectionFieldViewModel
{
    internal CommissioningFieldViewModel(CardFields owner, CommissioningField field, ILocalizer localizer)
        : base(owner, localizer)
    {
        Field = field;
        Reload();
    }

    /// <summary>Which entry this is.</summary>
    public CommissioningField Field { get; }

    /// <inheritdoc/>
    public override string Keyword => Field switch
    {
        CommissioningField.NodeId => "NodeID",
        CommissioningField.LssSerialNumber => "LSS_SerialNumber",
        _ => Field.ToString(),
    };

    /// <inheritdoc/>
    public override bool IsFreeText => Field is CommissioningField.NodeName or CommissioningField.NetworkName;

    private protected override string SectionName => "[DeviceComissioning]";

    private DeviceCommissioning Commissioning => Owner.Configuration!.DeviceCommissioning;

    private protected override bool CanChange
        => Owner.Configuration is not null && Owner.Rules().Keeps(Keyword);

    private protected override string? Read()
    {
        if (Owner.Configuration is null)
        {
            return null;
        }

        DeviceCommissioning commissioning = Commissioning;
        return Field switch
        {
            // A 1 that the reader took for a missing one is not what the file says.
            CommissioningField.NodeId => StatedNodeId.IsAssumed(commissioning) ? null : commissioning.NodeId.ToString(CultureInfo.InvariantCulture),
            CommissioningField.NodeName => commissioning.NodeName,
            CommissioningField.NetworkName => commissioning.NetworkName,
            CommissioningField.NetNumber => commissioning.NetNumber == 0 ? string.Empty : commissioning.NetNumber.ToString(CultureInfo.InvariantCulture),
            _ => commissioning.LssSerialNumber is { } serial ? $"0x{serial:X8}" : null,
        };
    }

    private protected override Func<ILocalizer, string>? Check(string input, out string? value)
    {
        value = input;
        if (string.Equals(input, Text ?? string.Empty, StringComparison.Ordinal))
        {
            return null;
        }

        switch (Field)
        {
            case CommissioningField.NodeId:
                value = CommissioningInput.NodeId(input)?.ToString(CultureInfo.InvariantCulture);
                return value is null ? l => l["Dcf_NodeIdInvalid"] : null;
            case CommissioningField.NetNumber:
                value = CommissioningInput.NetNumber(input)?.ToString(CultureInfo.InvariantCulture);
                return value is null ? l => l["Dcf_NetNumberInvalid"] : null;
            case CommissioningField.LssSerialNumber:
                if (input.Trim().Length == 0)
                {
                    value = null;
                    return null;
                }

                ValueInputResult result = ValueInput.CheckUnsigned(input, uint.MaxValue, allowHexadecimal: true);
                value = result.Value;
                string range = $"0 … {uint.MaxValue}";
                return result.IsValid ? null : l => l.Format("Edit_Error_UnsignedHex", range);
            default:
                int maximum = Field == CommissioningField.NodeName ? DcfFromEds.MaxNodeNameLength : DcfFromEds.MaxNetworkNameLength;
                value = input.Trim();
                return CommissioningInput.IsName(input, maximum) ? null : l => l.Format("Dcf_NameInvalid", maximum);
        }
    }

    // A number is compared as a number: "0x05" is the node-ID 5 the file has.
    private protected override bool IsChange(string? value)
    {
        if (string.Equals(value ?? string.Empty, Text ?? string.Empty, StringComparison.Ordinal))
        {
            return false;
        }

        return Field switch
        {
            CommissioningField.NodeId => StatedNodeId.IsAssumed(Commissioning) || byte.Parse(value!, CultureInfo.InvariantCulture) != Commissioning.NodeId,
            CommissioningField.NetNumber => uint.Parse(value!, CultureInfo.InvariantCulture) != Commissioning.NetNumber,
            CommissioningField.LssSerialNumber => Serial(value) != Commissioning.LssSerialNumber,
            _ => true,
        };
    }

    private protected override EditCommand Command(string? value)
    {
        if (Field != CommissioningField.NodeId)
        {
            return base.Command(value);
        }

        // The configured values that were filled in from $NODEID follow in the same step.
        // Nothing was filled in with a node-ID that the file does not state.
        bool wasAssumed = StatedNodeId.IsAssumed(Commissioning);
        byte before = Commissioning.NodeId, old = wasAssumed ? (byte)0 : before, nodeId = byte.Parse(value!, CultureInfo.InvariantCulture);
        IReadOnlyList<FollowedValue> followed = DcfFromEds.FollowNodeId(Owner.Configuration!, old, nodeId);
        NodeIdFormula[] unresolved = Lost(old, nodeId), unresolvedBefore = Lost(nodeId, old);
        string keyword = Keyword, section = SectionName;
        return new EditCommand(
            l => l.Format("Edit_Change", keyword, section),
            () => Set(nodeId, false, f => f.Value),
            () => Set(before, wasAssumed, f => f.Previous))
        {
            ReloadsEntries = true,
            Report = kind =>
            {
                object now = kind == EditKind.Undo ? wasAssumed ? "–" : before : nodeId;
                NodeIdFormula[] lost = kind == EditKind.Undo ? unresolvedBefore : unresolved;
                return lost.Length == 0
                    ? l => l.Format("Status_NodeIdChanged", now, followed.Count)
                    : l => l.Format("Status_NodeIdChangedUnresolved", now, followed.Count, lost.Length, NodeIdText.Addresses(lost));
            },
        };

        // The formulas that had a result with one node-ID and have none with the other. Their
        // configured values keep the number they have.
        NodeIdFormula[] Lost(byte from, byte to)
            => to == 0 ? [] : [.. NodeIdAnalysis.Unresolved(Owner.Configuration!.ObjectDictionary, to).Where(f => from == 0 || f.Evaluate(from) is not null)];

        void Set(byte id, bool isAssumed, Func<FollowedValue, string> configured)
        {
            DeviceConfigurationFile configuration = Owner.Configuration!;
            StatedNodeId.Set(configuration.DeviceCommissioning, id, isAssumed);
            foreach (FollowedValue f in followed)
            {
                CanOpenObject entry = configuration.ObjectDictionary.Objects[f.Index];
                if (f.SubIndex is { } sub)
                {
                    entry.SubObjects[sub].ParameterValue = configured(f);
                }
                else
                {
                    entry.ParameterValue = configured(f);
                }
            }
        }
    }

    private protected override (Action Apply, Action Revert) Change(string? value)
    {
        DeviceCommissioning commissioning = Commissioning;
        switch (Field)
        {
            case CommissioningField.NodeName:
                string nodeName = commissioning.NodeName;
                return (() => Commissioning.NodeName = value ?? string.Empty, () => Commissioning.NodeName = nodeName);
            case CommissioningField.NetworkName:
                string networkName = commissioning.NetworkName;
                return (() => Commissioning.NetworkName = value ?? string.Empty, () => Commissioning.NetworkName = networkName);
            case CommissioningField.NetNumber:
                uint netNumber = commissioning.NetNumber, newNumber = uint.Parse(value!, CultureInfo.InvariantCulture);
                return (() => Commissioning.NetNumber = newNumber, () => Commissioning.NetNumber = netNumber);
            default:
                uint? serial = commissioning.LssSerialNumber, newSerial = Serial(value);
                return (() => Commissioning.LssSerialNumber = newSerial, () => Commissioning.LssSerialNumber = serial);
        }
    }

    private static uint? Serial(string? value) => value is null ? null : uint.Parse(value, CultureInfo.InvariantCulture);
}

/// <summary>The switch of <c>CANopenManager</c> in <c>[DeviceComissioning]</c>.</summary>
public sealed class CommissioningToggleViewModel : ToggleViewModel
{
    private readonly CardFields _owner;

    internal CommissioningToggleViewModel(CardFields owner)
        : base(owner.History)
        => _owner = owner;

    /// <inheritdoc/>
    public override string Keyword => "CANopenManager";

    private protected override string SectionName => "[DeviceComissioning]";

    private protected override bool Read() => _owner.Configuration?.DeviceCommissioning.CANopenManager == true;

    private protected override void Write(bool value) => _owner.Configuration!.DeviceCommissioning.CANopenManager = value;
}
