using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Templates;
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

/// <summary>
/// The New page: choose a device specification, name the vendor and the product, optionally the
/// order code, create.
/// </summary>
public sealed partial class NewDeviceViewModel : ObservableObject
{
    private readonly Action<DeviceTemplateViewModel, NewDeviceOptions> _create;
    private readonly Action _cancel;
    private readonly ILocalizer _localizer;

    // Whether Create was refused; from then on the message follows what is typed.
    private bool _refused;

    /// <summary>Creates the form with the first device specification chosen.</summary>
    /// <param name="localizer">Translates the template names.</param>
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

    /// <summary>Clears the form. The vendor name is kept: it rarely changes between devices.</summary>
    public void Reset()
    {
        SelectedTemplate = Templates[0];
        ProductName = string.Empty;
        OrderCode = string.Empty;
        _refused = false;
        ShowVendorNameError();
    }

    [RelayCommand]
    private void Create()
    {
        // A list that is being rebuilt can clear the selection for a moment.
        DeviceTemplateViewModel template = SelectedTemplate ?? Templates[0];

        // Without a vendor name the new file would not pass validation.
        _refused = string.IsNullOrWhiteSpace(VendorName);
        ShowVendorNameError();
        if (_refused)
        {
            return;
        }

        _create(template, new NewDeviceOptions(VendorName, ProductName, OrderCode));
    }

    [RelayCommand]
    private void Cancel() => _cancel();

    partial void OnVendorNameChanged(string value) => ShowVendorNameError();

    private void ShowVendorNameError()
        => VendorNameError = _refused && string.IsNullOrWhiteSpace(VendorName) ? _localizer["New_VendorNameRequired"] : string.Empty;

    private void Relocalize(ILocalizer localizer)
    {
        ShowVendorNameError();
        OnPropertyChanged(nameof(ProductNameHint));

        foreach (DeviceTemplateViewModel template in Templates)
        {
            template.Relocalize(localizer);
        }
    }
}
