using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// The SRDOs of one document (EN 50325-5): the plain and the inverted data drawn to scale one below the
/// other, the communication parameters, the signature, and what the check of the file found. It only
/// shows; nothing is changed here (docs/decisions/0040-srdo-view.md).
/// </summary>
public sealed partial class SrdoMapViewModel : ObservableObject
{
    private readonly IPdoHost _host;
    private readonly ILocalizer _localizer;
    private (ushort Index, byte? SubIndex)? _selected;

    /// <param name="host">The document that is shown.</param>
    /// <param name="localizer">Renders the texts.</param>
    internal SrdoMapViewModel(IPdoHost host, ILocalizer localizer)
    {
        (_host, _localizer) = (host, localizer);
        Reload();
    }

    /// <summary>The SRDOs in the order of their numbers.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial IReadOnlyList<SrdoViewModel> Srdos { get; private set; } = [];

    /// <summary><see langword="true"/> when the file describes no SRDO.</summary>
    public bool IsEmpty => Srdos.Count == 0;

    /// <summary>Reads the document again: it was changed or saved, or the language is another.</summary>
    internal void Reload()
    {
        Srdos = [.. SrdoReader.Read(_host.Document).Select(s => new SrdoViewModel(s, _host, _localizer))];
        LinkObjects();
        MarkSelected();
    }

    /// <summary>Finds the objects of the tree again, whose findings the view shows: they may be others now.</summary>
    internal void LinkObjects()
    {
        foreach (SrdoViewModel srdo in Srdos)
        {
            srdo.Communication = _host.ObjectAt(srdo.CommunicationIndex, null);
            srdo.Mapping = _host.ObjectAt(srdo.MappingIndex, null);
            foreach (SrdoEntryViewModel entry in srdo.Entries)
            {
                entry.Link(_host.ObjectAt(srdo.MappingIndex, entry.SubIndex));
            }
        }
    }

    /// <summary>Marks the entry that is selected in the document, and the one that belongs to it.</summary>
    internal void Select(ushort? index, byte? subIndex)
    {
        _selected = index is { } i ? (i, subIndex) : null;
        MarkSelected();
    }

    private void MarkSelected()
    {
        foreach (SrdoViewModel srdo in Srdos)
        {
            foreach (SrdoPairViewModel pair in srdo.Pairs)
            {
                SrdoEntryViewModel? chosen = pair.Entries.FirstOrDefault(e => Nullable.Equals(_selected, (srdo.MappingIndex, (byte?)e.SubIndex)));
                foreach (SrdoEntryViewModel entry in pair.Entries)
                {
                    entry.IsSelected = ReferenceEquals(entry, chosen);
                    entry.IsCounterpart = chosen is not null && !entry.IsSelected;
                }
            }
        }
    }
}

/// <summary>One of the two frames of an SRDO.</summary>
/// <param name="Label">Whether it has the plain or the inverted data.</param>
/// <param name="TotalBits">How many bits the drawing is wide; the same for both frames.</param>
/// <param name="Blocks">The entries in it, and what is free.</param>
public sealed record SrdoFrameViewModel(string Label, int TotalBits, IReadOnlyList<SrdoBlockViewModel> Blocks);

/// <summary>A stretch of a frame: a mapped entry, or the bits that are free.</summary>
/// <param name="StartBit">The first bit.</param>
/// <param name="BitLength">How many bits it takes.</param>
/// <param name="Entry">The entry that takes them; <see langword="null"/> for free bits.</param>
/// <param name="Tooltip">All there is to say about it.</param>
public sealed record SrdoBlockViewModel(int StartBit, int BitLength, SrdoEntryViewModel? Entry, string Tooltip) : IBitRange
{
    /// <summary><see langword="true"/> for the bits no entry takes.</summary>
    public bool IsFree => Entry is null;

    /// <summary><see langword="true"/> when it reaches past the end of a CAN frame.</summary>
    public bool IsTooLong => StartBit + BitLength > Pdo.FrameBits;
}

/// <summary>A plain entry and the inverted one that belongs to it.</summary>
/// <param name="Number">The number of the pair, from 1.</param>
/// <param name="Entries">The plain entry and, where there is one, the inverted one.</param>
public sealed record SrdoPairViewModel(string Number, IReadOnlyList<SrdoEntryViewModel> Entries);

