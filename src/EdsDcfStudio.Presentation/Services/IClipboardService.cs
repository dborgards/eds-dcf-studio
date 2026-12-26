namespace EdsDcfStudio.Presentation.Services;

/// <summary>Puts text and objects on the system clipboard and takes objects from it. Implemented by the view layer.</summary>
public interface IClipboardService
{
    /// <summary>Replaces the clipboard's content with <paramref name="text"/>.</summary>
    Task SetTextAsync(string text);

    /// <summary>
    /// Replaces the clipboard's content with copied objects. Other applications see
    /// <paramref name="text"/>; <see cref="GetObjectsAsync"/> of any copy of this one returns
    /// <paramref name="objects"/>.
    /// </summary>
    Task SetObjectsAsync(string text, string objects);

    /// <summary>The objects put there by <see cref="SetObjectsAsync"/>; <see langword="null"/> when the clipboard holds none.</summary>
    Task<string?> GetObjectsAsync();
}
