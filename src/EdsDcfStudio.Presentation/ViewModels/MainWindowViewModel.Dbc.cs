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
    /// so it has what they say now. A DBC file is about one bus: with several networks there is a file, and
    /// a question for its place, for each.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanExportNetworkDbc))]
    private async Task ExportNetworkDbcAsync()
    {
        FolderSummaryViewModel summary = FolderSummary!;
        IReadOnlyList<FolderNetwork> networks = summary.Networks;
        foreach (FolderNetwork network in networks)
        {
            string name = networks.Count == 1 ? summary.FolderName : FormattableString.Invariant($"{summary.FolderName}-network-{network.NetNumber}");
            List<(string File, DeviceDocument Document)> devices = [];
            foreach (FolderFile file in network.Nodes.Select(n => n.File))
            {
                try
                {
                    devices.Add((file.RelativePath, await _documents.OpenAsync(file.FullPath)));
                }
                catch (DeviceDocumentException ex)
                {
                    // Without one of its devices it would not be the network.
                    ReportFailure(ex, file.RelativePath);
                    return;
                }
            }

            await WriteDbcAsync(DbcFile.OfNetwork(devices, name, DbcTool), name, name, summary.IsScannedFile);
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
