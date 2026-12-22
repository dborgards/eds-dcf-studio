using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// The editors of one document's overview cards: the entries of <c>[FileInfo]</c> and
/// <c>[DeviceInfo]</c>. They live as long as the document, not as long as the cards that show them,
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

    /// <summary>
    /// How the document's file was read, asked each time the card is rendered: a save gives a new
    /// document its encoding, and the card is not always rebuilt then.
    /// </summary>
    public Func<SourceEncoding?> SourceEncoding { get; init; } = () => null;

    /// <summary>
    /// Whether the document is written as XML (XDD, XDC). CiA 311 has no place for the description,
    /// the revision and the name of the EDS, so they are shown and not offered for editing there:
    /// a text typed into them would be gone with the save.
    /// </summary>
    public bool IsXml { get; init; }

    public CardFields(Func<EdsFileInfo> fileInfo, Func<DeviceInfo> deviceInfo, bool isConfiguration, EditHistory history, ILocalizer localizer)
    {
        _fileInfo = fileInfo;
        _deviceInfo = deviceInfo;
        History = history;
        _file = [.. Enum.GetValues<FileField>()
            .Where(f => isConfiguration || f != FileField.LastEds)
            .Select(f => new FileFieldViewModel(this, f, localizer))];
        _device = [.. Enum.GetValues<DeviceField>().Select(f => new DeviceFieldViewModel(this, f, localizer))];
        _toggles = [.. Enum.GetValues<DeviceToggle>().Select(t => new DeviceToggleViewModel(this, t))];
        _fields = [.. _file, .. _device];
    }

    public EdsFileInfo FileInfo => _fileInfo();

    public DeviceInfo DeviceInfo => _deviceInfo();

    public EditHistory History { get; }

    /// <summary>Applies the text box that is open elsewhere; set by the document.</summary>
    public Func<bool> CommitOtherEditing { get; set; } = () => true;

    /// <summary>Called when a text box opens or closes.</summary>
    public Action? EditingChanged { get; set; }

    public bool IsEditing => _fields.Any(f => f.IsEditing);

    /// <summary>The field to edit, or <see langword="null"/> when the document has none for it or cannot be edited.</summary>
    public FileFieldViewModel? Editable(FileField field)
        => IsXml && field is FileField.Revision or FileField.Description or FileField.LastEds
            ? null
            : Array.Find(_file, f => f.Field == field && f.CanEdit);

    /// <summary>The editor of an entry of <c>[DeviceInfo]</c>; it only shows the value when the document cannot be edited.</summary>
    public DeviceFieldViewModel Device(DeviceField field) => _device[(int)field];

    /// <summary>The switch of an entry of <c>[DeviceInfo]</c>.</summary>
    public DeviceToggleViewModel Toggle(DeviceToggle toggle) => _toggles[(int)toggle];

    public bool HasTypedText => _fields.Any(f => f.HasTypedText);

    public bool Commit()
    {
        bool closed = true;
        foreach (SectionFieldViewModel field in _fields)
        {
            closed &= field.Commit();
        }

        return closed;
    }

    public void Cancel()
    {
        foreach (SectionFieldViewModel field in _fields)
        {
            field.Cancel();
        }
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
    }

    public void Relocalize()
    {
        foreach (SectionFieldViewModel field in _fields)
        {
            field.Relocalize();
        }
    }

    public void RaiseEditingChanged() => EditingChanged?.Invoke();
}
