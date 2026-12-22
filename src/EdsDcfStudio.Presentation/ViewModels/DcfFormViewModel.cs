using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// The "Create DCF" page: which node of which network the EDS is configured as.
/// </summary>
public sealed partial class DcfFormViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;
    private readonly Action<DcfOptions> _create;
    private readonly Action _cancel;
    private readonly string _sourceName;

    // Whether Create was refused; from then on the messages follow what is typed.
    private bool _refused;

    /// <summary>Creates the form for one EDS.</summary>
    /// <param name="localizer">Translates the texts.</param>
    /// <param name="source">The EDS.</param>
    /// <param name="isModified">Whether the EDS has changes that are not saved.</param>
    /// <param name="create">Called with the user's choices when they confirm.</param>
    /// <param name="cancel">Called when they back out.</param>
    public DcfFormViewModel(ILocalizer localizer, DeviceDocument source, bool isModified, Action<DcfOptions> create, Action cancel)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(create);
        ArgumentNullException.ThrowIfNull(cancel);

        _localizer = localizer;
        _create = create;
        _cancel = cancel;
        _sourceName = source.FileName;
        IsSourceModified = isModified;

        IReadOnlyList<ushort> supported = DcfFromEds.SupportedBitRates(source.DeviceInfo.SupportedBaudRates);
        ShowNoBitRateHint = supported.Count == 0;
        BitRates = supported.Count == 0 ? DcfFromEds.BitRates : supported;
        SelectedBitRate = DcfFromEds.DefaultBitRate(supported);
    }

    /// <summary>The heading, which names the EDS.</summary>
    public string Title => _localizer.Format("Dcf_Title", _sourceName);

    /// <summary>What happens when <see cref="NodeName"/> is left empty.</summary>
    public string NodeNameHint => _localizer.Format("Dcf_NameHint", "NodeName");

    /// <summary>What happens when <see cref="NetworkName"/> is left empty.</summary>
    public string NetworkNameHint => _localizer.Format("Dcf_NameHint", "NetworkName");

    /// <summary><see langword="true"/> when the EDS has changes that are not saved; they are in the DCF.</summary>
    public bool IsSourceModified { get; }

    /// <summary>The bit rates to choose from, in kbit/s: the supported ones, or all when the EDS names none.</summary>
    public IReadOnlyList<ushort> BitRates { get; }

    /// <summary><see langword="true"/> when the EDS names no supported bit rate.</summary>
    public bool ShowNoBitRateHint { get; }

    /// <summary>The bit rate chosen, in kbit/s.</summary>
    [ObservableProperty]
    public partial ushort SelectedBitRate { get; set; }

    /// <summary>The node-ID as typed: decimal or <c>0x</c> hexadecimal.</summary>
    [ObservableProperty]
    public partial string NodeIdText { get; set; } = string.Empty;

    /// <summary><c>NodeName</c> as typed; may stay empty.</summary>
    [ObservableProperty]
    public partial string NodeName { get; set; } = string.Empty;

    /// <summary><c>NetNumber</c> as typed; may stay empty.</summary>
    [ObservableProperty]
    public partial string NetNumberText { get; set; } = string.Empty;

    /// <summary><c>NetworkName</c> as typed; may stay empty.</summary>
    [ObservableProperty]
    public partial string NetworkName { get; set; } = string.Empty;

    /// <summary>Why <see cref="NodeIdText"/> was refused; empty otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNodeIdError))]
    public partial string NodeIdError { get; private set; } = string.Empty;

    /// <summary>Why <see cref="NodeName"/> was refused; empty otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNodeNameError))]
    public partial string NodeNameError { get; private set; } = string.Empty;

    /// <summary>Why <see cref="NetNumberText"/> was refused; empty otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNetNumberError))]
    public partial string NetNumberError { get; private set; } = string.Empty;

    /// <summary>Why <see cref="NetworkName"/> was refused; empty otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNetworkNameError))]
    public partial string NetworkNameError { get; private set; } = string.Empty;

    /// <summary><see langword="true"/> while <see cref="NodeIdError"/> has something to show.</summary>
    public bool HasNodeIdError => NodeIdError.Length > 0;

    /// <summary><see langword="true"/> while <see cref="NodeNameError"/> has something to show.</summary>
    public bool HasNodeNameError => NodeNameError.Length > 0;

    /// <summary><see langword="true"/> while <see cref="NetNumberError"/> has something to show.</summary>
    public bool HasNetNumberError => NetNumberError.Length > 0;

    /// <summary><see langword="true"/> while <see cref="NetworkNameError"/> has something to show.</summary>
    public bool HasNetworkNameError => NetworkNameError.Length > 0;

    internal void Relocalize()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(NodeNameHint));
        OnPropertyChanged(nameof(NetworkNameHint));
        ShowErrors();
    }

    [RelayCommand]
    private void Create()
    {
        _refused = true;
        ShowErrors();
        if (HasNodeIdError || HasNodeNameError || HasNetNumberError || HasNetworkNameError)
        {
            return;
        }

        _create(new DcfOptions(
            (byte)ParseNumber(NodeIdText),
            SelectedBitRate,
            NodeName.Trim(),
            NetNumberText.Trim().Length == 0 ? 0 : ParseNumber(NetNumberText),
            NetworkName.Trim()));
    }

    [RelayCommand]
    private void Cancel() => _cancel();

    partial void OnNodeIdTextChanged(string value) => ShowErrors();

    partial void OnNodeNameChanged(string value) => ShowErrors();

    partial void OnNetNumberTextChanged(string value) => ShowErrors();

    partial void OnNetworkNameChanged(string value) => ShowErrors();

    private void ShowErrors()
    {
        if (!_refused)
        {
            return;
        }

        ValueInputResult nodeId = ValueInput.CheckUnsigned(NodeIdText, 127, allowHexadecimal: true);
        NodeIdError = nodeId is { IsValid: true, Value: not "0" } ? string.Empty : _localizer["Dcf_NodeIdInvalid"];
        NetNumberError = NetNumberText.Trim().Length == 0 || ValueInput.CheckUnsigned(NetNumberText, uint.MaxValue, allowHexadecimal: true).IsValid
            ? string.Empty
            : _localizer["Dcf_NetNumberInvalid"];
        NodeNameError = CheckName(NodeName, DcfFromEds.MaxNodeNameLength);
        NetworkNameError = CheckName(NetworkName, DcfFromEds.MaxNetworkNameLength);
    }

    // The writers refuse control characters; CiA 306 limits the length.
    private string CheckName(string name, int maximum)
    {
        string text = name.Trim();
        return text.Any(char.IsControl) || text.Length > maximum ? _localizer.Format("Dcf_NameInvalid", maximum) : string.Empty;
    }

    // Only for input that ShowErrors accepted.
    private static uint ParseNumber(string text)
        => uint.Parse(ValueInput.CheckUnsigned(text, uint.MaxValue, allowHexadecimal: true).Value!, CultureInfo.InvariantCulture);
}
