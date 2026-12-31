using System.Globalization;
using System.Numerics;
using EdsDcfNet;
using EdsDcfNet.Models;
using EdsDcfNet.PdoTesting;
using EdsDcfStudio.Core.Comparison;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Core.Validation;

namespace EdsDcfStudio.Core.Migration;

/// <summary>
/// Brings the configuration of a node (DCF or XDC) to another version of its device: which values can be
/// taken over, which are to be decided about, and the new DCF (docs/decisions/0039-dcf-migration.md).
/// No document that goes in is changed.
/// </summary>
public sealed class DcfMigration
{
    private const ushort FirstTransmitMapping = 0x1A00;

    private readonly DeviceDocument _configuration;
    private readonly DeviceDocument? _oldSheet;
    private readonly DeviceDocument _newSheet;
    private readonly Dictionary<ParameterAddress, MigrationRule> _rules;
    private readonly SortedDictionary<ParameterAddress, Entry> _defaults;
    private readonly SortedDictionary<ParameterAddress, Entry> _target;
    private readonly byte _nodeId;

    // Which entry of the new version each entry of the DCF becomes.
    private readonly Dictionary<ParameterAddress, ParameterAddress> _pairs = [];

    // The mapping parameters the DCF maps differently than the old version did.
    private readonly HashSet<ushort> _ownMappings = [];

    // The SRDOs whose signature in the DCF is the one of their parameters.
    private readonly IReadOnlyDictionary<int, RightSignature> _signatures;

    // The same for the new version: a signature only that has is the one of its parameters, too.
    private readonly IReadOnlyDictionary<int, RightSignature> _newSignatures;

    // The directions each SRDO can have in the new configuration, by the index of its mapping: two while
    // it is a question which one it gets.
    private readonly Dictionary<ushort, SrdoDirection[]> _srdoDirections;

    private DcfMigration(DeviceDocument configuration, DeviceDocument? oldSheet, DeviceDocument newSheet, IReadOnlyList<MigrationRule> rules)
    {
        (_configuration, _oldSheet, _newSheet) = (configuration, oldSheet, newSheet);
        _nodeId = configuration.Commissioning!.NodeId;
        _rules = rules.ToDictionary(r => r.Object);
        _signatures = SrdoSignature.Right(configuration);
        _newSignatures = SrdoSignature.Right(newSheet);
        SortedDictionary<ParameterAddress, Entry> source = Read(configuration);
        _defaults = oldSheet is null ? source : Read(oldSheet);
        _target = Read(newSheet);

        // The new configuration does not get a value the new version has there.
        foreach (ParameterAddress address in _target.Keys.Where(a => a.Index == SrdoSignature.ConfirmationIndex).ToArray())
        {
            _target[address] = _target[address] with { ParameterValue = null };
        }

        Pair(source);
        FindOwnMappings(source);
        _srdoDirections = _target.Keys.Select(a => a.Index).Distinct().Where(PdoMappingEntry.IsSrdoMappingParameter).ToDictionary(m => m, m => DirectionsOf(m, source));
        MigrationItem[] items =
        [
            .. source.Select(e => Migrate(e.Key, e.Value)).OfType<MigrationItem>()
                .Concat(_target.Where(e => e.Value.IsWritable && !_pairs.ContainsValue(e.Key)).Select(e => Added(e.Key, e.Value, null)))
                .OrderBy(i => i.Source ?? i.Target),
        ];

        // Also a mapping that only the new version has can go against the direction of its SRDO.
        ushort[] mappings = [.. source.Keys.Concat(_target.Keys).Select(a => a.Index).Distinct().Where(PdoMappingEntry.IsAnyMappingParameter)];
        // An entry that goes alone into a place another mapping has in use is decided with that one only.
        MigrationItem[] first = items;
        Dictionary<ushort, ParameterAddress[]> arrived = mappings.ToDictionary(m => m, m => StrangersIn(m, source, first));
        HashSet<ParameterAddress> gone = [.. arrived.Values.SelectMany(a => a)];
        // What a mapping that can only be replaced takes with it does not go back to the one it came from.
        HashSet<ParameterAddress> taken = [];
        foreach (ushort mapping in mappings)
        {
            // Half of the old mapping and half of the new one is neither.
            ParameterAddress? direction = OpposingDirection(mapping, items);
            (ParameterAddress[] used, bool? fits) = Carry(mapping, source, items, direction is not null);
            bool isOne = direction is not null || IsFilledFromElsewhere(mapping);
            bool IsAsked(ParameterAddress address) => !taken.Contains(address) && (used.Contains(address) || (isOne && IsOf(mapping, address)));
            // An entry that comes alone from another mapping into a place that is in use makes neither of the two.
            ParameterAddress[] strangers = arrived[mapping];
            fits = strangers.Length > 0 ? null : fits;
            // Where the number of this mapping goes elsewhere itself, it is that place that has no room, not this one:
            // what arrives here is decided with the mapping it comes from.
            bool isHere = !_pairs.ContainsKey(new ParameterAddress(mapping, 0));
            ParameterAddress? number = fits is null && isHere ? NumberArriving(mapping) : null;
            bool IsPart(MigrationItem i) => i.Source is { } address
                && (address == direction || address == number || strangers.Contains(address) || (!gone.Contains(address) && !taken.Contains(address) && IsOf(mapping, address)));
            if (fits is null)
            {
                // Also an entry that came with the number of its mapping: the number does not stay, so neither does it.
                ParameterAddress[] with = [.. source.Keys.Where(a => number is not null && a.Index != mapping && _pairs.TryGetValue(a, out ParameterAddress to) && to.Index == mapping)
                    .Concat(CountedWhereTheNumberGoes(mapping, source, items))];
                taken.UnionWith(with);
                items = [.. items.Select(i => IsPart(i) || with.Contains(i.Source ?? default) ? OnlyReplaced(Together(i, mapping)) : i)];
            }
            else if (fits is false)
            {
                // If the direction alone is the question, show the conflict there as well.
                ParameterAddress?[] ways = direction is null ? [] : [direction];
                items = [.. items.Select(i => IsPart(i) ? Together(i, mapping) : i)
                    .Select(i => i.Source == NumberOf(mapping) && i.NeedsDecision ? i with { Outcome = MigrationOutcome.MappingBroken } : i)
                    .Select(i => i.Outcome == MigrationOutcome.DefaultChanged && ways.Contains(i.Source) ? i with { Outcome = MigrationOutcome.MappingBroken } : i)];
            }
            else if (items.Any(i => i.NeedsDecision && IsAsked(i.Source!.Value)))
            {
                // Where two mappings change their numbers, the number that can be kept is asked about with the
                // places the number of the new version would switch on where it arrives.
                // The same where the number there goes on to a third, and where the number is a question only
                // because it is asked about with its mapping.
                var own = new ParameterAddress(mapping, 0);
                MigrationItem[] asked = items;
                bool isAsked = asked.Where(i => i.Source == own).Where(IsPart).Select(i => Together(i, mapping)).Any(i => i.NeedsDecision);
                IEnumerable<ParameterAddress> movesOn = _pairs.Where(p => p.Key == own).Select(p => p.Value).Where(other => other != own).Where(_pairs.ContainsKey);
                ParameterAddress[] with = [.. movesOn.Where(_ => isAsked).SelectMany(_ => CountedWhereTheNumberGoes(mapping, source, asked))];
                taken.UnionWith(with);
                items = [.. items.Select(i => IsPart(i) || with.Contains(i.Source ?? default) ? Together(i, mapping) : i)];
            }

            // The number goes elsewhere and none arrives, or only one from an object that is no mapping and brings
            // no entries: the mapping has that number or the one of the new version, whatever is decided. What it
            // counts and is not what the new version has there cannot stay, and neither can a direction the
            // entries of the new version do not go with. A number the places of the new version cannot be counted
            // with does not stay either: the mapping has the one of the new version then.
            MigrationItem[] before = items;
            foreach (ParameterAddress alone in LeftWithoutItsNumber(mapping))
            {
                ParameterAddress? refused = Refused(alone, before);
                BigInteger counted = refused is null ? CountedAfter(alone, before) : MostCounted(alone, []);
                ParameterAddress?[] left = [refused, OpposingDirectionAt(mapping, before, counted), .. StayingWithin(alone, counted, source, before).Cast<ParameterAddress?>()];
                items = [.. items.Select(i => i.Source is not null && left.Contains(i.Source) ? OnlyReplaced(Together(i, mapping)) : i)];
            }
        }

        // A mapping is kept as a whole or not at all.
        HashSet<ushort?> cannotStay = [.. items.Where(i => i is { Mapping: not null, CanKeep: false }).Select(i => i.Mapping)];
        Items = [.. items.Select(i => cannotStay.Contains(i.Mapping) ? i with { CanKeep = false } : i)];
        Notes = [.. FindNotes(source)];
    }

