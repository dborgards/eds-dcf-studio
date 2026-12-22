using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Core.Validation;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>A template or a file that objects can be taken from.</summary>
public sealed partial class InsertSourceViewModel : ObservableObject
{
    private readonly DeviceTemplateViewModel? _template;

    internal InsertSourceViewModel(DeviceTemplateViewModel template) => _template = template;

    internal InsertSourceViewModel(DeviceDocument file)
    {
        Document = file;
        Name = file.FileName;
    }

    /// <summary>The name in the list: the file name, or the specification and the kind of device of a template.</summary>
    [ObservableProperty]
    public partial string Name { get; private set; } = string.Empty;

    /// <summary>The name, which is what the closed box says to a screen reader.</summary>
    public override string ToString() => Name;

    /// <summary>Whether it is a file the user chose, not a template of the application.</summary>
    internal bool IsFile => _template is null;

    internal int? DeviceProfile => _template?.Template.DeviceProfile;

    internal DeviceDocument Document => field ??= _template!.Template.ReadDocument();

    internal void Relocalize(ILocalizer localizer)
    {
        if (_template is not null)
        {
            _template.Relocalize(localizer);
            Name = $"{_template.Specification} · {_template.Title}";
        }
    }
}

/// <summary>An object of the list on the "Insert objects" page.</summary>
public sealed partial class InsertObjectViewModel : ObservableObject
{
    private readonly Action _chosen;
    private readonly ILocalizer _localizer;

    internal InsertObjectViewModel(InsertableObject model, Action chosen, ILocalizer localizer)
        => (Model, _chosen, _localizer) = (model, chosen, localizer);

    internal InsertableObject Model { get; }

    /// <summary>The index, e.g. <c>0x6040</c>.</summary>
    public string IndexText => ObjectDescriptions.Index(Model.Index);

    /// <summary>The parameter name.</summary>
    public string Name => Model.Name;

    /// <summary>What a screen reader says for the check box.</summary>
    public string AccessibleName => SpokenText.Join(IndexText, Name, IsPresent ? _localizer["Insert_Present"] : null);

    internal void Relocalize() => OnPropertyChanged(nameof(AccessibleName));

    /// <summary>Whether the document has an object at this index already.</summary>
    public bool IsPresent => Model.IsPresent;

    /// <summary>Whether the object can be ticked.</summary>
    public bool CanInsert => !Model.IsPresent;

    /// <summary>Whether it is to be inserted.</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    partial void OnIsSelectedChanged(bool value) => _chosen();
}

