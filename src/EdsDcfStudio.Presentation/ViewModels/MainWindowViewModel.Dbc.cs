using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Folders;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Reports;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <content>The PDOs as a CAN database (docs/decisions/0060-dbc-export.md and 0061-dbc-of-a-network.md).</content>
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

    /// <summary>
    /// Writes the PDOs of all devices of the folder in front as one CAN database. The files are read again,
    /// so it has what they say now, but only while their node-IDs, bit rates and CAN-IDs are those of the scan. A DBC file is about one bus: with several networks there is a file, and
    /// a question for its place, for each.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanExportNetworkDbc))]
    private async Task ExportNetworkDbcAsync()
    {
        FolderSummaryViewModel summary = FolderSummary!;
        IReadOnlyList<FolderNetwork> networks = summary.Networks;
        List<(DeviceDocumentException Error, string File)> failures = [];
        NetworkConflict? unresolved = null;
        string? changed = null;
        foreach (FolderNetwork network in networks)
        {
            // One of two files that contradict each other would be in it, and nothing would say so.
            if (network.Unresolved is { } variants)
            {
                unresolved ??= variants;
                continue;
            }

            string name = networks.Count == 1 ? summary.FolderName : FormattableString.Invariant($"{summary.FolderName}-network-{network.NetNumber}");
            List<(string File, DeviceDocument Document)> devices = [];
            bool isAsScanned = true;
            foreach (NetworkDevice scanned in network.Files)
            {
                FolderFile file = scanned.File;
                try
                {
                    DeviceDocument document = await _documents.OpenAsync(file.FullPath);

                    // The conflicts are those of the scan. A file that says something else now may have others.
                    if (!scanned.IsUnchangedIn(NetworkDevice.Of(file, document)))
                    {
                        changed ??= file.RelativePath;
                        isAsScanned = false;
                    }
                    else if (network.Nodes.Contains(scanned))
                    {
                        devices.Add((file.RelativePath, document));
                    }
                }
                catch (DeviceDocumentException ex)
                {
                    failures.Add((ex, file.RelativePath));
                    isAsScanned = false;
                }
            }

            // Without one of its devices it would not be the network. The other networks do not depend on it.
            if (isAsScanned)
            {
                await WriteDbcAsync(DbcFile.OfNetwork(devices, name, DbcTool), name, name, summary.IsScannedFile);
            }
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
