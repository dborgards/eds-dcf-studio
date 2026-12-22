namespace EdsDcfStudio.Core.Settings;

/// <summary>The sizes the interface can be shown in, in percent.</summary>
public static class ZoomLevels
{
    /// <summary>The smallest zoom.</summary>
    public const int Minimum = 50;

    /// <summary>The largest zoom.</summary>
    public const int Maximum = 200;

    /// <summary>The distance between two neighbouring zoom levels.</summary>
    public const int Step = 10;

    /// <summary>The interface in its actual size.</summary>
    public const int Default = 100;

    /// <summary>
    /// The level nearest to <paramref name="percent"/>: within <see cref="Minimum"/> and
    /// <see cref="Maximum"/>, and a multiple of <see cref="Step"/>; a value halfway between two
    /// levels goes to the larger one. A settings file may hold anything.
    /// </summary>
    public static int Normalize(int percent)
        => (int)Math.Round(Math.Clamp(percent, Minimum, Maximum) / (double)Step, MidpointRounding.AwayFromZero) * Step;
}
