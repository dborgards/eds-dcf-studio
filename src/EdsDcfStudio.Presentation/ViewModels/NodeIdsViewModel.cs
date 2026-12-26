using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using EdsDcfNet;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>What the view of the <c>$NODEID</c> formulas needs of the document it shows.</summary>
internal interface INodeIdHost
{
    /// <summary>The document as it is now.</summary>
    DeviceDocument Document { get; }

    /// <summary>The name of an object or sub-object; <see langword="null"/> when there is none.</summary>
    string? NameOf(ushort index, byte? subIndex);

    /// <summary>Selects an object or sub-object.</summary>
    bool GoTo(ushort index, byte? subIndex);
}

/// <summary>Writes node-IDs and addresses; notation only, never translated.</summary>
internal static class NodeIdText
{
    // More addresses would push everything else out of the line.
    private const int MaxAddresses = 5;

    /// <summary><c>0x1800:01</c>, or <c>0x1014</c> for an object without sub-objects.</summary>
    public static string Address(ushort index, byte? subIndex)
        => ObjectDescriptions.Index(index) + (subIndex is { } sub ? ":" + sub.ToString("X2", CultureInfo.InvariantCulture) : string.Empty);

    /// <summary>The addresses of formulas, each once and at most five, with an ellipsis for the rest.</summary>
    public static string Addresses(IEnumerable<NodeIdFormula> formulas)
        => Addresses(formulas.Select(f => Address(f.Index, f.SubIndex)));

    /// <summary>Addresses, each once and at most five, with an ellipsis for the rest.</summary>
    public static string Addresses(IEnumerable<string> all)
    {
        string[] addresses = [.. all.Distinct()];
        return string.Join(", ", addresses.Take(MaxAddresses)) + (addresses.Length > MaxAddresses ? ", …" : string.Empty);
    }

    /// <summary>Ascending node-IDs with runs drawn together: <c>1–5, 9</c>.</summary>
    public static string Ranges(IReadOnlyList<byte> nodeIds)
    {
        List<string> ranges = [];
        for (int start = 0, end; start < nodeIds.Count; start = end + 1)
        {
            end = start;
            while (end + 1 < nodeIds.Count && nodeIds[end + 1] == nodeIds[end] + 1)
            {
                end++;
            }

            ranges.Add(start == end ? $"{nodeIds[start]}" : $"{nodeIds[start]}–{nodeIds[end]}");
        }

        return string.Join(", ", ranges);
    }
}

/// <summary>A <c>$NODEID</c> formula of the document, its results and what is wrong with it.</summary>
public sealed class NodeIdRowViewModel
{
    internal NodeIdRowViewModel(NodeIdResult result, string name, ILocalizer localizer)
    {
        Formula = result.Formula;
        Name = name;
        Problems = [.. result.Problems.Select(p => Describe(p, result.Formula, localizer))];
        Span = localizer.Format("NodeIds_Span", Formula.Describe(1) ?? "–", CommissioningInput.MaxNodeId, Formula.Describe(CommissioningInput.MaxNodeId) ?? "–");
    }

    internal NodeIdFormula Formula { get; }

    /// <summary>Where the formula stands, e.g. <c>0x1800:01</c>.</summary>
    public string Address => NodeIdText.Address(Formula.Index, Formula.SubIndex);

    /// <summary>The name of the object or sub-object.</summary>
    public string Name { get; }

    /// <summary>The key the formula stands under, e.g. <c>DefaultValue</c>.</summary>
    public string Keyword => Formula.Keyword;

    /// <summary>The formula as the file writes it: <c>$NODEID+0x180</c>.</summary>
    public string Expression => Formula.Expression;

    /// <summary>The results with the lowest and the highest node-ID.</summary>
    public string Span { get; }

    /// <summary>What is wrong, one sentence for each problem.</summary>
    public IReadOnlyList<string> Problems { get; }

    /// <summary>Whether there is a problem with any node-ID.</summary>
    public bool HasProblems => Problems.Count > 0;

    /// <summary>What a screen reader says for the row.</summary>
    public override string ToString() => SpokenText.Join([Address, Name, Keyword, Expression, Span, .. Problems]);

