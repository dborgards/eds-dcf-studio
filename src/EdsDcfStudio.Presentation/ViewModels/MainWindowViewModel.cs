using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfNet.Validation;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Presentation.Localization;
using EdsDcfStudio.Presentation.Services;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// The main window: one device description — opened from a file or newly created — with its
/// object tree and its validation result.
/// </summary>
public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly IDeviceDocumentService _documents;
    private readonly IFilePickerService _filePicker;
    private readonly ILocalizer _localizer;

    /// <summary>
    /// Produces the status text. Kept as a function so the text can be rendered again when the
    /// language changes instead of staying in the language it was first shown in.
    /// </summary>
    private Func<ILocalizer, string> _status = l => l["Status_Ready"];

    public MainWindowViewModel(
        IDeviceDocumentService documents,
        IFilePickerService filePicker,
        ILocalizer localizer,
        SettingsViewModel settings,
        AboutViewModel about)
    {
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(filePicker);
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(about);

        _documents = documents;
        _filePicker = filePicker;
        _localizer = localizer;
        Settings = settings;
        About = about;
        NewDevice = new NewDeviceViewModel(localizer, CreateFromTemplate, () => IsCreating = false);

        StatusText = _status(_localizer);
        IssueSummary = string.Empty;
        _localizer.LanguageChanged += (_, _) => Relocalize();
    }

    /// <summary>Language and theme.</summary>
    public SettingsViewModel Settings { get; }

    /// <summary>Version and project information.</summary>
    public AboutViewModel About { get; }

    /// <summary>The form of the New page.</summary>
    public NewDeviceViewModel NewDevice { get; }

    /// <summary>The current document, or <see langword="null"/> before one is opened or created.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDocument))]
    [NotifyPropertyChangedFor(nameof(IsDocumentNew))]
    [NotifyPropertyChangedFor(nameof(ShowWelcome))]
    [NotifyPropertyChangedFor(nameof(ShowDocument))]
    [NotifyPropertyChangedFor(nameof(WindowTitle))]
    [NotifyCanExecuteChangedFor(nameof(ValidateCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial DeviceDocument? Document { get; set; }

    /// <summary><see langword="true"/> while the New page is shown instead of the document.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowWelcome))]
    [NotifyPropertyChangedFor(nameof(ShowDocument))]
    public partial bool IsCreating { get; set; }

    public bool HasDocument => Document is not null;

    /// <summary><see langword="true"/> for a document that was created and not saved yet.</summary>
    public bool IsDocumentNew => Document?.IsNew == true;

    /// <summary>The welcome page shows while there is nothing else to show.</summary>
    public bool ShowWelcome => !HasDocument && !IsCreating;

    public bool ShowDocument => HasDocument && !IsCreating;

    public string WindowTitle => Document is null
        ? _localizer["App_Title"]
        : $"{Document.FileName} – {_localizer["App_Title"]}";

    /// <summary>The object dictionary, grouped by area and filtered by <see cref="SearchText"/>.</summary>
    public ObservableCollection<ObjectTreeNodeViewModel> Areas { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedEntry))]
    public partial ObjectTreeNodeViewModel? SelectedNode { get; set; }

    /// <summary>The selected object or sub-object; <see langword="null"/> while an area is selected.</summary>
    public ObjectEntryViewModel? SelectedEntry => SelectedNode as ObjectEntryViewModel;

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    /// <summary><see langword="true"/> when a document is open but the search hides every object.</summary>
    [ObservableProperty]
    public partial bool IsTreeEmpty { get; set; }

    public ObservableCollection<ValidationIssueViewModel> Issues { get; } = [];

    /// <summary>"n errors, m warnings", or "No issues found." — empty while there is no document.</summary>
    [ObservableProperty]
    public partial string IssueSummary { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    /// <summary>Shows the New page.</summary>
    [RelayCommand]
    private void New()
    {
        NewDevice.Reset();
        IsCreating = true;
    }

    /// <summary>Asks for a file and opens it.</summary>
    [RelayCommand]
    private async Task OpenAsync()
    {
        if (await _filePicker.PickDeviceDescriptionAsync() is { } path)
        {
            await OpenFileAsync(path);
        }
    }

    /// <summary>Opens <paramref name="filePath"/>. Also the entry point for drag and drop.</summary>
    public async Task OpenFileAsync(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        string fileName = Path.GetFileName(filePath);
        SetStatus(l => l.Format("Status_Loading", fileName));
        IsBusy = true;

        try
        {
            DeviceDocument document = await _documents.OpenAsync(filePath);

            Show(document);
            SetStatus(l => l.Format("Status_Loaded", document.FileName, document.ObjectDictionary.Objects.Count));
        }
        catch (DeviceDocumentException ex)
        {
            // The current document, if any, stays as it is: a failed open must not cost the user
            // what they were looking at.
            ReportFailure(ex, fileName);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Saves a new document for the first time. Documents read from a file cannot be saved yet
    /// (docs/ROADMAP.md, milestone M3).
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsDocumentNew))]
    private async Task SaveAsync()
    {
        if (Document is not { IsNew: true } document
            || await _filePicker.PickSaveLocationAsync(document.FileName) is not { } path)
        {
            return;
        }

        try
        {
            DeviceDocument saved = await _documents.SaveAsync(document, path);

            // Same model, now with a file: keep the tree, the selection and the search as they are.
            Document = saved;
            SetStatus(l => l.Format("Status_Saved", saved.FileName));
        }
        catch (DeviceDocumentException ex)
        {
            ReportFailure(ex, Path.GetFileName(path));
        }
    }

    /// <summary>Runs the CiA 306 / CiA 311 model validation on the current document.</summary>
    [RelayCommand(CanExecute = nameof(HasDocument))]
    private void Validate()
    {
        if (Document is null)
        {
            return;
        }

        IReadOnlyList<ValidationIssue> issues = _documents.Validate(Document);

        Issues.Clear();
        foreach (ValidationIssue issue in issues.OrderBy(i => i.Severity).ThenBy(i => i.Path, StringComparer.Ordinal))
        {
            Issues.Add(new ValidationIssueViewModel(issue));
        }

        UpdateIssueSummary();
    }

    partial void OnSearchTextChanged(string value) => RebuildTree();

    private void CreateFromTemplate(DeviceTemplateViewModel template, NewDeviceOptions options)
    {
        DeviceDocument document = _documents.CreateFromTemplate(template.Template, options);

        Show(document);
        SetStatus(l => l.Format("Status_Created", document.FileName, l[$"Template_{template.Template.Id}_Title"]));
    }

    private void Show(DeviceDocument document)
    {
        Document = document;
        IsCreating = false;
        SearchText = string.Empty;
        RebuildTree();
        Validate();
    }

    private void ReportFailure(DeviceDocumentException exception, string fileName)
    {
        string reason = exception.Message;
        string key = $"Status_Error_{exception.Error}";
        SetStatus(l => l.Format(key, fileName, reason));
    }

    private void RebuildTree()
    {
        Areas.Clear();
        SelectedNode = null;

        if (Document is null)
        {
            IsTreeEmpty = false;
            return;
        }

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

    private void SetStatus(Func<ILocalizer, string> status)
    {
        _status = status;
        StatusText = status(_localizer);
    }

    private void UpdateIssueSummary()
    {
        if (Document is null)
        {
            IssueSummary = string.Empty;
            return;
        }

        int errors = Issues.Count(i => i.IsError);
        IssueSummary = Issues.Count == 0
            ? _localizer["Issues_None"]
            : _localizer.Format("Issues_Summary", errors, Issues.Count - errors);
    }

    private void Relocalize()
    {
        foreach (ObjectAreaViewModel area in Areas.OfType<ObjectAreaViewModel>())
        {
            area.Title = _localizer[area.TitleKey];
        }

        StatusText = _status(_localizer);
        UpdateIssueSummary();
        OnPropertyChanged(nameof(WindowTitle));
    }
}
