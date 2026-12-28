using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// A command the command palette can list. The title is a recipe, not a string, so the palette
/// can render it again when the language changes.
/// </summary>
public sealed class PaletteCommand
{
    /// <summary>Creates a palette command.</summary>
    /// <param name="title">Renders the title in the current language.</param>
    /// <param name="execute">What the command does.</param>
    /// <param name="canExecute">Whether the command can run now. Always, when omitted.</param>
    /// <param name="shortcut">The keyboard shortcut as shown (<c>Ctrl+N</c>), if the command has one.</param>
    /// <param name="detail">A muted second line, e.g. the folder of a recent file.</param>
    public PaletteCommand(Func<ILocalizer, string> title, Action execute, Func<bool>? canExecute = null, string? shortcut = null, string? detail = null)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(execute);

        Title = title;
        Execute = execute;
        CanExecute = canExecute ?? (() => true);
        Shortcut = shortcut;
        Detail = detail;
    }

    /// <summary>Renders the title in the language of the given localizer.</summary>
    public Func<ILocalizer, string> Title { get; }

    /// <summary>Runs the command.</summary>
    public Action Execute { get; }

    /// <summary>Whether the command can run now.</summary>
    public Func<bool> CanExecute { get; }

    /// <summary>The keyboard shortcut as shown, or <see langword="null"/>.</summary>
    public string? Shortcut { get; }

    /// <summary>A muted second line, or <see langword="null"/>.</summary>
    public string? Detail { get; }

    /// <summary>The key of the text that says where the command is in the window, shown beside its title.</summary>
    public string? Place { get; init; }

    /// <summary>The key of further words that find the command (<c>Excel</c> for an export as CSV).</summary>
    public string? Keywords { get; init; }

    /// <summary>
    /// The key of the reason why the command cannot run now. A search lists it then, greyed out and with the
    /// reason; without one it is left out.
    /// </summary>
    public string? Unavailable { get; init; }
}

/// <summary>Writes keyboard shortcuts the way the platform does.</summary>
public static class ShortcutText
{
    /// <summary><c>Ctrl+N</c> on Windows and Linux, <c>⌘N</c> on macOS.</summary>
    /// <param name="key">The key, e.g. <c>N</c> or <c>F8</c>.</param>
    /// <param name="macOS">Whether the shortcut is for macOS; the running platform when omitted.</param>
    public static string Command(string key, bool? macOS = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return macOS ?? OperatingSystem.IsMacOS() ? $"⌘{key}" : $"Ctrl+{key}";
    }

    /// <summary><c>Ctrl+Shift+S</c> on Windows and Linux, <c>⇧⌘S</c> on macOS.</summary>
    /// <param name="macOS">Whether the shortcut is for macOS; the running platform when omitted.</param>
    public static string SaveAs(bool? macOS = null) => macOS ?? OperatingSystem.IsMacOS() ? "⇧⌘S" : "Ctrl+Shift+S";

    /// <summary><c>Del</c> on Windows and Linux, <c>⌘⌫</c> on macOS; they work while the tree or table has the keyboard focus.</summary>
    /// <param name="macOS">Whether the shortcut is for macOS; the running platform when omitted.</param>
    public static string Remove(bool? macOS = null) => macOS ?? OperatingSystem.IsMacOS() ? "⌘⌫" : "Del";

    /// <summary><c>Ctrl+H</c> on Windows and Linux, <c>⌥⌘F</c> on macOS, where ⌘H hides the application.</summary>
    /// <param name="macOS">Whether the shortcut is for macOS; the running platform when omitted.</param>
    public static string Replace(bool? macOS = null) => macOS ?? OperatingSystem.IsMacOS() ? "⌥⌘F" : "Ctrl+H";

    /// <summary><c>Ctrl+Y</c> on Windows and Linux (Ctrl+Shift+Z works too), <c>⇧⌘Z</c> on macOS.</summary>
    /// <param name="macOS">Whether the shortcut is for macOS; the running platform when omitted.</param>
    public static string Redo(bool? macOS = null) => macOS ?? OperatingSystem.IsMacOS() ? "⇧⌘Z" : "Ctrl+Y";
}

/// <summary>One line of the palette's result list: an object or a command.</summary>
public sealed class PaletteItemViewModel
{
    private readonly Action _run;

    private PaletteItemViewModel(string title, Action run)
    {
        Title = title;
        _run = run;
    }

    /// <summary>The object's name, or the command's title.</summary>
    public string Title { get; }

    /// <summary>A muted second line, or <see langword="null"/>.</summary>
    public string? Detail { get; private init; }

    /// <summary>The keyboard shortcut of a command, or <see langword="null"/>.</summary>
    public string? Shortcut { get; private init; }

    /// <summary><c>0x1018</c> or <c>0x1018:01</c> for an object; <see langword="null"/> for a command.</summary>
    public string? Address { get; private init; }

    /// <summary>The object's area as an identifier (<c>Communication</c>), for the colour bar.</summary>
    public string? AreaName { get; private init; }

    /// <summary>Whether running it does anything; a command that cannot run now says why in <see cref="Detail"/>.</summary>
    public bool IsAvailable { get; private init; } = true;

    /// <summary><see langword="true"/> for an object, <see langword="false"/> for a command.</summary>
    public bool IsObject => Address is not null;

    /// <summary>What a screen reader says for the row.</summary>
    public override string ToString() => SpokenText.Join(Address, Title, Detail, Shortcut);

    internal static PaletteItemViewModel ForObject(ObjectEntryViewModel entry, Action run)
        => new(entry.Name, run) { Address = entry.FullAddress, AreaName = entry.AreaName };

    internal static PaletteItemViewModel ForCommand(PaletteCommand command, ILocalizer localizer)
    {
        bool available = command.CanExecute();
        string? note = available ? command.Place : command.Unavailable;
        return new(command.Title(localizer), command.Execute)
        {
            IsAvailable = available,
            Shortcut = command.Shortcut,
            Detail = note is null ? command.Detail : localizer[note],
        };
    }

    internal void Run() => _run();
}
