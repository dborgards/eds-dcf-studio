using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfNet.PdoTesting;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

public sealed record PdoSummaryRow(PdoViewModel Card, string Slots, string Used, string Free, string Percent, string State);

/// <summary>
/// All PDOs of one document: what each carries, drawn to scale, and when it is sent. Built when the
/// view is first shown and read again after every change.
/// </summary>
public sealed partial class PdoMapViewModel : ObservableObject
{
    private readonly IPdoHost _host;
    private readonly ILocalizer _localizer;
    private (ushort Index, byte? SubIndex)? _selected;

    /// <param name="host">The document that is shown.</param>
    /// <param name="localizer">Renders the texts.</param>
    internal PdoMapViewModel(IPdoHost host, ILocalizer localizer)
    {
        (_host, _localizer) = (host, localizer);
        Reload();
    }

    [ObservableProperty]
    public partial IReadOnlyList<PdoSummaryRow> Summary { get; private set; } = [];

    [ObservableProperty]
    public partial string Totals { get; private set; } = string.Empty;

    private void RefreshSummary()
    {
        var cards = Groups.SelectMany(g => g.Pdos).ToArray();
        var findings = _host.Issues.ToLookup(i => i.ObjectIndex);
        Summary = [.. cards.Select(card => card.Summarize(findings[card.MappingIndex].Concat(findings[card.CommunicationIndex])))];
        Totals = _localizer.Format("Pdo_Totals", cards.Length, cards.Sum(c => c.Slots),
            cards.Count(c => c.IsTooLong), cards.Sum(c => findings[c.MappingIndex].Count(i => i.Code == "PDO003")));
    }

    /// <summary>The receive PDOs and the transmit PDOs; a direction without any is left out.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty), nameof(CanMap))]
    public partial IReadOnlyList<PdoGroupViewModel> Groups { get; private set; } = [];

    /// <summary><see langword="true"/> when the file describes no PDO.</summary>
    public bool IsEmpty => Groups.Count == 0;

    /// <summary>Whether objects can be mapped here at all: there is a PDO, and the document can be edited.</summary>
    public bool CanMap => !IsEmpty && _host.CanEdit;

    /// <summary>The simulator, which takes the place of the PDOs while it is open; <see langword="null"/> while it is not.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSimulating))]
    public partial PdoSimulatorViewModel? Simulator { get; private set; }

    /// <summary><see langword="true"/> while the simulator is shown instead of the PDOs.</summary>
    public bool IsSimulating => Simulator is not null;

    /// <summary>Opens the simulator.</summary>
    /// <param name="index">The communication or mapping parameter of the PDO to start with; for any other object it is the first PDO with a frame.</param>
    internal void Simulate(ushort? index)
    {
        IReadOnlyList<PdoLayout> layouts = PdoLayout.ReadAll(_host.Document);
        if ((layouts.FirstOrDefault(l => index == l.Pdo.MappingIndex || index == l.Pdo.CommunicationIndex) ?? layouts.FirstOrDefault()) is not { } layout)
        {
            return;
        }

        if (Simulator is null)
        {
            Simulator = new PdoSimulatorViewModel(_host, _localizer, layout, CloseSimulator);
        }
        else if (index is not null)
        {
            Simulator.Choose(layout.Pdo);
        }
    }

    /// <summary>Goes back to the PDOs.</summary>
    internal void CloseSimulator()
    {
        Simulator?.Detach();
        Simulator = null;
    }

    /// <summary>Reads the document again: it was changed or saved, or the language is another.</summary>
    internal void Reload()
    {
        IReadOnlyList<Pdo> pdos = PdoReader.Read(_host.Document);
        var repeats = PdoRepeats.Find(pdos);
        Groups =
        [
            .. pdos
                .GroupBy(p => p.Direction)
                .Select(g => new PdoGroupViewModel(
                    _localizer[g.Key == PdoDirection.Receive ? "Pdo_Receive" : "Pdo_Transmit"],
                    [.. g.Select(p => new PdoViewModel(p, repeats, _host, _localizer, Simulate))])),
        ];
        LinkObjects();
        MarkSelected();
        Simulator?.Reload();
    }

