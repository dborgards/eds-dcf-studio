namespace EdsDcfStudio.Core.Settings;

/// <summary>How one open document was showing when the session was saved.</summary>
public sealed record SessionDocument
{
    /// <summary>Full path of the file.</summary>
    public string FilePath { get; init; } = string.Empty;

    /// <summary><see langword="true"/> when the object dictionary was shown as a table, <see langword="false"/> for the tree.</summary>
    public bool IsTableView { get; init; }
}

/// <summary>
/// What was open when the application last ran: the files in tab order, the one in front and how
/// each showed its objects. Documents that were never saved are not part of it.
/// </summary>
public sealed record SessionState
{
    /// <summary>The open files, in the order of their tabs.</summary>
    public IReadOnlyList<SessionDocument> Documents { get; init; } = [];

    /// <summary>Full path of the file that was in front, or <see langword="null"/> when none was.</summary>
    public string? ActiveFile { get; init; }

    // A record compares a list by reference; two sessions with the same documents are equal.
    public bool Equals(SessionState? other)
        => other is not null
            && RecentFileList.PathComparer.Equals(ActiveFile ?? string.Empty, other.ActiveFile ?? string.Empty)
            && Documents.SequenceEqual(other.Documents);

    public override int GetHashCode() => HashCode.Combine(Documents.Count, ActiveFile?.Length);
}
