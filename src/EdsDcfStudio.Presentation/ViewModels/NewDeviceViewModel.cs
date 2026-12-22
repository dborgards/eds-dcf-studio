using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Core.Vendors;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>A device specification a new device can be based on, as offered on the New page.</summary>
public sealed partial class DeviceTemplateViewModel : ObservableObject
{
    public DeviceTemplateViewModel(DeviceTemplate template)
    {
        Template = template;
        Title = string.Empty;
        Text = string.Empty;
    }

    public DeviceTemplate Template { get; }

    /// <summary>What a device has when the form is left as the template fills it.</summary>
    internal DeviceTemplateDefaults Defaults => field ??= Template.ReadDefaults();

    /// <summary>The specification the template follows, e.g. <c>CiA 408</c>. Not translated.</summary>
    public string Specification
        => string.Create(CultureInfo.InvariantCulture, $"CiA {Template.DeviceProfile ?? 301}");

    /// <summary>The kind of device, in the current UI language.</summary>
    [ObservableProperty]
    public partial string Title { get; set; }

    /// <summary>What the template contains, in the current UI language.</summary>
    [ObservableProperty]
    public partial string Text { get; set; }

    internal void Relocalize(ILocalizer localizer)
    {
        Title = localizer[$"Template_{Template.Id}_Title"];
        Text = localizer[$"Template_{Template.Id}_Text"];
    }
}

/// <summary>A bit rate a new device can support.</summary>
public sealed partial class BitRateChoice : ObservableObject
{
    private readonly Action _chosen;

    internal BitRateChoice(ushort bitRate, Action chosen) => (BitRate, _chosen) = (bitRate, chosen);

    /// <summary>The bit rate in kbit/s.</summary>
    public ushort BitRate { get; }

    /// <summary>The bit rate with its unit. Not translated.</summary>
    public string Label => string.Create(CultureInfo.InvariantCulture, $"{BitRate} kbit/s");

    /// <summary>Whether the device supports it.</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    partial void OnIsSelectedChanged(bool value) => _chosen();
}

/// <summary>
/// The New page: choose a device specification, say who makes the device and what it is called,
/// which numbers identify it, which bit rates it supports and how many PDOs it has, create. Only the
/// vendor name has to be filled in; everything else has a value that yields a valid file.
/// </summary>
public sealed partial class NewDeviceViewModel : ObservableObject
{
    private readonly Action<DeviceTemplateViewModel, NewDeviceOptions> _create;
    private readonly Action _cancel;
    private readonly ILocalizer _localizer;

    // Whether Create was refused; from then on the messages follow what is typed.
    private bool _refused;

    // What the user has set stays when another specification is chosen; the rest follows it.
    private bool _filling;
    private bool _bitRatesChosen;
    private bool _rxPdosTyped;
    private bool _txPdosTyped;

    // The vendor name taken from CiA's list, as long as the user has not typed another one.
    private string? _suggestedVendorName;

    /// <summary>Creates the form with the first device specification chosen.</summary>
    /// <param name="localizer">Translates the texts.</param>
    /// <param name="create">Called with the user's choices when they confirm.</param>
    /// <param name="cancel">Called when they back out.</param>
    public NewDeviceViewModel(ILocalizer localizer, Action<DeviceTemplateViewModel, NewDeviceOptions> create, Action cancel)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(create);
        ArgumentNullException.ThrowIfNull(cancel);

        _localizer = localizer;
        _create = create;
        _cancel = cancel;

        Templates = [.. DeviceTemplates.All.Select(t => new DeviceTemplateViewModel(t))];
        BitRates = [.. DcfFromEds.BitRates.Select(r => new BitRateChoice(r, OnBitRateChosen))];
        SelectedTemplate = Templates[0];

