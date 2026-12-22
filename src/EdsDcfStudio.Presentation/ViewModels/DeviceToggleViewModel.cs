using EdsDcfNet.Models;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// The yes-or-no entries of <c>[DeviceInfo]</c> that can be edited. The bit rates are those EDS
/// and DCF have a key for: there is none for 100 kbit/s or for automatic detection, which the
/// model knows from XDD and XDC only.
/// </summary>
public enum DeviceToggle
{
    /// <summary><c>BaudRate_10</c>.</summary>
    BaudRate10,

    /// <summary><c>BaudRate_20</c>.</summary>
    BaudRate20,

    /// <summary><c>BaudRate_50</c>.</summary>
    BaudRate50,

    /// <summary><c>BaudRate_125</c>.</summary>
    BaudRate125,

    /// <summary><c>BaudRate_250</c>.</summary>
    BaudRate250,

    /// <summary><c>BaudRate_500</c>.</summary>
    BaudRate500,

    /// <summary><c>BaudRate_800</c>.</summary>
    BaudRate800,

    /// <summary><c>BaudRate_1000</c>.</summary>
    BaudRate1000,

    /// <summary><c>SimpleBootUpMaster</c>.</summary>
    SimpleBootUpMaster,

    /// <summary><c>SimpleBootUpSlave</c>.</summary>
    SimpleBootUpSlave,

    /// <summary><c>GroupMessaging</c>.</summary>
    GroupMessaging,

    /// <summary><c>LSS_Supported</c>.</summary>
    LssSupported,
}

/// <summary>A check box or toggle of the device details; setting it changes the document at once.</summary>
public sealed class DeviceToggleViewModel : ToggleViewModel
{
    private readonly CardFields _owner;

    internal DeviceToggleViewModel(CardFields owner, DeviceToggle toggle)
        : base(owner.History)
    {
        _owner = owner;
        Toggle = toggle;
    }

    /// <summary>Which entry this is.</summary>
    public DeviceToggle Toggle { get; }

    /// <inheritdoc/>
    public override string Keyword => Toggle switch
    {
        DeviceToggle.LssSupported => "LSS_Supported",
        <= DeviceToggle.BaudRate1000 => $"BaudRate_{Rate}",
        _ => Toggle.ToString(),
    };

    /// <summary>What the control says: the bit rate for a rate, the keyword otherwise.</summary>
    public override string Label => Toggle <= DeviceToggle.BaudRate1000 ? $"{Rate} kbit/s" : Keyword;

    private protected override string SectionName => "[DeviceInfo]";

    private string Rate => Toggle.ToString()["BaudRate".Length..];

    private protected override bool Read() => Read(_owner.DeviceInfo);

    private protected override void Write(bool value) => Write(_owner.DeviceInfo, value);

    private bool Read(DeviceInfo info) => Toggle switch
    {
        DeviceToggle.BaudRate10 => info.SupportedBaudRates.BaudRate10,
        DeviceToggle.BaudRate20 => info.SupportedBaudRates.BaudRate20,
        DeviceToggle.BaudRate50 => info.SupportedBaudRates.BaudRate50,
        DeviceToggle.BaudRate125 => info.SupportedBaudRates.BaudRate125,
        DeviceToggle.BaudRate250 => info.SupportedBaudRates.BaudRate250,
        DeviceToggle.BaudRate500 => info.SupportedBaudRates.BaudRate500,
        DeviceToggle.BaudRate800 => info.SupportedBaudRates.BaudRate800,
        DeviceToggle.BaudRate1000 => info.SupportedBaudRates.BaudRate1000,
        DeviceToggle.SimpleBootUpMaster => info.SimpleBootUpMaster,
        DeviceToggle.SimpleBootUpSlave => info.SimpleBootUpSlave,
        DeviceToggle.GroupMessaging => info.GroupMessaging,
        _ => info.LssSupported,
    };

    private void Write(DeviceInfo info, bool value)
    {
        switch (Toggle)
        {
            case DeviceToggle.BaudRate10:
                info.SupportedBaudRates.BaudRate10 = value;
                break;
            case DeviceToggle.BaudRate20:
                info.SupportedBaudRates.BaudRate20 = value;
                break;
            case DeviceToggle.BaudRate50:
                info.SupportedBaudRates.BaudRate50 = value;
                break;
            case DeviceToggle.BaudRate125:
                info.SupportedBaudRates.BaudRate125 = value;
                break;
            case DeviceToggle.BaudRate250:
                info.SupportedBaudRates.BaudRate250 = value;
                break;
            case DeviceToggle.BaudRate500:
                info.SupportedBaudRates.BaudRate500 = value;
                break;
            case DeviceToggle.BaudRate800:
                info.SupportedBaudRates.BaudRate800 = value;
                break;
            case DeviceToggle.BaudRate1000:
                info.SupportedBaudRates.BaudRate1000 = value;
                break;
            case DeviceToggle.SimpleBootUpMaster:
                info.SimpleBootUpMaster = value;
                break;
            case DeviceToggle.SimpleBootUpSlave:
                info.SimpleBootUpSlave = value;
                break;
            case DeviceToggle.GroupMessaging:
                info.GroupMessaging = value;
                break;
            default:
                info.LssSupported = value;
                break;
        }
    }
}