/// <summary>One SRDO.</summary>
public sealed partial class SrdoViewModel : ObservableObject
{
    private readonly Srdo _srdo;
    private readonly IPdoHost _host;
    private readonly ILocalizer _localizer;

    internal SrdoViewModel(Srdo srdo, IPdoHost host, ILocalizer localizer)
    {
        (_srdo, _host, _localizer) = (srdo, host, localizer);
        Pairs = [.. srdo.Pairs.Select(PairOf)];
        TotalBits = Math.Max(Pdo.FrameBits, (Math.Max(srdo.UsedBits, InvertedBits) + 7) / 8 * 8);
        Frames = srdo.Pairs.Count == 0 ? [] : [FrameOf("Srdo_Plain", false, srdo.UsedBits), FrameOf("Srdo_Inverted", true, InvertedBits)];
        Facts = [.. ReadFacts()];
        Problems = [.. SrdoChecks.Of(host.Document, srdo).Select(TextOf)];
        SignatureText = ReadSignature();
    }

    /// <summary><c>SRDO 1</c>; a protocol term, never translated.</summary>
    public string Title => string.Create(CultureInfo.InvariantCulture, $"SRDO {_srdo.Number}");

    /// <summary>The index of the communication parameter, <c>0x1301</c>.</summary>
    public string CommunicationAddress => ObjectDescriptions.Index(_srdo.CommunicationIndex);

    /// <summary>The index of the mapping parameter, <c>0x1381</c>.</summary>
    public string MappingAddress => ObjectDescriptions.Index(_srdo.MappingIndex);

    internal ushort CommunicationIndex => _srdo.CommunicationIndex;

    internal ushort MappingIndex => _srdo.MappingIndex;

    /// <summary>Whether the file has the communication parameter.</summary>
    public bool HasCommunication => _srdo.HasCommunication;

    /// <summary>Whether the file has the mapping parameter.</summary>
    public bool HasMapping => _srdo.HasMapping;

    /// <summary>The communication parameter in the tree, with its findings; <see langword="null"/> when the file lacks it.</summary>
    [ObservableProperty]
    public partial ObjectEntryViewModel? Communication { get; internal set; }

    /// <summary>The mapping parameter in the tree, with its findings and those of its entries; <see langword="null"/> when the file lacks it.</summary>
    [ObservableProperty]
    public partial ObjectEntryViewModel? Mapping { get; internal set; }

    /// <summary>Whether the device sends or receives it, or does not use it.</summary>
    public string Direction => _localizer[$"Srdo_Direction{_srdo.Direction}"];

    /// <summary>COB-IDs and times; only what the file states.</summary>
    public IReadOnlyList<PdoFactViewModel> Facts { get; }

    /// <summary>The plain and the inverted entries by twos.</summary>
    public IReadOnlyList<SrdoPairViewModel> Pairs { get; }

    internal IEnumerable<SrdoEntryViewModel> Entries => Pairs.SelectMany(p => p.Entries);

    /// <summary>The frame with the plain data and the one with the inverted data; empty when nothing is mapped.</summary>
    public IReadOnlyList<SrdoFrameViewModel> Frames { get; }

    /// <summary>Whether there is a frame to draw.</summary>
    public bool ShowFrames => Frames.Count > 0;

    /// <summary>How many bits the drawing is wide: a frame, or whole bytes for what is mapped beyond it.</summary>
    public int TotalBits { get; }

    /// <summary>The bytes the scale shows; more than eight when more is mapped than a frame carries.</summary>
    public IReadOnlyList<PdoByteViewModel> Bytes
        => [.. Enumerable.Range(0, TotalBits / 8).Select(b => new PdoByteViewModel(b * 8, b.ToString(CultureInfo.InvariantCulture)))];

    /// <summary>How much of each frame is used.</summary>
    public string Usage => ShowFrames ? _localizer.Format("Pdo_Usage", _srdo.UsedBits, _srdo.FreeBits) : string.Empty;

    /// <summary>Why there is no frame to see; empty when there is one.</summary>
    public string Note => ShowFrames ? string.Empty
        : HasMapping ? _localizer["Srdo_NothingMapped"]
        : _localizer.Format("Srdo_NoMapping", MappingAddress);

    /// <summary><see langword="true"/> when <see cref="Note"/> has something to say.</summary>
    public bool HasNote => !ShowFrames;

