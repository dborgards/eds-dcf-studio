using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Reports;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <content>The PDOs as a CAN database (docs/decisions/0060-dbc-export.md).</content>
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
        DbcFile file = new(active.Document, nodeId, $"{ValidationReport.DefaultToolName} {_about.Version}");
        if (file.MessageCount == 0)
        {
            string title = active.Title;
            SetStatus(l => l.Format("Status_DbcEmpty", title));
            return;
        }

        IReadOnlyList<ReportFormat> formats = [ReportFormat.Dbc];
        if (await _filePicker.PickReportLocationAsync(Path.GetFileNameWithoutExtension(active.Title), formats) is { } path)
        {
            await WriteExportAsync(path, formats, "Status_DbcFormatUnknown", async (fullPath, _) =>
            {
                await ReportFile.WriteBytesAsync(fullPath, file.ToBytes());
                return l => l.Format("Status_DbcExported", Path.GetFileName(fullPath), file.MessageCount, file.Omitted.Count);
            });
        }
    }
}