    /// <summary>Finds the objects of the tree again, whose findings the view shows: they may be others now.</summary>
    internal void LinkObjects()
    {
        RefreshSummary();
        foreach (PdoViewModel pdo in Groups.SelectMany(g => g.Pdos))
        {
            pdo.Communication = _host.ObjectAt(pdo.CommunicationIndex, null);
            pdo.Mapping = _host.ObjectAt(pdo.MappingIndex, null);
            foreach (PdoEntryViewModel entry in pdo.Entries)
            {
                entry.Link(_host.ObjectAt(pdo.MappingIndex, entry.SubIndex));
            }
        }
    }

    /// <summary>Whether one of the PDOs can take <paramref name="entry"/>.</summary>
    /// <param name="entry">An object or sub-object of the same document.</param>
    public bool Accepts(ObjectEntryViewModel entry) => Groups.SelectMany(g => g.Pdos).Any(p => p.Accepts(entry));

    /// <summary>Marks the entry that is selected in the document.</summary>
    internal void Select(ushort? index, byte? subIndex)
    {
        _selected = index is { } i ? (i, subIndex) : null;
        MarkSelected();
    }

    private void MarkSelected()
    {
        foreach (PdoViewModel pdo in Groups.SelectMany(g => g.Pdos))
        {
            foreach (PdoEntryViewModel entry in pdo.Entries)
            {
                entry.IsSelected = _selected == (pdo.MappingIndex, entry.SubIndex);
            }

            pdo.Offer(_selected);
        }
    }
}

/// <summary>The PDOs of one direction.</summary>
/// <param name="Title">The heading.</param>
/// <param name="Pdos">The PDOs in the order of their numbers.</param>
public sealed record PdoGroupViewModel(string Title, IReadOnlyList<PdoViewModel> Pdos);

/// <summary>One value of the communication parameter, with what it means.</summary>
/// <param name="Label">What it is.</param>
/// <param name="Value">The value as the file writes it.</param>
/// <param name="Meaning">What it stands for; empty when there is nothing to add.</param>
public sealed record PdoFactViewModel(string Label, string Value, string Meaning)
{
    /// <summary><see langword="true"/> when <see cref="Meaning"/> has something to show.</summary>
    public bool HasMeaning => Meaning.Length > 0;
}

/// <summary>Something that takes a number of bits of a frame.</summary>
public interface IBitRange
{
    /// <summary>The first bit.</summary>
    int StartBit { get; }

    /// <summary>How many bits it takes.</summary>
    int BitLength { get; }
}

/// <summary>A stretch of the frame: a mapped entry, or the bits that are free.</summary>
/// <param name="StartBit">The first bit.</param>
/// <param name="BitLength">How many bits it takes.</param>
/// <param name="Entry">The entry that takes them; <see langword="null"/> for free bits.</param>
/// <param name="Tooltip">All there is to say about it.</param>
public sealed record PdoBlockViewModel(int StartBit, int BitLength, PdoEntryViewModel? Entry, string Tooltip) : IBitRange
{
    /// <summary><see langword="true"/> for the bits no entry takes.</summary>
    public bool IsFree => Entry is null;

    /// <summary><see langword="true"/> when it reaches past the end of a CAN frame.</summary>
    public bool IsTooLong => StartBit + BitLength > Pdo.FrameBits;
}

/// <summary>One byte of the frame, for the scale above the blocks.</summary>
/// <param name="StartBit">The first bit.</param>
/// <param name="Text">The number of the byte, from 0.</param>
public sealed record PdoByteViewModel(int StartBit, string Text) : IBitRange
{
    /// <summary>A byte has eight bits.</summary>
    public int BitLength => 8;
}

