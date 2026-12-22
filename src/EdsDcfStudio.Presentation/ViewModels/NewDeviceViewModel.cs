using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfNet.Models;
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

    /// <summary>An existing EDS as the starting point.</summary>
    /// <param name="template">The copy of the EDS.</param>
    /// <param name="fileName">Its file name, which the card shows.</param>
    /// <param name="identity">What it says about its vendor and product.</param>
    internal DeviceTemplateViewModel(DeviceTemplate template, string fileName, DeviceInfo identity)
        : this(template)
    {
        Identity = identity;
        FileName = fileName;
        Title = string.IsNullOrWhiteSpace(identity.ProductName) ? fileName : identity.ProductName;
        Text = fileName;
    }

    /// <summary>What an existing device says about itself; <see langword="null"/> for a template of the application.</summary>
    internal DeviceInfo? Identity { get; }

    /// <summary>The file name of an existing device; <see langword="null"/> for a template of the application.</summary>
    public string? FileName { get; }

    public DeviceTemplate Template { get; }

    /// <summary>What a device has when the form is left as the template fills it.</summary>
    internal DeviceTemplateDefaults Defaults => field ??= Template.ReadDefaults();

    /// <summary>The specification the template follows, e.g. <c>CiA 408</c>; <c>EDS</c> for an existing device. Not translated.</summary>
    public string Specification
        => Identity is not null ? "EDS" : string.Create(CultureInfo.InvariantCulture, $"CiA {Template.DeviceProfile ?? 301}");

    /// <summary>The kind of device, in the current UI language.</summary>
    [ObservableProperty]
    public partial string Title { get; set; }

    /// <summary>What the template contains, in the current UI language.</summary>
    [ObservableProperty]
    public partial string Text { get; set; }

    /// <summary>What a screen reader says for the row.</summary>
    public override string ToString() => SpokenText.Join(Specification, Title, Text);

    internal void Relocalize(ILocalizer localizer)
    {
        if (Identity is not null)
        {
            return; // Its texts are those of its file.
        }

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
    private readonly Func<Task>? _chooseSource;
    private readonly ILocalizer _localizer;

    // Whether Create was refused; from then on the messages follow what is typed.
    private bool _refused;

    // What the user has set stays when another specification is chosen; the rest follows it.
    private bool _filling;
    private bool _bitRatesChosen;
    private bool _rxPdosTyped;
    private bool _txPdosTyped;
    private bool _vendorNameTyped;
    private bool _vendorNumberTyped;

    // What the existing device in front filled into the text boxes.
    private DeviceInfo? _filledFrom;

    // The vendor name taken from CiA's list, as long as the user has not typed another one.
    private string? _suggestedVendorName;

    /// <summary>Creates the form with the first device specification chosen.</summary>
    /// <param name="localizer">Translates the texts.</param>
    /// <param name="create">Called with the user's choices when they confirm.</param>
    /// <param name="cancel">Called when they back out.</param>
    /// <param name="chooseSource">
    /// Asks for an existing device to start from and hands it to <see cref="UseSource"/>, or says in
    /// <see cref="RefuseSource"/> why it cannot be used.
    /// </param>
    public NewDeviceViewModel(ILocalizer localizer, Action<DeviceTemplateViewModel, NewDeviceOptions> create, Action cancel, Func<Task>? chooseSource = null)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(create);
        ArgumentNullException.ThrowIfNull(cancel);

        _localizer = localizer;
        _create = create;
        _cancel = cancel;
        _chooseSource = chooseSource;

        Templates = [.. DeviceTemplates.All.Select(t => new DeviceTemplateViewModel(t))];
        BitRates = [.. DcfFromEds.BitRates.Select(r => new BitRateChoice(r, OnBitRateChosen))];
        SelectedTemplate = Templates[0];

        Relocalize(localizer);
        localizer.LanguageChanged += (_, _) => Relocalize(localizer);
    }

    /// <summary>The generic device first, then the device profiles, then the existing device that was chosen, if any.</summary>
    public ObservableCollection<DeviceTemplateViewModel> Templates { get; }

    /// <summary>Why the file chosen as an existing device cannot be used; empty otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSourceError))]
    public partial string SourceError { get; private set; } = string.Empty;

    /// <summary><see langword="true"/> while <see cref="SourceError"/> has something to show.</summary>
    public bool HasSourceError => SourceError.Length > 0;

    // The recipe of SourceError.
    private Func<ILocalizer, string>? _sourceError;

    /// <summary>Whose identity the form was filled with; empty while a template of the application is chosen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSourceHint))]
    public partial string SourceHint { get; private set; } = string.Empty;

    /// <summary><see langword="true"/> while <see cref="SourceHint"/> has something to show.</summary>
    public bool HasSourceHint => SourceHint.Length > 0;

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
        _bitRatesChosen = _rxPdosTyped = _txPdosTyped = _vendorNameTyped = _vendorNumberTyped = false;
        SelectedTemplate = Templates[0];
        RemoveSource();
        SetSourceError(null);
        FollowTemplate();
        ProductName = string.Empty;
        OrderCode = string.Empty;
        ProductNumberText = string.Empty;
        RevisionNumberText = string.Empty;
        ShowErrors();
    }

    /// <summary>
    /// Offers an existing device beside the templates and chooses it. Its identity fills the form,
    /// where the user has not typed anything else.
    /// </summary>
    /// <param name="template">The copy of the EDS.</param>
    /// <param name="fileName">Its file name.</param>
    /// <param name="identity">What it says about its vendor and product.</param>
    public void UseSource(DeviceTemplate template, string fileName, DeviceInfo identity)
    {
        SetSourceError(null);
        DeviceTemplateViewModel source = new(template, fileName, identity);

        // Chosen before the one it replaces goes, so that the list always has a selection.
        Templates.Add(source);
        SelectedTemplate = source;
        RemoveSource(except: source);
    }

    /// <summary>Says why a file cannot be the starting point of a new device.</summary>
    /// <param name="reason">The recipe of the message.</param>
    public void RefuseSource(Func<ILocalizer, string> reason) => SetSourceError(reason);

    [RelayCommand]
    private Task ChooseSourceAsync() => _chooseSource?.Invoke() ?? Task.CompletedTask;

    private void RemoveSource(DeviceTemplateViewModel? except = null)
    {
        foreach (DeviceTemplateViewModel old in Templates.Where(t => t.Identity is not null && !ReferenceEquals(t, except)).ToList())
        {
            Templates.Remove(old);
        }
    }

    private void SetSourceError(Func<ILocalizer, string>? reason)
    {
        _sourceError = reason;
        SourceError = reason?.Invoke(_localizer) ?? string.Empty;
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
        // A name the list suggests for a typed number counts as typed, so that both stay together.
        _vendorNameTyped |= !_filling;
        ShowErrors();
        ShowVendorHolder();
    }

    partial void OnVendorNumberTextChanged(string value)
    {
        _vendorNumberTyped |= !_filling;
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
        FollowIdentity(SelectedTemplate?.Identity);
        ShowSourceHint();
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

    // An existing device brings its identity along; choosing another starting point takes away what
    // it brought and the user has not changed. Vendor name and number stay in that case.
    private void FollowIdentity(DeviceInfo? identity)
    {
        DeviceInfo? before = _filledFrom;
        if (ReferenceEquals(identity, before))
        {
            return;
        }

        _filledFrom = identity;

        // Vendor name and number are kept from one device to the next, so a filled field does not
        // mean that the user typed it for this one. The name first: the number would suggest one
        // from the list for an empty field.
        if (identity is not null)
        {
            if (!_vendorNameTyped)
            {
                _suggestedVendorName = null; // The file's name is none, even where it is the same.
            }

            VendorName = Follow(_vendorNameTyped ? VendorName : string.Empty, before?.VendorName, identity.VendorName);
            VendorNumberText = Follow(_vendorNumberTyped ? VendorNumberText : string.Empty, NumberText(before?.VendorNumber), NumberText(identity.VendorNumber));
        }

        ProductName = Follow(ProductName, before?.ProductName, identity?.ProductName);
        OrderCode = Follow(OrderCode, before?.OrderCode, identity?.OrderCode);
        ProductNumberText = Follow(ProductNumberText, NumberText(before?.ProductNumber), NumberText(identity?.ProductNumber));
        RevisionNumberText = Follow(RevisionNumberText, NumberText(before?.RevisionNumber), NumberText(identity?.RevisionNumber));

        static string Follow(string typed, string? old, string? now) => typed.Trim().Length == 0 || typed == old ? now ?? string.Empty : typed;

        static string? NumberText(uint? number) => number is { } value ? string.Create(CultureInfo.InvariantCulture, $"0x{value:X8}") : null;
    }

    private void ShowSourceHint()
        => SourceHint = SelectedTemplate?.FileName is { } fileName ? _localizer.Format("New_SourceHint", fileName) : string.Empty;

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
        => _refused && PdoCount(text, minimum) is null ? _localizer.Format("New_PdoCountInvalid", minimum, Math.Max(minimum, PdoParameters.MaxPerDirection)) : string.Empty;

    // 0 for an empty text, null for one that is no UNSIGNED32.
    private static uint? Number(string text)
        => text.Trim().Length == 0 ? 0 : Unsigned(text, uint.MaxValue, allowHexadecimal: true);

    // The objects a profile requires can use the PDOs of the template, so there are never fewer.
    private static int? PdoCount(string text, int minimum)
        => Unsigned(text, (uint)Math.Max(minimum, PdoParameters.MaxPerDirection), allowHexadecimal: false) is { } count && count >= minimum ? (int)count : null;

    private static uint? Unsigned(string text, uint maximum, bool allowHexadecimal)
        => ValueInput.CheckUnsigned(text, maximum, allowHexadecimal) is { IsValid: true, Value: { } value }
            ? uint.Parse(value, CultureInfo.InvariantCulture)
            : null;

    private void Relocalize(ILocalizer localizer)
    {
        ShowErrors();
        ShowVendorHolder();
        ShowSourceHint();
        SetSourceError(_sourceError);
        OnPropertyChanged(nameof(ProductNameHint));

        foreach (DeviceTemplateViewModel template in Templates)
        {
            template.Relocalize(localizer);
        }
    }
}
