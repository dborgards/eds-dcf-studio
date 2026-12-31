using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>
/// The SRDOs of one document (EN 50325-5): the plain and the inverted data drawn to scale one below the
/// other, the communication parameters, the signature, and what the check of the file found
/// (docs/decisions/0040-srdo-view.md). Pairs are mapped, moved and removed here (0041-editing-srdos.md).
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

    /// <summary>What can be chosen for <see cref="PreviewNodeId"/>: nothing, or a node-ID; the place in the list is the number.</summary>
    public static IReadOnlyList<string> PreviewNodeIds { get; } =
        ["–", .. Enumerable.Range(1, CommissioningInput.MaxNodeId).Select(id => id.ToString(CultureInfo.InvariantCulture))];

    /// <summary>
    /// The node-ID the COB-IDs and signatures are shown for, in a file that has none; 0 for no preview.
    /// It is never written to the document, and none is assumed until the user chooses one.
    /// </summary>
    [ObservableProperty]
    public partial int PreviewNodeId { get; set; }

    /// <summary>Whether a signature depends on a node-ID the file does not have.</summary>
    [ObservableProperty]
    public partial bool OffersPreview { get; private set; }

    partial void OnPreviewNodeIdChanged(int value) => Reload();

    /// <summary>The signatures of SRDOs the file does not describe, in a sentence; empty without one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLeftSignatures))]
    public partial string LeftSignatures { get; private set; } = string.Empty;

    /// <summary>Whether there is such a signature.</summary>
    public bool HasLeftSignatures => LeftSignatures.Length > 0;

    /// <summary><see langword="true"/> when the file describes no SRDO.</summary>
    public bool IsEmpty => Srdos.Count == 0;

    /// <summary>Reads the document again: it was changed or saved, or the language is another.</summary>
    internal void Reload()
    {
        IReadOnlyList<Srdo> srdos = SrdoReader.Read(_host.Document);
        OffersPreview = srdos.Any(s => s.SignatureExample is not null);
        IReadOnlyList<Srdo> shown = OffersPreview && PreviewNodeId > 0 ? SrdoReader.Read(_host.Document, (byte)PreviewNodeId) : srdos;
        Srdos = [.. srdos.Zip(shown, (srdo, preview) => new SrdoViewModel(srdo, preview, _host, _localizer))];
        IReadOnlyList<int> left = SrdoSignature.WithoutSrdo(_host.Document);
        LeftSignatures = left.Count == 0 ? string.Empty : _localizer.Format("Srdo_LeftSignatures", string.Join(", ", left));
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

    /// <summary>Whether one of the SRDOs can take <paramref name="entry"/>.</summary>
    /// <param name="entry">An object or sub-object of the same document.</param>
    public bool Accepts(ObjectEntryViewModel entry) => Srdos.Any(s => s.Accepts(entry));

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

            srdo.Offer(_selected);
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
public sealed partial class SrdoPairViewModel
{
    private readonly int _number;

    internal SrdoPairViewModel(SrdoViewModel srdo, SrdoPair pair, IPdoHost host, ILocalizer localizer)
    {
        (Srdo, _number) = (srdo, pair.Number);
        RemoveName = SpokenText.Join(localizer["Srdo_RemovePair"], Number);
        MoveUpName = SpokenText.Join(localizer["Srdo_MovePairUp"], Number);
        MoveDownName = SpokenText.Join(localizer["Srdo_MovePairDown"], Number);
        Entries = [.. pair.Entries.Select(e => new SrdoEntryViewModel(this, e, host, localizer))];
    }

    /// <summary>The SRDO the pair belongs to.</summary>
    public SrdoViewModel Srdo { get; }

    /// <summary>The number of the pair, from 1.</summary>
    public string Number => _number.ToString(CultureInfo.InvariantCulture);

    /// <summary>The plain entry and, where there is one, the inverted one.</summary>
    public IReadOnlyList<SrdoEntryViewModel> Entries { get; }

    /// <summary>What a screen reader says for the button that removes the pair.</summary>
    public string RemoveName { get; }

    /// <summary>Whether the pair can be removed.</summary>
    public bool CanRemove => Srdo.CanChange && _number <= Srdo.PairCount;

    /// <summary>Takes both entries out of the mapping.</summary>
    [RelayCommand(CanExecute = nameof(CanRemove))]
    private void Remove() => Srdo.Remove(_number, Entries[0].Address);

    /// <summary>What a screen reader says for the button that moves the pair towards the start.</summary>
    public string MoveUpName { get; }

    /// <summary>What a screen reader says for the button that moves the pair towards the end.</summary>
    public string MoveDownName { get; }

    /// <summary>Whether there is a pair before it to change places with.</summary>
    public bool CanMoveUp => CanRemove && _number > 1;

    /// <summary>Whether there is a pair behind it to change places with.</summary>
    public bool CanMoveDown => Srdo.CanChange && _number < Srdo.PairCount;

    /// <summary>Moves both entries one pair towards the start of the frames.</summary>
    [RelayCommand(CanExecute = nameof(CanMoveUp))]
    private void MoveUp() => Srdo.Move(_number, -1, Entries[0].Address);

    /// <summary>Moves both entries one pair towards the end of the frames.</summary>
    [RelayCommand(CanExecute = nameof(CanMoveDown))]
    private void MoveDown() => Srdo.Move(_number, 1, Entries[0].Address);
}

/// <summary>One SRDO.</summary>
public sealed partial class SrdoViewModel : ObservableObject
{
    private readonly Srdo _srdo;
    private readonly Srdo _preview;
    private readonly IPdoHost _host;
    private readonly ILocalizer _localizer;
    private (ushort Index, byte SubIndex)? _offered;

    /// <param name="srdo">The SRDO as the document has it.</param>
    /// <param name="preview">The same one with the node-ID chosen for the preview; <paramref name="srdo"/> without one.</param>
    /// <param name="host">The document.</param>
    /// <param name="localizer">Renders the texts.</param>
    internal SrdoViewModel(Srdo srdo, Srdo preview, IPdoHost host, ILocalizer localizer)
    {
        (_srdo, _preview, _host, _localizer) = (srdo, preview, host, localizer);
        CanChange = host.CanEdit && SrdoMapping.WhyFixed(host.Document, srdo) == SrdoMappingRefusal.None;
        CanStoreSignature = host.CanEdit && SrdoSignature.Store(host.Document, srdo) is not null;
        Pairs = [.. preview.Pairs.Select(p => new SrdoPairViewModel(this, p, host, localizer))];
        TotalBits = Math.Max(Pdo.FrameBits, (Math.Max(preview.UsedBits, InvertedBits) + 7) / 8 * 8);
        Frames = preview.Pairs.Count == 0 ? [] : [FrameOf("Srdo_Plain", false, preview.UsedBits), FrameOf("Srdo_Inverted", true, InvertedBits)];
        Facts = [.. ReadFacts()];
        Problems = [.. SrdoChecks.Of(host.Document, preview).Select(TextOf)];
        SignatureText = ReadSignature();
        PreviewText = ReadPreview();
    }

    /// <summary><c>SRDO 1</c>; a protocol term, never translated.</summary>
    public string Title => TitleOf(_srdo.Number);

    internal static string TitleOf(int number) => string.Create(CultureInfo.InvariantCulture, $"SRDO {number}");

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
    public string Direction => _localizer[$"Srdo_Direction{_preview.Direction}"];

    /// <summary>COB-IDs and times; only what the file states.</summary>
    public IReadOnlyList<PdoFactViewModel> Facts { get; }

    /// <summary>The plain and the inverted entries by twos.</summary>
    public IReadOnlyList<SrdoPairViewModel> Pairs { get; }

    // Of the document: a preview can count pairs that cannot be changed. Known before the list of the pairs is made.
    internal int PairCount => _srdo.Pairs.Count;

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
    public string Usage => ShowFrames ? _localizer.Format("Pdo_Usage", _preview.UsedBits, _preview.FreeBits) : string.Empty;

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

    /// <summary>The signature with the node-ID chosen for the preview; empty without one, or when it does not depend on it.</summary>
    public string PreviewText { get; }

    /// <summary><see langword="true"/> when <see cref="PreviewText"/> has something to say.</summary>
    public bool HasPreviewText => PreviewText.Length > 0;

    /// <summary>Whether the stored signature is that of the parameters.</summary>
    public bool IsSignatureRight => _srdo.SignatureState is SrdoSignatureState.Matches or SrdoSignatureState.MatchesNodeId;

    /// <summary>Whether nothing can be said about the signature before the device has a node-ID.</summary>
    public bool IsSignatureOpen => _srdo is { SignatureState: SrdoSignatureState.DependsOnNodeId }
        or { SignatureState: SrdoSignatureState.Missing, SignatureExample: not null };

    /// <summary>Whether the signature needs a look: it is wrong, missing or cannot be calculated.</summary>
    public bool IsSignatureDoubtful => !IsSignatureRight && !IsSignatureOpen;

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

    /// <summary>Whether the calculated signature can be stored: it is another one than the file has.</summary>
    public bool CanStoreSignature { get; }

    /// <summary>Stores the calculated signature.</summary>
    [RelayCommand(CanExecute = nameof(CanStoreSignature))]
    private void StoreSignature() => _host.StoreSignature(_srdo.Number);

    /// <summary>Whether pairs can be mapped and removed.</summary>
    public bool CanChange { get; }

    /// <summary>"Map 0x6120:00 with 0x6121:00" when the selected object can be mapped here; empty otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOffer))]
    [NotifyCanExecuteChangedFor(nameof(MapOfferedCommand))]
    public partial string OfferText { get; private set; } = string.Empty;

    /// <summary><see langword="true"/> when the selected object can be mapped here.</summary>
    public bool HasOffer => OfferText.Length > 0;

    /// <summary>Why the selected object cannot be mapped here, where that is of use; empty otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOfferNote))]
    public partial string OfferNote { get; private set; } = string.Empty;

    /// <summary><see langword="true"/> when <see cref="OfferNote"/> has something to say.</summary>
    public bool HasOfferNote => OfferNote.Length > 0;

    /// <summary>Whether an object that can be mapped here is being dragged over the SRDO.</summary>
    [ObservableProperty]
    public partial bool IsDropTarget { get; set; }

    // As with the PDOs, the selected object is tried on every SRDO; one that cannot be mapped into any,
    // or goes the other way, is not mentioned.
    internal void Offer((ushort Index, byte? SubIndex)? selected)
    {
        _offered = null;
        (string text, string note) = (string.Empty, string.Empty);
        if (_host.CanEdit && selected is { } s && SubIndexToMap(s.Index, s.SubIndex) is { } subIndex)
        {
            string address = PdoEntryViewModel.AddressOf(s.Index, subIndex);
            switch (SrdoMapping.WhyNot(_host.Document, _srdo, s.Index, subIndex))
            {
                case SrdoMappingRefusal.None:
                    _offered = (s.Index, subIndex);
                    InvertedSrad inverted = SrdoMapping.InvertedOf(_host.Document, s.Index, subIndex)!.Value;
                    text = _localizer.Format("Srdo_Map", address, PdoEntryViewModel.AddressOf(inverted.Index, inverted.SubIndex));
                    break;
                case SrdoMappingRefusal.NoInverted:
                    note = _localizer.Format("Srdo_MapNoInverted", address);
                    break;
                case SrdoMappingRefusal.NoRoom:
                    note = _localizer.Format("Pdo_MapNoRoom", address);
                    break;
                case SrdoMappingRefusal.NoEntryLeft:
                    note = _localizer.Format("Pdo_MapNoEntry", address);
                    break;
            }
        }

        (OfferText, OfferNote) = (text, note);
    }

    /// <summary>Whether <paramref name="entry"/> can be mapped into this SRDO, with its inverted counterpart.</summary>
    /// <param name="entry">An object or sub-object of the same document.</param>
    public bool Accepts(ObjectEntryViewModel? entry)
        => entry is not null && _host.CanEdit && ReferenceEquals(_host.ObjectAt(entry.Index, entry.SubIndex), entry)
            && SubIndexToMap(entry.Index, entry.SubIndex) is { } subIndex
            && SrdoMapping.WhyNot(_host.Document, _srdo, entry.Index, subIndex) == SrdoMappingRefusal.None;

    // An object with sub-objects is not mapped itself, and must not stand for its first one.
    private byte? SubIndexToMap(ushort index, byte? subIndex)
        => subIndex ?? (_host.Document.ObjectDictionary.Objects.TryGetValue(index, out CanOpenObject? holder) && holder.SubObjects.Count == 0 ? (byte)0 : null);

    /// <summary>Maps an object and its inverted counterpart behind the others; does nothing when it cannot be mapped.</summary>
    /// <param name="entry">The object or sub-object with the plain data.</param>
    public void Map(ObjectEntryViewModel entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (Accepts(entry))
        {
            Map(entry.Index, entry.SubIndex ?? 0);
        }
    }

    /// <summary>Maps the object selected in the document.</summary>
    [RelayCommand(CanExecute = nameof(HasOffer))]
    private void MapOffered()
    {
        if (_offered is { } offered)
        {
            Map(offered.Index, offered.SubIndex);
        }
    }

    private void Map(ushort index, byte subIndex)
    {
        string address = PdoEntryViewModel.AddressOf(index, subIndex);
        _host.Change(
            () => Current() is { } srdo && SrdoMapping.WhyNot(_host.Document, srdo, index, subIndex) == SrdoMappingRefusal.None
                ? SrdoMapping.Add(_host.Document, srdo, index, subIndex)
                : null,
            l => l.Format("Edit_MapObject", address, Title));
    }

    internal void Remove(int pair, string address)
        => _host.Change(
            () => Current() is { } srdo && SrdoMapping.WhyFixed(_host.Document, srdo) == SrdoMappingRefusal.None && pair <= srdo.Pairs.Count
                ? SrdoMapping.Remove(_host.Document, srdo, pair)
                : null,
            l => l.Format("Edit_UnmapObject", address, Title));

    internal void Move(int pair, int by, string address)
    {
        PdoMappingChange? change = _host.Change(
            () => Current() is { } srdo && SrdoMapping.WhyFixed(_host.Document, srdo) == SrdoMappingRefusal.None && Math.Max(pair, pair + by) <= srdo.Pairs.Count
                ? SrdoMapping.Move(_host.Document, srdo, pair, pair + by)
                : null,
            l => l.Format("Edit_MoveMapping", address, Title));
        if (change is not null)
        {
            // The selection goes with the pair.
            _host.GoTo(change.MappingIndex, change.SubIndex);
        }
    }

    // Text that was still being typed may have changed the mapping just now.
    private Srdo? Current() => SrdoReader.Read(_host.Document).FirstOrDefault(s => s.Number == _srdo.Number);

    private int InvertedBits => _preview.Pairs.Sum(p => p.Inverted?.BitLength ?? 0);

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
        if (_preview.PlainCobId is { } plain)
        {
            yield return new PdoFactViewModel(_localizer["Srdo_CobIdPlain"], plain.Raw, Resolved(plain));
        }

        if (_preview.InvertedCobId is { } inverted)
        {
            yield return new PdoFactViewModel(_localizer["Srdo_CobIdInverted"], inverted.Raw, Resolved(inverted));
        }

        if (_preview.CycleTime is { } cycle)
        {
            yield return TimeOf(_localizer["Srdo_CycleTime"], cycle);
        }

        if (_preview.ValidationTime is { } validation)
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
        => cobId.Number is { } number && (cobId.Raw.Contains('$', StringComparison.Ordinal) || !cobId.Raw.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            ? string.Create(CultureInfo.InvariantCulture, $"0x{number:X}")
            : string.Empty;

    private string TextOf(SrdoProblem problem)
    {
        string text = _localizer[$"Srdo_Problem{problem.Kind}"];
        return problem.Pair is { } pair ? _localizer.Format("Srdo_PairProblem", pair, text) : text;
    }

    private static string MissingIn(Srdo srdo) => string.Join(", ", srdo.MissingValues.Select(m => PdoEntryViewModel.AddressOf(m.Index, m.SubIndex)));

    private string ReadPreview()
    {
        if (ReferenceEquals(_srdo, _preview) || _srdo.SignatureExample is null)
        {
            return string.Empty;
        }

        if (_preview.CalculatedSignature is not { } signature)
        {
            return _localizer.Format("Srdo_PreviewNotCalculable", MissingIn(_preview));
        }

        string calculated = ObjectDescriptions.Index(signature);
        return _srdo.IsStoredSignatureFormula && _preview.StoredSignature!.Number is { } stored
            ? _localizer.Format("Srdo_PreviewBothSignatures", string.Create(CultureInfo.InvariantCulture, $"0x{stored:X4}"), calculated)
            : _localizer.Format("Srdo_PreviewSignature", calculated);
    }

    private string ReadSignature()
    {
        string calculated = ObjectDescriptions.Index(_srdo.CalculatedSignature.GetValueOrDefault());
        return _srdo switch
        {
            { CalculatedSignature: null, SignatureExample: null } => _srdo.SignatureState == SrdoSignatureState.Unreadable ? $"{Unreadable()} {NotCalculable()}" : NotCalculable(),
            { SignatureState: SrdoSignatureState.MatchesNodeId } => _localizer.Format("Srdo_SignatureMatchesNodeId", _srdo.StoredSignature!.Raw, _srdo.SignatureNodeId!),
            { SignatureState: SrdoSignatureState.Unreadable } => Unreadable(),
            { SignatureState: SrdoSignatureState.NotComparable } => _localizer.Format("Srdo_SignatureNotComparable", _srdo.StoredSignature!.Raw),
            { SignatureExample: { } example } => _srdo.SignatureState == SrdoSignatureState.Differs
                ? _localizer.Format("Srdo_SignatureMatchesNoNodeId", _srdo.StoredSignature!.Raw, ObjectDescriptions.Index(example.Signature), example.NodeId)
                : _localizer.Format("Srdo_SignatureDependsOnNodeId", ObjectDescriptions.Index(example.Signature), example.NodeId),
            { SignatureState: SrdoSignatureState.Matches } => _localizer.Format("Srdo_SignatureMatches", _srdo.StoredSignature!.Raw),
            { SignatureState: SrdoSignatureState.Differs } => _localizer.Format("Srdo_SignatureDiffers", _srdo.StoredSignature!.Raw, calculated),
            _ => _localizer.Format("Srdo_SignatureMissing", calculated),
        };

        string Unreadable() => _localizer.Format("Srdo_SignatureUnreadable", _srdo.StoredSignature!.Raw);

        string NotCalculable() => _localizer.Format("Srdo_SignatureNotCalculable", MissingIn(_srdo));
    }
}

/// <summary>One entry of an SRDO mapping, as a row below the frames and as a block in one of them.</summary>
public sealed partial class SrdoEntryViewModel : ObservableObject
{
    private readonly IPdoHost _host;
    private readonly string _role;

    internal SrdoEntryViewModel(SrdoPairViewModel pair, PdoEntry entry, IPdoHost host, ILocalizer localizer)
    {
        (Pair, _host) = (pair, host);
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

    /// <summary>The pair the entry belongs to; it is removed as a whole.</summary>
    public SrdoPairViewModel Pair { get; }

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
    private void GoTo() => _host.GoTo(Pair.Srdo.MappingIndex, SubIndex);
}
