namespace EdsDcfStudio.Presentation.Services;

/// <summary>What the command line asks for: files to open, or two files to compare.</summary>
/// <param name="Files">The files to open, in the order given; for a comparison its files.</param>
/// <param name="IsComparison"><see langword="true"/> for <c>--diff LEFT RIGHT</c>.</param>
public sealed record StartupArguments(IReadOnlyList<string> Files, bool IsComparison)
{
    /// <summary>The option that starts the application as a comparison, for example as a git difftool.</summary>
    public const string DiffOption = "--diff";

    /// <summary>Reads the arguments of the process.</summary>
    /// <param name="args">The arguments, without the name of the program.</param>
    public static StartupArguments Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        bool isComparison = args.Count > 0 && args[0] == DiffOption;
        return new StartupArguments(
            [.. args.Skip(isComparison ? 1 : 0).Where(arg => !string.IsNullOrWhiteSpace(arg))],
            isComparison);
    }

    /// <summary>
    /// <see langword="true"/> for the null device, which git names for the side that has no file
    /// because it was added or deleted.
    /// </summary>
    /// <param name="path">An argument of a comparison.</param>
    public static bool IsNoFile(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        // Windows also spells it as a device path: \\.\nul, or //./nul from a Unix-like shell.
        string name = path.Replace('\\', '/');
        return name == "/dev/null"
            || name.Equals("nul", StringComparison.OrdinalIgnoreCase)
            || name.Equals("//./nul", StringComparison.OrdinalIgnoreCase);
    }
}
