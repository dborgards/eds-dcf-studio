using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Folders;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Reports;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <content>The PDOs as a CAN database (docs/decisions/0060-dbc-export.md, 0061-dbc-of-a-network.md and 0064-compare-with-a-dbc-file.md).</content>
public sealed partial class MainWindowViewModel
{
    /// <summary>
    /// Writes the PDOs of the document in front as a CAN database for bus analysers. A document without
    /// a node-ID has no identifiers of its own, so the user is asked for one.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanWorkOnDocument))]
    private async Task ExportDbcAsync()
    {
        DocumentViewModel active = ActiveDocument!;
        if (!active.CommitEditing()
            || (DbcFile.NodeIdOf(active.Document) ?? await _confirmation.AskNodeIdAsync(active.Title)) is not { } nodeId)
        {
            return;
        }

        // Made before the dialog opens, like the PDO table.
        await WriteDbcAsync(DbcFile.Of(active.Document, nodeId, DbcTool), active.Title, Path.GetFileNameWithoutExtension(active.Title));
    }

    /// <summary>Shows the result of a comparison with a DBC file, and gives back the row whose object the user wants to see. Set by the window.</summary>
    public Func<DbcComparisonViewModel, Task<DbcDifferenceLine?>>? ShowDbcComparison { get; set; }

    /// <summary>Compares the PDOs of the document in front with a DBC file the user chooses. It is only read.</summary>
    [RelayCommand(CanExecute = nameof(CanWorkOnDocument))]
    private async Task CompareDbcAsync()
    {
        DocumentViewModel active = ActiveDocument!;
        if (!active.CommitEditing())
        {
            return;
        }

        if (PdoReader.Read(active.Document).Count == 0)
        {
            SetStatus(l => l.Format("Status_DbcNotCompared", active.Title));
            return;
        }

        if (await _filePicker.PickDbcAsync() is not { } path
            || (DbcFile.NodeIdOf(active.Document) ?? await _confirmation.AskNodeIdAsync(active.Title)) is not { } nodeId)
        {
            return;
        }

        string name = Path.GetFileName(path);
        DbcDatabase database;
        try
        {
            database = await DbcDatabase.OpenAsync(path);
        }
        catch (DeviceDocumentException ex)
        {
            ReportFailure(ex, name);
            return;
        }

        if (database.Messages.Count == 0)
        {
            SetStatus(l => l.Format("Status_DbcNoMessages", name));
            return;
        }

        DbcComparison comparison = new(DbcFile.Of(active.Document, nodeId, DbcTool), database);
        if (ShowDbcComparison is { } show
            && await show(new DbcComparisonViewModel(comparison, database.UnreadableCount, active.Title, name, _localizer)) is { Difference: var wanted })
        {
            // One about the whole message leads to the parameter of the PDO.
            (ushort index, byte? subIndex) = wanted.Own?.Object is { } mapped ? (mapped.Index, (byte?)mapped.SubIndex) : (wanted.Pdo.CommunicationIndex, null);
            if (!active.GoTo(index, subIndex))
            {
                active.GoTo(index, null);
            }
        }
    }

    /// <summary>
    /// Writes the PDOs of all devices of the folder in front as one CAN database. The files are read again,
    /// so it has what they say now, but only while their node-IDs, bit rates, CAN-IDs and PDO mappings are those of the scan. A DBC file is about one bus: with several networks there is a file, and
    /// a question for its place, for each.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanExportNetworkDbc))]
    private async Task ExportNetworkDbcAsync()
    {
        FolderSummaryViewModel summary = FolderSummary!;
        IReadOnlyList<FolderNetwork> networks = summary.Networks;

        // One of two files that contradict each other would be in it, and nothing would say so.
        NetworkConflict? unresolved = networks.Select(n => n.Unresolved).FirstOrDefault(c => c is not null);
        HashSet<ulong> open = [.. networks.Where(n => n.Unresolved is null).Select(n => n.NetNumber)];
        HashSet<NetworkDevice> wanted = [.. networks.Where(n => open.Contains(n.NetNumber)).SelectMany(n => n.Nodes)];
        Dictionary<NetworkDevice, DeviceDocument> read = [];
        List<(DeviceDocumentException Error, string File)> failures = [];
        string? changed = null;

        // All configurations before the first file is written: a device can have moved into a network, or out of it.
        foreach (FolderFileResult result in open.Count > 0 ? summary.Configurations : [])
        {
            try
            {
                DeviceDocument document = await _documents.OpenAsync(result.File.FullPath);
                NetworkDevice? now = NetworkDevice.Of(result.File, document);
                if (result.Node is { } same && same.IsUnchangedIn(now))
                {
                    if (wanted.Contains(same))
                    {
                        read[same] = document;
                    }
                }
                else
                {
                    // Without one of its devices it would not be the network. The other networks do not depend on it.
                    bool wasOpen = result.Node is { } before && open.Remove(before.NetNumber);
                    bool isOpen = now is not null && open.Remove(now.NetNumber);
                    changed ??= wasOpen || isOpen ? result.File.RelativePath : null;
                }
            }
            catch (DeviceDocumentException ex)
            {
                if (result.Node is { } lost && networks.Any(n => n.NetNumber == lost.NetNumber && n.Unresolved is null))
                {
                    open.Remove(lost.NetNumber);
                    failures.Add((ex, result.File.RelativePath));
                }
            }
#pragma warning disable CA1031 // Whatever the reader throws, as in the scan.
            catch (Exception ex) when (result.Node is null && ex is not (OperationCanceledException or OutOfMemoryException))
#pragma warning restore CA1031
            {
                // The scan could not read this file either: it says nothing about a network.
            }
        }

        foreach (FolderNetwork network in networks.Where(n => open.Contains(n.NetNumber)))
        {
            string name = networks.Count == 1 ? summary.FolderName : FormattableString.Invariant($"{summary.FolderName}-network-{network.NetNumber}");
            await WriteDbcAsync(DbcFile.OfNetwork(network.Nodes.Select(n => (n.File.RelativePath, read[n])), name, DbcTool), name, name, summary.IsScannedFile);
        }

        // Last, so that the message about a written file does not hide it.
        if (unresolved is not null)
        {
            string[] files = [.. unresolved.Places.DistinctBy(p => p.Node.Format).Select(p => p.Node.File.RelativePath)];
            SetStatus(l => l.Format("Status_DbcVariants", files[0], files[1]));
        }

        if (changed is not null)
        {
            SetStatus(l => l.Format("Status_DbcChanged", changed));
        }

        foreach ((DeviceDocumentException error, string file) in failures)
        {
            ReportFailure(error, file);
        }
    }

    private bool CanExportNetworkDbc() => FolderSummary is { HasNetworks: true };

    private string DbcTool => $"{ValidationReport.DefaultToolName} {_about.Version}";

    private async Task WriteDbcAsync(DbcFile file, string source, string suggestedName, Func<string, bool>? isScannedFile = null)
    {
        if (file.PdoCount == 0)
        {
            SetStatus(l => l.Format("Status_DbcEmpty", source));
            return;
        }

        IReadOnlyList<ReportFormat> formats = [ReportFormat.Dbc];
        if (await _filePicker.PickReportLocationAsync(suggestedName, formats) is { } path)
        {
            await WriteExportAsync(
                path,
                formats,
                "Status_DbcFormatUnknown",
                async (fullPath, _) =>
                {
                    await ReportFile.WriteBytesAsync(fullPath, file.ToBytes());
                    return l => l.Format("Status_DbcExported", Path.GetFileName(fullPath), file.PdoCount, file.Omitted.Count);
                },
                isScannedFile);
        }
    }
}
