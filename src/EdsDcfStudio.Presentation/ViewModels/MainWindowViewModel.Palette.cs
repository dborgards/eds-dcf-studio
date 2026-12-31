using EdsDcfStudio.Core.Reports;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <content>What the search field offers besides the objects.</content>
public sealed partial class MainWindowViewModel
{
    // What the search offers. A command that cannot run now names the reason, so that a search for it does not
    // end in nothing; one without a reason is left out while it cannot run.
    private IReadOnlyList<PaletteCommand> PaletteCommands()
    {
        DocumentViewModel? document = ShowDocument ? ActiveDocument : null;
        ObjectEntryViewModel? entry = document?.SelectedEntry;
        bool tableView = document?.IsTableView == true;

        string? noDocument = document is null ? "Reason_NoDocument" : null;
        string? noFolder = FolderSummary is null ? "Reason_NoFolder" : null; // with one, it is only running
        string Of(string otherwise) => noDocument ?? otherwise;
        string OfSelection() => Of(entry is null ? "Reason_NoSelection" : "Reason_NotForObject");

        List<PaletteCommand> commands =
        [
            new(l => l["Action_New"], () => NewCommand.Execute(null), shortcut: ShortcutText.Command("N")),
            new(l => l["Review_Open"], () => OpenReviewCommand.Execute(null)),
            new(l => l["Action_Open"], () => OpenCommand.Execute(null), shortcut: ShortcutText.Command("O")),
            new(l => l["Action_Save"], () => SaveCommand.Execute(null), () => SaveCommand.CanExecute(null), ShortcutText.Command("S")) { Unavailable = Of("Reason_Unchanged") },
            new(l => l["Action_SaveAs"], () => SaveAsCommand.Execute(null), () => SaveAsCommand.CanExecute(null), ShortcutText.SaveAs()) { Keywords = "Find_Convert", Unavailable = noDocument },

            new(l => l["Action_CompareWith"], () => CompareWithCommand.Execute(null), () => CompareWithCommand.CanExecute(null)) { Place = "Menu_Reuse", Keywords = "Find_Compare", Unavailable = noDocument },
            new(l => l["Action_NewFromDevice"], () => NewFromDeviceCommand.Execute(null), () => NewFromDeviceCommand.CanExecute(null)) { Place = "Menu_Reuse", Unavailable = Of("Reason_NotForFormat") },
            new(l => l["Action_CreateDcf"], () => CreateDcfCommand.Execute(null), () => CreateDcfCommand.CanExecute(null)) { Place = "Menu_Reuse", Keywords = "Find_CreateDcf", Unavailable = Of("Reason_NotForFormat") },
            new(l => l["Action_MigrateDcf"], () => MigrateDcfCommand.Execute(null), () => MigrateDcfCommand.CanExecute(null)) { Place = "Menu_Reuse", Keywords = "Find_Migrate", Unavailable = Of("Reason_NotForFormat") },
            new(_ => ConvertText, () => ConvertFormatCommand.Execute(null), () => ConvertFormatCommand.CanExecute(null)) { Place = "Menu_Reuse", Keywords = "Find_Convert", Unavailable = noDocument },

            // Straight to the document: the palette's own text box has the focus while it runs, and its undo is not meant.
            new(_ => UndoText, UndoInFront, CanUndoInFront, ShortcutText.Command("Z")),
            new(_ => RedoText, RedoInFront, CanRedoInFront, ShortcutText.Redo()),
            new(l => l["Action_CopyObjects"], () => CopyObjectsCommand.Execute(null), () => CopyObjectsCommand.CanExecute(null), ShortcutText.Command("C")) { Place = "Place_Object", Unavailable = OfSelection() },
            new(l => l["Action_PasteObjects"], () => PasteObjectsCommand.Execute(null), () => PasteObjectsCommand.CanExecute(null), ShortcutText.Command("V")) { Unavailable = noDocument },
            new(l => l["Action_Replace"], () => ReplaceCommand.Execute(null), () => ReplaceCommand.CanExecute(null), ShortcutText.Replace()) { Keywords = "Find_Replace", Unavailable = noDocument },
            new(l => l["Action_AddObject"], () => document?.BeginAddObject(), () => document is { CanAddObject: true }) { Place = "Tree_Header", Unavailable = noDocument },
            new(l => l["Action_InsertObjects"], () => InsertObjectsCommand.Execute(null), () => InsertObjectsCommand.CanExecute(null)) { Place = "Tree_Header", Unavailable = noDocument },
            new(l => l["Action_SaveObjectGroup"], () => SaveObjectGroupCommand.Execute(null), () => SaveObjectGroupCommand.CanExecute(null)) { Place = "Place_Object", Unavailable = OfSelection() },
            new(l => l["Action_AddSubObject"], () => document?.Run(StructureAction.AddSubObject), () => document?.Allows(entry, StructureAction.AddSubObject) == true) { Place = "Place_Object", Unavailable = OfSelection() },
            new(l => l["Action_Duplicate"], () => document?.Run(StructureAction.Duplicate), () => document?.Allows(entry, StructureAction.Duplicate) == true) { Place = "Place_Object", Unavailable = OfSelection() },
            new(l => l["Action_Move"], () => document?.Run(StructureAction.Move), () => document?.Allows(entry, StructureAction.Move) == true) { Place = "Place_Object", Keywords = "Find_Move", Unavailable = OfSelection() },
            new(l => l["Action_RenameSeveral"], () => document?.Run(StructureAction.Rename), () => document?.Allows(entry, StructureAction.Rename) == true) { Place = "Place_Object", Unavailable = OfSelection() },
            new(l => l["Action_ExpandObject"], () => document?.Run(StructureAction.Expand), () => document?.Allows(entry, StructureAction.Expand) == true) { Place = "Place_Object", Unavailable = OfSelection() },
            new(l => l["Action_Remove"], () => document?.Run(StructureAction.Remove), () => document?.Allows(entry, StructureAction.Remove) == true, ShortcutText.Remove()) { Place = "Place_Object", Keywords = "Find_Remove", Unavailable = OfSelection() },
            new(l => l["Palette_CloseDocument"], () => CloseDocumentCommand.Execute(null), () => CloseDocumentCommand.CanExecute(null), ShortcutText.Command("W")),
            new(l => l["Action_Validate"], () => document?.Validate(), () => document is not null) { Keywords = "Find_Validate", Unavailable = noDocument },
            new(l => l["Action_ExportReport"], () => ExportReportCommand.Execute(null), () => document is not null && ExportReportCommand.CanExecute(null)) { Place = "Menu_Export", Keywords = "Find_Report", Unavailable = noDocument },
            new(l => l["Palette_GoDocuments"], () => SwitchViewCommand.Execute(ShellView.Documents), () => !IsShowingDocuments) { Unavailable = "Reason_Shown" },
            new(l => l["Palette_GoFolder"], () => SwitchViewCommand.Execute(ShellView.Folder), () => !IsShowingFolder) { Unavailable = "Reason_Shown" },
            new(l => l["Palette_GoCompare"], () => SwitchViewCommand.Execute(ShellView.Compare), () => !IsShowingCompare) { Keywords = "Find_Compare", Unavailable = "Reason_Shown" },
            new(l => l["Palette_GoMigrate"], () => SwitchViewCommand.Execute(ShellView.Migration), () => !IsShowingMigration) { Keywords = "Find_Migrate", Unavailable = "Reason_Shown" },
            new(l => l["Action_ValidateFolder"], () => ValidateFolderCommand.Execute(null)) { Place = "Rail_Folder" },
            .. AsksForFolders ? new PaletteCommand[] { new(l => l["Action_AllowFolder"], () => AllowFolderCommand.Execute(null)) { Place = "Menu_File" } } : [],
            new(l => l["Palette_ValidateFolderAgain"], () => FolderSummary?.ValidateAgainCommand.Execute(null), () => FolderSummary?.ValidateAgainCommand.CanExecute(null) == true) { Place = "Rail_Folder", Unavailable = noFolder },
            new(l => l["Palette_ExportFolderReport"], () => ExportFolderReportCommand.Execute(null), () => ExportFolderReportCommand.CanExecute(null)) { Place = "Rail_Folder", Keywords = "Find_Report", Unavailable = noFolder },
            new(l => l["Palette_ExportNetworkDbc"], () => ExportNetworkDbcCommand.Execute(null), () => ExportNetworkDbcCommand.CanExecute(null)) { Place = "Rail_Folder", Keywords = "Find_Dbc", Unavailable = FolderSummary is null ? noFolder : "Reason_NoNetwork" },
            new(l => l["Palette_ExportCompareReport"], () => ExportCompareReportCommand.Execute(null), () => ExportCompareReportCommand.CanExecute(null)) { Place = "Rail_Compare", Keywords = "Find_Report", Unavailable = Compare.HasResult ? "Reason_OtherView" : "Reason_NoComparison" },
            new(l => l["Palette_ExportMigrationOverview"], () => ExportMigrationOverviewCommand.Execute(null), () => ExportMigrationOverviewCommand.CanExecute(null)) { Place = "Rail_Migrate", Keywords = "Find_Table", Unavailable = Migration.CanExportBatch ? "Reason_OtherView" : "Reason_NoMigration" },
            new(l => l["Palette_ExportMigrationReport"], () => ExportMigrationReportCommand.Execute(null), () => ExportMigrationReportCommand.CanExecute(null)) { Place = "Rail_Migrate", Keywords = "Find_Report", Unavailable = Migration.HasResult ? "Reason_OtherView" : "Reason_NoMigration" },
            new(l => l["View_Tree"], () => document!.IsTableView = false, () => document is not null && tableView) { Place = "Tree_Header", Unavailable = Of("Reason_Shown") },
            new(l => l["View_Table"], () => document!.IsTableView = true, () => document is not null && !tableView) { Place = "Tree_Header", Unavailable = Of("Reason_Shown") },
            new(l => l["Palette_ShowOverview"], () => document!.Pane = DocumentPane.Overview, () => document is { ShowOverview: false }) { Place = "Place_ViewBar", Keywords = "Find_Overview", Unavailable = Of("Reason_Shown") },
            new(l => l["Palette_ShowSource"], () => document!.ShowSource = true, () => document is { ShowSource: false }) { Place = "Place_ViewBar", Keywords = "Find_Source", Unavailable = Of("Reason_Shown") },
            new(l => l["Palette_ShowPdos"], () => document!.ShowPdos = true, () => document is { ShowPdos: false }) { Place = "Place_ViewBar", Keywords = "Find_Pdos", Unavailable = Of("Reason_Shown") },
            new(l => l["Palette_ShowSrdos"], () => document!.ShowSrdos = true, () => document is { OffersSrdos: true, ShowSrdos: false }) { Place = "Place_ViewBar", Keywords = "Find_Srdos", Unavailable = Of(document is { OffersSrdos: true } ? "Reason_Shown" : "Reason_NoSrdos") },
            new(l => l["Palette_ShowCanIds"], () => document!.ShowCanIds = true, () => document is { ShowCanIds: false }) { Place = "Place_ViewBar", Keywords = "Find_CanIds", Unavailable = Of("Reason_Shown") },
            new(l => l["Srdo_Compare"], () => CompareSafetyCommand.Execute(null), () => document?.HasSrdos == true) { Place = "View_Srdos", Keywords = "Find_Srdos", Unavailable = Of("Reason_NoSrdos") },
            new(l => l["Palette_SimulatePdo"], () => document!.SimulatePdo(), () => document?.HasPdos == true) { Place = "View_Pdos", Keywords = "Find_Simulate", Unavailable = Of("Reason_NoPdos") },
            new(l => l["Palette_ShowProfile"], () => document!.ShowProfile = true, () => document is { ShowProfile: false }) { Place = "Place_ViewBar", Keywords = "Find_Profile", Unavailable = Of("Reason_Shown") },
            new(l => l["Palette_ShowNodeIds"], () => document!.ShowNodeIds = true, () => document is { ShowNodeIds: false }) { Place = "Place_ViewBar", Keywords = "Find_NodeIds", Unavailable = Of("Reason_Shown") },
            new(l => l["Palette_ShowTargets"], () => document!.ShowTargets = true, () => document is { CanCheckTargets: true, ShowTargets: false }) { Place = "Place_ViewBar", Keywords = "Find_Targets", Unavailable = Of(document is { CanCheckTargets: true } ? "Reason_Shown" : "Reason_NotForFormat") },
            new(l => l["Pane_Close"], () => document!.ClosePaneCommand.Execute(null), () => document is { PaneBesideTable: true }),
            new(l => l["Palette_ExportDictionary"], () => ExportDictionaryCommand.Execute(null), () => document is not null && ExportDictionaryCommand.CanExecute(null)) { Place = "Menu_Export", Keywords = "Find_Table", Unavailable = noDocument },
            new(l => l["Palette_ExportPdoTable"], () => ExportPdoTableCommand.Execute(null), () => document is not null && ExportPdoTableCommand.CanExecute(null)) { Place = "Menu_Export", Keywords = "Find_Table", Unavailable = noDocument },
            new(l => l["Palette_ExportDbc"], () => ExportDbcCommand.Execute(null), () => document is not null && ExportDbcCommand.CanExecute(null)) { Place = "Menu_Export", Keywords = "Find_Dbc", Unavailable = noDocument },
            new(l => l["Palette_CompareDbc"], () => CompareDbcCommand.Execute(null), () => document is not null && CompareDbcCommand.CanExecute(null)) { Place = "View_Pdos", Keywords = "Find_Dbc", Unavailable = noDocument },
            new(l => l["Palette_ExportSafetyReport"], () => ExportSafetyReportCommand.Execute(null), () => ExportSafetyReportCommand.CanExecute(null)) { Place = "Menu_Export", Keywords = "Find_Report", Unavailable = Of("Reason_NoSrdos") },
            new(l => l["Palette_ExportConversionReport"], () => ExportConversionReportCommand.Execute(null), () => ExportConversionReportCommand.CanExecute(null)) { Place = "Menu_Export", Keywords = "Find_Report", Unavailable = Of("Reason_NotConverted") },
            new(l => l["Inspect_Report"], () => ExportReviewCommand.Execute(ReviewExport.Device), () => ExportReviewCommand.CanExecute(ReviewExport.Device)) { Place = "Menu_Export", Keywords = "Find_Report", Unavailable = noDocument },
            new(l => l["Inspect_Supplier"], () => ExportReviewCommand.Execute(ReviewExport.Supplier), () => ExportReviewCommand.CanExecute(ReviewExport.Supplier)) { Place = "Menu_Export", Keywords = "Find_Report", Unavailable = noDocument },
            new(l => l["Inspect_Export"], () => ExportReviewCommand.Execute(ReviewExport.Identifiers), () => ExportReviewCommand.CanExecute(ReviewExport.Identifiers)) { Place = "Menu_Export", Keywords = "Find_Table", Unavailable = noDocument },
            new(l => l["Inspect_Archive"], () => ExportReviewCommand.Execute(ReviewExport.Archive), () => ExportReviewCommand.CanExecute(ReviewExport.Archive)) { Place = "Menu_Export", Keywords = "Find_Archive", Unavailable = noDocument },
            new(l => l["Filter_Clear"], () => document!.Filter.ClearCommand.Execute(null), () => document?.Filter.ClearCommand.CanExecute(null) == true),
            new(l => l["Copy_Index"], () => entry!.CopyIndexCommand.Execute(null), () => entry is not null) { Place = "Place_Object", Unavailable = OfSelection() },
            new(l => l["Copy_IndexSub"], () => entry!.CopyAddressCommand.Execute(null), () => entry is not null) { Place = "Place_Object", Unavailable = OfSelection() },
            new(l => l["Copy_Csv"], () => entry!.CopyCsvRowCommand.Execute(null), () => entry is not null) { Place = "Place_Object", Unavailable = OfSelection() },
            new(l => l["Copy_Markdown"], () => entry!.CopyMarkdownRowCommand.Execute(null), () => entry is not null) { Place = "Place_Object", Unavailable = OfSelection() },
        ];

        commands.Add(new(l => l["Zoom_In"], () => Settings.ZoomInCommand.Execute(null), () => Settings.ZoomInCommand.CanExecute(null), ShortcutText.Command("+")));
        commands.Add(new(l => l["Zoom_Out"], () => Settings.ZoomOutCommand.Execute(null), () => Settings.ZoomOutCommand.CanExecute(null), ShortcutText.Command("-")));
        commands.Add(new(l => l["Zoom_Reset"], () => Settings.ResetZoomCommand.Execute(null), shortcut: ShortcutText.Command("0")));
        commands.Add(new(l => l["Action_OpenManual"], () => About.OpenManualCommand.Execute(null), shortcut: "F1") { Keywords = "Find_Manual" });
        if (About.OffersReleases)
        {
            commands.Add(new(l => l["Action_OpenReleases"], () => About.OpenReleasesCommand.Execute(null)) { Keywords = "Find_Releases" });
        }

        commands.Add(new(
            l => l[Settings.CheckDeviceProfile ? "Palette_ProfileCheckOff" : "Palette_ProfileCheckOn"],
            () => Settings.CheckDeviceProfile = !Settings.CheckDeviceProfile));
        commands.Add(new(
            l => l[Settings.ShowReaderDiagnostics ? "Palette_ReaderDiagnosticsOff" : "Palette_ReaderDiagnosticsOn"],
            () => Settings.ShowReaderDiagnostics = !Settings.ShowReaderDiagnostics));
        commands.Add(new(
            l => l[Settings.CheckDataSheet ? "Palette_DataSheetCheckOff" : "Palette_DataSheetCheckOn"],
            () => Settings.CheckDataSheet = !Settings.CheckDataSheet));
        commands.Add(new(l => l["DataSheet_Choose"], () => ChooseDataSheetCommand.Execute(null), () => document is { DataSheetState.IsVisible: true }));
        commands.AddRange(Settings.Themes
            .Where(t => t != Settings.SelectedTheme)
            .Select(option => new PaletteCommand(l => $"{l["Settings_Theme"]}: {l[option.DisplayNameKey]}", () => Settings.SelectedTheme = option)));
        commands.AddRange(RecentFiles
            .Select(file => new PaletteCommand(l => l.Format("Palette_OpenRecent", file.FileName), () => OpenRecentCommand.Execute(file), detail: file.Directory)));

        return commands;
    }
}
