using CommunityToolkit.Mvvm.ComponentModel;
using EdsDcfStudio.Core.Migration;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>One of several configurations that are migrated together: the file and how far it is.</summary>
public sealed partial class MigrationBatchRowViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;
    private Func<ILocalizer, string>? _problem;

    /// <summary>Creates the row.</summary>
    /// <param name="filePath">The full path of the configuration.</param>
    /// <param name="decisions">What was decided about it already.</param>
    /// <param name="localizer">Renders the texts.</param>
    internal MigrationBatchRowViewModel(string filePath, Dictionary<ParameterAddress, (MigrationItem Item, MigrationDecision Decision)> decisions, ILocalizer localizer)
    {
        (Path, Decisions, _localizer) = (filePath, decisions, localizer);
        StateText = Render();
    }

    /// <summary>The full path of the configuration.</summary>
    public string Path { get; }

    /// <summary>Its file name.</summary>
    public string Title => System.IO.Path.GetFileName(Path);

    /// <summary>Its node-ID; a dash as long as that is not known.</summary>
    public string NodeId => Migration is { } migration ? migration.NodeId.ToString(System.Globalization.CultureInfo.CurrentCulture) : "–";

    /// <summary>How far it is, or why it cannot be migrated.</summary>
    [ObservableProperty]
    public partial string StateText { get; private set; }

    /// <summary>Whether something is still to be decided.</summary>
    public bool IsOpen => !HasProblem && OpenDecisions > 0;

    /// <summary>Whether the new file can be written.</summary>
    public bool IsReady => !HasProblem && Migration is not null && OpenDecisions == 0 && CreatedName is null;

    /// <summary>Whether the new file was written.</summary>
    public bool IsCreated => CreatedName is not null;

    /// <summary>Whether it cannot be migrated, or its new file was not written.</summary>
    public bool HasProblem => _problem is not null;

    /// <summary>What a screen reader says for the row.</summary>
    public override string ToString() => SpokenText.Join(Title, NodeId, StateText);

    internal Dictionary<ParameterAddress, (MigrationItem Item, MigrationDecision Decision)> Decisions { get; }

    internal DcfMigration? Migration { get; private set; }

    internal string? CreatedName { get; private set; }

    /// <summary>The problem for the report, which is English.</summary>
    internal string? Problem { get; private set; }

    internal Dictionary<ParameterAddress, MigrationDecision> Decided() => Decisions.ToDictionary(d => d.Key, d => d.Value.Decision);

    private int OpenDecisions => Migration?.Items.Count(i => i.NeedsDecision && !Decisions.ContainsKey(i.Source!.Value)) ?? 0;

    /// <summary>What the analysis found: a migration, a problem, or neither while the new version is not chosen.</summary>
    internal void Set(DcfMigration? migration, Func<ILocalizer, string>? problem = null, string? forReport = null)
    {
        (Migration, _problem, Problem, CreatedName) = (migration, problem, forReport, null);
        Changed();
    }

    /// <summary>A decision was made or taken over: what was written or refused before is another file.</summary>
    internal void Refresh() => Set(Migration);

    internal void Created(string name)
    {
        CreatedName = name;
        Changed();
    }

    internal void NotCreated(Func<ILocalizer, string> problem, string forReport)
    {
        (_problem, Problem) = (problem, forReport);
        Changed();
    }

    internal void Relocalize() => StateText = Render();

    private void Changed()
    {
        StateText = Render();
        OnPropertyChanged(nameof(NodeId));
        OnPropertyChanged(nameof(IsOpen));
        OnPropertyChanged(nameof(IsReady));
        OnPropertyChanged(nameof(IsCreated));
        OnPropertyChanged(nameof(HasProblem));
    }

    private string Render()
        => _problem is { } problem ? problem(_localizer)
            : Migration is null ? _localizer["Migrate_BatchWaiting"]
            : CreatedName is { } name ? WithLeftSignatures(_localizer.Format("Migrate_BatchCreated", name))
            : OpenDecisions is > 0 and var open ? _localizer.Format("Migrate_OpenDecisions", open)
            : WithLeftSignatures(_localizer["Migrate_BatchReady"]);

    private string WithLeftSignatures(string text) => MigrationViewModel.WithLeftSignatures(text, Migration!, Decided(), _localizer);
}
