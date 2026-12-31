using System.Globalization;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>The texts and numbers of <c>[DeviceInfo]</c> that can be edited.</summary>
public enum DeviceField
{
    /// <summary><c>ProductName</c>.</summary>
    ProductName,

    /// <summary><c>VendorName</c>.</summary>
    VendorName,

    /// <summary><c>RevisionNumber</c>: UNSIGNED32.</summary>
    RevisionNumber,

    /// <summary><c>OrderCode</c>.</summary>
    OrderCode,

    /// <summary><c>VendorNumber</c>: UNSIGNED32.</summary>
    VendorNumber,

    /// <summary><c>ProductNumber</c>: UNSIGNED32.</summary>
    ProductNumber,

    /// <summary><c>Granularity</c>: a number from 0 to 64.</summary>
    Granularity,

    /// <summary><c>DynamicChannelsSupported</c>: UNSIGNED8.</summary>
    DynamicChannelsSupported,

    /// <summary><c>NrOfRXPDO</c>: UNSIGNED16.</summary>
    NrOfRxPdo,

    /// <summary><c>NrOfTXPDO</c>: UNSIGNED16.</summary>
    NrOfTxPdo,
}

/// <summary>
/// One entry of <c>[DeviceInfo]</c> as the overview edits it: in the device card or in the card of
/// the device details.
/// </summary>
public sealed class DeviceFieldViewModel : SectionFieldViewModel
{
    // CiA 306-1: 0 means that the mapping cannot be modified, 1 to 64 is the granularity.
    private const uint MaxGranularity = 64;

    internal DeviceFieldViewModel(CardFields owner, DeviceField field, ILocalizer localizer)
        : base(owner, localizer)
    {
        Field = field;
        Reload();
    }

    /// <summary>Which entry this is.</summary>
    public DeviceField Field { get; }

    /// <inheritdoc/>
    public override string Keyword => Field switch
    {
        DeviceField.NrOfRxPdo => "NrOfRXPDO",
        DeviceField.NrOfTxPdo => "NrOfTXPDO",
        _ => Field.ToString(),
    };

    /// <inheritdoc/>
    public override bool IsFreeText => IsText;

    private bool IsText => Field is DeviceField.ProductName or DeviceField.VendorName or DeviceField.OrderCode;

    // The identity numbers (object 0x1018), which are written and typed in hexadecimal too.
    private bool IsIdentityNumber => Field is DeviceField.RevisionNumber or DeviceField.VendorNumber or DeviceField.ProductNumber;

    private uint Maximum => Field switch
    {
        DeviceField.Granularity => MaxGranularity,
        DeviceField.DynamicChannelsSupported => byte.MaxValue,
        DeviceField.NrOfRxPdo or DeviceField.NrOfTxPdo => ushort.MaxValue,
        _ => uint.MaxValue,
    };

    private protected override string SectionName => "[DeviceInfo]";

    private protected override bool CanChange
        => Field == DeviceField.RevisionNumber ? Owner.Rules().KeepsRevisionNumber(Owner.DeviceInfo) : base.CanChange;

    private protected override string? Read()
    {
        DeviceInfo info = Owner.DeviceInfo;
        return Field switch
        {
            DeviceField.ProductName => info.ProductName,
            DeviceField.VendorName => info.VendorName,
            DeviceField.OrderCode => info.OrderCode,
            _ when IsIdentityNumber => $"0x{Number(info):X8}",
            _ => Number(info).ToString(CultureInfo.InvariantCulture),
        };
    }

    private protected override Func<ILocalizer, string>? Check(string input, out string? value)
    {
        ValueInputResult result = IsText ? ValueInput.Check(input, null) : ValueInput.CheckUnsigned(input, Maximum, IsIdentityNumber);
        value = result.Value;
        if (result.IsValid)
        {
            return null;
        }

        if (IsText)
        {
            return l => l["Edit_Error_SingleLine"];
        }

        string key = IsIdentityNumber ? "Edit_Error_UnsignedHex" : "Edit_Error_Unsigned";
        string range = $"0 … {Maximum}";
        return l => l.Format(key, range);
    }

    // A number is compared as a number: "1" is the 0x00000001 the file has.
    private protected override bool IsChange(string? value)
        => IsText ? base.IsChange(value) : uint.Parse(value!, CultureInfo.InvariantCulture) != Number(Owner.DeviceInfo);

    private protected override (Action Apply, Action Revert) Change(string? value)
    {
        if (Field == DeviceField.OrderCode)
        {
            return Owner.Rules().ChangeOrderCode(Owner.DeviceInfo, value ?? string.Empty);
        }

        if (IsText)
        {
            string previous = Read() ?? string.Empty;
            return (() => SetText(value ?? string.Empty), () => SetText(previous));
        }

        uint old = Number(Owner.DeviceInfo), number = uint.Parse(value!, CultureInfo.InvariantCulture);
        if (Field == DeviceField.RevisionNumber)
        {
            return Owner.Rules().ChangeRevisionNumber(Owner.DeviceInfo, number);
        }

        return (() => SetNumber(number), () => SetNumber(old));
    }

    private uint Number(DeviceInfo info) => Field switch
    {
        DeviceField.RevisionNumber => info.RevisionNumber,
        DeviceField.VendorNumber => info.VendorNumber,
        DeviceField.ProductNumber => info.ProductNumber,
        DeviceField.Granularity => info.Granularity,
        DeviceField.DynamicChannelsSupported => info.DynamicChannelsSupported,
        DeviceField.NrOfRxPdo => info.NrOfRxPdo,
        _ => info.NrOfTxPdo,
    };

    private void SetText(string text)
    {
        if (Field == DeviceField.ProductName)
        {
            Owner.DeviceInfo.ProductName = text;
        }
        else
        {
            Owner.DeviceInfo.VendorName = text;
        }
    }

    // The number fits the property: it was checked against Maximum, or it is the previous value.
    private void SetNumber(uint number)
    {
        DeviceInfo info = Owner.DeviceInfo;
        switch (Field)
        {
            case DeviceField.VendorNumber:
                info.VendorNumber = number;
                break;
            case DeviceField.ProductNumber:
                info.ProductNumber = number;
                break;
            case DeviceField.Granularity:
                info.Granularity = (byte)number;
                break;
            case DeviceField.DynamicChannelsSupported:
                info.DynamicChannelsSupported = (byte)number;
                break;
            case DeviceField.NrOfRxPdo:
                info.NrOfRxPdo = (ushort)number;
                break;
            default:
                info.NrOfTxPdo = (ushort)number;
                break;
        }
    }
}