    /// <summary>What the check of the file found, a sentence each.</summary>
    public IReadOnlyList<string> Problems { get; }

    /// <summary>Whether the signature in 0x13FF is the one of the parameters.</summary>
    public string SignatureText { get; }

    /// <summary>Whether the stored signature is that of the parameters.</summary>
    public bool IsSignatureRight => _srdo.SignatureState == SrdoSignatureState.Matches;

    /// <summary>Selects the communication parameter in the document.</summary>
    [RelayCommand]
    private void GoToCommunication() => _host.GoTo(CommunicationIndex, null);

    /// <summary>Selects the mapping parameter in the document.</summary>
    [RelayCommand]
    private void GoToMapping() => _host.GoTo(MappingIndex, null);

    /// <summary>Whether there is an entry for the signature to go to.</summary>
    public bool HasSignature => _srdo.StoredSignature is not null;

    /// <summary>Selects the signature in the document.</summary>
    [RelayCommand]
    private void GoToSignature() => _host.GoTo(SrdoSignature.Index, (byte)_srdo.Number);

    /// <summary>The address of the signature, <c>0x13FF:01</c>.</summary>
    public string SignatureAddress => PdoEntryViewModel.AddressOf(SrdoSignature.Index, (byte)_srdo.Number);

    private int InvertedBits => _srdo.Pairs.Sum(p => p.Inverted?.BitLength ?? 0);

    private SrdoPairViewModel PairOf(SrdoPair pair) => new(
        pair.Number.ToString(CultureInfo.InvariantCulture),
        [.. new[] { pair.Plain, pair.Inverted }.OfType<PdoEntry>().Select(e => new SrdoEntryViewModel(MappingIndex, e, _host, _localizer))]);

    private SrdoFrameViewModel FrameOf(string label, bool isInverted, int used)
    {
        IEnumerable<SrdoBlockViewModel> blocks = Entries.Where(e => e.IsInverted == isInverted && e.BitLength > 0)
            .Select(e => new SrdoBlockViewModel(e.StartBit, e.BitLength, e, $"{e.Address} · {e.Name}\n{e.Bits}"));
        return new SrdoFrameViewModel(_localizer[label], TotalBits, used < Pdo.FrameBits
            ? [.. blocks, new SrdoBlockViewModel(used, Pdo.FrameBits - used, null, _localizer.Format("Pdo_Free", Pdo.FrameBits - used))]
            : [.. blocks]);
    }

    private IEnumerable<PdoFactViewModel> ReadFacts()
    {
        if (_srdo.PlainCobId is { } plain)
        {
            yield return new PdoFactViewModel(_localizer["Srdo_CobIdPlain"], plain.Raw, Resolved(plain));
        }

        if (_srdo.InvertedCobId is { } inverted)
        {
            yield return new PdoFactViewModel(_localizer["Srdo_CobIdInverted"], inverted.Raw, Resolved(inverted));
        }

        if (_srdo.CycleTime is { } cycle)
        {
            yield return TimeOf(_localizer["Srdo_CycleTime"], cycle);
        }

        if (_srdo.ValidationTime is { } validation)
        {
            yield return TimeOf("SRVT", validation);
        }
    }

    // "25 ms"; a formula or a hexadecimal number stays as it is written, with the time below it.
    private static PdoFactViewModel TimeOf(string label, PdoParameter time)
    {
        string number = time.Number?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        return number.Length == 0 ? new PdoFactViewModel(label, time.Raw, string.Empty)
            : number == time.Raw ? new PdoFactViewModel(label, $"{number} ms", string.Empty)
            : new PdoFactViewModel(label, time.Raw, $"{number} ms");
    }

    // What a formula or a decimal number stands for; a hexadecimal number says it itself.
    private static string Resolved(PdoParameter cobId)
        => cobId.Number is { } number && !cobId.Raw.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? string.Create(CultureInfo.InvariantCulture, $"0x{number:X}")
            : string.Empty;

    private string TextOf(SrdoProblem problem)
    {
        string text = _localizer[$"Srdo_Problem{problem.Kind}"];
        return problem.Pair is { } pair ? _localizer.Format("Srdo_PairProblem", pair, text) : text;
    }

