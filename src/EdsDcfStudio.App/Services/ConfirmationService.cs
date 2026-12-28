using Avalonia.Controls;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Core.Settings;
using EdsDcfStudio.Presentation.Localization;
using EdsDcfStudio.Presentation.Services;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.App.Services;

/// <summary>Asks in a dialog on top of the main window.</summary>
internal sealed class ConfirmationService(Func<TopLevel?> owner, ILocalizer localizer) : IConfirmationService
{
    // Without a window there is nobody to ask and nothing on screen to protect.
    public Task<bool> ConfirmCloseUnsavedAsync(string fileName)
        => AskAsync("Confirm_CloseUnsaved_Title", "Confirm_CloseUnsaved_Text", localizer["Confirm_CloseUnsaved_Action"], withoutWindow: true, null, fileName);

    public Task<bool> OfferSaveAsAfterConflictAsync(string fileName)
        => AskAsync("Conflict_Title", "Conflict_Text", localizer["Action_SaveAs"], withoutWindow: false, null, fileName);

    public Task<bool> ConfirmConversionAsync(string fileName, string formatName, IReadOnlyList<string> differences)
        => AskAsync(
            "Confirm_Convert_Title", "Confirm_Convert_Text", localizer.Format("Confirm_Convert_Action", formatName), withoutWindow: false,
            differences, fileName, formatName, differences.Count);

    private async Task<bool> AskAsync(string titleKey, string textKey, string action, bool withoutWindow, IReadOnlyList<string>? details, params object[] arguments)
    {
        if (owner() is not Window window)
        {
            return withoutWindow;
        }

        var dialog = new ConfirmDialog
        {
            Title = localizer[titleKey],
            Message = localizer.Format(textKey, arguments),
            ConfirmText = action,
            CancelText = localizer["Common_Cancel"],
            ZoomPercent = (window.DataContext as MainWindowViewModel)?.Settings.ZoomPercent ?? ZoomLevels.Default,
        };
        if (details is not null)
        {
            dialog.SetDetails(localizer["Confirm_Convert_List"], details);
        }

        return await dialog.ShowDialog<bool>(window);
    }
}
