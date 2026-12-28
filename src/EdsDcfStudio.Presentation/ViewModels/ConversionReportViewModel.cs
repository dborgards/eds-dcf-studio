using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// The card of a converted document: how many differences from its source there are and, when
/// asked for, the list of them. It lives as long as the document is open.
/// </summary>
public sealed partial class ConversionReportViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;
    private readonly ComparedDocument _source;
    private readonly IReadOnlyList<NamedConversionLoss> _losses;
    private readonly Action<ConversionLoss> _goTo;

    /// <summary>Creates the report.</summary>
    /// <param name="localizer">The texts.</param>
    /// <param name="source">The source, as it was at the conversion.</param>
    /// <param name="losses">The differences.</param>
    /// <param name="goTo">Selects the object a difference belongs to.</param>
    public ConversionReportViewModel(ILocalizer localizer, ComparedDocument source, IReadOnlyList<NamedConversionLoss> losses, Action<ConversionLoss> goTo)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(losses);
        ArgumentNullException.ThrowIfNull(goTo);

        _localizer = localizer;
        _source = source;
        _losses = losses;
        _goTo = goTo;
        Entries = [.. losses.Select(l => new ConversionEntryViewModel(l.Loss))];
        Summary = string.Empty;
        ToggleText = string.Empty;
        Relocalize();
    }

    /// <summary>The differences, in the order of the source.</summary>
    public IReadOnlyList<ConversionEntryViewModel> Entries { get; }

    /// <summary><see langword="true"/> when there is anything to list.</summary>
    public bool HasEntries => Entries.Count > 0;

    /// <summary>Where the document came from and how many differences there are.</summary>
    [ObservableProperty]
    public partial string Summary { get; private set; }

    /// <summary>The text of the button that shows or hides the list.</summary>
    [ObservableProperty]
    public partial string ToggleText { get; private set; }

    /// <summary>Whether the list shows.</summary>
    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    /// <summary>The entry the user chose; choosing one of an object goes to that object.</summary>
    [ObservableProperty]
    public partial ConversionEntryViewModel? SelectedEntry { get; set; }

    [RelayCommand]
    private void Toggle() => IsExpanded = !IsExpanded;

    partial void OnIsExpandedChanged(bool value) => UpdateToggleText();

    partial void OnSelectedEntryChanged(ConversionEntryViewModel? value)
    {
        if (value is { CanGoTo: true })
        {
            _goTo(value.Loss);
        }
    }

    /// <summary>The report as a document for people.</summary>
    /// <param name="target">The converted document as it is now.</param>
    /// <param name="toolVersion">The version of this application.</param>
    /// <param name="generatedAt">The time of the report.</param>
    internal ConversionReport CreateReport(ComparedDocument target, string toolVersion, DateTimeOffset generatedAt)
        => new(_source, target, _losses, ValidationReport.DefaultToolName, toolVersion, generatedAt);

    internal void Relocalize()
    {
        Summary = Entries.Count == 0
            ? _localizer.Format("Conversion_Complete", _source.FileName)
            : _localizer.Format("Conversion_Differences", _source.FileName, Entries.Count.ToString(CultureInfo.CurrentCulture));
        UpdateToggleText();
        foreach (ConversionEntryViewModel entry in Entries)
        {
            entry.Relocalize(_localizer);
        }
    }

    private void UpdateToggleText() => ToggleText = _localizer[IsExpanded ? "Conversion_Hide" : "Conversion_Show"];
}

/// <summary>One difference in a <see cref="ConversionReportViewModel"/>.</summary>
public sealed partial class ConversionEntryViewModel : ObservableObject
{
    // Long values (a whole label, a comment) would push the place out of sight.
    private const int MaxValueLength = 60;

    internal ConversionEntryViewModel(ConversionLoss loss)
    {
        Loss = loss;
        KindText = string.Empty;
        Place = string.Empty;
        Values = string.Empty;
    }

    /// <summary>The difference.</summary>
    public ConversionLoss Loss { get; }

    /// <summary>Whether it belongs to an object that can be gone to.</summary>
    public bool CanGoTo => Loss.Index is not null;

    /// <summary>What happened, in the UI language.</summary>
    [ObservableProperty]
    public partial string KindText { get; private set; }

    /// <summary>Where: section or element, and key, as the source format spells them.</summary>
    [ObservableProperty]
    public partial string Place { get; private set; }

    /// <summary>The value before and, when it was changed, after; empty when there is none to show.</summary>
    [ObservableProperty]
    public partial string Values { get; private set; }

    /// <summary>The difference in one line: what happened, where, and the values.</summary>
    public override string ToString() => $"{KindText}: {Place}" + (Values.Length == 0 ? string.Empty : $" ({Values})");

    internal void Relocalize(ILocalizer localizer)
    {
        KindText = localizer[$"Conversion_{Loss.Kind}"];

        if (Loss.Place == ConversionLoss.CommentsPlace)
        {
            Place = localizer.Format("Conversion_Comments", Loss.Before);
            Values = string.Empty;
            return;
        }

        // An object's element path says little without the object.
        string place = Loss.Place.StartsWith('[') || Loss.Index is not { } index
            ? Loss.Place
            : ObjectDescriptions.Index(index) + (Loss.SubIndex is { } sub ? "sub" + sub.ToString("X", CultureInfo.InvariantCulture) : string.Empty);
        Place = Loss.Item.Length == 0 ? place : $"{place} {Loss.Item}";
        Values = Loss.Kind switch
        {
            ConversionLossKind.Altered => $"{Shorten(Loss.Before)} → {Shorten(Loss.After)}",
            ConversionLossKind.Added => Shorten(Loss.After),
            _ => Shorten(Loss.Before),
        };
    }

    private static string Shorten(string value) => value.Length <= MaxValueLength ? value : value[..MaxValueLength] + "…";
}
