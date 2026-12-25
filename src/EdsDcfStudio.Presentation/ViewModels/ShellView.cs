namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// The views of the main window, one of which is in front at any time. The activity rail at the
/// left edge of the window switches between them; nothing a view holds is lost by switching.
/// </summary>
public enum ShellView
{
    /// <summary>The documents: the welcome page, the New page and the tabs of the open device descriptions.</summary>
    Documents,

    /// <summary>The folder validation: the summary of the last "Validate folder", or its empty state.</summary>
    Folder,

    /// <summary>The comparison of two device descriptions.</summary>
    Compare,

    /// <summary>The migration of a DCF to another version of its device.</summary>
    Migration,
}

/// <summary>The small mark on the rail's button for the folder validation.</summary>
public enum RailMark
{
    /// <summary>No mark.</summary>
    None,

    /// <summary>A folder is being validated while another view is in front.</summary>
    Activity,

    /// <summary>The last run found files with errors or files that could not be read, and another view is in front.</summary>
    Errors,
}
