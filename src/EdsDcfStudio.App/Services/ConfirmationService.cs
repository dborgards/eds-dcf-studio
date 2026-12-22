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
        => AskAsync("Confirm_CloseUnsaved_Title", "Confirm_CloseUnsaved_Text", "Confirm_CloseUnsaved_Action", fileName, withoutWindow: true);

    public Task<bool> OfferSaveAsAfterConflictAsync(string fileName)
        => AskAsync("Conflict_Title", "Conflict_Text", "Action_SaveAs", fileName, withoutWindow: false);

    private async Task<bool> AskAsync(string titleKey, string textKey, string actionKey, string fileName, bool withoutWindow)
    {
        if (owner() is not Window window)
        {
            return withoutWindow;
        }

        var dialog = new ConfirmDialog
        {
            Title = localizer[titleKey],
            Message = localizer.Format(textKey, fileName),
            ConfirmText = localizer[actionKey],
            CancelText = localizer["Common_Cancel"],
            ZoomPercent = (window.DataContext as MainWindowViewModel)?.Settings.ZoomPercent ?? ZoomLevels.Default,
        };

        return await dialog.ShowDialog<bool>(window);
    }
}
