using System.Globalization;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// The entries of <c>[FileInfo]</c> that the user maintains. The others follow from the file
/// itself (name, dates) or describe its format (<c>EDSVersion</c>).
/// </summary>
public enum FileField
{
    /// <summary><c>FileVersion</c>: a number from 0 to 255.</summary>
    Version,

    /// <summary><c>FileRevision</c>: a number from 0 to 255.</summary>
    Revision,

    /// <summary><c>Description</c>.</summary>
    Description,

    /// <summary><c>CreatedBy</c>.</summary>
    CreatedBy,

    /// <summary><c>ModifiedBy</c>.</summary>
    ModifiedBy,

    /// <summary><c>LastEDS</c>, which only a configuration has.</summary>
    LastEds,
}

/// <summary>One entry of <c>[FileInfo]</c> as the file card of the overview edits it.</summary>
public sealed class FileFieldViewModel : EditableFieldViewModel
{
    private readonly FileFields _owner;

    internal FileFieldViewModel(FileFields owner, FileField field, ILocalizer localizer)
        : base(localizer)
    {
        _owner = owner;
        Field = field;
        Reload();
    }

    /// <summary>Which entry this is.</summary>
    public FileField Field { get; }

    /// <summary>The key as the file writes it, a protocol term that is never translated.</summary>
    public string Keyword => Field switch
    {
        FileField.Version => "FileVersion",
        FileField.Revision => "FileRevision",
        FileField.LastEds => "LastEDS",
        _ => Field.ToString(),
    };

    /// <summary><see langword="true"/> for an entry that is prose rather than a number or a file name.</summary>
    public bool IsFreeText => Field is FileField.Description or FileField.CreatedBy or FileField.ModifiedBy;

    private bool IsNumber => Field is FileField.Version or FileField.Revision;

    internal void Reload()
    {
        EdsFileInfo info = _owner.Info;
        Text = Field switch
        {
            FileField.Version => info.FileVersion.ToString(CultureInfo.InvariantCulture),
            FileField.Revision => info.FileRevision.ToString(CultureInfo.InvariantCulture),
            FileField.Description => info.Description,
            FileField.CreatedBy => info.CreatedBy,
            FileField.ModifiedBy => info.ModifiedBy,
            _ => info.LastEds,
        };
        CanEdit = _owner.History.IsEditable;
        if (!CanEdit)
        {
            Cancel();
        }
    }

    private protected override bool CommitOtherEditors() => _owner.CommitOtherEditing();

    private protected override Func<ILocalizer, string>? Check(string input, out string? value)
    {
        ValueInputResult result = IsNumber ? ValueInput.CheckFileNumber(input) : ValueInput.Check(input, null);
        value = result.Value;
        if (result.IsValid)
        {
            return null;
        }

        return IsNumber ? l => l["Edit_Error_FileNumber"] : l => l["Edit_Error_SingleLine"];
    }

    // A number is compared as a number: "01" is the version 1 the file has.
    private protected override bool IsChange(string? value)
        => IsNumber
            ? byte.Parse(value!, CultureInfo.InvariantCulture) != byte.Parse(Text!, CultureInfo.InvariantCulture)
            : base.IsChange(value);

    private protected override void Apply(string? value)
    {
        EdsFileInfo info = _owner.Info;
        Action apply;
        Action revert;
        switch (Field)
        {
            case FileField.Version:
                byte version = info.FileVersion, newVersion = byte.Parse(value!, CultureInfo.InvariantCulture);
                (apply, revert) = (() => _owner.Info.FileVersion = newVersion, () => _owner.Info.FileVersion = version);
                break;
            case FileField.Revision:
                byte revision = info.FileRevision, newRevision = byte.Parse(value!, CultureInfo.InvariantCulture);
                (apply, revert) = (() => _owner.Info.FileRevision = newRevision, () => _owner.Info.FileRevision = revision);
                break;
            case FileField.Description:
                string description = info.Description;
                (apply, revert) = (() => _owner.Info.Description = value ?? string.Empty, () => _owner.Info.Description = description);
                break;
            case FileField.CreatedBy:
                string createdBy = info.CreatedBy;
                (apply, revert) = (() => _owner.Info.CreatedBy = value ?? string.Empty, () => _owner.Info.CreatedBy = createdBy);
                break;
            case FileField.ModifiedBy:
                string modifiedBy = info.ModifiedBy;
                (apply, revert) = (() => _owner.Info.ModifiedBy = value ?? string.Empty, () => _owner.Info.ModifiedBy = modifiedBy);
                break;
            default:
                string? lastEds = info.LastEds;
                (apply, revert) = (() => _owner.Info.LastEds = value ?? string.Empty, () => _owner.Info.LastEds = lastEds);
                break;
        }

        string keyword = Keyword;
        _owner.History.Execute(new EditCommand(l => l.Format("Edit_Change", keyword, "[FileInfo]"), apply, revert));
    }

    private protected override void OnEditingChanged() => _owner.RaiseEditingChanged();
}

/// <summary>
/// The editable entries of one document's <c>[FileInfo]</c>. They live as long as the document,
/// not as long as the cards that show them, so that an open text box survives a rebuild of those.
/// </summary>
internal sealed class FileFields
{
    private readonly Func<EdsFileInfo> _info;
    private readonly FileFieldViewModel[] _fields;

    public FileFields(Func<EdsFileInfo> info, bool isConfiguration, EditHistory history, ILocalizer localizer)
    {
        _info = info;
        History = history;
        _fields = [.. Enum.GetValues<FileField>()
            .Where(f => isConfiguration || f != FileField.LastEds)
            .Select(f => new FileFieldViewModel(this, f, localizer))];
    }

    public EdsFileInfo Info => _info();

    public EditHistory History { get; }

    /// <summary>Applies the text box that is open elsewhere; set by the document.</summary>
    public Func<bool> CommitOtherEditing { get; set; } = () => true;

    /// <summary>Called when a text box opens or closes.</summary>
    public Action? EditingChanged { get; set; }

    public bool IsEditing => _fields.Any(f => f.IsEditing);

    /// <summary>The field to edit, or <see langword="null"/> when the document has none for it or cannot be edited.</summary>
    public FileFieldViewModel? Editable(FileField field) => Array.Find(_fields, f => f.Field == field && f.CanEdit);

    public bool Commit()
    {
        bool closed = true;
        foreach (FileFieldViewModel field in _fields)
        {
            closed &= field.Commit();
        }

        return closed;
    }

    public void Cancel()
    {
        foreach (FileFieldViewModel field in _fields)
        {
            field.Cancel();
        }
    }

    public void Reload()
    {
        foreach (FileFieldViewModel field in _fields)
        {
            field.Reload();
        }
    }

    public void Relocalize()
    {
        foreach (FileFieldViewModel field in _fields)
        {
            field.Relocalize();
        }
    }

    public void RaiseEditingChanged() => EditingChanged?.Invoke();
}
