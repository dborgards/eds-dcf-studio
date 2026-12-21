using CommunityToolkit.Mvvm.ComponentModel;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// One card of the file overview: a section of the file with its rows. It keeps the recipes of
/// its texts, so it can be rendered again when the language changes.
/// </summary>
public sealed partial class FileSectionViewModel : ObservableObject
{
    private readonly Func<ILocalizer, string> _title;

    /// <summary>Creates the card and renders its texts in the localizer's language.</summary>
    public FileSectionViewModel(string id, Func<ILocalizer, string> title, string? keyword, IReadOnlyList<FileRowViewModel> rows, ILocalizer localizer)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(localizer);

        Id = id;
        Keyword = keyword;
        Rows = rows;
        _title = title;
        Title = title(localizer);
        foreach (FileRowViewModel row in rows)
        {
            row.Relocalize(localizer);
        }
    }

    /// <summary>Stable identifier of the section (<c>File</c>, <c>Comments</c>, <c>Unknown:[Name]</c>).</summary>
    public string Id { get; }

    /// <summary>The heading in the current UI language.</summary>
    [ObservableProperty]
    public partial string Title { get; set; }

    /// <summary>The section's name as the file format writes it, or <see langword="null"/>.</summary>
    public string? Keyword { get; }

    /// <summary>The rows; never empty.</summary>
    public IReadOnlyList<FileRowViewModel> Rows { get; }

    internal void Relocalize(ILocalizer localizer)
    {
        Title = _title(localizer);
        foreach (FileRowViewModel row in Rows)
        {
            row.Relocalize(localizer);
        }
    }
}

/// <summary>A label and its value, or its chips, in a <see cref="FileSectionViewModel"/>.</summary>
public sealed partial class FileRowViewModel : ObservableObject
{
    private readonly Func<ILocalizer, string> _label;
    private readonly Func<ILocalizer, string>? _value;
    private readonly Func<ILocalizer, IReadOnlyList<string>>? _chips;
    private bool _hidesWhenEmpty;

    private FileRowViewModel(
        Func<ILocalizer, string> label,
        bool isKeyword,
        Func<ILocalizer, string>? value,
        Func<ILocalizer, IReadOnlyList<string>>? chips,
        bool isProtocolValue)
    {
        _label = label;
        _value = value;
        _chips = chips;
        IsKeyword = isKeyword;
        IsProtocolValue = isProtocolValue;
        Label = string.Empty;
        Value = string.Empty;
        Chips = [];
    }

    /// <summary>A row with a translated label.</summary>
    public static FileRowViewModel Text(string labelKey, Func<ILocalizer, string> value, bool isProtocolValue = false)
        => new(l => l[labelKey], false, value, null, isProtocolValue);

    /// <summary>A row whose label is a keyword of the file format, shown as it is.</summary>
    public static FileRowViewModel Keyword(string keyword, Func<ILocalizer, string> value, bool isProtocolValue = true)
        => new(_ => keyword, true, value, null, isProtocolValue);

    /// <summary>A row with a translated label and a list of chips.</summary>
    public static FileRowViewModel Chip(string labelKey, Func<ILocalizer, IReadOnlyList<string>> chips)
        => new(l => l[labelKey], false, null, chips, true);

    /// <summary>A row with a translated label and a fixed value.</summary>
    public static FileRowViewModel Text(string labelKey, string value, bool isProtocolValue = false)
        => Text(labelKey, _ => value, isProtocolValue);

