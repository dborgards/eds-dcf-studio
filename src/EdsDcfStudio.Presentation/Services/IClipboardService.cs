namespace EdsDcfStudio.Presentation.Services;

/// <summary>Puts text on the system clipboard. Implemented by the view layer.</summary>
public interface IClipboardService
{
    /// <summary>Replaces the clipboard's content with <paramref name="text"/>.</summary>
    Task SetTextAsync(string text);
}
