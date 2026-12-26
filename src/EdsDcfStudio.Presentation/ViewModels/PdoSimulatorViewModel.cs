using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfNet.PdoTesting;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Mapping;
using EdsDcfStudio.Core.Objects;
using EdsDcfStudio.Presentation.Localization;
using EdsDcfStudio.Presentation.Services;

namespace EdsDcfStudio.Presentation.ViewModels;

/// <summary>What the PDO simulator needs beyond the document it belongs to.</summary>
/// <param name="Open">The open documents, which it offers to compare with.</param>
/// <param name="Documents">Reads a file that is not open.</param>
/// <param name="FilePicker">Asks for files.</param>
internal sealed record PdoSimulatorTools(ObservableCollection<DocumentViewModel> Open, IDeviceDocumentService Documents, IFilePickerService FilePicker);

/// <summary>A PDO that can be simulated.</summary>
/// <param name="Direction">Whether the device receives or sends it.</param>
/// <param name="Number">Its number.</param>
/// <param name="Title"><c>TPDO 1</c>.</param>
public sealed record PdoChoiceViewModel(PdoDirection Direction, int Number, string Title)
{
    internal bool Is(Pdo pdo) => (Direction, Number) == (pdo.Direction, pdo.Number);

    /// <summary>The name of the PDO, for a screen reader and for searching the list by typing.</summary>
    public override string ToString() => Title;
}

/// <summary>
/// Reads the values out of a CAN frame as the document maps them, writes values into it, sets another
/// version of the file beside it, and keeps frames as test cases. It changes nothing in the document.
/// </summary>
public sealed partial class PdoSimulatorViewModel : ObservableObject
{
    private readonly IPdoHost _host;
    private readonly PdoSimulatorTools? _tools;
    private readonly ILocalizer _localizer;
    private readonly Action _close;
    private IReadOnlyList<PdoLayout> _layouts = [];
    private PdoLayout _layout;
    private IReadOnlyList<byte> _data;
    private Func<ILocalizer, string>? _frameError;
    private Func<ILocalizer, string>? _identifierNote;

    // The frame of a trace, while its bytes are those that show: its CAN identifier says which PDO it is.
    private CanFrame? _traced;

    // The other version: its document, and the comparison with its PDO of the same number, if it has one.
    private DeviceDocument? _other;
    private PdoLayoutComparison? _comparison;
    private IReadOnlyList<byte>? _counterexample;
    private Func<ILocalizer, string>? _compareError;

    // The document's path when the test cases beside it were looked for.
    private string? _documentPath;
    private string? _testFile;
    private IReadOnlyList<PdoTestCase> _cases = [];
    private Func<ILocalizer, string>? _testError;

    // True while the simulator itself sets a text or a list, which the view must not hand back as a choice.
    private bool _updating;

    internal PdoSimulatorViewModel(IPdoHost host, ILocalizer localizer, PdoLayout layout, Action close)
    {
        (_host, _tools, _localizer, _layout, _close) = (host, host.SimulatorTools, localizer, layout, close);
        _data = new byte[layout.Length];
        Update(() => FrameText = CanFrame.Write(_data));
        if (_tools is not null)
        {
            _tools.Open.CollectionChanged += OnOpenDocumentsChanged;
            OnOpenDocumentsChanged(null, null);
        }

        Reload();
    }

    /// <summary>The PDOs of the document that have a frame.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<PdoChoiceViewModel> Pdos { get; private set; } = [];

    /// <summary>The PDO the frame is read as.</summary>
    [ObservableProperty]
    public partial PdoChoiceViewModel? SelectedPdo { get; set; }

    /// <summary>The frame as it is typed or pasted; bytes when it was made here.</summary>
    [ObservableProperty]
    public partial string FrameText { get; set; } = string.Empty;

    /// <summary>Why <see cref="FrameText"/> is no frame; empty when it is one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFrameError))]
    [NotifyCanExecuteChangedFor(nameof(AddTestCommand))]
    public partial string FrameError { get; private set; } = string.Empty;

    /// <summary><see langword="true"/> when the text is no frame. The values are then those of the last one.</summary>
    public bool HasFrameError => FrameError.Length > 0;

    /// <summary>Whose CAN identifier the frame has, and whether its length is that of the PDO.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFrameNote))]
    public partial string FrameNote { get; private set; } = string.Empty;

    /// <summary><see langword="true"/> when <see cref="FrameNote"/> has something to say.</summary>
    public bool HasFrameNote => FrameNote.Length > 0;