    /// <summary>The node the configuration is for.</summary>
    public byte NodeId => _nodeId;

    /// <summary>The parameters, in the order of their addresses.</summary>
    public IReadOnlyList<MigrationItem> Items { get; }

    /// <summary>What is to be known beside the parameters.</summary>
    public IReadOnlyList<MigrationNote> Notes { get; }

    /// <summary>Looks at a configuration and the two versions of its device.</summary>
    /// <param name="configuration">The DCF or XDC.</param>
    /// <param name="oldSheet">The EDS or XDD it was made from; without it the defaults in the configuration count.</param>
    /// <param name="newSheet">The EDS, for an XDC the XDD, of the version to go to.</param>
    /// <param name="rules">What the maker of the device states about the step; may be empty.</param>
    /// <exception cref="ArgumentException">A document has another format than the others need, or the configuration no node-ID from 1 to 127.</exception>
    public static DcfMigration Analyze(DeviceDocument configuration, DeviceDocument? oldSheet, DeviceDocument newSheet, IReadOnlyList<MigrationRule> rules)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(newSheet);
        ArgumentNullException.ThrowIfNull(rules);
        if (!HasNodeId(configuration))
        {
            throw new ArgumentException("Not a configuration with a node-ID.", nameof(configuration));
        }

        if (!IsVersionFor(configuration, newSheet) || (oldSheet is not null && !IsVersionFor(configuration, oldSheet)))
        {
            throw new ArgumentException("A version of the device is described by an EDS for a DCF, and by an XDD for an XDC.", nameof(newSheet));
        }

