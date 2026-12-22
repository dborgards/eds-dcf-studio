namespace EdsDcfStudio.Core.Comparison;

/// <summary>
/// The differences that are taken over into a document in one step, prepared by <see cref="TakeOver"/>.
/// <see cref="Apply"/> and <see cref="Revert"/> are called alternately, starting with
/// <see cref="Apply"/>; both put the very same model instances in place again.
/// </summary>
public sealed class TakeOverChange
{
    private readonly IReadOnlyList<(Action Apply, Action Revert)> _steps;

    internal TakeOverChange(
        IReadOnlyList<(Action Apply, Action Revert)> steps, IReadOnlyList<ComparisonEntry> taken, IReadOnlyList<ComparisonEntry> refused)
    {
        _steps = steps;
        Taken = taken;
        Refused = refused;
        Indexes = taken.Select(e => e.Index).OfType<ushort>().ToHashSet();
    }

    /// <summary>The differences the change takes over; when there are none, the change does nothing.</summary>
    public IReadOnlyList<ComparisonEntry> Taken { get; }

    /// <summary>The differences that are left as they are: they cannot be made, or a save would not keep them.</summary>
    public IReadOnlyList<ComparisonEntry> Refused { get; }

    /// <summary>The objects that are added, removed or changed.</summary>
    public IReadOnlySet<ushort> Indexes { get; }

    /// <summary>Whether a section that is no object changes, such as <c>[DeviceInfo]</c>.</summary>
    public bool ChangesSections => Taken.Any(e => e.Index is null);

    /// <summary>Makes the change.</summary>
    public void Apply()
    {
        foreach ((Action apply, _) in _steps)
        {
            apply();
        }
    }

    /// <summary>Takes the change back.</summary>
    public void Revert()
    {
        foreach ((_, Action revert) in _steps.Reverse())
        {
            revert();
        }
    }
}