    /// <summary>The objects of the PDO with their values.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<PdoValueViewModel> Values { get; private set; } = [];

    /// <summary>Goes back to the PDOs.</summary>
    [RelayCommand]
    private void Close() => _close();

    internal void Choose(Pdo pdo) => SelectedPdo = Pdos.FirstOrDefault(c => c.Is(pdo)) ?? SelectedPdo;

    /// <summary>Reads the document again: it was changed, or the language is another. The frame stays.</summary>
    internal void Reload()
    {
        _layouts = PdoLayout.ReadAll(_host.Document);
        PdoLayout? same = _layouts.FirstOrDefault(l => (l.Pdo.Direction, l.Pdo.Number) == (_layout.Pdo.Direction, _layout.Pdo.Number));
        if ((same ?? _layouts.FirstOrDefault()) is not { } layout)
        {
            // Nothing is left to simulate.
            _close();
            return;
        }

        PdoChoiceViewModel[] choices = [.. _layouts.Select(l => new PdoChoiceViewModel(l.Pdo.Direction, l.Pdo.Number, PdoViewModel.TitleOf(l.Pdo)))];
        IReadOnlyList<PdoChoiceViewModel> pdos = choices.SequenceEqual(Pdos) ? Pdos : choices;
        PdoChoiceViewModel selected = pdos.First(c => c.Is(layout.Pdo));
        Update(() => (Pdos, SelectedPdo) = (pdos, selected));
        if (same is null)
        {
            _data = new byte[layout.Length];
            _frameError = null;
            Trace(null, layout);
            Update(() => FrameText = CanFrame.Write(_data));
        }

        // With another COB-ID or node-ID the frame can be that of another PDO, or of none.
        Show(Trace(_traced, layout));
        FollowDocument();
        RunTests();
    }

    partial void OnSelectedPdoChanged(PdoChoiceViewModel? value)
    {
        if (_updating || value is null || _layouts.FirstOrDefault(l => value.Is(l.Pdo)) is not { } layout)
        {
            return;
        }

        SetData(new byte[layout.Length], layout);
    }

    partial void OnFrameTextChanged(string value)
    {
        if (_updating)
        {
            return;
        }

        CanFrameError error = CanFrame.TryParse(value, out CanFrame? frame);
        _frameError = error == CanFrameError.None ? null : l => l[$"Sim_Frame{error}"];
        if (frame is null)
        {
            RenderFrame();
            return;
        }

        _data = frame.Data;
        Show(Trace(frame, _layout));
    }

    // Finds the PDO a frame with a CAN identifier belongs to, chooses it and says so. Without an
    // identifier, or a PDO that has it, the current one stays.
    private PdoLayout Trace(CanFrame? frame, PdoLayout current)
    {
        _traced = frame;
        _identifierNote = null;
        if (frame?.Identifier is not { } identifier)
        {
            return current;
        }

        string id = "0x" + identifier.ToString("X", CultureInfo.InvariantCulture);
        if (PdoLayout.Find(_layouts, frame, current) is not var (found, nodeId))
        {
            string unknown = PdoViewModel.TitleOf(current.Pdo);
            _identifierNote = l => l.Format("Sim_IdUnknown", id, unknown);
            return current;
        }

        string title = PdoViewModel.TitleOf(found.Pdo);
        _identifierNote = nodeId is { } node ? l => l.Format("Sim_IdFoundNode", id, title, node) : l => l.Format("Sim_IdFound", id, title);
        Update(() => Choose(found.Pdo));
        return found;
    }

    // Puts a frame in place that was made here, not typed. It has no CAN identifier.
    private void SetData(IReadOnlyList<byte> data, PdoLayout layout, PdoValueViewModel? typedIn = null)
    {
        _data = data;
        _frameError = null;
        Trace(null, layout);
        Update(() => FrameText = CanFrame.Write(data));
        Show(layout, typedIn);
    }

    internal void SetValue(PdoValueViewModel row, PdoValue value) => SetData(row.Signal!.Write(_data, value), _layout, row);

    internal ILocalizer Localizer => _localizer;

    internal string FileName => _host.Document.FileName;

    private void Show(PdoLayout layout, PdoValueViewModel? typedIn = null)
    {
        // Rows are kept while they stand for the same objects, so that typing in one is not interrupted.
        if (typedIn is null)
        {
            bool sameRows = Values.Count > 0 && _layout.Signals.SequenceEqual(layout.Signals);
            _layout = layout;
            Compare(rebuild: !sameRows);
        }

        foreach (PdoValueViewModel row in Values)
        {
            row.Show(_data, _comparison is not null, keepText: ReferenceEquals(row, typedIn));
        }

        RenderFrame();
        RenderComparison();
        AddTestCommand.NotifyCanExecuteChanged();
    }