        return new DcfMigration(configuration, oldSheet, newSheet, rules);
    }

    /// <summary>Whether a configuration says which node it is for, without which it cannot be migrated.</summary>
    /// <param name="configuration">The configuration.</param>
    public static bool HasNodeId(DeviceDocument configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return configuration.NodeId is not null;
    }

    /// <summary>
    /// Whether a file can describe a version of the device for a configuration: an EDS for a DCF and an XDD
    /// for an XDC. Across the two, what only one of them can say would be lost without a word.
    /// </summary>
    /// <param name="configuration">The configuration.</param>
    /// <param name="sheet">The file.</param>
    public static bool IsVersionFor(DeviceDocument configuration, DeviceDocument sheet)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(sheet);
        return sheet.Format == (configuration.Format.IsIni() ? DeviceDescriptionFormat.Eds : DeviceDescriptionFormat.Xdd);
    }

    /// <summary>
    /// The file a configuration was made from, looked for in its folder: the EDS a DCF names
    /// (<c>LastEDS</c>), or the XDD with the name of the XDC, which names none.
    /// </summary>
    /// <param name="configuration">The configuration.</param>
    /// <returns>The path; <see langword="null"/> when there is no such file.</returns>
    public static string? FindOldSheet(DeviceDocument configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        if (configuration.FilePath is not { } own)
        {
            return null;
        }

        // Some tools write a path, of the computer they ran on; only the name says something here.
        (string name, string extension) = configuration.Format.IsIni()
            ? (DataSheetResolver.NameIn(configuration.FileInfo.LastEds), ".eds")
            : (Path.GetFileNameWithoutExtension(own) + ".xdd", ".xdd");
        try
        {
            return DataSheetResolver.Find(own, name, extension);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The configuration may be an open document whose folder is gone.
            return null;
        }
    }

    /// <summary>
    /// Makes the new configuration: that of the new version for the same node, with the values taken
    /// over and decided. It is a new, unsaved document.
    /// </summary>
    /// <param name="documents">Creates the configuration.</param>
    /// <param name="decisions">What was decided, by the address in the old version.</param>
    /// <exception cref="InvalidOperationException">A decision is missing, keeps a value that cannot be kept, or differs within one mapping.</exception>
    public DeviceDocument Create(IDeviceDocumentService documents, IReadOnlyDictionary<ParameterAddress, MigrationDecision> decisions)
    {
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(decisions);
        return Fill(documents.CreateConfiguration(_newSheet, Options()).Configuration!, decisions);
    }

    /// <summary>
    /// What becomes of the signatures that are to be calculated, read from the configuration these decisions
    /// lead to: with a parameter that has no usable value there, a signature cannot be calculated.
    /// </summary>
    /// <param name="decisions">What was decided, by the address in the old version.</param>
    /// <returns><see langword="null"/> while a decision is open; empty when there is no such signature.</returns>
    public IReadOnlyList<MigratedSignature>? Signatures(IReadOnlyDictionary<ParameterAddress, MigrationDecision> decisions)
    {
        ArgumentNullException.ThrowIfNull(decisions);
        if (!Items.Any(i => i.Outcome == MigrationOutcome.Recalculated || i.IsDefaultCalculated))
        {
            return [];
        }

        if (Items.Any(i => i.NeedsDecision && !decisions.ContainsKey(i.Source!.Value)))
        {
            return null;
        }

        MigrationItem[] signatures = [.. Items.Where(i => IsCalculated(i, decisions))];

        DeviceDocument made = Fill(DcfFromEds.Convert(_newSheet.DataSheet!, string.Empty, Options()), decisions);
        Dictionary<int, Srdo> srdos = SrdoReader.Read(made).ToDictionary(s => s.Number);
        var values = ParameterValues.Of(made);
        return
        [
            .. from item in signatures
               let at = item.Target!.Value
               let srdo = srdos.GetValueOrDefault(at.SubIndex)
               select new MigratedSignature(
                   item,
                   srdo?.SignatureState == SrdoSignatureState.Matches,
                   values.Raw(made.ObjectDictionary.Objects[at.Index], at.SubIndex),
                   [.. srdo?.MissingValues.Select(m => new ParameterAddress(m.Index, m.SubIndex)) ?? []]),
        ];
    }

    // Also a signature somebody chose the one of the new version for: it is right for the parameters there only.
    private static bool IsCalculated(MigrationItem item, IReadOnlyDictionary<ParameterAddress, MigrationDecision> decisions)
        => item.Outcome == MigrationOutcome.Recalculated
            || (item is { NeedsDecision: true, IsDefaultCalculated: true } && decisions[item.Source!.Value].Choice == MigrationChoice.NewDefault);

    private DcfOptions Options()
    {
        ushort rate = _configuration.Configuration!.DeviceCommissioning.Baudrate;
        return new DcfOptions(_nodeId, DcfFromEds.BitRates.Contains(rate) ? rate : DcfFromEds.DefaultBitRate([]));
    }

    // Takes over into the configuration the new version gives for the node.
    private DeviceDocument Fill(DeviceConfigurationFile made, IReadOnlyDictionary<ParameterAddress, MigrationDecision> decisions)
    {
        DeviceConfigurationFile old = _configuration.Configuration!;
        DeviceCommissioning node = old.DeviceCommissioning;

        // A new configuration has its signatures calculated already, for the parameters of the new version alone.
        foreach (int number in _newSignatures.Keys)
        {
            made.ObjectDictionary.Objects[SrdoSignature.Index].SubObjects[(byte)number].ParameterValue
                = _newSheet.ObjectDictionary.Objects[SrdoSignature.Index].SubObjects[(byte)number].ParameterValue;
        }

        TakeOverNode(node, made.DeviceCommissioning);
        TakeOverSections(old, made);
        TakeOverKeys(old, made);

        foreach (MigrationItem item in Items.Where(i => i.Source is not null && i.Target is not null))
        {
            MigrationDecision? decision = decisions.GetValueOrDefault(item.Source!.Value);
            if (item.NeedsDecision && (decision is null || (decision.Choice == MigrationChoice.Keep && !item.CanKeep)))
            {
                throw new InvalidOperationException($"Nothing that can be done was decided about {item.Source}.");
            }

            if (item.IsDefaultOnly && decision!.Choice != MigrationChoice.NewDefault)
            {
                throw new InvalidOperationException($"The new version has no place for all entries of the mapping {item.Source}; only its own can be chosen.");
            }

            if (DecidedWith(item).Any(i => decisions.GetValueOrDefault(i.Source!.Value)?.Choice != decision?.Choice))
            {
                throw new InvalidOperationException($"The entries of the mapping {item.Source} were decided differently.");
            }

            // What the new version starts with is in the new configuration already. An own mapping is
            // written as a whole: what it leaves at the old default may have another one now.
            bool isTaken = item.Outcome switch
            {
                MigrationOutcome.Unchanged or MigrationOutcome.ByRule => item.IsConfigured || (_ownMappings.Contains(item.Source.Value.Index) && !MovedOut(item.Source.Value)),
                MigrationOutcome.New or MigrationOutcome.ReadOnly or MigrationOutcome.Recalculated or MigrationOutcome.ConfirmationDropped => false,
                _ => decision!.Choice != MigrationChoice.NewDefault,
            };
            if (isTaken && !IsConfirmation(item.Source.Value, item.Target!.Value))
            {
                SetValue(made, item.Target!.Value, item.NewValue(decision));
            }
        }

        string fileName = MigratedName(_configuration.FileName);
        made.FileInfo.FileName = fileName;
        DeviceDocument document = DeviceDocument.ForNewConfiguration(fileName, made, _configuration.Format);
        int[] recalculated = [.. Items.Where(i => IsCalculated(i, decisions)).Select(i => (int)i.Target!.Value.SubIndex)];
        Srdo[] srdos = [.. SrdoReader.Read(document).Where(s => recalculated.Contains(s.Number))];
        foreach (Srdo srdo in srdos)
        {
            SrdoSignature.Store(document, srdo)?.Apply();
        }

        return document;
    }

    /// <summary>The name of the file that is made from another: <c>valve-migrated.dcf</c> from <c>valve.dcf</c>.</summary>
    /// <param name="fileName">The name, or the path, of the configuration.</param>
    public static string MigratedName(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        return $"{Path.GetFileNameWithoutExtension(fileName)}-migrated{Path.GetExtension(fileName).ToLowerInvariant()}";
    }

    /// <summary>
    /// The decisions about another configuration that answer a question of this one as well: the same
    /// parameter with the same values in both. A PDO mapping is answered as a whole or not at all.
    /// </summary>
    /// <param name="other">The migration that was decided about.</param>
    /// <param name="decisions">What was decided there, by the address in the old version.</param>
    public IReadOnlyDictionary<ParameterAddress, MigrationDecision> DecisionsLike(DcfMigration other, IReadOnlyDictionary<ParameterAddress, MigrationDecision> decisions)
    {
        ArgumentNullException.ThrowIfNull(other);
        ArgumentNullException.ThrowIfNull(decisions);
        Dictionary<ParameterAddress, MigrationItem> decided = other.Items
            .Where(i => i.NeedsDecision && decisions.ContainsKey(i.Source!.Value)).ToDictionary(i => i.Source!.Value);
        return Items
            .Where(i => i.NeedsDecision && DecidedWith(i).All(m => decided.TryGetValue(m.Source!.Value, out MigrationItem? same) && m.AsksSameAs(same)))
            .ToDictionary(i => i.Source!.Value, i => decisions[i.Source!.Value]);
    }

    /// <summary>
    /// The parameters that a decision about <paramref name="item"/> covers: itself, or all entries of its
    /// PDO or SRDO mapping that differ, because half of one mapping and half of another is neither.
    /// </summary>
    /// <param name="item">One of <see cref="Items"/>.</param>
    public IEnumerable<MigrationItem> DecidedWith(MigrationItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Mapping is { } mapping ? Items.Where(i => i.Mapping == mapping) : [item];
    }

    // The default an entry has for the node, or null when it states none.
    private string? DefaultOf(Entry entry)
        => DcfFromEds.ConfiguredValue(entry.ParameterValue, entry.DefaultValue, entry.DataType, _nodeId) is { } text && !string.IsNullOrWhiteSpace(text) ? text.Trim() : null;

    // The DCF's own ParameterValue is the value, not the default.
    private string? OldDefaultOf(ParameterAddress address, Entry inDcf)
        => _defaults.TryGetValue(address, out Entry? entry) && entry.IsSub == inDcf.IsSub
            ? DefaultOf(_oldSheet is null ? entry with { ParameterValue = null } : entry)
            : DefaultOf(inDcf with { ParameterValue = null });

    // A rule comes first; without one an entry stays where it is, unless a rule moves another there.
    // An object that got or lost its sub-objects is not the same any more.
    private void Pair(SortedDictionary<ParameterAddress, Entry> source)
    {
        HashSet<ParameterAddress> taken = [];
        foreach (MigrationRule rule in _rules.Values.Where(r => r.MovedTo is not null && source.ContainsKey(r.Object)))
        {
            ParameterAddress target = rule.MovedTo!.Value;
            if (_target.ContainsKey(target))
            {
                _pairs[rule.Object] = target;
                taken.Add(target);
            }
        }

        foreach ((ParameterAddress address, Entry entry) in source)
        {
            if (_rules.GetValueOrDefault(address)?.MovedTo is null && !taken.Contains(address)
                && _target.TryGetValue(address, out Entry? same) && same.IsSub == entry.IsSub)
            {
                _pairs[address] = address;
            }
        }
    }

    // Either all of a mapping is what the old version had, or it is somebody's own.
    private void FindOwnMappings(SortedDictionary<ParameterAddress, Entry> source)
    {
        foreach ((ParameterAddress address, Entry entry) in source.Where(e => PdoMappingEntry.IsAnyMappingParameter(e.Key.Index)))
        {
            if (IsOwn(address, entry))
            {
                _ownMappings.Add(address.Index);
            }
        }
    }

    // The number of entries and the entries that take the places it counts in the new version, and whether
    // they fit there. Null: something of the mapping has no place, and it would count what is not there.
    // False: the number would switch on an entry of the new version that the old mapping does not have, one
    // that the new version leaves off and cannot map, or an empty one.
    private (ParameterAddress[] Used, bool? Fits) Carry(ushort mapping, SortedDictionary<ParameterAddress, Entry> source, MigrationItem[] items, bool isOpposed)
    {
        ParameterAddress count = NumberOf(mapping);
        if (_pairs.ContainsValue(count) && !_pairs.ContainsKey(count))
        {
            // A rule moved the number of another mapping there. It is decided about where it comes from, unless
            // it counts entries that stay here: half of each mapping is neither.
            return ([], CountsWhatStays(mapping, source, items) ? null : true);
        }

        if (MovedOut(count))
        {
            // A rule moved the number to an object that is no mapping. It counts nothing there: it is a value
            // like any other, and the mapping has the number of the new version.
            return ([], true);
        }

        string? stated = source.TryGetValue(count, out Entry? counter) ? counter.Value ?? OldDefaultOf(count, counter) : null;
        if (stated is null && isOpposed)
        {
            // The new version says what is in use. Its mapping stays on whatever is answered, so a direction
            // that does not go with it cannot be kept.
            return ([], null);
        }

        // The number itself, 0 as well, says what the entries are worth.
        bool isLost = stated is not null && !Arrives(count, counter!);
        if (isLost || (_pairs.TryGetValue(count, out ParameterAddress to) && to.SubIndex > 0))
        {
            return ([], null);
        }

        if (CounterOf(count) is not { } counterThere || (stated ?? DefaultOf(_target[counterThere])) is not { } text)
        {
            return ([], true);
        }

        // A rule may say that the new version counts another number than the old one stated.
        ushort? type = (counter ?? _target[counterThere]).DataType;
        BigInteger? old = Number(text, type);
        BigInteger? number = Number(Convert(text, stated is null ? null : _rules.GetValueOrDefault(count), type, type).Value ?? text, type);
        bool isSrdo = PdoMappingEntry.IsSrdoMappingParameter(counterThere.Index);
        if (number is not { } counted || counted < 0 || counted > (isSrdo ? SrdoReader.MaxEntries : Pdo.FrameBits))
        {
            // It was no number of entries before, or a rule made it none.
            bool previousCount = count.SubIndex == 0 && PdoMappingEntry.IsAnyMappingParameter(count.Index)
                && PdoMappingEntry.IsSrdoMappingParameter(count.Index) == isSrdo;
            bool multiplexed = !isSrdo && (number == 254 || number == 255);
            return ([], number == old && (previousCount || multiplexed) ? true : null);
        }

        if (counted.IsZero)
        {
            // Nothing is in use. Where the number is a question, the entries are part of it.
            return ([count], true);
        }

        // What counts is where an entry goes: a rule can move one into a place that is counted, or out of it.
        BigInteger last = BigInteger.Max(old ?? 0, counted);
        ParameterAddress[] inUse = [.. source.Keys.Where(a => a != count && IsOf(mapping, a) && PlaceOf(mapping, a) > 0 && PlaceOf(mapping, a) <= last)];
        ParameterAddress[] landed = [.. inUse.Where(a => Arrives(a, source[a]) && _pairs[a].Index == counterThere.Index && _pairs[a].SubIndex > 0 && _pairs[a].SubIndex <= counted)];
        ParameterAddress[] used = [count, .. landed];
        ParameterAddress[] places = [.. Enumerable.Range(1, (int)counted).Select(n => new ParameterAddress(counterThere.Index, (byte)n))];
        if (!places.All(_target.ContainsKey) || (landed.Length < places.Length && landed.Length < inUse.Length))
        {
            return (used, null);
        }

        // A rule can change the frame or an SRDO pair through the number, a single entry or a place left to
        // the new version because its entry went elsewhere. What is in use then is judged as a whole, the
        // entries of the new version and the ones that are taken over.
        // A change of place can split a pair. Even without rules the sheet can name a different inverted object.
        bool isChanged = used.Any(a => _pairs.GetValueOrDefault(a, a) != a) || used.Any(ConvertsValue)
            || (landed.Length < places.Length && source.Keys.Where(a => a.Index == mapping && a.SubIndex > 0 && a.SubIndex <= last).Any(MovedOut));
        if ((isChanged || (isSrdo && counted.IsEven)) && !CanCountHere(counterThere, counted, items, checkAccess: isChanged))
        {
            return (used, null);
        }

        if (isOpposed && landed.Length == 0)
        {
            // All entries are the ones of the new version, and they do not go with the old direction.
            return (used, null);
        }

        BigInteger own = Number(DefaultOf(_target[counterThere]) ?? "0", _target[counterThere].DataType) ?? 0;
        return (used, landed.Count(a => (source[a].Value ?? OldDefaultOf(a, source[a])) is not null) == places.Length
            && places.All(p => TakesUsableEntry(p, p.SubIndex > own, items.FirstOrDefault(i => i.Target == p)?.Kept)));
    }

    private bool ConvertsValue(ParameterAddress address) => _rules.GetValueOrDefault(address) is { ConvertsValue: true };

    // The number or an entry of a mapping that a rule moves to an object that is no mapping. It is no part of the
    // mapping any more: what is decided about the mapping does not decide about it, and it is written only where
    // it was set.
    private bool MovedOut(ParameterAddress address)
        => PdoMappingEntry.IsAnyMappingParameter(address.Index)
            && _pairs.TryGetValue(address, out ParameterAddress to) && !PdoMappingEntry.IsAnyMappingParameter(to.Index);

    // Whether a parameter is part of a mapping: its own ones, and what a rule moves there from an object that is
    // no mapping itself. What comes from another mapping is decided about with that one.
    private bool IsOf(ushort mapping, ParameterAddress address)
        => (address.Index == mapping && !MovedOut(address))
            || (!PdoMappingEntry.IsAnyMappingParameter(address.Index) && _pairs.TryGetValue(address, out ParameterAddress to) && to.Index == mapping);

    // The number of entries that a rule moves to a mapping from another place.
    private ParameterAddress? NumberArriving(ushort mapping)
    {
        var own = new ParameterAddress(mapping, 0);
        return _pairs.Where(p => p.Value == own && p.Key != own).Select(p => (ParameterAddress?)p.Key).FirstOrDefault();
    }

    // Whether the number that can be there counts an entry of the old mapping that is not the one of the new
    // version. The number is the one that arrives or the new default: which of them it becomes is decided
    // with the mapping it comes from, and a number that cannot be set stays what the new version has.
    private bool CountsWhatStays(ushort mapping, SortedDictionary<ParameterAddress, Entry> source, MigrationItem[] items)
    {
        var own = new ParameterAddress(mapping, 0);
        BigInteger counted = MostCounted(own, items);
        return source.Keys.Where(a => a != own && IsOf(mapping, a)).Any(a => EndsWithin(a, mapping, counted) && !IsAsInNewVersion(_pairs[a], items));
    }

    // The number of the mapping goes to another one alone and becomes the one of the new version there. What that
    // mapping keeps in the places this number counts, and is not what the new version has, cannot stay either.
    private ParameterAddress[] CountedWhereTheNumberGoes(ushort mapping, SortedDictionary<ParameterAddress, Entry> source, MigrationItem[] items)
    {
        var own = new ParameterAddress(mapping, 0);
        IEnumerable<ParameterAddress> goes = _pairs.Where(p => p.Key == own).Select(p => p.Value)
            .Where(to => to.Index != mapping).Where(to => PdoMappingEntry.IsAnyMappingParameter(to.Index)).Where(to => to.SubIndex == 0).Where(_target.ContainsKey);
        return [.. goes.SelectMany(to => StayingWithin(to, MostCounted(to, []), source, items))];
    }

    // A number that another mapping brings comes with what that mapping says about its entries; one from any
    // other object, or none, leaves the entries that are here.
    private IEnumerable<ParameterAddress> LeftWithoutItsNumber(ushort mapping)
    {
        var own = new ParameterAddress(mapping, 0);
        return _pairs.Where(p => p.Key == own).Where(p => p.Value != own).Select(_ => own).Where(_target.ContainsKey)
            .Where(_ => NumberArriving(mapping) is not { } arriving || !PdoMappingEntry.IsAnyMappingParameter(arriving.Index));
    }

    // What the number is afterwards: what arrives there unasked, and else the most that an answer can make it.
    private BigInteger CountedAfter(ParameterAddress number, MigrationItem[] items)
    {
        MigrationItem[] arriving = [.. items.Where(i => i.Target == number).Where(i => i.Outcome is MigrationOutcome.Unchanged or MigrationOutcome.ByRule)];
        return arriving.Select(i => i.Kept).OfType<string>().Select(v => Number(v, _target[number].DataType)).OfType<BigInteger>()
            .DefaultIfEmpty(MostCounted(number, items)).Max();
    }

    // The number that arrives where the places of the new version cannot be counted with it.
    private ParameterAddress? Refused(ParameterAddress number, MigrationItem[] items)
        => items.Where(i => i.Target == number).Where(i => NumbersOf(i, number).Any(n => !CanCountHere(number, n, []))).Select(i => i.Source).FirstOrDefault();

    private IEnumerable<BigInteger> NumbersOf(MigrationItem item, ParameterAddress number)
        => new[] { item.Kept }.OfType<string>().Select(v => Number(v, _target[number].DataType)).OfType<BigInteger>();

    // Whether a mapping of the new version can have that number of entries with the places as the new version
    // has them: all of them are there and name an entry, what the new version leaves off can be used, the
    // entries fit into one frame, and an SRDO has whole pairs of an entry and its inverted one. The places have
    // what the items put there, and what the new version has where no item does.
    private bool CanCountHere(ParameterAddress number, BigInteger proposed, MigrationItem[] items, bool checkAccess = true)
    {
        BigInteger standard = MostCounted(number, []);
        ParameterAddress[] places = [.. _target.Keys.Where(p => p.Index == number.Index && p.SubIndex > 0 && p.SubIndex <= proposed)];
        if (proposed == standard && places.All(p => IsAsInNewVersion(p, items)))
        {
            return true;
        }

        bool isSrdo = PdoMappingEntry.IsSrdoMappingParameter(number.Index);
        PdoMappingEntry[] mapped = [.. places.Select(p => PdoMappingEntry.Parse(EntryAt(p, items), _nodeId)).OfType<PdoMappingEntry>()];
        if (mapped.Length != proposed || mapped.Any(m => m.BitLength == 0) || (isSrdo && !proposed.IsEven)
            || (checkAccess && places.Where(p => p.SubIndex > standard).Any(p => !TakesUsableEntry(p, true, EntryAt(p, items)))))
        {
            return false;
        }

        // The two halves of an SRDO go in a frame each.
        PdoMappingEntry[] frame = isSrdo ? [.. mapped.Where((_, i) => i % 2 == 0)] : mapped;
        PdoMappingEntry[] inverted = isSrdo ? [.. mapped.Where((_, i) => i % 2 == 1)] : [];
        return frame.Sum(m => m.BitLength) <= Pdo.FrameBits && frame.Zip(inverted).All(pair => IsPair(pair.First, pair.Second));
    }

    private string? EntryAt(ParameterAddress place, MigrationItem[] items)
        => items.Where(i => i.Target == place).Where(i => i.Outcome is not (MigrationOutcome.ReadOnly or MigrationOutcome.New)).Select(i => i.Kept)
            .Append(DefaultOf(_target[place])).FirstOrDefault(v => v is not null);

    private bool IsPair(PdoMappingEntry plain, PdoMappingEntry inverted)
        => plain.BitLength == inverted.BitLength && new[] { SrdoMapping.InvertedOf(_newSheet, plain.Index, plain.SubIndex) }.OfType<InvertedSrad>()
            .All(named => named == new InvertedSrad(inverted.Index, inverted.SubIndex));

    private IEnumerable<ParameterAddress> StayingWithin(ParameterAddress number, BigInteger counted, SortedDictionary<ParameterAddress, Entry> source, MigrationItem[] items)
    {
        return source.Keys.Where(a => IsOf(number.Index, a)).Where(a => EndsWithin(a, number.Index, counted))
            .Where(a => _pairs[a].SubIndex > 0).Where(a => !IsAsInNewVersion(_pairs[a], items));
    }

    // The entries of other mappings that a rule moves into counted places of this one without the number of
    // their mapping, and that are not what the new version has there. A place behind the number is not in use.
    private ParameterAddress[] StrangersIn(ushort mapping, SortedDictionary<ParameterAddress, Entry> source, MigrationItem[] items)
    {
        var own = new ParameterAddress(mapping, 0);
        if (!_target.ContainsKey(own))
        {
            return [];
        }

        ParameterAddress[] arriving = [.. source.Keys.Where(a => a.Index != mapping && IsMappingEntry(a) && _pairs.GetValueOrDefault(new ParameterAddress(a.Index, 0)) != own)];
        BigInteger counted = MostCounted(own, items);
        return [.. arriving.Where(a => EndsWithin(a, mapping, counted) && _pairs[a].SubIndex > 0 && !IsAsInNewVersion(_pairs[a], items))];
    }

    private BigInteger MostCounted(ParameterAddress number, MigrationItem[] items)
    {
        Entry next = _target[number];
        IEnumerable<string?> possible = items.Where(i => i.Target == number).Select(i => i.Kept).Append(DefaultOf(next));
        return possible.Max(v => v is null ? 0 : Number(v, next.DataType) ?? 0);
    }

    // Also an entry that a rule puts into the mapping from an object that is no mapping ends in a place there.
    private bool EndsWithin(ParameterAddress address, ushort mapping, BigInteger counted)
        => _pairs.TryGetValue(address, out ParameterAddress to) && to.Index == mapping && to.SubIndex <= counted;

    // Nothing is written to a place the new version fixes, or to one that was fixed and no longer is: it stays
    // what the new version has.
    private bool IsAsInNewVersion(ParameterAddress place, MigrationItem[] items)
        => items.Where(i => i.Target == place).Where(i => i.Outcome is not (MigrationOutcome.ReadOnly or MigrationOutcome.New))
            .All(i => Same(i.Kept, _target[place].DataType, DefaultOf(_target[place]), _target[place].DataType));

    // A rule that puts something else into a mapping makes a new one of it, which is one question.
    private bool IsFilledFromElsewhere(ushort mapping)
        => _pairs.Any(p => p.Value.Index == mapping && p.Value.SubIndex > 0 && !PdoMappingEntry.IsAnyMappingParameter(p.Key.Index));

    private byte PlaceOf(ushort mapping, ParameterAddress address) => address.Index == mapping ? address.SubIndex : _pairs[address].SubIndex;

    // Where the configuration has the number of entries of a mapping.
    private ParameterAddress NumberOf(ushort mapping)
    {
        var own = new ParameterAddress(mapping, 0);
        return _pairs.ContainsKey(own) ? own : _pairs.Where(p => p.Value == own && IsOf(mapping, p.Key)).Select(p => p.Key).DefaultIfEmpty(own).First();
    }

    // The number of entries in the new version, also of a mapping that had none in the old one.
    private ParameterAddress? CounterOf(ParameterAddress count)
    {
        if (_pairs.TryGetValue(count, out ParameterAddress there))
        {
            return there;
        }

        return _target.ContainsKey(count) ? count : null;
    }

    // What the new version has in use itself is its own matter, unless it is only wrong because the SRDO
    // keeps another direction. An empty place, 0, is no entry to be counted.
    private bool TakesUsableEntry(ParameterAddress place, bool isSwitchedOn, string? kept)
    {
        Entry next = _target[place];
        string? standard = DefaultOf(next);
        string? entry = kept ?? standard;
        PdoMappingEntry? named = PdoMappingEntry.Parse(entry, _nodeId);
        if (!isSwitchedOn && Same(entry, next.DataType, standard, next.DataType))
        {
            return named is not { } own || !OnlyInOwnDirection(own, place.Index);
        }

        return named is { } mapped && CanBeMapped(mapped, place.Index);
    }

    private bool OnlyInOwnDirection(PdoMappingEntry mapped, ushort parameter)
        => PdoMappingEntry.IsSrdoMappingParameter(parameter) && !CanBeMapped(mapped, parameter) && CanBeMapped(mapped, parameter, [OwnDirectionOf(parameter)]);

    // The direction that is taken over for an SRDO when the mapping of the new version does not work with
    // it. The two are one question then: neither goes with the other version's half.
    private ParameterAddress? OpposingDirection(ushort mapping, MigrationItem[] items)
        => OpposingDirectionAt(_pairs.TryGetValue(new ParameterAddress(mapping, 0), out ParameterAddress to) ? to.Index : mapping, items, null);

    // The same for the mapping parameter of the new version itself, with the number it has there.
    private ParameterAddress? OpposingDirectionAt(ushort there, MigrationItem[] items, BigInteger? counted)
    {
        if (!PdoMappingEntry.IsSrdoMappingParameter(there) || !_target.TryGetValue(new ParameterAddress(there, 0), out Entry? counter))
        {
            return null;
        }

        BigInteger own = counted ?? Number(DefaultOf(counter) ?? "0", counter.DataType) ?? 0;
        return _target.Where(e => e.Key.Index == there && e.Key.SubIndex > 0 && e.Key.SubIndex <= own)
            .Any(e => PdoMappingEntry.Parse(DefaultOf(e.Value), _nodeId) is { } mapped && OnlyInOwnDirection(mapped, there))
            ? items.First(i => i.Target == DirectionOf(there)).Source
            : null;
    }

    private static ParameterAddress DirectionOf(ushort mapping) => new((ushort)(mapping - SrdoReader.MappingOffset), 1);

    private SrdoDirection OwnDirectionOf(ushort mapping)
        => _target.TryGetValue(DirectionOf(mapping), out Entry? entry) ? Direction(DefaultOf(entry), entry) : SrdoDirection.Unknown;

    private SrdoDirection Direction(string? value, Entry entry) => SrdoReader.DirectionOf(value is null ? null : Number(value, entry.DataType));

    // Whether the new version can map what an entry names into that mapping parameter: the object with its
    // length, and in the direction of the parameter. A dummy entry fills a gap only in what is received.
    private bool CanBeMapped(PdoMappingEntry mapped, ushort parameter, SrdoDirection[]? directions = null)
    {
        bool isSrdo = PdoMappingEntry.IsSrdoMappingParameter(parameter);
        PdoDirection direction = parameter < FirstTransmitMapping ? PdoDirection.Receive : PdoDirection.Transmit;
        if (mapped.IsDummy)
        {
            return mapped.BitLength > 0 && (isSrdo || direction == PdoDirection.Receive);
        }

        if (!_target.TryGetValue(new ParameterAddress(mapped.Index, mapped.SubIndex), out Entry? entry)
            || (DataTypeLimits.Of(entry.DataType) is { } limits && limits.BitLength != mapped.BitLength))
        {
            return false;
        }

        return isSrdo
            ? entry.IsSrdoMappable && (directions ?? _srdoDirections[parameter]).All(d => SrdoMapping.Fits(entry.Access, d))
            : entry.IsMappable && PdoMapping.Fits(entry.Access, entry.Mode, direction);
    }

    // The communication parameter states the direction, and it is migrated like any other parameter.
    private SrdoDirection[] DirectionsOf(ushort mapping, SortedDictionary<ParameterAddress, Entry> source)
    {
        ParameterAddress direction = DirectionOf(mapping);
        if (!_target.TryGetValue(direction, out Entry? next))
        {
            return [];
        }

        MigrationItem? item = source.Where(e => _pairs.TryGetValue(e.Key, out ParameterAddress to) && to == direction).Select(e => Migrate(e.Key, e.Value)).FirstOrDefault();
        string?[] values = item switch
        {
            null or { Outcome: MigrationOutcome.ReadOnly or MigrationOutcome.New } => [DefaultOf(next)],
            { NeedsDecision: true, CanKeep: true } => [item.Kept, item.NewDefault],
            { NeedsDecision: true } => [item.NewDefault],
            _ => [item.Kept],
        };
        return [.. values.Select(v => Direction(v, next))];
    }

    private bool Arrives(ParameterAddress address, Entry entry)
    {
        if (!_pairs.TryGetValue(address, out ParameterAddress target))
        {
            return false;
        }

        Entry next = _target[target];
        return (next.IsWritable && (entry.IsWritable || IsOwn(address, entry)))
            || IsFixedAt(target, address, entry, entry.Value ?? OldDefaultOf(address, entry));
    }

    // Whether the new version has the value already, as a rule converts it or moves the object it maps.
    private bool IsFixedAt(ParameterAddress target, ParameterAddress address, Entry entry, string? value)
    {
        Entry next = _target[target];
        string? kept = value is null ? null : Convert(value, _rules.GetValueOrDefault(address), entry.DataType, next.DataType).Value;
        if (IsMappingEntry(target))
        {
            kept = Follow(kept, target.Index).Value;
        }

        return Same(kept, next.DataType, DefaultOf(next), next.DataType);
    }

    private static bool IsMappingEntry(ParameterAddress address) => PdoMappingEntry.IsAnyMappingParameter(address.Index) && address.SubIndex > 0;

    // An entry that is decided about with its whole mapping. Nothing to ask where the new version has the same one.
    private MigrationItem Together(MigrationItem item, ushort mapping)
        => item.NeedsDecision ? item with { Mapping = mapping }
            : item.Outcome is MigrationOutcome.Unchanged or MigrationOutcome.ByRule && !Same(item.Kept, item.NewType, item.NewDefault, item.NewType)
                ? item with { Outcome = MigrationOutcome.MappingBroken, Mapping = mapping }
                : item;

    private static MigrationItem OnlyReplaced(MigrationItem item)
        => item.NeedsDecision ? item with { Outcome = MigrationOutcome.MappingBroken, CanKeep = false, IsDefaultOnly = true } : item;

    private bool IsOwn(ParameterAddress address, Entry entry)
        => entry.Value is not null && !Same(entry.Value, entry.DataType, OldDefaultOf(address, entry), entry.DataType);

    private MigrationItem? Migrate(ParameterAddress address, Entry entry)
    {
        string? oldDefault = OldDefaultOf(address, entry);
        string? value = entry.Value ?? oldDefault;
        bool isOwn = IsOwn(address, entry);
        MigrationRule? rule = _rules.GetValueOrDefault(address);
        if (!_pairs.TryGetValue(address, out ParameterAddress target))
        {
            // What could not be set was no parameter; the new version simply does not have it.
            return entry.IsWritable || isOwn
                ? new MigrationItem(MigrationOutcome.Removed, address, null, entry.Name, value, entry.Value is not null, oldDefault, OldType: entry.DataType, Rule: rule)
                : null;
        }

        Entry next = _target[target];
        string? newDefault = DefaultOf(next);
        var item = new MigrationItem(
            MigrationOutcome.Unchanged, address, target, next.Name, value, entry.Value is not null, oldDefault, newDefault, OldType: entry.DataType, NewType: next.DataType, Rule: rule, IsDefaultCalculated: IsNewSignature(target));
        if (IsConfirmation(address, target) && entry.Value is { } confirmation && Number(confirmation, entry.DataType) is not { IsZero: true })
        {
            // It confirms the parameters it was written with, wherever a rule takes it or brings it from, and is lost also
            // where the new version starts with the same.
            return item with { Outcome = MigrationOutcome.ConfirmationDropped };
        }

        if (!next.IsWritable)
        {
            return entry.Value is not null && (entry.IsWritable || isOwn) && !IsFixedAt(target, address, entry, value)
                ? item with { Outcome = MigrationOutcome.ReadOnly }
                : null;
        }

        // One that was wrong before is taken over like any other value: nobody confirmed those parameters.
        // A rule that replaces other values says nothing about this one, and neither does one that calculates nothing.
        if (address == target && address.Index == SrdoSignature.Index && _signatures.ContainsKey(address.SubIndex)
            && !ChangesValue(rule, value, entry.DataType))
        {
            return item with { Outcome = MigrationOutcome.Recalculated };
        }

        if (!entry.IsWritable && !isOwn)
        {
            return Added(target, next, address);
        }

        if (IsConfirmation(address, target))
        {
            return entry.Value is { } unconfirmed && !Same(unconfirmed, entry.DataType, newDefault, next.DataType) ? item with { Outcome = MigrationOutcome.ConfirmationDropped }
                : newDefault is null ? null : item with { Kept = newDefault };
        }

        return value is null
            ? (newDefault is null ? null : item with { Kept = newDefault, Outcome = IsNewSignature(target) ? MigrationOutcome.Recalculated : MigrationOutcome.Unchanged })
            : Migrate(item, entry, next, value);
    }

    private static bool IsConfirmation(ParameterAddress source, ParameterAddress target)
        => source.Index == SrdoSignature.ConfirmationIndex || target.Index == SrdoSignature.ConfirmationIndex;

    private bool IsNewSignature(ParameterAddress target) => target.Index == SrdoSignature.Index && _newSignatures.ContainsKey(target.SubIndex);

    // The first thing that speaks against taking the value over is the one to say.
    private MigrationItem Migrate(MigrationItem item, Entry entry, Entry next, string value)
    {
        (ParameterAddress address, ParameterAddress target) = (item.Source!.Value, item.Target!.Value);
        // What names an object is what ends in a mapping, also where a rule moves it there from elsewhere. An
        // entry that a rule moves out of a mapping is a number where it goes.
        bool isMapping = IsMappingEntry(target);
        (string? kept, bool isConverted) = Convert(value, item.Rule, entry.DataType, next.DataType);
        string? standard = item.OldDefault is { } text ? Convert(text, item.Rule, entry.DataType, next.DataType).Value : null;
        bool follows = false, isBroken = false;

        // Of a mapping that follows the old default all open entries are one question. In an own mapping
        // the rest is taken over, and only what cannot be is asked for.
        bool isOfMapping = PdoMappingEntry.IsAnyMappingParameter(address.Index) && !MovedOut(address);
        bool isOwnMapping = isOfMapping && _ownMappings.Contains(address.Index);
        item = item with { Mapping = isOfMapping && !isOwnMapping ? address.Index : null };
        if (isMapping)
        {
            (kept, follows, isBroken) = Follow(kept, target.Index);
            (standard, _, _) = Follow(standard, target.Index);
        }

        if (kept is not { } proposal)
        {
            // Without a rule for the value it is the other data type that has no such number. It is shown, but cannot be kept.
            return isConverted ? item with { Outcome = MigrationOutcome.RuleFailed } : item with { Outcome = MigrationOutcome.DataTypeChanged, Kept = value.Trim() };
        }

        bool fits = Fits(proposal, next.DataType);
        item = item with { Kept = proposal, CanKeep = fits };
        MigrationItem done = item with { Outcome = follows || address != target || isConverted ? MigrationOutcome.ByRule : MigrationOutcome.Unchanged, Mapping = null };
        bool isNewDefault = Same(proposal, next.DataType, item.NewDefault, next.DataType);
        if (!fits || (entry.DataType != next.DataType && !isNewDefault && !isConverted))
        {
            return item with { Outcome = MigrationOutcome.DataTypeChanged };
        }

        // Nothing to decide where both ways lead to the same value. What nobody configured is the signature of the
        // new version then, and not one that is kept.
        if (isNewDefault)
        {
            return item is { IsDefaultCalculated: true, IsConfigured: false } ? done with { Outcome = MigrationOutcome.Recalculated } : done;
        }

        if (isBroken)
        {
            return item with { Outcome = MigrationOutcome.MappingBroken };
        }

        if (ValueLimits.Of(next.DataType, next.LowLimit, next.HighLimit, _nodeId) is { } limits && !limits.Allows(proposal))
        {
            return item with { Outcome = MigrationOutcome.OutOfRange, Range = limits.Range };
        }

        if (!Same(proposal, next.DataType, standard, next.DataType) || isOwnMapping)
        {
            return done;
        }

        return item with { Outcome = MigrationOutcome.DefaultChanged };
    }

    private MigrationItem Added(ParameterAddress address, Entry entry, ParameterAddress? source)
        => new(IsNewSignature(address) ? MigrationOutcome.Recalculated : MigrationOutcome.New, source, address, entry.Name, NewDefault: DefaultOf(entry), NewType: entry.DataType);

    // A mapping entry names an object. It follows one that a rule moved, and it is broken when the new
    // version cannot map what it names.
    private (string? Value, bool Follows, bool IsBroken) Follow(string? mapping, ushort parameter)
    {
        if (PdoMappingEntry.Parse(mapping, _nodeId) is not { } mapped)
        {
            return (mapping, false, false);
        }

        var from = new ParameterAddress(mapped.Index, mapped.SubIndex);
        if (!_pairs.TryGetValue(from, out ParameterAddress to))
        {
            to = from;
        }

        bool isBroken = !CanBeMapped(new PdoMappingEntry(to.Index, to.SubIndex, mapped.BitLength), parameter);
        return to == from
            ? (mapping, false, isBroken)
            : (string.Create(CultureInfo.InvariantCulture, $"0x{to.Index:X4}{to.SubIndex:X2}{mapped.BitLength:X2}"), true, isBroken);
    }

    // The value in the new version, written for the data type it has there, and whether the rule says what it
    // is. A rule that replaces other values says nothing about this one.
    private (string? Value, bool IsConverted) Convert(string value, MigrationRule? rule, ushort? from, ushort? to)
    {
        if (Replacement(value, rule, from) is { } replaced)
        {
            return (replaced.To.Trim(), true);
        }

        if (rule is { Factor: null, Offset: null } or null)
        {
            return (Transcribe(value, from, to), false);
        }

        // A rule that leaves the number as it is does not make one of it that the data type has.
        if (Exact(value, from) is not { } number || (IsIdentity(rule) && Transcribe(value, from, to) is null))
        {
            return (null, true);
        }

        ExactNumber result = (number * ExactNumber.Of(rule.Factor ?? 1)) + ExactNumber.Of(rule.Offset ?? 0);
        string? converted = IsInteger(to)
            ? result.ToInteger() is { } whole ? Write(whole, IsInteger(from) ? value : string.Empty, to) : null
            : IsReal(to) && result.ToInteger() is { } integer && !HasRoomFor(integer, to) ? null
            : result.ToDecimal(to == CanOpenDataType.Real32)?.ToString("0.############################", CultureInfo.InvariantCulture);
        return (converted, true);
    }

    private ValueReplacement? Replacement(string value, MigrationRule? rule, ushort? type) => rule?.Values.FirstOrDefault(v => Same(value, type, v.From, type));

    private bool ChangesValue(MigrationRule? rule, string? value, ushort? type)
        => rule is not null && value is not null && (!IsIdentity(rule) || Replacement(value, rule, type) is not null);

    // Whether it leaves every number as it is, but for the values it replaces.
    private static bool IsIdentity(MigrationRule rule) => rule is { Factor: null or 1, Offset: null or 0 };

    // The same number in the other data type; null when that has none.
    private string? Transcribe(string value, ushort? from, ushort? to)
    {
        if (from != to && IsReal(from))
        {
            return TranscribeReal(value.Trim(), from, to);
        }

        if (from == to || !IsInteger(from) || IsFormula(value) || Number(value, from) is not { } number)
        {
            return value.Trim();
        }

        // A REAL has no room for every large integer.
        return IsInteger(to) ? Write(number, value, to)
            : !IsReal(to) || HasRoomFor(number, to) ? number.ToString(CultureInfo.InvariantCulture) : null;
    }

    // A number that is too large becomes infinite.
    private static bool HasRoomFor(BigInteger number, ushort? real)
        => (real == CanOpenDataType.Real32 ? (float)number : (double)number) is var nearest && double.IsFinite(nearest) && new BigInteger(nearest) == number;

    private static string? TranscribeReal(string value, ushort? from, ushort? to)
    {
        if (ValueNotation.ReadReal(value, from) is not { } number)
        {
            return IsInteger(to) || IsReal(to) ? null : value;
        }

        if (!double.IsFinite(number))
        {
            return null;
        }

        if (IsInteger(to))
        {
            return double.IsInteger(number) ? new BigInteger(number).ToString(CultureInfo.InvariantCulture) : null;
        }

        if (to == CanOpenDataType.Real32 && !((double)(float)number).Equals(number))
        {
            return null;
        }

        // What is written stays, unless it is a bit pattern or a rounded text of a whole number.
        bool isRounded = double.IsInteger(number) && !number.Equals(ValueNotation.ReadReal(value, CanOpenDataType.Real64));
        return isRounded || ValueNotation.IsRealPattern(value) ? RealText(number, to) : value;
    }

    // The shortest text that is read as the same number, in the precision of the data type.
    private static string RealText(double number, ushort? type)
        => type == CanOpenDataType.Real32 ? ((float)number).ToString("R", CultureInfo.InvariantCulture) : number.ToString("R", CultureInfo.InvariantCulture);

    // In the notation of the old value. A number the type cannot hold is written as it is, so that it
    // is refused and not taken for the pattern of another.
    private static string Write(BigInteger number, string like, ushort? type)
    {
        string plain = number.ToString(CultureInfo.InvariantCulture);
        return ValueInput.Check(plain, type).IsValid ? ValueNotation.WriteLike(number, like, type) : plain;
    }

    // A bit pattern counts as the number the device has, and so does what is a whole number there: 134217730 is
    // 134217728 in a REAL32. Another literal such as 0.1 is what somebody wrote, and not the nearest REAL to it.
    private ExactNumber? Exact(string value, ushort? type)
        => IsReal(type) && ValueNotation.ReadReal(value, type) is { } real && (ValueNotation.IsRealPattern(value) || (double.IsInteger(real) && !real.Equals(0))) ? ExactNumber.Of(real)
            : !IsInteger(type) ? ExactNumber.Parse(value) : Number(value, type) is { } number ? ExactNumber.Of(number) : null;

    private bool Fits(string value, ushort? type)
        => ValueInput.Check(value, type).IsValid && (!IsFormula(value) || !IsInteger(type) || Number(value, type) is not null);

    private bool Same(string? left, ushort? leftType, string? right, ushort? rightType)
        => left is null || right is null
            ? left == right
            : ComparedValue.IsValueFor(left, leftType, right, rightType, _nodeId) || ComparedValue.IsValueFor(right, rightType, left, leftType, _nodeId);

    private BigInteger? Number(string value, ushort? type)
        => IsFormula(value) ? ValueNotation.ResolveNodeIdNumber(value.Trim(), type, _nodeId) : ValueNotation.ReadInteger(value, type);

    private static bool IsFormula(string value) => value.Contains("$NODEID", StringComparison.OrdinalIgnoreCase);

    private static bool IsReal(ushort? type) => type is CanOpenDataType.Real32 or CanOpenDataType.Real64;

    private static bool IsInteger(ushort? type) => type is not { } known || ValueNotation.IsInteger(known);

    private IEnumerable<MigrationNote> FindNotes(SortedDictionary<ParameterAddress, Entry> source)
    {
        if (_oldSheet is null)
        {
            yield return new MigrationNote(MigrationNoteKind.NoOldDataSheet);
        }
        else if (IsOtherDevice(_oldSheet))
        {
            yield return new MigrationNote(MigrationNoteKind.OldOfOtherDevice);
        }

        if (IsOtherDevice(_newSheet))
        {
            yield return new MigrationNote(MigrationNoteKind.NewOfOtherDevice);
        }

        if (StatedBitRate.Of(_configuration.Commissioning!) is { } rate && DcfFromEds.SupportedBitRates(_newSheet.DeviceInfo.SupportedBaudRates) is { Count: > 0 } supported && !supported.Contains(rate))
        {
            yield return new MigrationNote(MigrationNoteKind.BitRateNotSupported, rate.ToString(CultureInfo.InvariantCulture));
        }

        if (_configuration.Configuration!.ConnectedModules.Count > 0 && !HasConnectedModules)
        {
            yield return new MigrationNote(MigrationNoteKind.ModulesDropped);
        }

        // The library reads the values of the objects, not those an XDC gives the parameters beside them.
        if (_configuration.Configuration!.ApplicationProcess?.ParameterList.Any(p => p.ActualValue is not null) == true)
        {
            yield return new MigrationNote(MigrationNoteKind.ParameterValuesDropped);
        }

        foreach (MigrationRule rule in _rules.Values.OrderBy(r => r.Object))
        {
            if (!source.ContainsKey(rule.Object))
            {
                yield return new MigrationNote(MigrationNoteKind.RuleWithoutSource, rule.Object.ToString());
            }
            else if (rule.MovedTo is { } target && !_target.ContainsKey(target))
            {
                yield return new MigrationNote(MigrationNoteKind.RuleWithoutTarget, target.ToString());
            }
        }
    }

    // A file that states no number (0) contradicts none.
    private bool IsOtherDevice(DeviceDocument sheet)
    {
        DeviceInfo mine = _configuration.DeviceInfo, its = sheet.DeviceInfo;
        return Differ(mine.VendorNumber, its.VendorNumber) || Differ(mine.ProductNumber, its.ProductNumber);

        static bool Differ(uint left, uint right) => left != 0 && right != 0 && left != right;
    }

    // Modules are named by their number in the EDS.
    private bool HasConnectedModules
        => _configuration.Configuration!.ConnectedModules.All(number => _newSheet.SupportedModules.Any(m => m.ModuleNumber == number));

    private static void TakeOverNode(DeviceCommissioning from, DeviceCommissioning to)
    {
        StatedBitRate.Copy(to, from);
        to.NodeName = from.NodeName;
        to.NetNumber = from.NetNumber;
        to.NetworkName = from.NetworkName;
        to.CANopenManager = from.CANopenManager;
        to.LssSerialNumber = from.LssSerialNumber;
        to.NodeRefd = from.NodeRefd;
        to.NetRefd = from.NetRefd;
        foreach ((string key, string value) in from.RemainingEntries)
        {
            to.RemainingEntries[key] = value;
        }
    }

    // What stands in the DCF only was added to the configuration, not taken from the EDS.
    private void TakeOverSections(DeviceConfigurationFile old, DeviceConfigurationFile made)
    {
        if (HasConnectedModules)
        {
            made.ConnectedModules.AddRange(old.ConnectedModules);
        }

        foreach ((string name, Dictionary<string, string> entries) in old.AdditionalSections)
        {
            if (!made.AdditionalSections.ContainsKey(name) && _oldSheet?.AdditionalSections.ContainsKey(name) != true)
            {
                made.AdditionalSections.Add(name, new Dictionary<string, string>(entries, entries.Comparer));
            }
        }

        if (old.Comments is { CommentLines.Count: > 0 } comments && !Lines(comments).SequenceEqual(Lines(_oldSheet?.Comments)))
        {
            made.Comments = new Comments { Lines = comments.Lines };
            foreach ((int number, string line) in comments.CommentLines)
            {
                made.Comments.CommentLines[number] = line;
            }
        }

        static IEnumerable<KeyValuePair<int, string>> Lines(Comments? of) => of?.CommentLines.OrderBy(l => l.Key) ?? Enumerable.Empty<KeyValuePair<int, string>>();
    }

    // The keys only a configuration has go with their object.
    private void TakeOverKeys(DeviceConfigurationFile old, DeviceConfigurationFile made)
    {
        // What stays comes last, so that its keys win over those of an object that moved in.
        foreach (CanOpenObject from in old.ObjectDictionary.Objects.Values.OrderBy(o => NewIndexOf(o) == o.Index))
        {
            ParameterAddress address = new(from.Index, 0);
            bool isParameter = from.SubObjects.Count == 0;
            if (NewIndexOf(from) is { } at && made.ObjectDictionary.Objects.TryGetValue(at, out CanOpenObject? to) && to.SubObjects.Count == 0 == isParameter)
            {
                to.Denotation = from.Denotation ?? to.Denotation;
                to.ParamRefd = from.ParamRefd ?? to.ParamRefd;
                to.UploadFile = from.UploadFile ?? to.UploadFile;
                to.DownloadFile = from.DownloadFile ?? to.DownloadFile;
            }

            foreach (CanOpenSubObject sub in from.SubObjects.Values.Where(s => _pairs.ContainsKey(address with { SubIndex = s.SubIndex })))
            {
                ParameterAddress target = _pairs[address with { SubIndex = sub.SubIndex }];
                if (made.ObjectDictionary.Objects[target.Index].SubObjects.GetValueOrDefault(target.SubIndex) is { } next)
                {
                    next.Denotation = sub.Denotation ?? next.Denotation;
                    next.ParamRefd = sub.ParamRefd ?? next.ParamRefd;
                }
            }
        }
    }

    // A record is where its sub-objects are: at its old index as long as one of them is, or at the one
    // index they all moved to. The number of entries (sub-index 0) says nothing, because every
    // record has one; it only counts where there is nothing else. Without any sub-object left the
    // record is gone, whatever has its index now. Sub-index FFh describes the record and is no entry.
    private ushort? NewIndexOf(CanOpenObject from)
    {
        if (from.SubObjects.Count == 0)
        {
            return _pairs.TryGetValue(new ParameterAddress(from.Index, 0), out ParameterAddress moved) ? moved.Index : null;
        }

        bool isCountOnly = from.SubObjects.Keys.All(s => s is 0 or 0xFF);
        ushort[] indices = [.. _pairs.Where(p => p.Key.Index == from.Index && (p.Key.SubIndex > 0 || isCountOnly)).Select(p => p.Value.Index).Distinct()];
        return indices.Contains(from.Index) ? from.Index : indices.Length == 1 ? indices[0] : null;
    }

    private static void SetValue(DeviceConfigurationFile made, ParameterAddress address, string? value)
    {
        CanOpenObject entry = made.ObjectDictionary.Objects[address.Index];
        if (entry.SubObjects.Count == 0)
        {
            entry.ParameterValue = value;
        }
        else
        {
            entry.SubObjects[address.SubIndex].ParameterValue = value;
        }
    }

    // What the analysis asks of an object without sub-objects and of a sub-object alike.
    private sealed record Entry(
        string Name, bool IsSub, ushort? DataType, AccessType Access, bool IsMappable, PdoMappingMode Mode, bool IsSrdoMappable, string? DefaultValue, string? ParameterValue, string? LowLimit, string? HighLimit)
    {
        public bool IsWritable => Access is not (AccessType.ReadOnly or AccessType.Constant);

        public string? Value => string.IsNullOrWhiteSpace(ParameterValue) ? null : ParameterValue.Trim();
    }

    private static SortedDictionary<ParameterAddress, Entry> Read(DeviceDocument document)
    {
        SortedDictionary<ParameterAddress, Entry> entries = [];

        // Below 0x1000 are data types; sub-index FFh describes the object itself.
        foreach (CanOpenObject o in document.ObjectDictionary.Objects.Values.Where(o => o.Index >= 0x1000))
        {
            if (o.SubObjects.Count == 0)
            {
                entries.Add(new ParameterAddress(o.Index, 0), new Entry(
                    o.ParameterName, false, o.DataType, o.AccessType, o.PdoMapping, o.PdoMappingMode, o.SrdoMapping || !o.SrdoMappingSpecified, o.DefaultValue, o.ParameterValue, o.LowLimit, o.HighLimit));
                continue;
            }

            foreach (CanOpenSubObject s in o.SubObjects.Values.Where(s => s.SubIndex != 0xFF))
            {
                (string? low, string? high) = ObjectComparison.Limits(o, s.SubIndex, s);
                entries.Add(new ParameterAddress(o.Index, s.SubIndex), new Entry(
                    $"{o.ParameterName} / {s.ParameterName}", true, s.DataType, s.AccessType, s.PdoMapping, s.PdoMappingMode, s.SrdoMapping || !s.SrdoMappingSpecified, s.DefaultValue, s.ParameterValue, low, high));
            }
        }

        return entries;
    }
}
