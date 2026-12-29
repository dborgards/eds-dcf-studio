using Avalonia.Controls;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Settings;
using EdsDcfStudio.Presentation.Localization;
using EdsDcfStudio.Presentation.Services;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Services;

/// <summary>Asks in a dialog on top of the main window.</summary>
internal sealed class ConfirmationService(Func<TopLevel?> owner, ILocalizer localizer) : IConfirmationService
{
    // Without a window there is nobody to ask and nothing on screen to protect.
    public async Task<UnsavedAnswer> ConfirmCloseUnsavedAsync(string fileName, bool canSave)
    {
        if (owner() is not Window window)
        {
            return UnsavedAnswer.Discard;
        }

        ConfirmDialog dialog = CreateDialog(
            window, "Confirm_CloseUnsaved_Title", localizer.Format("Confirm_CloseUnsaved_Text", fileName), localizer["Confirm_CloseUnsaved_Action"]);
        if (canSave)
        {
            dialog.OfferSave(localizer["Action_Save"]);
        }

        return !await dialog.ShowDialog<bool>(window) ? UnsavedAnswer.KeepOpen
            : dialog.IsSaveChosen ? UnsavedAnswer.Save
            : UnsavedAnswer.Discard;
    }

    public Task<bool> OfferSaveAsAfterConflictAsync(string fileName)
        => AskAsync("Conflict_Title", "Conflict_Text", localizer["Action_SaveAs"], withoutWindow: false, null, fileName);

    public Task<bool> ConfirmConversionAsync(string fileName, string formatName, IReadOnlyList<string> differences)
        => AskAsync(
            "Confirm_Convert_Title", "Confirm_Convert_Text", localizer.Format("Confirm_Convert_Action", formatName), withoutWindow: false,
            differences, fileName, formatName, differences.Count);

    public async Task<byte?> AskNodeIdAsync(string fileName)
    {
        if (owner() is not Window window)
        {
            return null;
        }

        ConfirmDialog dialog = CreateDialog(window, "Dbc_NodeId_Title", localizer.Format("Dbc_NodeId_Text", fileName), localizer["Dbc_NodeId_Action"]);
        dialog.AskFor(localizer["Device_NodeId"], localizer["Dcf_NodeIdHint"], text => CommissioningInput.NodeId(text) is not null);
        return await dialog.ShowDialog<bool>(window) ? CommissioningInput.NodeId(dialog.Input) : null;
    }

    private async Task<bool> AskAsync(string titleKey, string textKey, string action, bool withoutWindow, IReadOnlyList<string>? details, params object[] arguments)
    {
        if (owner() is not Window window)
        {
            return withoutWindow;
        }

        ConfirmDialog dialog = CreateDialog(window, titleKey, localizer.Format(textKey, arguments), action);
        if (details is not null)
        {
            dialog.SetDetails(localizer["Confirm_Convert_List"], details);
        }

        return await dialog.ShowDialog<bool>(window);
    }

    private ConfirmDialog CreateDialog(Window window, string titleKey, string message, string action) => new()
    {
        Title = localizer[titleKey],
        Message = message,
        ConfirmText = action,
        CancelText = localizer["Common_Cancel"],
        ZoomPercent = (window.DataContext as MainWindowViewModel)?.Settings.ZoomPercent ?? ZoomLevels.Default,
    };
}
