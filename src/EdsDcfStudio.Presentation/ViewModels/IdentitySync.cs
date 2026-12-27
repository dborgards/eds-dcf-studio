using CommunityToolkit.Mvvm.ComponentModel;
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

public sealed partial class DeviceReviewViewModel
{
    private readonly EditPoint _point;
    private readonly DeviceDocument _source;
    public IdentityChoice[] Choices { get; }
    public bool CanSynchronize => Choices.Length > 0;
    public bool HasSelection => Choices.Any(c => c.Selected is not null);

    private static IEnumerable<IdentityChoice> Preview(DeviceDocument document, DeviceAnalysis analysis, ILocalizer localizer)
    {
        if (!document.ObjectDictionary.Objects.TryGetValue(0x1018, out var identity))
        {
            yield break;
        }

        var rules = EditRules.For(document.Format);
        var info = document.DeviceInfo;
        foreach (var field in analysis.Identity)
        {
            if (field.SubIndex is < 1 or > 3 || field.Status != Assessment.Mismatch ||
                field.Header is not { } header || field.Actual is not { } actual ||
                !identity.SubObjects.TryGetValue(field.SubIndex, out var entry))
            {
                continue;
            }

            var edits = new List<IdentityEdit>();
            if (rules.Keeps(field.Key))
            {
                void Set(uint value)
                {
                    switch (field.SubIndex)
                    {
                        case 1: info.VendorNumber = value; break;
                        case 2: info.ProductNumber = value; break;
                        case 3: info.RevisionNumber = value; break;
                    }
                }

                edits.Add(new($"DeviceInfo.{field.Key}   0x{header:X8} → 0x{actual:X8}", () => Set(actual), () => Set(header)));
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

    public bool ApplyIdentity()
    {
        var history = _tab.History;
        if (_tab.IsReview || !history.IsEditable || !ReferenceEquals(_tab.Document, _source) || history.Snapshot() != _point)
        {
            return false;
        }

        var edits = Choices.Select(c => c.Selected).OfType<IdentityEdit>().ToList();
        if (edits.Count == 0)
        {
            return false;
        }

        history.Execute(new EditCommand(l => l["Identity_Apply"],
            () => edits.ForEach(e => e.Apply()), () => edits.ForEach(e => e.Revert()))
        { ReloadsEntries = true });
        return true;
    }
}