    private void RenderFrame()
    {
        FrameError = _frameError?.Invoke(_localizer) ?? string.Empty;
        FrameNote = HasFrameError
            ? string.Empty
            : string.Join(' ', new[]
            {
                _identifierNote?.Invoke(_localizer),
                _data.Count != _layout.Length ? _localizer.Format("Sim_Length", _layout.Length, _data.Count) : null,
            }.OfType<string>());
    }

    private void Update(Action change)
    {
        bool before = _updating;
        _updating = true;
        try
        {
            change();
        }
        finally
        {
            _updating = before;
        }
    }

    // ─── Another version of the file ────────────────────────────────────────────────────────────

    /// <summary>What can be compared with: the other open documents, and the files that were chosen.</summary>
    public ObservableCollection<CompareSourceViewModel> Sources { get; } = [];

    /// <summary>The other version; <see langword="null"/> while there is none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsComparing))]
    public partial CompareSourceViewModel? SelectedSource { get; set; }

    /// <summary>Whether another version was chosen.</summary>
    public bool IsComparing => SelectedSource is not null;

    /// <summary>The reading of the other version that runs, or the last one.</summary>
    public Task Comparing { get; private set; } = Task.CompletedTask;

    /// <summary>What came of the comparison: whether the versions read the frame, and every frame, alike.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasVerdict))]
    public partial string Verdict { get; private set; } = string.Empty;

    /// <summary><see langword="true"/> when <see cref="Verdict"/> has something to say.</summary>
    public bool HasVerdict => Verdict.Length > 0;

    /// <summary>Whether the other version reads the frame that shows differently.</summary>
    [ObservableProperty]
    public partial bool FrameDiffers { get; private set; }

    /// <summary>What else is different: COB-ID and length.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCompareNote))]
    public partial string CompareNote { get; private set; } = string.Empty;

    /// <summary><see langword="true"/> when <see cref="CompareNote"/> has something to say.</summary>
    public bool HasCompareNote => CompareNote.Length > 0;

    /// <summary>Why there is nothing to compare with; empty when there is.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCompareError))]
    public partial string CompareError { get; private set; } = string.Empty;

    /// <summary><see langword="true"/> when the comparison failed.</summary>
    public bool HasCompareError => CompareError.Length > 0;

    /// <summary>Asks for a file to compare with.</summary>
    [RelayCommand]
    private async Task ChooseFileAsync()
    {
        if (_tools is null || await _tools.FilePicker.PickDeviceDescriptionAsync() is not { } picked)
        {
            return;
        }

        string path = Path.GetFullPath(picked);
        CompareSourceViewModel? known = Sources.FirstOrDefault(s => s.IsFile(path) || (s.Path.Length > 0 && FilePaths.AreSameFile(s.Path, path)));
        if (known is null)
        {
            known = new CompareSourceViewModel(path, _tools.Documents);
            Sources.Add(known);
        }

        if (ReferenceEquals(known, SelectedSource))
        {
            // Chosen once more: it may have been written meanwhile.
            Comparing = ReadOtherAsync(known);
        }

        SelectedSource = known;
        await Comparing;
    }

    /// <summary>Gives up the other version.</summary>
    [RelayCommand]
    private void StopComparing() => SelectedSource = null;

    private bool HasCounterexample => _counterexample is not null;

    /// <summary>Puts a frame in place that the two versions read differently.</summary>
    [RelayCommand(CanExecute = nameof(HasCounterexample))]
    private void FindCounterexample() => SetData(_counterexample!, _layout);

    partial void OnSelectedSourceChanged(CompareSourceViewModel? oldValue, CompareSourceViewModel? newValue)
    {
        if (oldValue?.Document is { } before)
        {
            before.PropertyChanged -= OnOtherChanged;
        }

        if (newValue?.Document is { } now)
        {
            now.PropertyChanged += OnOtherChanged;
        }

        Comparing = ReadOtherAsync(newValue);
    }