/// <summary>One RPDO or TPDO.</summary>
public sealed partial class PdoViewModel : ObservableObject
{
    private readonly Pdo _pdo;
    private readonly IPdoHost _host;
    private readonly ILocalizer _localizer;
    private readonly Action<ushort?> _simulate;
    private (ushort Index, byte SubIndex)? _offered;

    internal PdoViewModel(
        Pdo pdo, IReadOnlyDictionary<(ushort MappingIndex, byte SubIndex), PdoRepeat> repeats, IPdoHost host, ILocalizer localizer, Action<ushort?> simulate)
    {
        (_pdo, _host, _localizer, _simulate) = (pdo, host, localizer, simulate);
        CanSimulate = PdoLayout.Of(host.Document, pdo) is not null;
        CanChange = host.CanEdit && PdoMapping.WhyFixed(host.Document, pdo) == PdoMappingRefusal.None;
        int active = pdo.Entries.Count(e => e.IsActive);
        Entries = [.. pdo.Entries.Where(e => e.IsActive || e.Target is not null).Select(e => new PdoEntryViewModel(this, e, repeats.GetValueOrDefault((pdo.MappingIndex, e.SubIndex)), CanChange ? active : 0, host, localizer))];
        Facts = [.. ReadFacts()];
        Blocks = [.. ReadBlocks()];
        Note = StateNote();
    }

    /// <summary><c>RPDO 1</c>, <c>TPDO 3</c>; a protocol term, never translated.</summary>
    public string Title => TitleOf(_pdo);

    internal static string TitleOf(Pdo pdo) => TitleOf(pdo.Direction, pdo.Number);

    internal static string TitleOf(PdoDirection direction, int number)
        => string.Create(CultureInfo.InvariantCulture, $"{(direction == PdoDirection.Receive ? "RPDO" : "TPDO")} {number}");

    /// <summary>The index of the communication parameter, <c>0x1800</c>.</summary>
    public string CommunicationAddress => ObjectDescriptions.Index(_pdo.CommunicationIndex);

    /// <summary>The index of the mapping parameter, <c>0x1A00</c>.</summary>
    public string MappingAddress => ObjectDescriptions.Index(_pdo.MappingIndex);

    internal int Slots => _pdo.MappedCount;

    internal PdoSummaryRow Summarize(IEnumerable<ValidationIssueViewModel> findings)
    {
        bool complete = ShowFrame && _pdo.Entries.Where(e => e.IsActive && e.Target is not null && e.BitLength > 0)
            .Select(e => (int)e.SubIndex).SequenceEqual(Enumerable.Range(1, Slots));
        bool invalid = IsTooLong || _pdo.State == PdoMappingState.Invalid || (ShowFrame && !complete)
            || findings.Any(i => i.IsError || i.Code == "PDO003");
        string state = invalid ? "Inspect_Invalid"
            : IsSwitchedOff || _pdo.State == PdoMappingState.Off ? "Inspect_Disabled"
            : complete && _pdo.CobId is not null ? "Inspect_Active" : "Inspect_Unchecked";
        return new(this, ShowFrame || _pdo.State == PdoMappingState.Off ? Slots.ToString(CultureInfo.CurrentCulture) : "—",
            complete ? _pdo.UsedBits.ToString(CultureInfo.CurrentCulture) : "—",
            complete ? (Pdo.FrameBits - _pdo.UsedBits).ToString(CultureInfo.CurrentCulture) : "—",
            complete ? $"{100d * _pdo.UsedBits / Pdo.FrameBits:0.##}%" : "—", _localizer[state]);
    }

    internal ushort CommunicationIndex => _pdo.CommunicationIndex;

    internal ushort MappingIndex => _pdo.MappingIndex;

    /// <summary>The communication parameter in the tree, with its findings; <see langword="null"/> when the file lacks it.</summary>
    [ObservableProperty]
    public partial ObjectEntryViewModel? Communication { get; internal set; }

