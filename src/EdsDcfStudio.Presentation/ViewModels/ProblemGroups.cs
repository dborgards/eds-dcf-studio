using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>How the problems panel arranges its findings.</summary>
public enum ProblemGrouping
{
    /// <summary>One flat list: errors first, then by location.</summary>
    None,

    /// <summary>Errors, then warnings.</summary>
    Severity,

    /// <summary>One group for each rule code.</summary>
    Rule,

    /// <summary>One group for each object; sub-objects belong to their object.</summary>
    Object,
}

/// <summary>One way of grouping, as the choice in the panel's toolbar offers it.</summary>
public sealed partial class ProblemGroupingOptionViewModel : ObservableObject
{
    private readonly string _titleKey;

    /// <summary>Creates the choice for <paramref name="grouping"/>.</summary>
    public ProblemGroupingOptionViewModel(ProblemGrouping grouping, string titleKey, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(titleKey);
        ArgumentNullException.ThrowIfNull(localizer);

        Grouping = grouping;
        _titleKey = titleKey;
        Title = localizer[titleKey];
    }

    /// <summary>What the choice stands for.</summary>
    public ProblemGrouping Grouping { get; }

    /// <summary>The translated name.</summary>
    [ObservableProperty]
    public partial string Title { get; private set; }

    /// <summary>The name, which is what the closed box says to a screen reader.</summary>
    public override string ToString() => Title;

    internal void Relocalize(ILocalizer localizer) => Title = localizer[_titleKey];
}

/// <summary>The header of a group in the problems panel: its name and how many findings it holds.</summary>
public sealed partial class ProblemGroupViewModel : ProblemRowViewModel
{
    private readonly Func<ILocalizer, string> _title;

    /// <summary>Creates a header.</summary>
    /// <param name="title">How the name is composed; kept so that it can be rendered again in another language.</param>
    /// <param name="count">The number of findings in the group.</param>
    /// <param name="isCode"><see langword="true"/> when the name is a rule code or an address, shown in the monospaced face.</param>
    /// <param name="severity">The group's severity for a group by severity: <see langword="true"/> error, <see langword="false"/> warning; <see langword="null"/> otherwise.</param>
    /// <param name="localizer">Renders the name.</param>
    public ProblemGroupViewModel(Func<ILocalizer, string> title, int count, bool isCode, bool? severity, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(localizer);

        _title = title;
        Count = count;
        IsCode = isCode;
        IsErrorGroup = severity == true;
        IsWarningGroup = severity == false;
        Title = title(localizer);
    }

    /// <inheritdoc />
    public override bool IsHeader => true;

    /// <summary>The group's name.</summary>
    [ObservableProperty]
    public partial string Title { get; private set; }

    /// <summary>The number of findings in the group.</summary>
    public int Count { get; }

    /// <summary><see langword="true"/> when the name is a rule code or an address and is shown in the monospaced face.</summary>
    public bool IsCode { get; }

    /// <summary><see langword="true"/> for the group of errors, which carries the error mark.</summary>
    public bool IsErrorGroup { get; }

    /// <summary><see langword="true"/> for the group of warnings, which carries the warning mark.</summary>
    public bool IsWarningGroup { get; }

    /// <summary>What a screen reader says for the row.</summary>
    public override string ToString() => SpokenText.Join(Title, Count.ToString(CultureInfo.InvariantCulture));

    internal void Relocalize(ILocalizer localizer) => Title = _title(localizer);
}
