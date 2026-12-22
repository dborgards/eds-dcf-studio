using System.Globalization;
using System.Text;

namespace EdsDcfStudio.Core.Diagnostics;

/// <summary>A crash report as it was found on disk.</summary>
/// <param name="Text">The report, plain English text.</param>
/// <param name="WrittenAt">When it was written, in local time.</param>
public sealed record CrashReport(string Text, DateTimeOffset WrittenAt);

/// <summary>
/// The one file an unexpected error leaves behind. It stays on the user's computer: the
/// application shows it on the next start and never sends it. A later crash replaces the report
/// of an earlier one.
/// </summary>
public sealed class CrashReportFile
{
    /// <summary>The name of the report, beside the settings file.</summary>
    public const string FileName = "crash-report.txt";

    /// <summary>Names the file; nothing is read or written yet.</summary>
    /// <param name="filePath">The report's path. Its directory is created when a report is written.</param>
    public CrashReportFile(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        FilePath = filePath;
    }

    /// <summary>Where the report is.</summary>
    public string FilePath { get; }

    /// <summary>The report that lies beside <paramref name="settingsFilePath"/>.</summary>
    /// <param name="settingsFilePath">The path of the settings file.</param>
    public static CrashReportFile Beside(string settingsFilePath)
        => new(Path.Join(Path.GetDirectoryName(settingsFilePath), FileName));

    /// <summary>
    /// Writes the report of <paramref name="exception"/>. The process is about to end and has an
    /// error to report already, so a report that cannot be written is given up without another one.
    /// </summary>
    /// <param name="info">The running build and its platform.</param>
    /// <param name="exception">What went wrong.</param>
    /// <param name="time">When it went wrong.</param>
    /// <returns><see langword="true"/> when the report is on disk.</returns>
    public bool TryWrite(AppInfo info, Exception exception, DateTimeOffset time)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(exception);

        try
        {
            if (Path.GetDirectoryName(FilePath) is { Length: > 0 } directory)
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(FilePath, Compose(info, exception, time), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>The report of the last crash, or <see langword="null"/> when there is none or it cannot be read.</summary>
    public CrashReport? Read()
    {
        try
        {
            return File.Exists(FilePath)
                ? new CrashReport(File.ReadAllText(FilePath), File.GetLastWriteTime(FilePath))
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Deletes the report.</summary>
    /// <returns><see langword="true"/> when there is none afterwards.</returns>
    public bool TryDelete()
    {
        try
        {
            File.Delete(FilePath);
            return true;
        }
        catch (DirectoryNotFoundException)
        {
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // English and not localized, like AppInfo.ToReport: the reader is whoever handles the issue.
    private static string Compose(AppInfo info, Exception exception, DateTimeOffset time)
        => new StringBuilder()
            .AppendLine(info.ToReport())
            .AppendLine(CultureInfo.InvariantCulture, $"Time: {time:yyyy-MM-dd HH:mm:ss zzz}")
            .AppendLine()
            .AppendLine(exception.ToString())
            .ToString();
}
