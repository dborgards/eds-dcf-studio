using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

internal sealed record IdentityEdit(string Preview, Action Apply, Action Revert);

public sealed partial class IdentityChoice : ObservableObject
{
    private readonly IdentityEdit[] _edits;
    public string Name { get; }
    public string[] Options { get; }

    [ObservableProperty]
    public partial int SelectedIndex { get; set; }

    internal IdentityChoice(string name, string keep, IdentityEdit[] edits)
    {
        Name = name;
        _edits = edits;
        Options = [keep, .. edits.Select(edit => edit.Preview)];
    }

    internal IdentityEdit? Selected => SelectedIndex > 0 && SelectedIndex <= _edits.Length ? _edits[SelectedIndex - 1] : null;
}

/// <summary>One number of the identity, as <c>[DeviceInfo]</c> and object 0x1018 have it.</summary>
/// <param name="Name">The key of <c>[DeviceInfo]</c>.</param>
/// <param name="Address">Where the object dictionary has the number.</param>
/// <param name="Header">The number in <c>[DeviceInfo]</c>.</param>
/// <param name="Value">The text of the value in the object dictionary.</param>
/// <param name="State">How the two compare.</param>
/// <param name="Alert">Whether they contradict each other.</param>
public sealed record IdentityRow(string Name, string Address, string Header, string Value, string State, bool Alert)
{
    /// <summary>What a screen reader says for the row.</summary>
    public override string ToString() => SpokenText.Join(Name, Header, Address, Value, State);
}

/// <summary>
/// The identity of the device, which its file states twice, and the choice of what to do about a
/// difference (docs/decisions/0053-identity-sync.md). It is of one moment; after a change it is made again.
/// </summary>
public sealed partial class IdentityViewModel : ObservableObject
{
    private readonly DocumentViewModel _tab;
    private readonly EditPoint _point;
    private readonly DeviceDocument _source;

    internal IdentityViewModel(DocumentViewModel tab, ILocalizer localizer)
    {
        _tab = tab;
        _source = tab.Document;
        _point = tab.History.Snapshot();
        IReadOnlyList<IdentityField> fields = DeviceAnalysis.IdentityOf(_source, tab.HasUnsavedChanges);
        Rows = [.. fields.Select(f => new IdentityRow(f.Key, f.Address, f.Header is { } n ? $"0x{n:X8}" : "—", f.Raw ?? "—",
            localizer["Inspect_" + f.Status], f.Status == Assessment.Mismatch))];
        Choices = tab.History.IsEditable ? [.. Preview(_source, fields, localizer)] : [];
        foreach (IdentityChoice choice in Choices)
        {
            choice.PropertyChanged += (_, _) => ApplyCommand.NotifyCanExecuteChanged();
        }
    }

    /// <summary>Vendor, product, revision and serial number.</summary>
    public IReadOnlyList<IdentityRow> Rows { get; }

    /// <summary>What can be done about each difference.</summary>
    public IReadOnlyList<IdentityChoice> Choices { get; }

    /// <summary>Whether there is a difference that can be settled here.</summary>
    public bool CanSynchronize => Choices.Count > 0;

    private bool HasSelection => Choices.Any(c => c.Selected is not null);

    private static IEnumerable<IdentityChoice> Preview(DeviceDocument document, IReadOnlyList<IdentityField> fields, ILocalizer localizer)
    {
        if (!document.ObjectDictionary.Objects.TryGetValue(0x1018, out var identity))
        {
            yield break;
        }

        var rules = EditRules.For(document.Format);
        var info = document.DeviceInfo;
        foreach (var field in fields)
        {
            if (field.SubIndex is < 1 or > 3 || field.Status != Assessment.Mismatch ||
                field.Header is not { } header || field.Actual is not { } actual ||
                !identity.SubObjects.TryGetValue(field.SubIndex, out var entry))
            {
                continue;
            }

            var edits = new List<IdentityEdit>();
            if (field.SubIndex != 3 || rules.KeepsRevisionNumber(info))
            {
                (Action apply, Action revert) = field.SubIndex switch
                {
                    1 => (() => info.VendorNumber = actual, () => info.VendorNumber = header),
                    2 => (() => info.ProductNumber = actual, () => info.ProductNumber = header),
                    _ => rules.ChangeRevisionNumber(info, actual),
                };
                edits.Add(new($"DeviceInfo.{field.Key}   0x{header:X8} → 0x{actual:X8}", apply, revert));
            }

            bool configured = document.Configuration is not null && !string.IsNullOrWhiteSpace(entry.ParameterValue);
            if (entry.DataType == 7 && !ObjectStructure.IsCompact(identity) &&
                (configured || rules.CanEdit(identity, field.SubIndex, EntryAttribute.DefaultValue)))
            {
                string key = configured ? "ParameterValue" : "DefaultValue";
                string? previous = configured ? entry.ParameterValue : entry.DefaultValue;
                string replacement = $"0x{header:X8}";
                void Set(string? value)
                {
                    if (configured)
                    {
                        entry.ParameterValue = value;
                    }
                    else
                    {
                        entry.DefaultValue = value;
                    }
                }

                edits.Add(new($"{field.Address} {key}   {previous} → {replacement}", () => Set(replacement), () => Set(previous)));
            }

            if (edits.Count > 0)
            {
                yield return new IdentityChoice(field.Key, localizer["Identity_Keep"], [.. edits]);
            }
        }
    }

    /// <summary>Makes the chosen changes, as one step that can be undone.</summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Apply()
    {
        EditHistory history = _tab.History;
        IdentityEdit[] edits = [.. Choices.Select(c => c.Selected).OfType<IdentityEdit>()];
        if (edits.Length == 0 || !history.IsEditable || !ReferenceEquals(_tab.Document, _source) || history.Snapshot() != _point)
        {
            return;
        }

        history.Execute(new EditCommand(l => l["Identity_Apply"],
            () => Array.ForEach(edits, e => e.Apply()), () => Array.ForEach(edits, e => e.Revert()))
        { ReloadsEntries = true });
    }
}