    /// <summary>
    /// A row with a translated label whose value is read whenever the row is rendered, and that
    /// is hidden while the value is empty: a save can bring the value without the card being rebuilt.
    /// </summary>
    public static FileRowViewModel Optional(string labelKey, Func<ILocalizer, string?> value, ILocalizer localizer, bool isProtocolValue = false)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(localizer);
        FileRowViewModel row = Text(labelKey, l => value(l) ?? string.Empty, isProtocolValue);
        row._hidesWhenEmpty = true;
        row.IsVisible = !string.IsNullOrWhiteSpace(value(localizer));
        return row;
    }

    /// <summary>A row with a translated label whose value can be edited in place.</summary>
    public static FileRowViewModel Edit(string labelKey, SectionFieldViewModel field, bool isProtocolValue = false)
    {
        ArgumentNullException.ThrowIfNull(field);
        FileRowViewModel row = Text(labelKey, _ => field.Text ?? string.Empty, isProtocolValue);
        row.Field = field;
        return row;
    }

    /// <summary>A row labelled with the keyword of its entry whose value can be edited in place.</summary>
    public static FileRowViewModel EditKeyword(SectionFieldViewModel field)
    {
        ArgumentNullException.ThrowIfNull(field);
        FileRowViewModel row = Keyword(field.Keyword, _ => field.Text ?? string.Empty);
        row.Field = field;
        return row;
    }

    /// <summary>A row whose label and value are both taken from the file.</summary>
    public static FileRowViewModel Raw(string label, string value) => Keyword(label, _ => value);

    /// <summary>A keyword row with a fixed value.</summary>
    public static FileRowViewModel Keyword(string keyword, string value, bool isProtocolValue = true)
        => Keyword(keyword, _ => value, isProtocolValue);

    /// <summary><see langword="true"/> when <see cref="Label"/> is a keyword of the file format.</summary>
    public bool IsKeyword { get; }

    /// <summary><see langword="true"/> when the value is a protocol value, shown in the monospaced face.</summary>
    public bool IsProtocolValue { get; }

    [ObservableProperty]
    public partial string Label { get; set; }

    [ObservableProperty]
    public partial string Value { get; set; }

    /// <summary>Chips shown instead of a value, or empty.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> Chips { get; set; }

    /// <summary><see langword="true"/> when <see cref="Chips"/> are shown rather than <see cref="Value"/>.</summary>
    public bool HasChips => _chips is not null;

    /// <summary><see langword="true"/> when the row shows <see cref="Value"/>.</summary>
    public bool HasValue => _value is not null;

    /// <summary><see langword="false"/> for a row that has nothing to show at the moment.</summary>
    [ObservableProperty]
    public partial bool IsVisible { get; private set; } = true;

    /// <summary>The editor of the value, or <see langword="null"/> for a row that is only shown.</summary>
    public SectionFieldViewModel? Field { get; private set; }

    /// <summary>The check box shown instead of the value, or <see langword="null"/>.</summary>
    public DeviceToggleViewModel? Toggle { get; internal set; }

    /// <summary>The toggles shown instead of the chips, or empty.</summary>
    public IReadOnlyList<DeviceToggleViewModel> Toggles { get; internal set; } = [];

    /// <summary><see langword="true"/> when <see cref="Field"/> shows the value.</summary>
    public bool HasField => Field is not null;

    /// <summary><see langword="true"/> when the row has a check box.</summary>
    public bool HasToggle => Toggle is not null;

    /// <summary><see langword="true"/> when the row has toggles.</summary>
    public bool HasToggles => Toggles.Count > 0;

    /// <summary><see langword="true"/> when the row can be edited, by its field or its toggles.</summary>
    public bool IsEditable => HasField || HasToggle || HasToggles;

    /// <summary><see langword="true"/> when <see cref="Value"/> is shown as plain text.</summary>
    public bool ShowText => HasValue && !IsEditable;

    /// <summary><see langword="true"/> when <see cref="Chips"/> are shown.</summary>
    public bool ShowChips => HasChips && !IsEditable;

    internal void Relocalize(ILocalizer localizer)
    {
        Label = _label(localizer);
        if (_chips is not null)
        {
            Chips = _chips(localizer);
        }
        else
        {
            Value = _value!(localizer);
            if (_hidesWhenEmpty)
            {
                IsVisible = !string.IsNullOrWhiteSpace(Value);
            }
        }
    }
}