    // The other version is edited in its own tab.
    private void OnOtherChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DocumentViewModel.HasUnsavedChanges))
        {
            Show(_layout);
        }
    }

    private async Task ReadOtherAsync(CompareSourceViewModel? source)
    {
        DeviceDocument? document = null;
        Func<ILocalizer, string>? error = null;
        try
        {
            document = source is null ? null : await source.ReadAsync();
        }
        catch (DeviceDocumentException ex)
        {
            (string key, string file, string reason) = ($"Status_Error_{ex.Error}", source!.Title, ex.Message);
            error = l => l.Format(key, file, reason);
        }

        if (ReferenceEquals(source, SelectedSource))
        {
            (_other, _compareError) = (document, error);
            Show(_layout);
        }
    }

    // Reads the PDO of the same number out of the other version, and sets the rows up for both.
    private void Compare(bool rebuild)
    {
        // An open document is another object after it was saved under another name.
        DeviceDocument? other = SelectedSource?.Document?.Document ?? _other;
        PdoLayoutComparison? before = _comparison;
        PdoLayout? layout = other is null
            ? null
            : PdoLayout.ReadAll(other).FirstOrDefault(l => (l.Pdo.Direction, l.Pdo.Number) == (_layout.Pdo.Direction, _layout.Pdo.Number));
        _comparison = layout is null ? null : new PdoLayoutComparison(_layout, layout);
        _counterexample = _comparison?.FindCounterexample();
        FindCounterexampleCommand.NotifyCanExecuteChanged();
        if (!rebuild && before is null == _comparison is null && (_comparison is null || before!.Pairs.SequenceEqual(_comparison.Pairs)))
        {
            foreach (PdoValueViewModel row in Values)
            {
                row.Name = NameOf(row.Signal ?? row.OtherSignal!, row.Signal is null ? other : null);
            }

            return;
        }

        Values =
        [
            .. _layout.Signals.Select(s => new PdoValueViewModel(this, s, _comparison?.Pairs.FirstOrDefault(p => p.Left == s)?.Right) { Name = NameOf(s, null) }),
            .. (_comparison?.Pairs ?? []).Where(p => p.Left is null).Select(p => new PdoValueViewModel(this, null, p.Right) { Name = NameOf(p.Right!, other) }),
        ];
    }

    private string NameOf(PdoSignal signal, DeviceDocument? other)
    {
        if (signal.IsGap)
        {
            return _localizer.Format("Pdo_Gap", ObjectDescriptions.DataType(signal.Index));
        }

        if (_host.NameOf(signal.Index, signal.SubIndex) is { } name)
        {
            return name;
        }

        // Only the other version has it.
        return other?.ObjectDictionary.Objects.GetValueOrDefault(signal.Index) is { } found
            ? found.SubObjects.GetValueOrDefault(signal.SubIndex) is { } sub ? $"{found.ParameterName}: {sub.ParameterName}" : found.ParameterName
            : _localizer["Detail_MappingMissing"];
    }

    private void RenderComparison()
    {
        string file = SelectedSource?.Title ?? string.Empty;
        CompareError = _compareError?.Invoke(_localizer)
            ?? (_other is not null && _comparison is null ? _localizer.Format("Sim_PdoMissing", file, PdoViewModel.TitleOf(_layout.Pdo)) : string.Empty);
        if (_comparison is not { } comparison)
        {
            (Verdict, CompareNote, FrameDiffers) = (string.Empty, string.Empty, false);
            return;
        }

        int differing = comparison.Pairs.Count(p => p.Differs(_data));
        FrameDiffers = differing > 0;
        Verdict = differing > 0 ? _localizer.Format("Sim_FrameDiffers", file, differing)
            : _localizer.Format(_counterexample is null ? "Sim_AllAlike" : "Sim_FrameAlike", file);
        CompareNote = string.Join(' ', new[]
        {
            comparison.HasOtherIdentifier
                ? _localizer.Format("Sim_CobIdDiffers", comparison.Left.Pdo.CobId?.Raw ?? "–", comparison.Right.Pdo.CobId?.Raw ?? "–")
                : null,
            comparison.Left.Length != comparison.Right.Length ? _localizer.Format("Sim_LengthDiffers", comparison.Left.Length, comparison.Right.Length) : null,
        }.OfType<string>());
    }

    private void OnOpenDocumentsChanged(object? sender, NotifyCollectionChangedEventArgs? e)
    {
        foreach (CompareSourceViewModel closed in Sources.Where(s => s.Document is { } d && !_tools!.Open.Contains(d)).ToArray())
        {
            if (ReferenceEquals(closed, SelectedSource))
            {
                SelectedSource = null;
            }

            Sources.Remove(closed);
        }

        foreach (DocumentViewModel opened in _tools!.Open.Where(d => !ReferenceEquals(d, _host) && Sources.All(s => !ReferenceEquals(s.Document, d))))
        {
            Sources.Add(new CompareSourceViewModel(opened, _tools.Documents));
        }
    }

    /// <summary>Lets go of the other documents, which would otherwise keep the simulator alive.</summary>
    internal void Detach()
    {
        SelectedSource = null;
        if (_tools is not null)
        {
            _tools.Open.CollectionChanged -= OnOpenDocumentsChanged;
        }
    }

    // ─── Test cases ─────────────────────────────────────────────────────────────────────────────

    /// <summary>The test cases of the file that is open, each with what came of it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTests))]
    public partial IReadOnlyList<PdoTestViewModel> Tests { get; private set; } = [];

    /// <summary><see langword="true"/> when there are test cases.</summary>
    public bool HasTests => Tests.Count > 0;

    /// <summary>The name for the next test case; may stay empty.</summary>
    [ObservableProperty]
    public partial string TestName { get; set; } = string.Empty;

    /// <summary>How many test cases passed, and the file they are from.</summary>
    [ObservableProperty]
    public partial string TestSummary { get; private set; } = string.Empty;

    /// <summary>Whether a test case failed.</summary>
    [ObservableProperty]
    public partial bool HasFailedTest { get; private set; }

    /// <summary>Why the file of test cases cannot be used; empty when nothing is wrong.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTestError))]
    public partial string TestError { get; private set; } = string.Empty;

    /// <summary><see langword="true"/> when <see cref="TestError"/> has something to say.</summary>
    public bool HasTestError => TestError.Length > 0;

    private bool CanAddTest => !HasFrameError && _tools is not null && _layout.HasValueIn(_data);

    /// <summary>
    /// Keeps the frame and its values as a test case, in the file that is open; without one it asks
    /// where to.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanAddTest))]
    private async Task AddTestAsync()
    {
        string name = TestName.Trim() is { Length: > 0 } typed ? typed : $"{PdoViewModel.TitleOf(_layout.Pdo)}: {CanFrame.Write(_data)}";
        PdoTestCase added = _layout.Record(name, _data);
        string suggested = PdoTestFile.PathFor(_host.Document.FilePath ?? _host.Document.FileName);
        if ((_testFile ?? await _tools!.FilePicker.PickPdoTestsLocationAsync(suggested)) is { } path
            && await ChangeTestsAsync(path, cases => [.. cases, added]))
        {
            TestName = string.Empty;
        }
    }

    /// <summary>Asks for a file of test cases and runs them.</summary>
    [RelayCommand]
    private async Task OpenTestsAsync()
    {
        if (_tools is not null && await _tools.FilePicker.PickPdoTestsAsync() is { } path)
        {
            ReadTests(path);
            RunTests();
        }
    }

    internal void ShowTest(PdoTestCase test)
    {
        if (_layouts.FirstOrDefault(l => (l.Pdo.Direction, l.Pdo.Number) == (test.Direction, test.Number)) is { } layout)
        {
            Update(() => Choose(layout.Pdo));
            SetData(test.Frame, layout);
        }
    }

    internal Task RemoveTestAsync(PdoTestCase test)
    {
        // The file may have changed since it was read: the test case is found by what it says.
        string text = PdoTestFile.Render([test]);
        return ChangeTestsAsync(_testFile!, cases =>
        {
            int found = cases.Select(c => PdoTestFile.Render([c])).ToList().IndexOf(text);
            return [.. cases.Where((_, i) => i != found)];
        });
    }

    // The test cases that lie beside the document belong to it, also after it was saved under another
    // name. A file that was chosen from elsewhere stays.
    private void FollowDocument()
    {
        string? before = _documentPath;
        _documentPath = _host.Document.FilePath;
        if (_documentPath is not { } path || path == before
            || (_testFile is not null && (before is null || !FilePaths.AreSameFile(_testFile, PdoTestFile.PathFor(before)))))
        {
            return;
        }

        (_cases, _testFile, _testError) = ([], null, null);
        if (PdoTestFile.PathFor(path) is var tests && File.Exists(tests))
        {
            ReadTests(tests);
        }
    }

    private void ReadTests(string path)
    {
        try
        {
            (_cases, _testFile, _testError) = (PdoTestFile.Read(path), path, null);
        }
        catch (PdoTestFileException ex)
        {
            Refuse(path, ex);
        }
    }

    private async Task<bool> ChangeTestsAsync(string path, Func<IReadOnlyList<PdoTestCase>, IReadOnlyList<PdoTestCase>> change)
    {
        bool done = false;
        try
        {
            (_cases, _testFile, _testError) = (await PdoTestFile.ChangeAsync(path, change), path, null);
            done = true;
        }
        catch (PdoTestFileException ex)
        {
            Refuse(path, ex);
        }

        RunTests();
        return done;
    }

    // The test cases that show stay, and so does the file they are from.
    private void Refuse(string path, PdoTestFileException ex)
    {
        (string file, string reason) = (Path.GetFileName(path), ex.Message);
        _testError = l => l.Format("Sim_TestsUnreadable", file, reason);
    }

    private void RunTests()
    {
        IReadOnlyList<PdoTestResult> results = PdoTestFile.Run(_host.Document, _cases);
        Tests = [.. results.Select(r => new PdoTestViewModel(this, r))];
        HasFailedTest = results.Any(r => !r.Passed);
        TestSummary = _testFile is null ? string.Empty : _localizer.Format("Sim_TestsPassed", results.Count(r => r.Passed), results.Count, Path.GetFileName(_testFile));
        TestError = _testError?.Invoke(_localizer) ?? string.Empty;
    }
}

