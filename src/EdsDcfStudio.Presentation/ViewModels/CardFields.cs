using System.Globalization;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// The editors of one document's overview cards: the entries of <c>[FileInfo]</c>,
/// <c>[DeviceInfo]</c> and, for a DCF, <c>[DeviceComissioning]</c>. They live as long as the document, not as long as the cards that show them,
/// so that an open text box survives a rebuild of those.
/// </summary>
internal sealed class CardFields
{
    private readonly Func<EdsFileInfo> _fileInfo;
    private readonly Func<DeviceInfo> _deviceInfo;
    private readonly FileFieldViewModel[] _file;
    private readonly DeviceFieldViewModel[] _device;
    private readonly DeviceToggleViewModel[] _toggles;
    private readonly SectionFieldViewModel[] _fields;
    private readonly Func<DeviceConfigurationFile?> _configuration;
    private readonly CommissioningFieldViewModel[] _commissioning;

    /// <summary>
    /// How the document's file was read, asked each time the card is rendered: a save gives a new
    /// document its encoding, and the card is not always rebuilt then.
    /// </summary>
    public Func<SourceEncoding?> SourceEncoding { get; init; } = () => null;

    /// <summary>
    /// What a save of the document writes, by its format; asked each time, as a new EDS can become
    /// an XDD. An entry it does not keep is shown and not offered: a text typed into it would be
    /// gone with the save.
    /// </summary>
    public Func<EditRules> Rules { get; }

    public CardFields(Func<EdsFileInfo> fileInfo, Func<DeviceInfo> deviceInfo, Func<DeviceConfigurationFile?> configuration, Func<EditRules> rules, EditHistory history, ILocalizer localizer)
    {
        _fileInfo = fileInfo;
        _deviceInfo = deviceInfo;
        _configuration = configuration;
        Rules = rules;
        History = history;
        bool isConfiguration = configuration() is not null;
        _file = [.. Enum.GetValues<FileField>()
            .Where(f => isConfiguration || f != FileField.LastEds)
            .Select(f => new FileFieldViewModel(this, f, localizer))];
        _device = [.. Enum.GetValues<DeviceField>().Select(f => new DeviceFieldViewModel(this, f, localizer))];
        _toggles = [.. Enum.GetValues<DeviceToggle>().Select(t => new DeviceToggleViewModel(this, t))];
        _commissioning = [.. Enum.GetValues<CommissioningField>().Select(f => new CommissioningFieldViewModel(this, f, localizer))];
        _fields = [.. _file, .. _device, .. _commissioning];
        Manager = new CommissioningToggleViewModel(this);
        BitRate = new ChoiceFieldViewModel(() => CommitOtherEditing(), RaiseEditingChanged, ApplyBitRate, localizer);
        ReloadBitRate();
    }

    public EdsFileInfo FileInfo => _fileInfo();

    public DeviceInfo DeviceInfo => _deviceInfo();

    public EditHistory History { get; }

    /// <summary>The DCF or XDC, whose node is described in <c>[DeviceComissioning]</c>; <see langword="null"/> otherwise.</summary>
    public DeviceConfigurationFile? Configuration => _configuration();

    /// <summary>The editor of an entry of <c>[DeviceComissioning]</c>.</summary>
    public CommissioningFieldViewModel Commissioning(CommissioningField field) => _commissioning[(int)field];

    /// <summary>The switch of <c>CANopenManager</c>.</summary>
    public CommissioningToggleViewModel Manager { get; }

    /// <summary>The bit rate of the node, chosen from a list.</summary>
    public ChoiceFieldViewModel BitRate { get; }

    /// <summary>Applies the text box that is open elsewhere; set by the document.</summary>
    public Func<bool> CommitOtherEditing { get; set; } = () => true;

    /// <summary>Called when a text box opens or closes.</summary>
    public Action? EditingChanged { get; set; }

    public bool IsEditing => _fields.Any(f => f.IsEditing) || BitRate.IsEditing;

    /// <summary>The field to edit, or <see langword="null"/> when the document has none for it or cannot be edited.</summary>
    public FileFieldViewModel? Editable(FileField field)
        => Array.Find(_file, f => f.Field == field && f.CanEdit);

    /// <summary>The editor of an entry of <c>[DeviceInfo]</c>; it only shows the value when the document cannot be edited.</summary>
    public DeviceFieldViewModel Device(DeviceField field) => _device[(int)field];

    /// <summary>The switch of an entry of <c>[DeviceInfo]</c>.</summary>
    public DeviceToggleViewModel Toggle(DeviceToggle toggle) => _toggles[(int)toggle];

    public bool HasTypedText => _fields.Any(f => f.HasTypedText) || BitRate.HasTypedText;

    public bool Commit()
    {
        bool closed = true;
        foreach (SectionFieldViewModel field in _fields)
        {
            closed &= field.Commit();
        }

        closed &= BitRate.Commit();
        return closed;
    }

    public void Cancel()
    {
        foreach (SectionFieldViewModel field in _fields)
        {
            field.Cancel();
        }

        BitRate.Cancel();
    }

    public void Reload()
    {
        foreach (SectionFieldViewModel field in _fields)
        {
            field.Reload();
        }

        foreach (DeviceToggleViewModel toggle in _toggles)
        {
            toggle.Reload();
        }

        Manager.Reload();
        ReloadBitRate();
    }

    public void Relocalize()
    {
        foreach (SectionFieldViewModel field in _fields)
        {
            field.Relocalize();
        }

        BitRate.Relocalize();
    }

    public void RaiseEditingChanged() => EditingChanged?.Invoke();

    // The rates the device says it supports, or all of CiA 306 when it names none, and always the
    // one the node has, whatever it is, so that opening the list changes nothing. A file that states
    // no rate shows none.
    private void ReloadBitRate()
    {
        if (Configuration is not { } configuration)
        {
            BitRate.Reload(null, []);
            return;
        }

        ushort? current = StatedBitRate.Of(configuration.DeviceCommissioning);
        IReadOnlyList<ushort> supported = DcfFromEds.SupportedBitRates(configuration.DeviceInfo.SupportedBaudRates);
        IEnumerable<ushort> offered = supported.Count == 0 ? DcfFromEds.BitRates : supported;
        if (current is { } own)
        {
            offered = offered.Append(own).Distinct().Order();
        }

        BitRate.Reload(current is { } rate ? RateText(rate) : null, History.IsEditable ? offered.Select(r => (RateText(r), r)) : []);
    }

    private static string RateText(ushort rate) => string.Create(CultureInfo.InvariantCulture, $"{rate} kbit/s");

    private void ApplyBitRate(ushort rate)
    {
        DeviceCommissioning node = Configuration!.DeviceCommissioning;
        (ushort old, bool wasAssumed) = (node.Baudrate, node.IsBaudrateAssumed);
        History.Execute(new EditCommand(
            l => l.Format("Edit_Change", "Baudrate", "[DeviceComissioning]"),
            () => StatedBitRate.Set(Configuration!.DeviceCommissioning, rate),
            () => StatedBitRate.Set(Configuration!.DeviceCommissioning, old, wasAssumed)));
    }
}
