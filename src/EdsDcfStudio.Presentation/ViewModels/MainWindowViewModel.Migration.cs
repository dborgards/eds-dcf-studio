using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Presentation.Services;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>The migration view (docs/decisions/0039-dcf-migration.md).</summary>
public sealed partial class MainWindowViewModel
{
    /// <summary>The migration of configurations; there is one, and it keeps its files and decisions while another view is in front.</summary>
    public MigrationViewModel Migration { get; }

    /// <summary><see langword="true"/> while the migration is in front.</summary>
    public bool IsShowingMigration => ActiveView == ShellView.Migration;

    /// <summary>Tooltip of the rail's migration button: its name and the shortcut.</summary>
    public string MigrationRailTooltip => $"{_localizer["Rail_Migrate"]} ({ShortcutText.Command("4")})";

    private MigrationViewModel CreateMigration()
    {
        var migration = new MigrationViewModel(Documents, _documents, _filePicker, _localizer, ShowMigrated, SetStatus);
        migration.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MigrationViewModel.HasAnySide))
            {
                CloseDocumentCommand.NotifyCanExecuteChanged();
            }
            else if (e.PropertyName == nameof(MigrationViewModel.HasResult))
            {
                ExportMigrationReportCommand.NotifyCanExecuteChanged();
            }
            else if (e.PropertyName == nameof(MigrationViewModel.CanExportBatch))
            {
                ExportMigrationOverviewCommand.NotifyCanExecuteChanged();
            }
        };
        return migration;
    }

    private void OnMigrationViewChanged()
    {
        OnPropertyChanged(nameof(IsShowingMigration));
        ExportMigrationReportCommand.NotifyCanExecuteChanged();
        ExportMigrationOverviewCommand.NotifyCanExecuteChanged();
        if (IsShowingMigration)
        {
            _ = Migration.EnterAsync(ActiveDocument);
        }
    }

    // The view that shows is changed by the document that comes to the front.
    private void ShowMigrated(DeviceDocument document, string sourceName)
    {
        Show(document);
        SetStatus(l => l.Format("Status_Migrated", document.FileName, sourceName));
    }

    /// <summary>
    /// Takes the DCF or XDC in front to the migration view. Text that is typed but not applied is applied
    /// first, so that the migration sees it.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanMigrateDcf))]
    private void MigrateDcf()
    {
        if (CanMigrateDcf() && ActiveDocument!.CommitEditing())
        {
            Migration.Start(ActiveDocument);
            ActiveView = ShellView.Migration;
        }
    }

    private bool CanMigrateDcf() => ShowDocument && ActiveDocument!.Document.Format.IsConfiguration();

    /// <summary>
    /// Writes what becomes of the parameters, and what was decided, as a report in HTML, Markdown or PDF,
    /// as the chosen file's extension says. All parameters are in it, whatever the filter shows.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanExportMigrationReport))]
    private async Task ExportMigrationReportAsync()
    {
        // Made before the dialog opens: what is written is what the user saw.
        if (!IsShowingMigration || Migration.CreateReport(_about.Version, _time.GetUtcNow()) is not { } report)
        {
            return;
        }

        string name = Path.GetFileNameWithoutExtension(report.Configuration.FileName) + "-migration";
        if (await _filePicker.PickReportLocationAsync(name, MigrationReportFormats.All) is { } path)
        {
            await WriteReportAsync(
                path,
                MigrationReportFormats.All,
                "Status_CompareReportFormatUnknown",
                () => report,
                MigrationReportFormats.Render,
                MigrationReportFormats.Document,
                r => r.Migration.Items.Count);
        }
    }

    private bool CanExportMigrationReport() => IsShowingMigration && Migration.HasResult;

    /// <summary>Writes the overview of several configurations: how far each is, what was decided and what is lost.</summary>
    [RelayCommand(CanExecute = nameof(CanExportMigrationOverview))]
    private async Task ExportMigrationOverviewAsync()
    {
        if (!IsShowingMigration || Migration.CreateBatchReport(_about.Version, _time.GetUtcNow()) is not { } report)
        {
            return;
        }

        string name = Path.GetFileNameWithoutExtension(report.NewSheet.FileName) + "-migrations";
        if (await _filePicker.PickReportLocationAsync(name, MigrationReportFormats.All) is { } path)
        {
            await WriteReportAsync(
                path,
                MigrationReportFormats.All,
                "Status_CompareReportFormatUnknown",
                () => report,
                MigrationReportFormats.Render,
                MigrationReportFormats.Document,
                r => r.Files.Count);
        }
    }

    private bool CanExportMigrationOverview() => IsShowingMigration && Migration.CanExportBatch;
}