    /// <summary>The mapping parameter in the tree, with its findings and those of its entries; <see langword="null"/> when the file lacks it.</summary>
    [ObservableProperty]
    public partial ObjectEntryViewModel? Mapping { get; internal set; }

    /// <summary>Whether the file has the communication parameter.</summary>
    public bool HasCommunication => _pdo.HasCommunication;

    /// <summary>Whether the file has the mapping parameter.</summary>
    public bool HasMapping => _pdo.HasMapping;

    /// <summary>Whether the COB-ID says that the PDO is not used.</summary>
    public bool IsSwitchedOff => _pdo.CobId is { IsSwitchedOff: true };

    /// <summary>COB-ID, transmission type and times; only what the file states.</summary>
    public IReadOnlyList<PdoFactViewModel> Facts { get; }

    /// <summary>The entries of the mapping, the ones sub-index 0 does not count included when they map something.</summary>
    public IReadOnlyList<PdoEntryViewModel> Entries { get; }

    /// <summary>The frame from its first bit to its last: the mapped entries and what is free.</summary>
    public IReadOnlyList<PdoBlockViewModel> Blocks { get; }

    /// <summary>The bytes the scale shows; more than eight when more is mapped than a frame carries.</summary>
    public IReadOnlyList<PdoByteViewModel> Bytes
        => [.. Enumerable.Range(0, TotalBits / 8).Select(b => new PdoByteViewModel(b * 8, b.ToString(CultureInfo.InvariantCulture)))];

    /// <summary>How many bits the drawing is wide: a frame, or whole bytes for what is mapped beyond it.</summary>
    public int TotalBits => Math.Max(Pdo.FrameBits, (_pdo.UsedBits + 7) / 8 * 8);

    /// <summary>Whether a frame can be drawn: the mapping is one of objects at fixed places.</summary>
    public bool ShowFrame => _pdo.State == PdoMappingState.Mapped;

    /// <summary>Whether more is mapped than a frame carries.</summary>
    public bool IsTooLong => _pdo.UsedBits > Pdo.FrameBits;

    /// <summary>How much of the frame is used.</summary>
    public string Usage => !ShowFrame
        ? string.Empty
        : IsTooLong
            ? _localizer.Format("Pdo_TooLong", _pdo.UsedBits, _pdo.UsedBits - Pdo.FrameBits)
            : _localizer.Format("Pdo_Usage", _pdo.UsedBits, _pdo.FreeBits);

    /// <summary>Why there is no frame to see, or none to simulate; empty when there is one.</summary>
    public string Note { get; }

    /// <summary><see langword="true"/> when <see cref="Note"/> has something to say.</summary>
    public bool HasNote => Note.Length > 0;

    /// <summary>Selects the communication parameter in the document.</summary>
    [RelayCommand]
    private void GoToCommunication() => _host.GoTo(_pdo.CommunicationIndex, null);

    /// <summary>Selects the mapping parameter in the document.</summary>
    [RelayCommand]
    private void GoToMapping() => _host.GoTo(_pdo.MappingIndex, null);

    /// <summary>Whether a frame of the PDO can be read and written: its mapping is complete and fits.</summary>
    public bool CanSimulate { get; }

    /// <summary>What the simulator does with this PDO, or why it cannot be opened.</summary>
    public string SimulateHint => CanSimulate ? _localizer["Sim_OpenHint"] : Note;

    /// <summary>Opens the simulator with this PDO.</summary>
    [RelayCommand(CanExecute = nameof(CanSimulate))]
    private void Simulate() => _simulate(_pdo.MappingIndex);

    /// <summary>Whether the mapping can be changed here.</summary>
    public bool CanChange { get; }

    /// <summary>The object that can be mapped into this PDO, <c>Map 0x6060:00</c>; empty when none is offered.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOffer))]
    [NotifyCanExecuteChangedFor(nameof(MapOfferedCommand))]
    public partial string OfferText { get; private set; } = string.Empty;

