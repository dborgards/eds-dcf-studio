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
public sealed class FileFieldViewModel : SectionFieldViewModel
{
    internal FileFieldViewModel(CardFields owner, FileField field, ILocalizer localizer)
        : base(owner, localizer)
    {
        Field = field;
        Reload();
    }

    /// <summary>Which entry this is.</summary>
    public FileField Field { get; }

    /// <inheritdoc/>
    public override string Keyword => Field switch
    {
        FileField.Version => "FileVersion",
        FileField.Revision => "FileRevision",
        FileField.LastEds => "LastEDS",
        _ => Field.ToString(),
    };

    /// <summary><see langword="true"/> for an entry that is prose rather than a number or a file name.</summary>
    public override bool IsFreeText => Field is FileField.Description or FileField.CreatedBy or FileField.ModifiedBy;

    private bool IsNumber => Field is FileField.Version or FileField.Revision;

    private protected override string SectionName => "[FileInfo]";

    private protected override string? Read()
    {
        EdsFileInfo info = Owner.FileInfo;
        return Field switch
        {
            FileField.Version => info.FileVersion.ToString(CultureInfo.InvariantCulture),
            FileField.Revision => info.FileRevision.ToString(CultureInfo.InvariantCulture),
            FileField.Description => info.Description,
            FileField.CreatedBy => info.CreatedBy,
            FileField.ModifiedBy => info.ModifiedBy,
            _ => info.LastEds,
        };
    }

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

    private protected override (Action Apply, Action Revert) Change(string? value)
    {
        EdsFileInfo info = Owner.FileInfo;
        switch (Field)
        {
            case FileField.Version:
                byte version = info.FileVersion, newVersion = byte.Parse(value!, CultureInfo.InvariantCulture);
                return (() => Owner.FileInfo.FileVersion = newVersion, () => Owner.FileInfo.FileVersion = version);
            case FileField.Revision:
                byte revision = info.FileRevision, newRevision = byte.Parse(value!, CultureInfo.InvariantCulture);
                return (() => Owner.FileInfo.FileRevision = newRevision, () => Owner.FileInfo.FileRevision = revision);
            case FileField.Description:
                string description = info.Description;
                return (() => Owner.FileInfo.Description = value ?? string.Empty, () => Owner.FileInfo.Description = description);
            case FileField.CreatedBy:
                string createdBy = info.CreatedBy;
                return (() => Owner.FileInfo.CreatedBy = value ?? string.Empty, () => Owner.FileInfo.CreatedBy = createdBy);
            case FileField.ModifiedBy:
                string modifiedBy = info.ModifiedBy;
                return (() => Owner.FileInfo.ModifiedBy = value ?? string.Empty, () => Owner.FileInfo.ModifiedBy = modifiedBy);
            default:
                string? lastEds = info.LastEds;
                return (() => Owner.FileInfo.LastEds = value ?? string.Empty, () => Owner.FileInfo.LastEds = lastEds);
        }
    }
}