        Relocalize(localizer);
        localizer.LanguageChanged += (_, _) => Relocalize(localizer);
    }

    /// <summary>The generic device first, then the device profiles.</summary>
    public IReadOnlyList<DeviceTemplateViewModel> Templates { get; }

    [ObservableProperty]
    public partial DeviceTemplateViewModel SelectedTemplate { get; set; }

    [ObservableProperty]
    public partial string VendorName { get; set; } = string.Empty;

    /// <summary>Why <see cref="VendorName"/> was refused; empty otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasVendorNameError))]
    public partial string VendorNameError { get; private set; } = string.Empty;

    /// <summary><see langword="true"/> while <see cref="VendorNameError"/> has something to show.</summary>
    public bool HasVendorNameError => VendorNameError.Length > 0;

    [ObservableProperty]
    public partial string ProductName { get; set; } = string.Empty;

    /// <summary>The product's order code; may stay empty.</summary>
    [ObservableProperty]
    public partial string OrderCode { get; set; } = string.Empty;

    /// <summary>What happens when <see cref="ProductName"/> is left empty.</summary>
    public string ProductNameHint => _localizer.Format("New_ProductNameHint", NewDeviceOptions.DefaultProductName);

    /// <summary>The vendor-ID as typed, decimal or <c>0x</c> hexadecimal; may stay empty.</summary>
    [ObservableProperty]
    public partial string VendorNumberText { get; set; } = string.Empty;

    /// <summary>The product code as typed, decimal or <c>0x</c> hexadecimal; may stay empty.</summary>
    [ObservableProperty]
    public partial string ProductNumberText { get; set; } = string.Empty;

    /// <summary>The revision number as typed, decimal or <c>0x</c> hexadecimal; may stay empty.</summary>
    [ObservableProperty]
    public partial string RevisionNumberText { get; set; } = string.Empty;

    /// <summary>Who holds the vendor-ID according to CiA's list; empty for an ID that is not in it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasVendorHolder))]
    public partial string VendorHolder { get; private set; } = string.Empty;

    /// <summary><see langword="true"/> while <see cref="VendorHolder"/> has something to show.</summary>
    public bool HasVendorHolder => VendorHolder.Length > 0;

    /// <summary>Why <see cref="VendorNumberText"/> was refused; empty otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasVendorNumberError))]
    public partial string VendorNumberError { get; private set; } = string.Empty;

    /// <summary>Why <see cref="ProductNumberText"/> was refused; empty otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProductNumberError))]
    public partial string ProductNumberError { get; private set; } = string.Empty;

    /// <summary>Why <see cref="RevisionNumberText"/> was refused; empty otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRevisionNumberError))]
    public partial string RevisionNumberError { get; private set; } = string.Empty;

    /// <summary><see langword="true"/> while <see cref="VendorNumberError"/> has something to show.</summary>
    public bool HasVendorNumberError => VendorNumberError.Length > 0;

    /// <summary><see langword="true"/> while <see cref="ProductNumberError"/> has something to show.</summary>
    public bool HasProductNumberError => ProductNumberError.Length > 0;

    /// <summary><see langword="true"/> while <see cref="RevisionNumberError"/> has something to show.</summary>
    public bool HasRevisionNumberError => RevisionNumberError.Length > 0;

    /// <summary>The bit rates of CiA 306, ascending.</summary>
    public IReadOnlyList<BitRateChoice> BitRates { get; }

    /// <summary>What is wrong with the choice of <see cref="BitRates"/>; empty otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBitRatesError))]
    public partial string BitRatesError { get; private set; } = string.Empty;

    /// <summary><see langword="true"/> while <see cref="BitRatesError"/> has something to show.</summary>
    public bool HasBitRatesError => BitRatesError.Length > 0;

    /// <summary>The number of RPDOs as typed.</summary>
    [ObservableProperty]
    public partial string RxPdosText { get; set; } = string.Empty;

    /// <summary>The number of TPDOs as typed.</summary>
    [ObservableProperty]
    public partial string TxPdosText { get; set; } = string.Empty;

    /// <summary>Why <see cref="RxPdosText"/> was refused; empty otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRxPdosError))]
    public partial string RxPdosError { get; private set; } = string.Empty;

    /// <summary>Why <see cref="TxPdosText"/> was refused; empty otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTxPdosError))]
    public partial string TxPdosError { get; private set; } = string.Empty;

    /// <summary><see langword="true"/> while <see cref="RxPdosError"/> has something to show.</summary>
    public bool HasRxPdosError => RxPdosError.Length > 0;

    /// <summary><see langword="true"/> while <see cref="TxPdosError"/> has something to show.</summary>
    public bool HasTxPdosError => TxPdosError.Length > 0;

    private DeviceTemplateDefaults Defaults => (SelectedTemplate ?? Templates[0]).Defaults;

    /// <summary>
    /// Clears the form. The vendor name and the vendor-ID are kept: they rarely change between
    /// devices.
    /// </summary>
    public void Reset()
    {
        _refused = false;
        _bitRatesChosen = _rxPdosTyped = _txPdosTyped = false;
        SelectedTemplate = Templates[0];
        FollowTemplate();
        ProductName = string.Empty;
        OrderCode = string.Empty;
        ProductNumberText = string.Empty;
        RevisionNumberText = string.Empty;
        ShowErrors();
    }

    [RelayCommand]
    private void Create()
    {
        // A list that is being rebuilt can clear the selection for a moment.
        DeviceTemplateViewModel template = SelectedTemplate ?? Templates[0];

        _refused = true;
        ShowErrors();
        if (HasVendorNameError || HasVendorNumberError || HasProductNumberError || HasRevisionNumberError
            || HasBitRatesError || HasRxPdosError || HasTxPdosError)
        {
            return;
        }

        _refused = false;
        _create(template, new NewDeviceOptions(VendorName, ProductName, OrderCode)
        {
            VendorNumber = Number(VendorNumberText)!.Value,
            ProductNumber = Number(ProductNumberText)!.Value,
            RevisionNumber = Number(RevisionNumberText)!.Value,
            BitRates = [.. BitRates.Where(r => r.IsSelected).Select(r => r.BitRate)],
            RxPdos = PdoCount(RxPdosText, Defaults.RxPdos),
            TxPdos = PdoCount(TxPdosText, Defaults.TxPdos),
        });
    }

    [RelayCommand]
    private void Cancel() => _cancel();

    partial void OnSelectedTemplateChanged(DeviceTemplateViewModel value)
    {
        if (value is not null)
        {
            FollowTemplate();
            ShowErrors();
        }
    }

    partial void OnVendorNameChanged(string value)
    {
        ShowErrors();
        ShowVendorHolder();
    }

    partial void OnVendorNumberTextChanged(string value)
    {
        SuggestVendorName();
        ShowErrors();
        ShowVendorHolder();
    }

    partial void OnProductNumberTextChanged(string value) => ShowErrors();

    partial void OnRevisionNumberTextChanged(string value) => ShowErrors();

    partial void OnRxPdosTextChanged(string value)
    {
        _rxPdosTyped |= !_filling;
        ShowErrors();
    }

    partial void OnTxPdosTextChanged(string value)
    {
        _txPdosTyped |= !_filling;
        ShowErrors();
    }

    private void OnBitRateChosen()
    {
        _bitRatesChosen |= !_filling;
        ShowErrors();
    }

    private void FollowTemplate()
    {
        _filling = true;
        if (!_bitRatesChosen)
        {
            foreach (BitRateChoice choice in BitRates)
            {
                choice.IsSelected = Defaults.BitRates.Contains(choice.BitRate);
            }
        }

        if (!_rxPdosTyped)
        {
            RxPdosText = Defaults.RxPdos.ToString(CultureInfo.InvariantCulture);
        }

        if (!_txPdosTyped)
        {
            TxPdosText = Defaults.TxPdos.ToString(CultureInfo.InvariantCulture);
        }

        _filling = false;
    }

    // CiA's list knows the holder of an ID: fill the name in where the user has not stated one.
    private void SuggestVendorName()
    {
        if (VendorName.Trim().Length > 0 && VendorName != _suggestedVendorName)
        {
            return;
        }

        IReadOnlyList<VendorEntry> holders = Holders();
        _suggestedVendorName = holders.Count == 1 ? holders[0].Company : null;
        VendorName = _suggestedVendorName ?? string.Empty;
    }

    private void ShowVendorHolder()
    {
        IReadOnlyList<VendorEntry> holders = Holders();
        string key = VendorName.Trim().Length == 0 || VendorDirectory.NameFits(VendorName, holders) ? "New_VendorHolder" : "New_VendorHolderDiffers";
        VendorHolder = holders.Count == 0 ? string.Empty : _localizer.Format(key, string.Join(" / ", holders.Select(h => h.Company).Distinct()));
    }

    private IReadOnlyList<VendorEntry> Holders()
        => Number(VendorNumberText) is > 0 and var id ? VendorDirectory.Bundled.Find(id) : [];

    private void ShowErrors()
    {
        // Without a vendor name the new file would not pass validation.
        VendorNameError = _refused && string.IsNullOrWhiteSpace(VendorName) ? _localizer["New_VendorNameRequired"] : string.Empty;
        VendorNumberError = NumberError(VendorNumberText);
        ProductNumberError = NumberError(ProductNumberText);
        RevisionNumberError = NumberError(RevisionNumberText);
        BitRatesError = _refused && !BitRates.Any(r => r.IsSelected) ? _localizer["New_BitRatesRequired"] : string.Empty;
        RxPdosError = PdoCountError(RxPdosText, Defaults.RxPdos);
        TxPdosError = PdoCountError(TxPdosText, Defaults.TxPdos);
    }

    private string NumberError(string text)
        => _refused && Number(text) is null ? _localizer.Format("Edit_Error_UnsignedHex", $"0 … {uint.MaxValue}") : string.Empty;

    private string PdoCountError(string text, int minimum)
        => _refused && PdoCount(text, minimum) is null ? _localizer.Format("New_PdoCountInvalid", minimum, PdoParameters.MaxPerDirection) : string.Empty;

    // 0 for an empty text, null for one that is no UNSIGNED32.
    private static uint? Number(string text)
        => text.Trim().Length == 0 ? 0 : Unsigned(text, uint.MaxValue, allowHexadecimal: true);

    // The objects a profile requires can use the PDOs of the template, so there are never fewer.
    private static int? PdoCount(string text, int minimum)
        => Unsigned(text, PdoParameters.MaxPerDirection, allowHexadecimal: false) is { } count && count >= minimum ? (int)count : null;

    private static uint? Unsigned(string text, uint maximum, bool allowHexadecimal)
        => ValueInput.CheckUnsigned(text, maximum, allowHexadecimal) is { IsValid: true, Value: { } value }
            ? uint.Parse(value, CultureInfo.InvariantCulture)
            : null;

    private void Relocalize(ILocalizer localizer)
    {
        ShowErrors();
        ShowVendorHolder();
        OnPropertyChanged(nameof(ProductNameHint));

        foreach (DeviceTemplateViewModel template in Templates)
        {
            template.Relocalize(localizer);
        }
    }
}