/// <summary>One object of the PDO with its value, and the value the other version reads.</summary>
public sealed partial class PdoValueViewModel : ObservableObject
{
    private readonly PdoSimulatorViewModel _simulator;
    private bool _showing;

    // Whether the box for the scaled value is the one that is typed in.
    private bool _typingScaled;

    /// <param name="simulator">The simulator.</param>
    /// <param name="signal">The place of the object; <see langword="null"/> when only the other version maps it.</param>
    /// <param name="other">Its place in the other version.</param>
    internal PdoValueViewModel(PdoSimulatorViewModel simulator, PdoSignal? signal, PdoSignal? other)
    {
        (_simulator, Signal, OtherSignal) = (simulator, signal, other);
        PdoSignal shown = signal ?? other!;
        Address = shown.Address;
        AreaName = ObjectAreas.Of(shown.Index).ToString();
        DataType = shown.IsGap ? string.Empty : ObjectDescriptions.DataType(shown.DataType);
    }

    internal PdoSignal? Signal { get; }

    internal PdoSignal? OtherSignal { get; }

    /// <summary>The object, <c>0x6041:00</c>.</summary>
    public string Address { get; }

    /// <summary>The name of the object, or what stands in its place.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ValueLabel), nameof(ScaledLabel))]
    public partial string Name { get; internal set; } = string.Empty;