/// <summary>
/// The "Insert objects" page: which objects of a template, an object group or another device
/// description are copied into the document in front.
/// </summary>
public sealed partial class InsertObjectsViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;
    private readonly DeviceDocument _target;
    private readonly Func<Task> _chooseFile;
    private readonly Action<InsertSourceViewModel, IReadOnlyCollection<ushort>> _insert;
    private readonly Action _cancel;
    private Func<ILocalizer, string>? _fileError;

    // Ticks are being set for the whole list; the button follows once at the end.
    private bool _filling;

    /// <summary>Creates the page for one document.</summary>
    /// <param name="localizer">Translates the texts.</param>
    /// <param name="target">The document the objects go to.</param>
    /// <param name="chooseFile">Asks for a file; it answers with <see cref="UseFile"/> or <see cref="RefuseFile"/>.</param>
    /// <param name="insert">Called with the source and the chosen indexes when the user confirms.</param>
    /// <param name="cancel">Called when they back out.</param>
    public InsertObjectsViewModel(
        ILocalizer localizer,
        DeviceDocument target,
        Func<Task> chooseFile,
        Action<InsertSourceViewModel, IReadOnlyCollection<ushort>> insert,
        Action cancel)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(chooseFile);
        ArgumentNullException.ThrowIfNull(insert);
        ArgumentNullException.ThrowIfNull(cancel);

        _localizer = localizer;
        _target = target;
        _chooseFile = chooseFile;
        _insert = insert;
        _cancel = cancel;
        Sources = [.. DeviceTemplates.All.Select(t => new InsertSourceViewModel(new DeviceTemplateViewModel(t)))];
        foreach (InsertSourceViewModel source in Sources)
        {
            source.Relocalize(localizer);
        }

        // The template of the device's own profile shows what the device may lack.
        int? profile = DeviceProfiles.GetDeviceProfile(target);
        SelectedSource = Sources.FirstOrDefault(s => s.DeviceProfile == profile) ?? Sources[0];
    }

    /// <summary>The heading, which names the document.</summary>
    public string Title => _localizer.Format("Insert_Title", _target.FileName);

    /// <summary>The templates, and the file the user chose last.</summary>
    public ObservableCollection<InsertSourceViewModel> Sources { get; }

    /// <summary>Where the objects are taken from.</summary>
    [ObservableProperty]
    public partial InsertSourceViewModel SelectedSource { get; set; }

    /// <summary>The objects of the source, by index.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNothingMissing))]
    [NotifyCanExecuteChangedFor(nameof(SelectAllCommand))]
    [NotifyCanExecuteChangedFor(nameof(SelectNoneCommand))]
    public partial IReadOnlyList<InsertObjectViewModel> Objects { get; private set; } = [];

    /// <summary>The document has every object of the source already.</summary>
    public bool HasNothingMissing => Objects.All(o => o.IsPresent);

    /// <summary>The label of the button that inserts, with the number of ticked objects.</summary>
    public string SubmitText => _localizer.Format("Insert_Submit", Objects.Count(o => o.IsSelected));

    /// <summary>Why the chosen file cannot be used; empty otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFileError))]
    public partial string FileError { get; private set; } = string.Empty;

    /// <summary><see langword="true"/> while <see cref="FileError"/> has something to show.</summary>
    public bool HasFileError => FileError.Length > 0;

    /// <summary>Offers a file as the source and chooses it, in place of the one before.</summary>
    public void UseFile(DeviceDocument file)
    {
        SetFileError(null);
        InsertSourceViewModel source = new(file);
        InsertSourceViewModel? before = Sources.FirstOrDefault(s => s.IsFile);

        // Chosen before the one it replaces goes, so that the list always has a selection.
        Sources.Add(source);
        SelectedSource = source;
        if (before is not null)
        {
            Sources.Remove(before);
        }
    }

    /// <summary>Says why a file cannot be used.</summary>
    /// <param name="reason">The recipe of the message.</param>
    public void RefuseFile(Func<ILocalizer, string> reason) => SetFileError(reason);

    internal void Relocalize()
    {
        foreach (InsertSourceViewModel source in Sources)
        {
            source.Relocalize(_localizer);
        }

        foreach (InsertObjectViewModel item in Objects)
        {
            item.Relocalize();
        }

        SetFileError(_fileError);
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(SubmitText));
    }

    partial void OnSelectedSourceChanged(InsertSourceViewModel value)
    {
        // A list that is being rebuilt can clear the selection for a moment.
        if (value is null)
        {
            return;
        }

        Objects = [.. ObjectGroup.Offer(_target, value.Document).Select(o => new InsertObjectViewModel(o, OnChosen, _localizer))];

        // Who chooses a file means its objects; a template has many that a device may do without.
        Tick(value.IsFile);
    }

    [RelayCommand]
    private Task ChooseFileAsync() => _chooseFile();

    [RelayCommand(CanExecute = nameof(HasMissing))]
    private void SelectAll() => Tick(true);

    [RelayCommand(CanExecute = nameof(HasMissing))]
    private void SelectNone() => Tick(false);

    private bool HasMissing() => !HasNothingMissing;

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Insert() => _insert(SelectedSource, [.. Objects.Where(o => o.IsSelected).Select(o => o.Model.Index)]);

    private bool HasSelection() => Objects.Any(o => o.IsSelected);

    [RelayCommand]
    private void Cancel() => _cancel();

    private void Tick(bool selected)
    {
        _filling = true;
        foreach (InsertObjectViewModel item in Objects.Where(o => o.CanInsert))
        {
            item.IsSelected = selected;
        }

        _filling = false;
        OnChosen();
    }

    private void OnChosen()
    {
        if (!_filling)
        {
            OnPropertyChanged(nameof(SubmitText));
            InsertCommand.NotifyCanExecuteChanged();
        }
    }

    private void SetFileError(Func<ILocalizer, string>? reason)
    {
        _fileError = reason;
        FileError = reason?.Invoke(_localizer) ?? string.Empty;
    }
}
