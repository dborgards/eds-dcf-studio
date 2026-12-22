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
    public async Task<bool> ConfirmCloseUnsavedAsync(string fileName)
    {
        // Without a window there is nobody to ask and nothing on screen to protect.
        if (owner() is not Window window)
        {
            return true;
        }

        var dialog = new ConfirmDialog
        {
            Title = localizer["Confirm_CloseUnsaved_Title"],
            Message = localizer.Format("Confirm_CloseUnsaved_Text", fileName),
            ConfirmText = localizer["Confirm_CloseUnsaved_Action"],
            CancelText = localizer["Common_Cancel"],
            ZoomPercent = (window.DataContext as MainWindowViewModel)?.Settings.ZoomPercent ?? ZoomLevels.Default,
        };

        return await dialog.ShowDialog<bool>(window);
    }
}