    /// <summary>The area of the object, for its colour.</summary>
    public string AreaName { get; }

    /// <summary>The data type, which says how the bits are read.</summary>
    public string DataType { get; }

    /// <summary>Which bits it takes.</summary>
    [ObservableProperty]
    public partial string Bits { get; private set; } = string.Empty;

    /// <summary>Whether a value can be put in: the PDO carries an object here.</summary>
    public bool CanEdit => Signal is { IsGap: false };

    /// <summary>What stands in place of the text box; empty when that is shown.</summary>
    [ObservableProperty]
    public partial string Instead { get; private set; } = string.Empty;

    /// <summary>What a screen reader calls the text box.</summary>
    public string ValueLabel => _simulator.Localizer.Format("Sim_ValueOf", $"{Address} {Name}");

    /// <summary>The value as it is typed or read.</summary>
    [ObservableProperty]
    public partial string Text { get; set; } = string.Empty;

    /// <summary>Whether the file scales the value, so that there is a second text box.</summary>
    public bool HasScaled => CanEdit && Signal!.Scaling is { IsReadable: true, Changes: true };

    /// <summary>The engineering value as it is typed or calculated.</summary>
    [ObservableProperty]
    public partial string Scaled { get; set; } = string.Empty;

    /// <summary>The placeholder of its text box: the frame ends before the object, or the number is too large or too small to be scaled.</summary>
    [ObservableProperty]
    public partial string ScaledPlaceholder { get; private set; } = string.Empty;

    /// <summary>What a screen reader calls the text box for it.</summary>
    public string ScaledLabel => _simulator.Localizer.Format("Sim_ScaledValueOf", SpokenText.Join($"{Address} {Name}", Unit));

    /// <summary>The unit; empty when the file names none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPlainUnit), nameof(ScaledLabel))]
    public partial string Unit { get; private set; } = string.Empty;

    /// <summary>Whether the unit belongs to the raw value, because nothing scales it.</summary>
    public bool HasPlainUnit => Unit.Length > 0 && !HasScaled;

    /// <summary>What a screen reader says about the text box for the scaled value: why it is refused, else how it is scaled.</summary>
    public string ScaledHelp => HasError ? Error : ScalingHint;

