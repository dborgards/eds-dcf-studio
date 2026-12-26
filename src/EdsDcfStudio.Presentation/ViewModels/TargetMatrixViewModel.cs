using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using EdsDcfStudio.Core.Compatibility;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Presentation.Localization;
using EdsDcfStudio.Presentation.Services;

namespace EdsDcfStudio.Presentation.ViewModels;

public sealed partial class MainWindowViewModel
{
    /// <summary>Capture the same committed model as the single-target card, only on request.</summary>
    public TargetMatrixViewModel? CreateTargetMatrix()
    {
        if (!CanWorkOnDocument || ActiveDocument is not { CanCheckTargets: true } active || !active.CommitEditing())
        {
            return null;
        }

        var english = new Localizer(CultureInfo.GetCultureInfo("en"));
        var snapshot = TargetMatrix.Create(active.Document, active.HasUnsavedChanges, _about.Version, _time.GetUtcNow(),
            f => english.Format("Target_" + f.Code, f.Detail));
        return new(snapshot, _localizer, path => Documents.Any(d => d.Document.FilePath is { } open && FilePaths.AreSameFile(open, path)),
            active.OpenTargetIssue);
    }
}

/// <summary>One clickable value in the localized comparison.</summary>
public sealed partial class MatrixCell(TargetRow row, TargetCell result, string title) : ObservableObject
{
    public TargetRow Row => row;
    public TargetCell Result => result;
    public string Title => title;
    public bool IsMatch => result.Status == "match";
    public bool IsProblem => result.Status == "problem";
    public bool IsRisk => result.Status == "risk";
    public string Symbol => result.Status switch
    {
        "match" => "✓",
        "problem" => "×",
        "risk" => "!",
        _ => result.References.Count > 0 ? "? ·" : "–",
    };
    public string Label => result.Issues.Count > 0 ? $"{Symbol}  {result.Issues.Count}" : Symbol;

    [ObservableProperty]
    public partial bool Selected { get; set; }
}

/// <summary>One target and its nine feature buttons.</summary>
public sealed record MatrixLine(string Name, IReadOnlyList<MatrixCell> Cells);

/// <summary>Localized explanation with a link only when an object in this document is known.</summary>
public sealed record MatrixIssue(ImportTarget Target, TargetIssue Issue, string Text)
{
    public string? Address => Issue.Address;
    public bool CanLocate => Address is not null;
}

/// <summary>Dialog lifetime matches the snapshot. All exports use the original English recommendations.</summary>
public sealed partial class TargetMatrixViewModel : ObservableObject
{
    private static readonly ReportFormat[] Formats = [ReportFormat.Html, ReportFormat.Markdown, ReportFormat.Pdf, ReportFormat.Json];
    private readonly Func<string, bool> _isOpen;
    private readonly Action<ImportTarget, ImportFinding> _navigate;

    internal TargetMatrixViewModel(TargetMatrix snapshot, ILocalizer localizer, Func<string, bool> isOpen,
        Action<ImportTarget, ImportFinding> navigate)
    {
        Snapshot = snapshot;
        Localizer = localizer;
        _isOpen = isOpen;
        _navigate = navigate;
        Headers = [.. TargetMatrix.Features.Select(f => f is "PDO" or "SRDO" or "REAL32" or "DCF" ? f : localizer["TargetMatrix_" + f])];
        Rows = [.. snapshot.Rows.Select(row => new MatrixLine(row.Target.Name, [.. row.Cells.Select((cell, i) =>
            new MatrixCell(row, cell, $"{row.Target.Name} · {Headers[i]} · {Grade(cell.Status)}"))]))];
        var cells = Rows.SelectMany(r => r.Cells).ToList();
        Select(cells.FirstOrDefault(c => c.IsProblem) ?? cells.FirstOrDefault(c => c.IsRisk)
            ?? cells.FirstOrDefault(c => c.IsMatch) ?? cells[0]);
    }

    public TargetMatrix Snapshot { get; }
    public ILocalizer Localizer { get; }
    public IReadOnlyList<string> Headers { get; }
    public IReadOnlyList<MatrixLine> Rows { get; }
    public string FileInfo => Snapshot.FileName + " · " + (Snapshot.Sha256 is { } sha ? "SHA-256 " + sha
        : Localizer[Snapshot.Unsaved ? "Document_Unsaved" : "TargetMatrix_NoHash"]);

    [ObservableProperty]
    public partial MatrixCell? Current { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<MatrixIssue> Issues { get; private set; } = [];

    [ObservableProperty]
    public partial string Evidence { get; private set; } = "";

    [ObservableProperty]
    public partial string Status { get; private set; } = "";

    private string Grade(string status) => Localizer[status switch
    {
        "match" => "Target_Match",
        "risk" => "TargetMatrix_Risk",
        "problem" => "TargetMatrix_Problem",
        _ => "Target_Unknown",
    }];

    public void Select(MatrixCell cell)
    {
        ArgumentNullException.ThrowIfNull(cell);
        if (Current is { } previous)
        {
            previous.Selected = false;
        }

        cell.Selected = true;
        Current = cell;
        Issues = [.. cell.Result.Issues.Select(i => new MatrixIssue(cell.Row.Target, i,
            i.Finding.Code + " · " + Localizer.Format("Target_" + i.Finding.Code, i.Finding.Detail)))];
        Evidence = DocumentViewModel.DescribeEvidence(Localizer, cell.Row.Target,
            new(cell.Row.Scope == "exact", cell.Result.References));
    }

    public void Locate(MatrixIssue issue)
    {
        ArgumentNullException.ThrowIfNull(issue);
        if (issue.CanLocate)
        {
            _navigate(issue.Target, issue.Issue.Finding);
        }
    }

    public async Task ExportAsync(IFilePickerService picker, Func<TargetMatrix, byte[]> pdf)
    {
        ArgumentNullException.ThrowIfNull(picker);
        ArgumentNullException.ThrowIfNull(pdf);
        string name = Path.GetFileNameWithoutExtension(Snapshot.FileName) + "-targets";
        try
        {
            if (await picker.PickReportLocationAsync(name, Formats) is not { } path)
            {
                return;
            }

            name = Path.GetFileName(path);
            string full = Path.GetFullPath(path);
            if (_isOpen(full))
            {
                Status = Localizer.Format("Status_ReportIsDocument", name);
                return;
            }

            if (!ReportFormats.TryFromPath(full, out var format) || !Formats.Contains(format))
            {
                Status = Localizer.Format("TargetMatrix_Format", name);
                return;
            }

            if (format == ReportFormat.Pdf)
            {
                await ReportFile.WriteBytesAsync(full, pdf(Snapshot));
            }
            else
            {
                await ReportFile.WriteAsync(full, format switch
                {
                    ReportFormat.Html => TargetReportWriter.Html(Snapshot),
                    ReportFormat.Markdown => TargetReportWriter.Markdown(Snapshot),
                    _ => TargetReportWriter.Json(Snapshot),
                });
            }

            Status = Localizer.Format("Status_ReportExported", name, Snapshot.Rows.Sum(r => r.Cells.Sum(c => c.Issues.Count)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidOperationException)
        {
            Status = Localizer.Format("Status_ReportFailed", name, ex.Message);
        }
    }
}