    /// <summary>Whether the object selected in the document can be mapped into this PDO.</summary>
    public bool HasOffer => OfferText.Length > 0;

    /// <summary>Why the selected object, which would suit the PDO, cannot be mapped into it; empty when there is nothing to say.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOfferNote))]
    public partial string OfferNote { get; private set; } = string.Empty;

    /// <summary><see langword="true"/> when <see cref="OfferNote"/> has something to say.</summary>
    public bool HasOfferNote => OfferNote.Length > 0;

    /// <summary>Whether an object that can be mapped here is being dragged over the PDO.</summary>
    [ObservableProperty]
    public partial bool IsDropTarget { get; set; }

    // The selected object is tried on every PDO, so that nobody has to look up what suits it. One
    // that cannot be mapped at all, or goes the other way, is not mentioned.
    internal void Offer((ushort Index, byte? SubIndex)? selected)
    {
        _offered = null;
        (string text, string note) = (string.Empty, string.Empty);
        if (_host.CanEdit && selected is { } s && SubIndexToMap(s.Index, s.SubIndex) is { } subIndex)
        {
            string address = PdoEntryViewModel.AddressOf(s.Index, subIndex);
            switch (PdoMapping.WhyNot(_host.Document, _pdo, s.Index, subIndex))
            {
                case PdoMappingRefusal.None:
                    _offered = (s.Index, subIndex);
                    text = PdoMapping.EntryToAdd(_host.Document, _pdo) is { } added
                        ? _localizer.Format("Pdo_MapAdding", address, PdoEntryViewModel.AddressOf(_pdo.MappingIndex, added))
                        : _localizer.Format("Pdo_Map", address);
                    break;
                case PdoMappingRefusal.NoRoom:
                    note = _localizer.Format("Pdo_MapNoRoom", address);
                    break;
                case PdoMappingRefusal.NoEntryLeft:
                    note = _localizer.Format("Pdo_MapNoEntry", address);
                    break;
                case PdoMappingRefusal.Fixed when PdoMapping.IsMappable(_host.Document, s.Index, subIndex, _pdo.Direction):
                    note = _localizer["Pdo_MapFixed"];
                    break;
            }
        }

        (OfferText, OfferNote) = (text, note);
    }

    /// <summary>Whether <paramref name="entry"/> can be mapped into this PDO.</summary>
    /// <param name="entry">An object or sub-object of the same document.</param>
    public bool Accepts(ObjectEntryViewModel? entry)
        => entry is not null && _host.CanEdit && ReferenceEquals(_host.ObjectAt(entry.Index, entry.SubIndex), entry)
            && SubIndexToMap(entry.Index, entry.SubIndex) is { } subIndex
            && PdoMapping.WhyNot(_host.Document, _pdo, entry.Index, subIndex) == PdoMappingRefusal.None;

    // An object without sub-objects is mapped as its sub-index 0. One with sub-objects is not mapped
    // itself, and must not stand for its first one.
    private byte? SubIndexToMap(ushort index, byte? subIndex)
        => subIndex ?? (_host.Document.ObjectDictionary.Objects.GetValueOrDefault(index) is { SubObjects.Count: 0 } ? (byte)0 : null);

