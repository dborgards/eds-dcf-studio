using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// One open device description: its object tree, the selection, the search and the validation
/// result. Each document tab has one, so switching tabs loses none of them.
/// </summary>
public sealed partial class DocumentViewModel : ObservableObject
{
    private readonly IDeviceDocumentService _documents;
    private readonly ILocalizer _localizer;

    public DocumentViewModel(DeviceDocument document, IDeviceDocumentService documents, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(localizer);

        _documents = documents;
        _localizer = localizer;
        Document = document;
        IssueSummary = string.Empty;

        RebuildTree();
        Validate();
    }

    /// <summary>The device description. Replaced by <see cref="Saved"/> when it gets a file.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    [NotifyPropertyChangedFor(nameof(IsNew))]
    [NotifyPropertyChangedFor(nameof(FormatName))]
    public partial DeviceDocument Document { get; private set; }

    /// <summary>The file name, as shown on the tab.</summary>
    public string Title => Document.FileName;

    /// <summary><see langword="true"/> for a document that was created and not saved yet.</summary>
    public bool IsNew => Document.IsNew;

    /// <summary><c>EDS</c>, <c>DCF</c>, <c>XDD</c> or <c>XDC</c>.</summary>
    public string FormatName => NameOf(Document.Format);

    public int ObjectCount => Document.ObjectDictionary.Objects.Count;

    /// <summary>The object dictionary, grouped by area and filtered by <see cref="SearchText"/>.</summary>
    public ObservableCollection<ObjectTreeNodeViewModel> Areas { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedEntry))]
    public partial ObjectTreeNodeViewModel? SelectedNode { get; set; }

    /// <summary>The selected object or sub-object; <see langword="null"/> while an area is selected.</summary>
    public ObjectEntryViewModel? SelectedEntry => SelectedNode as ObjectEntryViewModel;

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    /// <summary><see langword="true"/> when the search hides every object.</summary>
    [ObservableProperty]
    public partial bool IsTreeEmpty { get; set; }

    public ObservableCollection<ValidationIssueViewModel> Issues { get; } = [];

    /// <summary>"n errors, m warnings", or "No issues found."</summary>
    [ObservableProperty]
    public partial string IssueSummary { get; set; }

    /// <summary>The format's name as the standards write it; a protocol term, never translated.</summary>
    public static string NameOf(DeviceDescriptionFormat format) => format.ToString().ToUpperInvariant();

    /// <summary>Runs the CiA 306 / CiA 311 model validation.</summary>
    public void Validate()
    {
        IReadOnlyList<ValidationIssue> issues = _documents.Validate(Document);

        Issues.Clear();
        foreach (ValidationIssue issue in issues.OrderBy(i => i.Severity).ThenBy(i => i.Path, StringComparer.Ordinal))
        {
            Issues.Add(new ValidationIssueViewModel(issue));
        }

        UpdateIssueSummary();
    }

    /// <summary>
    /// The document was written to a file: the same model, now with a path. The tree, the selection
    /// and the search stay as they are.
    /// </summary>
    internal void Saved(DeviceDocument saved) => Document = saved;

    /// <summary>Renders the translated parts again after the language changed.</summary>
    internal void Relocalize()
    {
        foreach (ObjectAreaViewModel area in Areas.OfType<ObjectAreaViewModel>())
        {
            area.Title = _localizer[area.TitleKey];
        }

        UpdateIssueSummary();
    }

    partial void OnSearchTextChanged(string value) => RebuildTree();

    private void RebuildTree()
    {
        Areas.Clear();
        SelectedNode = null;

        IEnumerable<IGrouping<ObjectArea, ObjectEntryViewModel>> groups = Document.ObjectDictionary.Objects.Values
            .OrderBy(o => o.Index)
            .Select(o => new ObjectEntryViewModel(o))
            .Where(e => e.Matches(SearchText))
            .GroupBy(e => ObjectAreas.Of(e.Index))
            .OrderBy(g => g.Key);

        foreach (IGrouping<ObjectArea, ObjectEntryViewModel> group in groups)
        {
            var area = new ObjectAreaViewModel(group.Key, string.Empty);
            area.Title = _localizer[area.TitleKey];
            foreach (ObjectEntryViewModel entry in group)
            {
                area.Children.Add(entry);
            }

            Areas.Add(area);
        }

        IsTreeEmpty = Areas.Count == 0;
    }

    private void UpdateIssueSummary()
    {
        int errors = Issues.Count(i => i.IsError);
        IssueSummary = Issues.Count == 0
            ? _localizer["Issues_None"]
            : _localizer.Format("Issues_Summary", errors, Issues.Count - errors);
    }
}
