using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Core.Validation;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>What the profile view needs of the document it shows.</summary>
internal interface IProfileHost
{
    /// <summary>The document as it is now.</summary>
    DeviceDocument Document { get; }

    /// <summary>The text of the document as it is now; <see langword="null"/> when there is none.</summary>
    string? Text { get; }

    /// <summary>Whether objects can be added.</summary>
    bool CanAddObject { get; }

    /// <summary>Selects an object.</summary>
    bool GoTo(ushort index, byte? subIndex);

    /// <summary>Adds objects of the templates as one step of the history.</summary>
    void Add(IReadOnlyCollection<ProfileObject> objects, string from);

    /// <summary>Opens the form for a new object with the index filled in.</summary>
    void BeginAdd(ushort index);
}

/// <summary>A row of the profile view: a heading or an object.</summary>
public abstract class ProfileRowViewModel : ObservableObject
{
    /// <summary>Whether the row is an object, which can be chosen.</summary>
    public abstract bool IsObject { get; }

    /// <summary>Whether the arrow keys stop at the row.</summary>
    public abstract bool IsReachable { get; }

    /// <summary>What Enter does on the row: the same as its button; <see langword="null"/> when it has none.</summary>
    public abstract IRelayCommand? KeyCommand { get; }
}

/// <summary>The heading of the missing, the required or the optional objects.</summary>
public sealed class ProfileGroupViewModel : ProfileRowViewModel
{
    internal ProfileGroupViewModel(string title, int count, bool isMissing, bool canExpand, bool isExpanded, IRelayCommand? toggle, string addAllText, IRelayCommand? addAll, string toggleText)
    {
        Title = title;
        Count = count.ToString(CultureInfo.InvariantCulture);
        IsMissing = isMissing;
        CanExpand = canExpand;
        IsExpanded = isExpanded;
        ToggleCommand = toggle;
        AddAllText = addAllText;
        AddAllCommand = addAll;
        _toggleText = toggleText;
    }

    private readonly string _toggleText;

    /// <inheritdoc />
    public override bool IsObject => false;

    /// <summary>The heading.</summary>
    public string Title { get; }

    /// <summary>The number of objects.</summary>
    public string Count { get; }

    /// <summary>Whether these are the objects the file lacks.</summary>
    public bool IsMissing { get; }

    /// <summary>Whether the objects can be shown and hidden.</summary>
    public bool CanExpand { get; }

    /// <summary>Whether the objects are shown.</summary>
    public bool IsExpanded { get; }

    /// <summary>Shows or hides the objects.</summary>
    public IRelayCommand? ToggleCommand { get; }

    /// <summary>The label of the button that adds all objects the templates have.</summary>
    public string AddAllText { get; }

    /// <summary>Adds them; <see langword="null"/> when there is nothing to add at once.</summary>
    public IRelayCommand? AddAllCommand { get; }

    /// <summary>Whether the button shows.</summary>
    public bool HasAddAll => AddAllCommand is not null;

    /// <summary>Whether the heading has a button, and so can be reached by the keyboard.</summary>
    public override bool IsReachable => CanExpand || HasAddAll;

    /// <inheritdoc />
    public override IRelayCommand? KeyCommand => ToggleCommand ?? AddAllCommand;

    /// <summary>What a screen reader says for the row.</summary>
    public override string ToString() => SpokenText.Join(Title, Count, HasAddAll ? AddAllText : null, CanExpand ? _toggleText : null);
}

/// <summary>An object the profile requires or allows.</summary>
public sealed class ProfileObjectViewModel : ProfileRowViewModel
{
    internal ProfileObjectViewModel(ProfileObject model, bool showProfile, ILocalizer localizer, IRelayCommand? add)
    {
        Model = model;
        AddCommand = add;
        ProfileText = showProfile ? $"CiA {model.Profile}" : string.Empty;
        Alternatives = model.Alternatives.Count == 0
            ? string.Empty
            : localizer.Format("Profile_Alternatives", string.Join(", ", model.Alternatives.Select(ObjectDescriptions.Index)));
        _presentText = localizer["Insert_Present"];
        AddTooltip = localizer[model.Template is null ? "Profile_AddByForm" : "Profile_AddFromTemplate"];
    }