    /// <summary>Maps an object into this PDO; does nothing when it cannot be mapped.</summary>
    /// <param name="entry">The object or sub-object.</param>
    /// <param name="before">The entry it goes before; <see langword="null"/> puts it at the end.</param>
    public void Map(ObjectEntryViewModel entry, PdoEntryViewModel? before = null)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (Accepts(entry))
        {
            Map(entry.Index, entry.SubIndex ?? 0, before is { IsActive: true } ? before.SubIndex : null);
        }
    }

    /// <summary>Maps the object selected in the document.</summary>
    [RelayCommand(CanExecute = nameof(HasOffer))]
    private void MapOffered()
    {
        if (_offered is { } offered)
        {
            Map(offered.Index, offered.SubIndex, null);
        }
    }

    private void Map(ushort index, byte subIndex, byte? before)
    {
        string address = PdoEntryViewModel.AddressOf(index, subIndex);
        _host.Change(
            () => Current() is { } pdo && PdoMapping.WhyNot(_host.Document, pdo, index, subIndex) == PdoMappingRefusal.None
                ? PdoMapping.Add(_host.Document, pdo, index, subIndex, before)
                : null,
            l => l.Format("Edit_MapObject", address, Title));
    }

    internal void Remove(PdoEntryViewModel entry)
        => _host.Change(
            () => Changeable(entry) is { } pdo ? PdoMapping.Remove(_host.Document, pdo, entry.SubIndex) : null,
            l => l.Format("Edit_UnmapObject", entry.Address, Title));

    internal void Move(PdoEntryViewModel entry, int by)
    {
        PdoMappingChange? change = _host.Change(
            () => Changeable(entry) is { } pdo ? PdoMapping.Move(_host.Document, pdo, entry.SubIndex, (byte)(entry.SubIndex + by)) : null,
            l => l.Format("Edit_MoveMapping", entry.Address, Title));
        if (change is not null)
        {
            // The selection goes with the object.
            _host.GoTo(change.MappingIndex, change.SubIndex);
        }
    }

    // Text that was still being typed may have changed the mapping just now.
    private Pdo? Current() => PdoReader.Read(_host.Document).FirstOrDefault(p => p.MappingIndex == _pdo.MappingIndex);

    private Pdo? Changeable(PdoEntryViewModel entry)
        => Current() is { } pdo
            && PdoMapping.WhyFixed(_host.Document, pdo) == PdoMappingRefusal.None
            && pdo.Entries.Any(e => e.IsActive && e.SubIndex == entry.SubIndex)
                ? pdo
                : null;

    private IEnumerable<PdoFactViewModel> ReadFacts()
    {
        if (_pdo.CobId is { } cobId)
        {
            string identifier = cobId.Identifier is { } id ? "0x" + id.ToString("X", CultureInfo.InvariantCulture) : string.Empty;
            yield return new PdoFactViewModel("COB-ID", cobId.Raw, identifier.Equals(cobId.Raw, StringComparison.OrdinalIgnoreCase) ? string.Empty : identifier);
        }

        if (_pdo.TransmissionType is { } type)
        {
            yield return new PdoFactViewModel(_localizer["Pdo_TransmissionType"], type.Raw, TransmissionMeaning(type.Number));
        }

        if (_pdo.InhibitTime is { } inhibit)
        {
            yield return new PdoFactViewModel(_localizer["Pdo_InhibitTime"], inhibit.Raw, Milliseconds(inhibit.Number / 10m));
        }

        if (_pdo.EventTimer is { } timer)
        {
            yield return new PdoFactViewModel(_localizer["Pdo_EventTimer"], timer.Raw, Milliseconds(timer.Number));
        }
    }

    // 0 switches either of the two times off.
    private string Milliseconds(decimal? time)
        => time switch
        {
            null => string.Empty,
            0 => _localizer["Pdo_NotUsed"],
            _ => string.Create(CultureInfo.InvariantCulture, $"{time:0.#} ms"),
        };

    // CiA 301, transmission type of the PDO communication parameters.
    private string TransmissionMeaning(uint? type) => (_pdo.Direction, type) switch
    {
        (_, null) => string.Empty,
        (PdoDirection.Receive, <= 240) => _localizer["Pdo_TypeSync"],
        (PdoDirection.Transmit, 0) => _localizer["Pdo_TypeSyncAcyclic"],
        (PdoDirection.Transmit, <= 240) => _localizer.Format("Pdo_TypeSyncCyclic", type),
        (PdoDirection.Transmit, 252 or 253) => _localizer["Pdo_TypeRtr"],
        (_, 254 or 255) => _localizer["Pdo_TypeEvent"],
        _ => _localizer["Pdo_TypeReserved"],
    };

    private IEnumerable<PdoBlockViewModel> ReadBlocks()
    {
        if (!ShowFrame)
        {
            yield break;
        }

        foreach (PdoEntryViewModel entry in Entries.Where(e => e.BitLength > 0 && e.StartBit is not null))
        {
            yield return new PdoBlockViewModel(entry.StartBit!.Value, entry.BitLength, entry, $"{entry.Address} · {entry.Name}\n{entry.Bits}");
        }

        if (_pdo.FreeBits > 0)
        {
            yield return new PdoBlockViewModel(_pdo.UsedBits, _pdo.FreeBits, null, _localizer.Format("Pdo_Free", _pdo.FreeBits));
        }
    }

    private string StateNote() => _pdo switch
    {
        { HasMapping: false } => _localizer.Format("Pdo_NoMapping", MappingAddress),
        { State: PdoMappingState.Unknown } => _localizer["Pdo_StateUnknown"],
        { State: PdoMappingState.Off } => _localizer["Pdo_StateOff"],
        { State: PdoMappingState.Multiplexed } => _localizer["Pdo_StateMultiplexed"],
        { State: PdoMappingState.Invalid } => _localizer["Pdo_StateInvalid"],
        _ when CanSimulate => string.Empty,
        _ when EntryWithoutPlace() is { } subIndex => _localizer.Format("Sim_NoEntry", PdoEntryViewModel.AddressOf(_pdo.MappingIndex, subIndex)),
        _ => _localizer["Sim_TooLong"],
    };

    // The first entry that sub-index 0 counts and that takes no bits: behind it no place is certain.
    private byte? EntryWithoutPlace()
        => Enumerable.Range(1, _pdo.MappedCount)
            .Where(s => !_pdo.Entries.Any(e => e.IsActive && e.SubIndex == s && e.BitLength > 0))
            .Select(s => (byte?)s)
            .FirstOrDefault();
}

