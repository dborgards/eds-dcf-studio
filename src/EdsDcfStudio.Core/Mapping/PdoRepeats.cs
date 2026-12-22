namespace EdsDcfStudio.Core.Mapping;

/// <summary>Where else an object is mapped that an entry of a PDO maps.</summary>
/// <param name="InSamePdo">Whether another entry of the same PDO maps it too, so that a frame carries it twice.</param>
/// <param name="OtherPdos">The other PDOs of the same direction that map it, in their order.</param>
public sealed record PdoRepeat(bool InSamePdo, IReadOnlyList<Pdo> OtherPdos);

/// <summary>
/// Finds the objects that are mapped more than once in one direction. Drives map their controlword
/// into several RPDOs on purpose, so that is a fact to show and not a finding. Twice in the same PDO
/// is the warning PDO005 of the validation as well.
/// </summary>
public static class PdoRepeats
{
    /// <summary>The entries of <paramref name="pdos"/> whose object is mapped elsewhere as well.</summary>
    /// <param name="pdos">All PDOs of a device.</param>
    /// <returns>
    /// The repeats by mapping parameter and sub-index. Gaps, entries that sub-index 0 does not count
    /// and PDOs that are switched off take no part.
    /// </returns>
    public static IReadOnlyDictionary<(ushort MappingIndex, byte SubIndex), PdoRepeat> Find(IEnumerable<Pdo> pdos)
    {
        ArgumentNullException.ThrowIfNull(pdos);

        var mapped =
            from pdo in pdos
            where pdo.CobId is not { IsSwitchedOff: true }
            from entry in pdo.Entries
            where entry.IsActive
            let target = entry.Target.GetValueOrDefault()
            where entry.Target is not null && !target.IsDummy
            group (Pdo: pdo, entry.SubIndex) by (pdo.Direction, target.Index, target.SubIndex);

        Dictionary<(ushort, byte), PdoRepeat> repeats = [];
        foreach (var places in mapped.Select(g => g.ToList()).Where(p => p.Count > 1))
        {
            foreach ((Pdo pdo, byte subIndex) in places)
            {
                repeats[(pdo.MappingIndex, subIndex)] = new PdoRepeat(
                    places.Count(p => p.Pdo.MappingIndex == pdo.MappingIndex) > 1,
                    [.. places.Select(p => p.Pdo).Where(p => p.MappingIndex != pdo.MappingIndex).DistinctBy(p => p.MappingIndex)]);
            }
        }

        return repeats;
    }
}