    private static string Describe(NodeIdProblem problem, NodeIdFormula formula, ILocalizer localizer)
    {
        // Without a data type a formula is evaluated as an UNSIGNED32.
        string nodeIds = NodeIdText.Ranges(problem.NodeIds);
        return problem.Kind switch
        {
            NodeIdProblemKind.NotEvaluable => localizer["NodeIds_NotEvaluable"],
            NodeIdProblemKind.OutOfRange => localizer.Format("NodeIds_OutOfRange", nodeIds, ObjectDescriptions.DataType(formula.DataType ?? CanOpenDataType.Unsigned32)),
            NodeIdProblemKind.SameIdentifier => localizer.Format("NodeIds_SameIdentifier", nodeIds, NodeIdText.Address(problem.Other!.Value.Index, problem.Other.Value.SubIndex)),
            _ => localizer.Format($"NodeIds_{problem.Kind}", nodeIds),
        };
    }
}

/// <summary>
/// The <c>$NODEID</c> formulas of a document, evaluated for the node-IDs 1 to 127, those with a
/// problem first. Built when the view is first shown and read again after every change.
/// </summary>
public sealed partial class NodeIdsViewModel : ObservableObject
{
    private readonly INodeIdHost _host;
    private readonly ILocalizer _localizer;
    private IReadOnlyList<NodeIdResult> _results = [];
    private (ushort Index, byte? SubIndex)? _selected;

    // Which formula of the entry was chosen; the rows are new objects after every change.
    private string? _chosenKeyword;

    // The selection of the document is being shown; that is not a choice of the user's.
    private bool _marking;

    /// <param name="host">The document that is shown.</param>
    /// <param name="localizer">Renders the texts.</param>
    internal NodeIdsViewModel(INodeIdHost host, ILocalizer localizer)
    {
        (_host, _localizer) = (host, localizer);
        Reload();
    }

    /// <summary>The formulas, those with a problem first, otherwise by address.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRows))]
    public partial IReadOnlyList<NodeIdRowViewModel> Rows { get; private set; } = [];

    /// <summary>Whether the document has a formula.</summary>
    public bool HasRows => Rows.Count > 0;

    /// <summary>How many formulas there are and how many have a problem.</summary>
    [ObservableProperty]
    public partial string Summary { get; private set; } = string.Empty;

    /// <summary>The chosen row; choosing one selects its object in the document.</summary>
    [ObservableProperty]
    public partial NodeIdRowViewModel? SelectedRow { get; set; }

    /// <summary>Reads the document again.</summary>
    internal void Reload()
    {
        _results = NodeIdAnalysis.Analyze(_host.Document.ObjectDictionary);
        Render();
    }

    /// <summary>Writes the rows again, for instance in another language.</summary>
    internal void Render()
    {
        int problems = _results.Count(r => r.Problems.Count > 0);
        Summary = _results.Count == 0 ? _localizer["NodeIds_None"]
            : problems == 0 ? _localizer.Format("NodeIds_SummaryOk", _results.Count, CommissioningInput.MaxNodeId)
            : _localizer.Format("NodeIds_SummaryProblems", _results.Count, CommissioningInput.MaxNodeId, problems);

        _marking = true;
        Rows = [.. _results
            .OrderBy(r => r.Problems.Count == 0)
            .Select(r => new NodeIdRowViewModel(r, _host.NameOf(r.Formula.Index, r.Formula.SubIndex) ?? string.Empty, _localizer))];
        _marking = false;
        MarkSelected();
    }

    /// <summary>Marks the object or sub-object that is selected in the document.</summary>
    internal void Select(ushort? index, byte? subIndex)
    {
        _selected = index is { } i ? (i, subIndex) : null;
        MarkSelected();
    }

    partial void OnSelectedRowChanged(NodeIdRowViewModel? value)
    {
        if (!_marking && value is not null)
        {
            _chosenKeyword = value.Keyword;
            _host.GoTo(value.Formula.Index, value.Formula.SubIndex);
        }
    }

    // One entry can have several formulas: the row that was chosen stays chosen.
    private void MarkSelected()
    {
        _marking = true;
        NodeIdRowViewModel[] rows = [.. Rows.Where(r => (r.Formula.Index, r.Formula.SubIndex) == _selected)];
        SelectedRow = Array.Find(rows, r => r.Keyword == _chosenKeyword) ?? rows.FirstOrDefault();
        _marking = false;
    }
}