    /// <summary>How the value is scaled, and what is not calculated with.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ScaledHelp))]
    public partial string ScalingHint { get; private set; } = string.Empty;

    /// <summary>That the typed value was rounded, or that the scaling cannot be read.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasScalingNote))]
    public partial string ScalingNote { get; private set; } = string.Empty;

    /// <summary><see langword="true"/> when <see cref="ScalingNote"/> has something to say.</summary>
    public bool HasScalingNote => ScalingNote.Length > 0;

    /// <summary>The bits of the value, <c>0x8000</c>; empty when the frame ends before them.</summary>
    [ObservableProperty]
    public partial string Hex { get; private set; } = string.Empty;

    /// <summary>Why <see cref="Text"/> is no value; empty when it is one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError), nameof(ScaledHelp))]
    public partial string Error { get; private set; } = string.Empty;

    /// <summary><see langword="true"/> when the text is no value. The frame then keeps the last one.</summary>
    public bool HasError => Error.Length > 0;

    /// <summary>What the other version reads; empty when nothing is compared.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOther))]
    public partial string Other { get; private set; } = string.Empty;

    /// <summary><see langword="true"/> when there is another version to compare with.</summary>
    public bool HasOther => Other.Length > 0;

    /// <summary>Whether the other version reads another value.</summary>
    [ObservableProperty]
    public partial bool Differs { get; private set; }

    partial void OnTextChanged(string value)
    {
        if (_showing || !CanEdit)
        {
            return;
        }

        Take(Signal!.TryParse(value, out PdoValue parsed), parsed, isScaled: false);
    }

    partial void OnScaledChanged(string value)
    {
        if (_showing || !HasScaled)
        {
            return;
        }

        ScalingNote = string.Empty;
        PdoScaling scaling = Signal!.Scaling!;
        PdoValueError error = scaling.TryParse(Signal, value, out PdoValue parsed);
        Take(error, parsed, isScaled: true);
        if (error == PdoValueError.None && scaling.RoundedTo(value, parsed) is { } rounded)
        {
            ScalingNote = _simulator.Localizer.Format("Sim_Rounded", WithUnit(PdoScaling.Write(rounded), Unit));
        }
    }

    private void Take(PdoValueError error, PdoValue value, bool isScaled)
    {
        Error = error switch
        {
            PdoValueError.None => string.Empty,
            PdoValueError.OutOfRange => _simulator.Localizer.Format("Sim_OutOfRange", Signal!.BitLength, DataType),
            _ => _simulator.Localizer["Sim_NotANumber"],
        };
        if (error == PdoValueError.None)
        {
            _typingScaled = isScaled;
            _simulator.SetValue(this, value);
        }
    }

    internal void Show(IReadOnlyList<byte> data, bool compares, bool keepText)
    {
        ILocalizer localizer = _simulator.Localizer;
        PdoValue? value = Signal?.Read(data);
        Hex = value?.Hex ?? string.Empty;
        Instead = Signal is null ? localizer["Sim_NotMapped"]
            : Signal.IsGap ? value?.Hex ?? localizer["Sim_NotInFrame"]
            : string.Empty;
        PdoSignal place = Signal ?? OtherSignal!;
        Bits = place.BitLength == 1
            ? localizer.Format("Pdo_Bit", place.StartBit)
            : localizer.Format("Pdo_Bits", place.StartBit, place.StartBit + place.BitLength - 1, place.BitLength);
        OnPropertyChanged(nameof(ValueLabel));
        ShowScaling(localizer);
        _showing = true;
        if (!keepText || _typingScaled)
        {
            Text = value?.Text ?? string.Empty;
        }

        if (!keepText || !_typingScaled)
        {
            Scaled = HasScaled && value is { } raw && Signal!.Scaling!.Apply(raw) is { } scaled ? PdoScaling.Write(scaled) : string.Empty;
        }

        ScaledPlaceholder = localizer[value is null ? "Sim_NotInFrame" : "Sim_NotScalable"];

        _showing = false;
        if (!keepText)
        {
            Error = string.Empty;
        }

        Differs = compares && !place.IsGap && new PdoSignalPair(Signal, OtherSignal).Differs(data);
        Other = !compares || place.IsGap ? string.Empty
            : OtherSignal is null ? localizer["Sim_NotMapped"]
            : OtherSignal.Read(data) is { } read ? Describe(OtherSignal, read)
            : localizer["Sim_NotInFrame"];
    }