    internal ProfileObject Model { get; }

    /// <inheritdoc />
    public override bool IsObject => true;

    /// <summary>The index, e.g. <c>0x6040</c>.</summary>
    public string IndexText => ObjectDescriptions.Index(Model.Index);

    /// <summary>The name in the file or in a template; empty when neither has the object.</summary>
    public string Name => Model.Name ?? string.Empty;

    /// <summary>Whether the file has the object.</summary>
    public bool IsPresent => Model.IsPresent;

    /// <summary>Whether the profile requires the object and the file lacks it.</summary>
    public bool IsMissing => Model is { IsRequired: true, IsPresent: false };

    /// <summary><c>CiA 402</c> in a file with more than one profile; empty otherwise.</summary>
    public string ProfileText { get; }

    /// <summary>Whether <see cref="ProfileText"/> has something to show.</summary>
    public bool HasProfileText => ProfileText.Length > 0;

    /// <summary>The indexes that would do as well; empty when there is none.</summary>
    public string Alternatives { get; }

    /// <summary>Whether <see cref="Alternatives"/> has something to show.</summary>
    public bool HasAlternatives => Alternatives.Length > 0;

    /// <summary>Adds the object; <see langword="null"/> when the file has it or cannot be edited.</summary>
    public IRelayCommand? AddCommand { get; }

    /// <summary>Whether the button shows.</summary>
    public bool CanAdd => AddCommand is not null;

    /// <summary>Whether it is taken from a template, or a form asks for it.</summary>
    public string AddTooltip { get; }

    /// <inheritdoc />
    public override bool IsReachable => true;

    /// <inheritdoc />
    public override IRelayCommand? KeyCommand => AddCommand;

    private readonly string _presentText;

    /// <summary>What a screen reader says for the row.</summary>
    public override string ToString() => SpokenText.Join(IndexText, Name, ProfileText, Alternatives, IsPresent ? _presentText : null, CanAdd ? AddTooltip : null);
}

/// <summary>
/// The objects the device profile of a document requires and allows, the missing ones first. Built
/// when the view is first shown and read again after every change.
/// </summary>
public sealed partial class ProfileViewModel : ObservableObject
{
    private readonly IProfileHost _host;
    private readonly ILocalizer _localizer;
    private ProfileObjectList? _list;
    private ushort? _selected;
    private bool _showOptional;

    // The selection of the document is being shown; that is not a choice of the user's.
    private bool _marking;

    /// <param name="host">The document that is shown.</param>
    /// <param name="localizer">Renders the texts.</param>
    internal ProfileViewModel(IProfileHost host, ILocalizer localizer)
    {
        (_host, _localizer) = (host, localizer);
        Reload();
    }

    /// <summary>The headings and the objects.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRows))]
    public partial IReadOnlyList<ProfileRowViewModel> Rows { get; private set; } = [];

    /// <summary>Whether there is a profile with known objects.</summary>
    public bool HasRows => Rows.Count > 0;

    /// <summary>How many of the required objects are missing, or why none are known.</summary>
    [ObservableProperty]
    public partial string Summary { get; private set; } = string.Empty;

    /// <summary>Whether required objects are missing.</summary>
    [ObservableProperty]
    public partial bool HasMissing { get; private set; }

    /// <summary>Whether the file leaves open what the profile requires.</summary>
    [ObservableProperty]
    public partial bool IsIncomplete { get; private set; }

    /// <summary>The chosen row; choosing an object of the file selects it in the document.</summary>
    [ObservableProperty]
    public partial ProfileRowViewModel? SelectedRow { get; set; }