/// <summary>One entry of a PDO mapping, as a row below the frame and as a block in it.</summary>
public sealed partial class PdoEntryViewModel : ObservableObject
{
    private readonly PdoViewModel _pdo;
    private readonly IPdoHost _host;
    private readonly bool _canMoveUp;
    private readonly bool _canMoveDown;

    /// <param name="pdo">The PDO.</param>
    /// <param name="entry">The entry.</param>
    /// <param name="repeat">Where else its object is mapped.</param>
    /// <param name="last">The last entry that can be changed; 0 when none can.</param>
    /// <param name="host">The document.</param>
    /// <param name="localizer">Renders the texts.</param>
    internal PdoEntryViewModel(PdoViewModel pdo, PdoEntry entry, PdoRepeat? repeat, int last, IPdoHost host, ILocalizer localizer)
    {
        (_pdo, _host) = (pdo, host);
        CanChange = entry.IsActive && last > 0;
        (_canMoveUp, _canMoveDown) = (CanChange && entry.SubIndex > 1, CanChange && entry.SubIndex < last);
        SubIndex = entry.SubIndex;
        StartBit = entry.StartBit;
        BitLength = entry.BitLength;
        Bits = !entry.IsActive
            ? localizer["Pdo_NotCounted"]
            : BitLength switch
            {
                0 => string.Empty,
                1 => localizer.Format("Pdo_Bit", StartBit),
                _ => localizer.Format("Pdo_Bits", StartBit, StartBit + BitLength - 1, BitLength),
            };
        IsTwice = repeat is { InSamePdo: true };
        Repeat = repeat switch
        {
            null => string.Empty,
            { InSamePdo: true } => localizer["Pdo_Twice"],
            _ => localizer.Format("Pdo_AlsoIn", string.Join(", ", repeat.OtherPdos.Select(PdoViewModel.TitleOf))),
        };
        if (entry.Target is { } target)
        {
            Address = AddressOf(target.Index, target.SubIndex);
            AreaName = ObjectAreas.Of(target.Index).ToString();
            IsMissing = !target.IsDummy && host.NameOf(target.Index, target.SubIndex) is null;
            Name = target.IsDummy
                ? localizer.Format("Pdo_Gap", ObjectDescriptions.DataType(target.Index))
                : host.NameOf(target.Index, target.SubIndex) ?? localizer["Detail_MappingMissing"];
        }
        else
        {
            Address = entry.Raw;
            AreaName = string.Empty;
            Name = localizer["Pdo_EmptyEntry"];
        }
    }

