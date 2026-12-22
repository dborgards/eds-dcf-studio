namespace EdsDcfStudio.Core.Documents;

/// <summary>Why a device description could not be opened.</summary>
public enum DeviceDocumentError
{
    /// <summary>The file extension is none of the supported formats.</summary>
    UnsupportedFormat,

    /// <summary>The file could not be read (missing, locked, no permission).</summary>
    Unreadable,

    /// <summary>The file was read but its content is not a valid device description.</summary>
    Malformed,

    /// <summary>The file could not be written (no permission, disk full, rejected by the writer).</summary>
    Unwritable,

    /// <summary>
    /// The document has a file but not the text it was read from (it was saved and could not be
    /// read back), so it cannot be updated in place.
    /// </summary>
    SourceTextMissing,

    /// <summary>
    /// The text holds a character that the encoding of the opened file cannot represent, so saving
    /// would change the file's encoding or lose the character. Nothing is written.
    /// </summary>
    UnencodableText,

    /// <summary>
    /// The document's own file was changed by somebody else since it was read or last saved. Nothing is
    /// written: the file, its backup and the document stay as they are.
    /// </summary>
    ChangedOnDisk,
}

/// <summary>
/// The single exception type <see cref="IDeviceDocumentService"/> lets escape, so callers do not
/// need to know which EdsDcfNet or I/O exception was the cause.
/// </summary>
public sealed class DeviceDocumentException : Exception
{
    public DeviceDocumentException()
    {
    }

    public DeviceDocumentException(string message)
        : base(message)
    {
    }

    public DeviceDocumentException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public DeviceDocumentException(DeviceDocumentError error, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Error = error;
    }

    /// <summary>The kind of failure.</summary>
    public DeviceDocumentError Error { get; }
}