    private string ReadSignature()
    {
        string calculated = ObjectDescriptions.Index(_srdo.CalculatedSignature.GetValueOrDefault());
        return _srdo switch
        {
            { CalculatedSignature: null } => _localizer.Format("Srdo_SignatureNotCalculable", string.Join(", ", _srdo.MissingValues.Select(m => PdoEntryViewModel.AddressOf(m.Index, m.SubIndex)))),
            { SignatureState: SrdoSignatureState.Matches } => _localizer.Format("Srdo_SignatureMatches", _srdo.StoredSignature!.Raw),
            { SignatureState: SrdoSignatureState.Differs } => _localizer.Format("Srdo_SignatureDiffers", _srdo.StoredSignature!.Raw, calculated),
            _ => _localizer.Format("Srdo_SignatureMissing", calculated),
        };
    }
}

/// <summary>One entry of an SRDO mapping, as a row below the frames and as a block in one of them.</summary>
public sealed partial class SrdoEntryViewModel : ObservableObject
{
    private readonly IPdoHost _host;
    private readonly ushort _mappingIndex;
    private readonly string _role;

    internal SrdoEntryViewModel(ushort mappingIndex, PdoEntry entry, IPdoHost host, ILocalizer localizer)
    {
        (_mappingIndex, _host) = (mappingIndex, host);
        SubIndex = entry.SubIndex;
        IsInverted = entry.SubIndex % 2 == 0;
        _role = localizer[IsInverted ? "Srdo_Inverted" : "Srdo_Plain"];
        StartBit = entry.StartBit.GetValueOrDefault();
        BitLength = entry.BitLength;
        Bits = BitLength switch
        {
            0 => string.Empty,
            1 => localizer.Format("Pdo_Bit", StartBit),
            _ => localizer.Format("Pdo_Bits", StartBit, StartBit + BitLength - 1, BitLength),
        };
        if (entry.Target is { } target)
        {
            Address = PdoEntryViewModel.AddressOf(target.Index, target.SubIndex);
            AreaName = ObjectAreas.Of(target.Index).ToString();
            string? name = target.IsDummy
                ? localizer.Format("Pdo_Gap", ObjectDescriptions.DataType(target.Index))
                : host.NameOf(target.Index, target.SubIndex);
            IsMissing = name is null;
            Name = name ?? localizer["Detail_MappingMissing"];
        }
        else
        {
            Address = entry.Raw;
            AreaName = string.Empty;
            Name = localizer["Pdo_EmptyEntry"];
        }
    }

    internal byte SubIndex { get; }

    /// <summary>The number of the entry in the mapping parameter.</summary>
    public string Number => SubIndex.ToString("X2", CultureInfo.InvariantCulture);

    /// <summary>Whether it is the inverted data of its pair.</summary>
    public bool IsInverted { get; }

    /// <summary>The first bit it takes in its frame.</summary>
    public int StartBit { get; }

    /// <summary>How many bits it takes.</summary>
    public int BitLength { get; }

    /// <summary>Which bits it takes.</summary>
    public string Bits { get; }

    /// <summary>The mapped object, <c>0x6120:00</c>.</summary>
    public string Address { get; }

    /// <summary>The name of the mapped object, or what stands in its place.</summary>
    public string Name { get; }

    /// <summary>Whether the file lacks the mapped object.</summary>
    public bool IsMissing { get; }

    /// <summary>The area of the mapped object, for its colour.</summary>
    public string AreaName { get; }

    /// <summary>The entry in the tree, with its findings.</summary>
    [ObservableProperty]
    public partial ObjectEntryViewModel? Object { get; private set; }

    // Also called when the object is the same and its findings are others.
    internal void Link(ObjectEntryViewModel? entry)
    {
        Object = entry;
        OnPropertyChanged(nameof(AccessibleName));
    }

    /// <summary>What a screen reader says for the entry.</summary>
    public string AccessibleName => SpokenText.Join(Number, _role, Address, Name, Bits, Object?.FindingsText);

    /// <summary>Whether the entry is the one selected in the document.</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; internal set; }

    /// <summary>Whether the other entry of its pair is selected.</summary>
    [ObservableProperty]
    public partial bool IsCounterpart { get; internal set; }

    /// <summary>Selects the entry of the mapping parameter in the document.</summary>
    [RelayCommand]
    private void GoTo() => _host.GoTo(_mappingIndex, SubIndex);
}