    internal byte SubIndex { get; }

    /// <summary>The PDO the entry belongs to.</summary>
    public PdoViewModel Pdo => _pdo;

    internal static string AddressOf(ushort index, byte subIndex)
        => string.Create(CultureInfo.InvariantCulture, $"{ObjectDescriptions.Index(index)}:{subIndex:X2}");

    /// <summary>The number of the entry in the mapping parameter.</summary>
    public string Number => SubIndex.ToString("X2", CultureInfo.InvariantCulture);

    /// <summary>The first bit it takes; <see langword="null"/> when sub-index 0 does not count the entry.</summary>
    public int? StartBit { get; }

    /// <summary>How many bits it takes.</summary>
    public int BitLength { get; }

    /// <summary>Which bits it takes, or that it is not counted.</summary>
    public string Bits { get; }

    /// <summary>Whether the entry is part of the mapping.</summary>
    public bool IsActive => StartBit is not null;

    /// <summary>The mapped object, <c>0x6041:00</c>.</summary>
    public string Address { get; }

    /// <summary>The name of the mapped object, or what stands in its place.</summary>
    public string Name { get; }

    /// <summary>Whether the file lacks the mapped object.</summary>
    public bool IsMissing { get; }

    /// <summary>Where else the object is mapped; empty when it is mapped here only.</summary>
    public string Repeat { get; }

    /// <summary><see langword="true"/> when <see cref="Repeat"/> has something to say.</summary>
    public bool HasRepeat => Repeat.Length > 0;

    /// <summary>Whether the same PDO maps the object twice.</summary>
    public bool IsTwice { get; }

    /// <summary>The entry in the tree, with its findings.</summary>
    [ObservableProperty]
    public partial ObjectEntryViewModel? Object { get; private set; }

    // Also called when the object is the same and its findings are others.
    internal void Link(ObjectEntryViewModel? entry)
    {
        Object = entry;
        OnPropertyChanged(nameof(AccessibleName));
    }

    /// <summary>The area of the mapped object, for its colour.</summary>
    public string AreaName { get; }

    /// <summary>What a screen reader says for the entry.</summary>
    public string AccessibleName => SpokenText.Join(Number, Address, Name, Bits, Repeat, Object?.FindingsText);

    /// <summary>Whether the entry is the one selected in the document.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowActions))]
    public partial bool IsSelected { get; internal set; }

    /// <summary>Whether the entry can be moved or taken out here.</summary>
    public bool CanChange { get; }

    /// <summary>Whether the buttons that change the entry are shown: beside the selected one only.</summary>
    public bool ShowActions => IsSelected && CanChange;

    private bool CanMoveUp() => _canMoveUp;

    private bool CanMoveDown() => _canMoveDown;

    /// <summary>Moves the entry one place towards the start of the frame.</summary>
    [RelayCommand(CanExecute = nameof(CanMoveUp))]
    private void MoveUp() => _pdo.Move(this, -1);

    /// <summary>Moves the entry one place towards the end of the frame.</summary>
    [RelayCommand(CanExecute = nameof(CanMoveDown))]
    private void MoveDown() => _pdo.Move(this, 1);

    /// <summary>Takes the entry out of the PDO.</summary>
    [RelayCommand(CanExecute = nameof(CanChange))]
    private void Remove() => _pdo.Remove(this);

    /// <summary>Selects the entry of the mapping parameter in the document.</summary>
    [RelayCommand]
    private void GoTo() => _host.GoTo(_pdo.MappingIndex, SubIndex);
}