    /// <summary>Reads the document again.</summary>
    internal void Reload()
    {
        _list = ProfileObjects.Read(_host.Document, _host.Text);
        Render();
    }

    /// <summary>Builds the rows again: the language, or whether the document can be edited, is another.</summary>
    internal void Render()
    {
        IReadOnlyList<ProfileObject> objects = _list?.Objects ?? [];
        ProfileObject[] required = [.. objects.Where(o => o.IsRequired)];
        ProfileObject[] missing = [.. required.Where(o => !o.IsPresent)];
        ProfileObject[] optional = [.. objects.Where(o => !o.IsRequired)];

        HasMissing = missing.Length > 0;
        IsIncomplete = _list is { IsComplete: false, Objects.Count: > 0 };
        Summary = SummaryOf(required.Length, missing.Length);

        List<ProfileRowViewModel> rows = [];
        AddGroup(rows, "Profile_Missing", missing, addAll: true);
        AddGroup(rows, "Profile_Required", [.. required.Where(o => o.IsPresent)]);
        AddGroup(rows, "Profile_Optional", optional, collapsible: true);
        _marking = true;
        Rows = rows;
        _marking = false;
        MarkSelected();
    }

    /// <summary>Marks the object that is selected in the document.</summary>
    internal void Select(ushort? index)
    {
        _selected = index;
        MarkSelected();
    }

    partial void OnSelectedRowChanged(ProfileRowViewModel? value)
    {
        if (!_marking && value is ProfileObjectViewModel { IsPresent: true } row)
        {
            _host.GoTo(row.Model.Index, null);
        }
    }

    private void MarkSelected()
    {
        _marking = true;
        SelectedRow = Rows.OfType<ProfileObjectViewModel>().FirstOrDefault(r => r.Model.Index == _selected);
        _marking = false;
    }

    private string SummaryOf(int required, int missing)
    {
        if (_list is null)
        {
            return _localizer[_host.Document.Format.IsIni() ? "Profile_NoText" : "Profile_NotForXml"];
        }

        if (_list.Objects.Count == 0)
        {
            return _localizer.Format("Profile_Unknown", string.Join(", ", DeviceProfiles.Checked));
        }

        string profiles = ProfileNames();
        return missing > 0
            ? _localizer.Format("Profile_SummaryMissing", profiles, missing, required)
            : _localizer.Format("Profile_SummaryComplete", profiles, required);
    }

    private string ProfileNames() => "CiA " + string.Join(", ", _list!.Profiles);

    private void AddGroup(List<ProfileRowViewModel> rows, string titleKey, ProfileObject[] objects, bool addAll = false, bool collapsible = false)
    {
        if (objects.Length == 0)
        {
            return;
        }

        ProfileObject[] atOnce = addAll && _host.CanAddObject ? [.. objects.Where(o => o.Template is not null)] : [];
        bool expanded = !collapsible || _showOptional;
        rows.Add(new ProfileGroupViewModel(
            _localizer[titleKey],
            objects.Length,
            addAll,
            collapsible,
            expanded,
            collapsible ? new RelayCommand(ToggleOptional) : null,
            _localizer.Format("Profile_AddAll", atOnce.Length),
            atOnce.Length > 1 ? new RelayCommand(() => _host.Add(atOnce, ProfileNames())) : null,
            _localizer["Profile_ToggleOptional"]));
        if (expanded)
        {
            bool several = _list!.Profiles.Count > 1;
            rows.AddRange(objects.Select(o => new ProfileObjectViewModel(o, several, _localizer, AddCommandFor(o))));
        }
    }

    private RelayCommand? AddCommandFor(ProfileObject item)
    {
        if (item.IsPresent || !_host.CanAddObject)
        {
            return null;
        }

        return item.Template is null
            ? new RelayCommand(() => _host.BeginAdd(item.Index))
            : new RelayCommand(() => _host.Add([item], $"CiA {item.Profile}"));
    }

    private void ToggleOptional()
    {
        _showOptional = !_showOptional;
        Render();
    }
}