    private void ShowScaling(ILocalizer localizer)
    {
        PdoScaling? scaling = Signal?.Scaling;
        Unit = scaling?.UnitIn(Language) ?? string.Empty;
        string multiplier = scaling?.Unit?.Multiplier.Trim() ?? string.Empty;
        bool isPlain = multiplier.Length == 0 || (decimal.TryParse(multiplier, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal factor) && factor == 1);
        ScalingHint = string.Join('\n', new[]
        {
            HasScaled ? localizer.Format("Sim_Scaling", PdoScaling.Write(scaling!.Offset), PdoScaling.Write(scaling.Multiplier)) : null,
            isPlain ? null : localizer.Format("Sim_UnitMultiplier", multiplier),
            scaling?.Source is { } source ? localizer.Format("Sim_ScalingFrom", source) : null,
        }.OfType<string>());
        ScalingNote = scaling is { IsReadable: false }
            ? localizer.Format("Sim_ScalingUnreadable", scaling.OffsetText ?? "–", scaling.MultiplierText ?? "–")
            : string.Empty;
    }

    private string Language => _simulator.Localizer.Culture.TwoLetterISOLanguageName;

    // The raw value, and behind it what the file makes of it.
    private string Describe(PdoSignal signal, PdoValue value)
    {
        if (signal.Scaling is not { } scaling)
        {
            return value.Text;
        }

        string unit = scaling.UnitIn(Language);
        if (!scaling.Changes)
        {
            return WithUnit(value.Text, unit);
        }

        return scaling.Apply(value) is { } scaled ? $"{value.Text} ({WithUnit(PdoScaling.Write(scaled), unit)})" : value.Text;
    }

    private static string WithUnit(string number, string unit) => unit.Length > 0 ? $"{number} {unit}" : number;

    /// <summary>The placeholder of the text box: the frame ends before the object.</summary>
    public string Placeholder => _simulator.Localizer["Sim_NotInFrame"];

    /// <summary>What a screen reader says for the row.</summary>
    public override string ToString() => SpokenText.Join(Address, Name, HasPlainUnit ? WithUnit(Text, Unit) : Text, HasScaled ? WithUnit(Scaled, Unit) : string.Empty, Instead, Other);
}

/// <summary>A test case with what came of it.</summary>
public sealed partial class PdoTestViewModel : ObservableObject
{
    private readonly PdoSimulatorViewModel _simulator;
    private readonly PdoTestCase _case;

    internal PdoTestViewModel(PdoSimulatorViewModel simulator, PdoTestResult result)
    {
        (_simulator, _case) = (simulator, result.Case);
        ILocalizer localizer = simulator.Localizer;
        Name = _case.Name;
        Pdo = PdoViewModel.TitleOf(_case.Direction, _case.Number);
        Frame = CanFrame.Write(_case.Frame);
        Passed = result.Passed;
        CanShow = !result.IsPdoMissing;
        State = localizer[Passed ? "Sim_TestPassed" : "Sim_TestFailed"];
        Details = result.IsPdoMissing
            ? localizer.Format("Sim_PdoMissing", simulator.FileName, Pdo)
            : string.Join('\n', result.Deviations.Select(d => d.Actual is { } actual
                ? localizer.Format("Sim_Deviation", d.Expected.Address, d.Expected.Value, actual)
                : localizer.Format("Sim_DeviationMissing", d.Expected.Address, d.Expected.Value)));
    }

    /// <summary>What it is called.</summary>
    public string Name { get; }

    /// <summary>The PDO, <c>TPDO 1</c>.</summary>
    public string Pdo { get; }

    /// <summary>The bytes.</summary>
    public string Frame { get; }

    /// <summary>Whether all values are the expected ones.</summary>
    public bool Passed { get; }

    /// <summary>Whether it passed, in a word.</summary>
    public string State { get; }

    /// <summary>What is not as expected, a line for each value; empty when it passed.</summary>
    public string Details { get; }

    /// <summary><see langword="true"/> when <see cref="Details"/> has something to say.</summary>
    public bool HasDetails => Details.Length > 0;

    /// <summary>Whether the document has the PDO.</summary>
    public bool CanShow { get; }

    /// <summary>Puts the frame into the simulator.</summary>
    [RelayCommand(CanExecute = nameof(CanShow))]
    private void Show() => _simulator.ShowTest(_case);

    /// <summary>Takes the test case out of its file.</summary>
    [RelayCommand]
    private Task RemoveAsync() => _simulator.RemoveTestAsync(_case);

    /// <summary>What a screen reader says for the row.</summary>
    public override string ToString() => SpokenText.Join(Name, Pdo, Frame, State, Details);
}
