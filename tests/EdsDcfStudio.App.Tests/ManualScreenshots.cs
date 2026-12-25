using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Presentation.Services;
using EdsDcfStudio.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace EdsDcfStudio.App.Tests;

/// <summary>
/// Not a check of the application: writes the screenshots of the user manual (docs/manual/README.md).
/// Skipped unless the environment names where to: EDSDCF_MANUAL_SCREENSHOTS for the pictures and
/// EDSDCF_MANUAL_DEVICES for a new folder of sample files, whose path the pictures show.
/// </summary>
public sealed class ManualScreenshots
{
    private static readonly string Out = Environment.GetEnvironmentVariable("EDSDCF_MANUAL_SCREENSHOTS") ?? string.Empty;
    private static readonly string Devices = Environment.GetEnvironmentVariable("EDSDCF_MANUAL_DEVICES") ?? string.Empty;
    private static readonly string[] Languages = ["de", "en"];
    private static readonly string[] Scenes =
    [
        "welcome", "overview", "tabs", "table", "filter", "search", "palette", "details", "menu", "finding", "problems", "folder", "rules", "new",
        "edit", "card", "add", "multi", "insert", "pdo", "profile", "dcf", "convert", "compare", "dark", "language", "about", "reports",
    ];

    private string _tag = "en";
    private readonly string _tmp = Directory.CreateTempSubdirectory("shots-").FullName;

    private static readonly PathPicker Picker = new();

    private static string TestFile(string f) => Path.Join(AppContext.BaseDirectory, "TestData", f);

    private MainWindow Show(out MainWindowViewModel vm, bool dark = false, double w = 1240, double h = 800)
    {
        Application.Current!.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        ServiceProvider services = App.ConfigureServices(Application.Current!, () => null, Path.Join(_tmp, Guid.NewGuid() + ".json"))
            .AddSingleton<IFilePickerService>(Picker).BuildServiceProvider();
        vm = services.GetRequiredService<MainWindowViewModel>();
        string tag = _tag;
        vm.Settings.SelectedLanguage = vm.Settings.Languages.Single(l => l.Tag == tag);
        var window = new MainWindow { DataContext = vm, Width = w, Height = h };
        window.SetRenderScaling(2);
        window.Show();
        Pump();
        return window;
    }

    private static void Pump()
    {
        for (int i = 0; i < 4; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }

        Dispatcher.UIThread.RunJobs();
    }

    private void Save(Window w, string name)
    {
        Pump();
        string dir = Path.Join(Out, _tag);
        Directory.CreateDirectory(dir);
        using var frame = w.CaptureRenderedFrame()!;
        frame.Save(Path.Join(dir, name + ".png"), new PngBitmapEncoderOptions());
        File.WriteAllLines(Path.Join(dir, name + ".txt"), w.GetVisualDescendants().OfType<Control>()
            .Where(c => !string.IsNullOrEmpty(c.Name) && !c.Name!.StartsWith("PART_", StringComparison.Ordinal) && c.IsEffectivelyVisible && c.TranslatePoint(default, w) is not null)
            .Select(c => { var p = c.TranslatePoint(default, w)!.Value; return FormattableString.Invariant($"{c.Name}\t{p.X:0}\t{p.Y:0}\t{c.Bounds.Width:0}\t{c.Bounds.Height:0}"); }));
    }

    private string Copy(string source, string name, Func<string, string>? change = null)
    {
        string path = Path.Join(_tmp, name);
        string text = File.ReadAllText(TestFile(source));
        File.WriteAllText(path, change is null ? text : change(text));
        return path;
    }

    private static string WithValue(string text, string value)
    {
        text = text.ReplaceLineEndings("\n");
        int at = text.IndexOf("ParameterName=", text.IndexOf("[2000]", StringComparison.Ordinal), StringComparison.Ordinal);
        return text[..at] + "ParameterValue=" + value + "\n" + text[at..];
    }

    private static string BreakCount(string text)
    {
        text = text.ReplaceLineEndings("\n");
        int at = text.IndexOf("SubNumber=3", text.IndexOf("[1018]", StringComparison.Ordinal), StringComparison.Ordinal);
        return text[..at] + "SubNumber=4" + text[(at + 11)..];
    }

    private static async Task<DocumentViewModel> Open(MainWindowViewModel vm, string path)
    {
        await vm.OpenFileAsync(path);
        Pump();
        return vm.ActiveDocument!;
    }

    private static void OpenFlyout(Window w, string name)
    {
        Button b = w.GetVisualDescendants().OfType<Button>().First(x => x.Name == name);
        b.Flyout!.ShowAt(b);
        Pump();
    }

    public static TheoryData<string, string> Cases()
    {
        var data = new TheoryData<string, string>();
        foreach (string tag in Languages)
        {
            foreach (string s in Scenes)
            {
                data.Add(tag, s);
            }
        }

        return data;
    }

    [AvaloniaTheory]
    [MemberData(nameof(Cases))]
    public async Task Shot(string tag, string scene)
    {
        Assert.SkipWhen(Out.Length == 0 || Devices.Length == 0, "Writes the pictures of the manual on request only.");
        _tag = tag;
        MainWindow w;
        MainWindowViewModel vm;
        DocumentViewModel d;
        switch (scene)
        {
            case "welcome":
                w = Show(out vm);
                Save(w, scene);
                break;

            case "overview":
                w = Show(out vm);
                d = await Open(vm, TestFile("sample-node.dcf"));
                d.GoTo(0x1018, null);
                Save(w, scene);
                break;

            case "tabs":
                w = Show(out vm);
                await Open(vm, TestFile("sample-device.eds"));
                await Open(vm, TestFile("sample-node.dcf"));
                d = await Open(vm, TestFile("pdo-drive.eds"));
                d.GoTo(0x2100, null);
                d.SelectedEntry!.NameField.BeginEdit();
                d.SelectedEntry!.NameField.EditText = "Motor temperature";
                d.SelectedEntry!.NameField.Commit().Should().BeTrue();
                Save(w, scene);
                break;

            case "table":
                w = Show(out vm);
                d = await Open(vm, TestFile("pdo-drive.eds"));
                vm.Settings.ProblemsCollapsed = true;
                d.IsTableView = true;
                d.GoTo(0x607A, null);
                Save(w, scene);
                break;

            case "filter":
                w = Show(out vm);
                d = await Open(vm, TestFile("pdo-drive.eds"));
                vm.Settings.ProblemsCollapsed = true;
                d.IsTableView = true;
                d.Filter.PdoMappableOnly = true;
                d.Filter.AccessTypes.First(a => a.Key == "ro").IsSelected = true;
                OpenFlyout(w, "FilterButton");
                Save(w, scene);
                break;

            case "search":
                w = Show(out vm);
                d = await Open(vm, TestFile("pdo-drive.eds"));
                d.SearchText = "position";
                Save(w, scene);
                break;

            case "palette":
                w = Show(out vm);
                await Open(vm, TestFile("pdo-drive.eds"));
                vm.OpenPaletteCommand.Execute(null);
                Pump();
                vm.Palette!.Query = "export";
                Save(w, "palette-commands");
                break;

            case "details":
                w = Show(out vm);
                d = await Open(vm, Copy("sample-node.dcf", "sample-node.dcf", t => WithValue(t, "250")));
                d.GoTo(0x2000, null);
                Save(w, scene);
                w.Close();
                w = Show(out vm);
                d = await Open(vm, Copy("sample-node.dcf", "sample-node.dcf", t => WithValue(t, "1500")));
                d.GoTo(0x2000, null);
                Save(w, "details-outside");
                break;

            case "menu":
                w = Show(out vm);
                d = await Open(vm, TestFile("sample-device.eds"));
                d.IsTableView = true;
                d.GoTo(0x2000, null);
                Pump();
                {
                    ListBox rows = w.FindControl<ListBox>("ObjectRows")!;
                    Control row = rows.ContainerFromItem(d.Rows.Single(r => r.FullAddress == "0x2000"))!;
                    Point at = row.TranslatePoint(new Point(220, row.Bounds.Height / 2), w)!.Value;
                    w.MouseDown(at, MouseButton.Right);
                    w.MouseUp(at, MouseButton.Right);
                }

                Save(w, scene);
                break;

            case "finding":
                w = Show(out vm);
                d = await Open(vm, Copy("sample-device.eds", "sample-device.eds", BreakCount));
                d.SelectedIssue = d.Issues.First(i => i.Code == "OBJ006");
                Pump();
                d.ShowSource = true;
                Save(w, scene);
                {
                    Button fix = w.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "QuickFixButton" && b.IsEffectivelyVisible);
                    fix.Command!.Execute(fix.CommandParameter);
                }

                Save(w, "fixed");
                break;

            case "problems":
                w = Show(out vm);
                d = await Open(vm, TestFile("pdo-drive.eds"));
                d.SelectedGrouping = d.GroupingChoices.First(g => g.Grouping == ProblemGrouping.Object);
                Save(w, scene);
                break;

            case "folder":
                w = Show(out vm);
                MakeFolder();
                await SaveNewDriveAsync(vm);
                await vm.ValidateFolderAsync(Devices);
                Pump();
                Save(w, scene);
                break;

            case "rules":
                w = Show(out vm);
                MakeFolder();
                await Open(vm, Path.Join(Devices, "drives", "pdo-drive.eds"));
                OpenFlyout(w, "RulesChipButton");
                Save(w, scene);
                break;

            case "new":
                w = Show(out vm);
                FillNewDrive(vm);
                Save(w, scene);
                w.FindControl<NewDeviceView>("NewDevicePanel")!.GetVisualDescendants().OfType<ScrollViewer>().OrderByDescending(s => s.Bounds.Height).First().ScrollToEnd();
                Save(w, "new-end");
                vm.NewDevice.CreateCommand.Execute(null);
                Save(w, "created");
                break;

            case "edit":
                w = Show(out vm);
                d = await Open(vm, TestFile("sample-device.eds"));
                d.GoTo(0x1017, null);
                Pump();
                vm.EditSelectedCommand.Execute(null);
                Pump();
                {
                    TextBox box = w.FindControl<ScrollViewer>("InspectorScroll")!.GetVisualDescendants().OfType<TextBox>().First(b => b.IsEffectivelyVisible);
                    box.Text = "1500";
                    box.SelectionStart = box.SelectionEnd = 4;
                    Save(w, scene);
                    box.Text = "70000";
                    box.SelectionStart = box.SelectionEnd = 5;
                    box.Focus();
                    w.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                    Save(w, "edit-error");
                    box.Text = "1500";
                    w.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                    Pump();
                    d.ShowSource = true;
                }

                Save(w, "edited");
                break;

            case "card":
                w = Show(out vm);
                await Open(vm, TestFile("sample-node.dcf"));
                Save(w, scene);
                break;

            case "add":
                w = Show(out vm);
                d = await Open(vm, TestFile("sample-device.eds"));
                vm.AddObjectCommand.Execute(null);
                d.StructureForm!.IndexText = "2001";
                d.StructureForm.Name = "Valve Ramp Time";
                Save(w, scene);
                break;

            case "multi":
                w = Show(out vm);
                d = await Open(vm, TestFile("pdo-drive.eds"));
                vm.Settings.ProblemsCollapsed = true;
                d.IsTableView = true;
                d.SearchText = "60";
                {
                    ListBox rows = w.FindControl<ListBox>("ObjectRows")!;
                    string[] addresses = ["0x6041", "0x6061", "0x6064"];
                    foreach (string a in addresses)
                    {
                        var item = d.Rows.Single(r => r.FullAddress == a);
                        rows.ScrollIntoView(item);
                        Pump();
                        Control row = rows.ContainerFromItem(item)!;
                        Point at = row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), w)!.Value;
                        RawInputModifiers m = a == "0x6041" ? RawInputModifiers.None : RawInputModifiers.Control;
                        w.MouseDown(at, MouseButton.Left, m);
                        w.MouseUp(at, MouseButton.Left, m);
                        Pump();
                    }
                }

                Save(w, scene);
                break;

            case "insert":
                w = Show(out vm);
                await Open(vm, TestFile("sample-device.eds"));
                vm.InsertObjectsCommand.Execute(null);
                vm.InsertForm!.SelectedSource = vm.InsertForm.Sources.First(s => s.Name.StartsWith("CiA 402", StringComparison.Ordinal));
                Pump();
                foreach (InsertObjectViewModel o in vm.InsertForm.Objects)
                {
                    o.IsSelected = o.CanInsert && o.IndexText is "0x6060" or "0x6061" or "0x6064" or "0x607A";
                }

                Save(w, scene);
                break;

            case "pdo":
                w = Show(out vm);
                d = await Open(vm, TestFile("pdo-drive.eds"));
                vm.Settings.ProblemsCollapsed = true;
                d.ShowPdos = true;
                d.GoTo(0x6060, null);
                Pump();
                using (DataTransfer data = ObjectDrag.Data(d.SelectedEntry!))
                {
                    Border card = w.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("pdo") && b.DataContext is PdoViewModel { Title: "RPDO 1" });
                    Point c = card.TranslatePoint(new Point(card.Bounds.Width / 2, 30), w)!.Value;
                    w.DragDrop(c, RawDragEventType.DragEnter, data, DragDropEffects.Link);
                    w.DragDrop(c, RawDragEventType.DragOver, data, DragDropEffects.Link);
                    Save(w, "pdo-drag");
                    w.DragDrop(c, RawDragEventType.Drop, data, DragDropEffects.Link);
                    Save(w, "pdo-after");
                }

                {
                    ScrollViewer s = w.GetVisualDescendants().OfType<PdoMapView>().Single().GetVisualDescendants().OfType<ScrollViewer>().First();
                    Border card = w.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("pdo") && b.DataContext is PdoViewModel { Title: "TPDO 2" });
                    s.Offset = new Vector(0, s.Offset.Y + card.TranslatePoint(default, s)!.Value.Y - 40);
                }

                Save(w, "pdo-long");
                break;

            case "profile":
                w = Show(out vm);
                FillNewDrive(vm);
                vm.NewDevice.CreateCommand.Execute(null);
                Pump();
                d = vm.ActiveDocument!;
                ushort[] removed = [0x6064, 0x6081];
                foreach (ushort i in removed)
                {
                    d.GoTo(i, null);
                    vm.RemoveEntryCommand.Execute(null);
                }

                d.ShowProfile = true;
                Save(w, scene);
                break;

            case "dcf":
                w = Show(out vm);
                await Open(vm, TestFile("sample-device.eds"));
                vm.CreateDcfCommand.Execute(null);
                vm.DcfForm!.NodeIdText = "5";
                vm.DcfForm.NodeName = "Valve 5";
                vm.DcfForm.NetworkName = "Press line";
                vm.DcfForm.NetNumberText = "1";
                Save(w, scene);
                vm.DcfForm.CreateCommand.Execute(null);
                Save(w, "dcf-created");
                break;

            case "convert":
                w = Show(out vm);
                await Open(vm, TestFile("convert-device.eds"));
                vm.ConvertFormatCommand.Execute(null);
                Pump();
                w.FindControl<Button>("ConversionToggle")!.Command!.Execute(null);
                Save(w, scene);
                break;

            case "compare":
                w = Show(out vm);
                await Open(vm, TestFile("sample-device.eds"));
                await Open(vm, Copy("sample-device.eds", "sample-device-v2.eds", t =>
                {
                    t = t.ReplaceLineEndings("\n").Replace("ProductName=", "ProductName=New ", StringComparison.Ordinal);
                    int a = t.IndexOf("[1017]", StringComparison.Ordinal);
                    int b = t.IndexOf("DefaultValue=", a, StringComparison.Ordinal);
                    int e = t.IndexOf('\n', b);
                    return t[..b] + "DefaultValue=500" + t[e..];
                }));
                vm.AddObjectCommand.Execute(null);
                vm.ActiveDocument!.StructureForm!.IndexText = "2001";
                vm.ActiveDocument.StructureForm.Name = "Valve Ramp Time";
                vm.ActiveDocument.StructureForm.SubmitCommand.Execute(null);
                await vm.SaveCommand.ExecuteAsync(null);
                vm.SwitchViewCommand.Execute(ShellView.Compare);
                Pump();
                await vm.Compare.Running;
                Pump();
                vm.Compare.SelectedRow = vm.Compare.Rows.First(r => r.Address == "0x1017");
                Save(w, scene);
                break;

            case "dark":
                w = Show(out vm);
                vm.Settings.SelectedTheme = vm.Settings.Themes.First(x => x.Preference.ToString() == "Dark");
                d = await Open(vm, TestFile("sample-node.dcf"));
                d.GoTo(0x2000, null);
                Save(w, scene);
                break;

            case "language":
                w = Show(out vm);
                await Open(vm, TestFile("sample-node.dcf"));
                OpenFlyout(w, "LanguageButton");
                Save(w, scene);
                break;

            case "about":
                w = Show(out vm);
                await Open(vm, TestFile("sample-node.dcf"));
                OpenFlyout(w, "AboutButton");
                Save(w, scene);
                break;

            case "reports":
                w = Show(out vm);
                MakeFolder();
                await Open(vm, Path.Join(Devices, "drives", "pdo-drive.eds"));
                (string, IAsyncRelayCommand)[] exports =
                    [("report-validation", vm.ExportReportCommand), ("report-pdos", vm.ExportPdoTableCommand), ("report-dictionary", vm.ExportDictionaryCommand)];
                foreach ((string name, IAsyncRelayCommand export) in exports)
                {
                    Picker.Path = Path.Join(Out, _tag, name + ".html");
                    await export.ExecuteAsync(null);
                }

                break;

            default:
                throw new InvalidOperationException(scene);
        }

        w.Close();
        Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
    }

    private static void FillNewDrive(MainWindowViewModel vm)
    {
        vm.NewCommand.Execute(null);
        vm.NewDevice!.SelectedTemplate = vm.NewDevice.Templates.First(t => t.Template.Id == "cia402");
        vm.NewDevice.VendorName = "Example Vendor";
        vm.NewDevice.ProductName = "Sample Drive";
        vm.NewDevice.OrderCode = "SD-100";
        vm.NewDevice.VendorNumberText = "0x12345678";
        vm.NewDevice.ProductNumberText = "0x100";
        vm.NewDevice.RevisionNumberText = "0x10000";
    }

    private static async Task SaveNewDriveAsync(MainWindowViewModel vm)
    {
        FillNewDrive(vm);
        vm.NewDevice!.CreateCommand.Execute(null);
        Picker.Path = Path.Join(Devices, "drives", "sample-drive.eds");
        await vm.SaveCommand.ExecuteAsync(null);
        vm.CloseDocumentCommand.Execute(null);
        Pump();
    }

    // Made once and never cleared: it is a folder outside the test's own temporary files.
    private static void MakeFolder()
    {
        if (File.Exists(Path.Join(Devices, "edsdcf-check.json")))
        {
            return;
        }

        string[] folders = ["drives", "nodes", "vendor"];
        foreach (string folder in folders)
        {
            Directory.CreateDirectory(Path.Join(Devices, folder));
        }

        File.Copy(TestFile("sample-device.eds"), Path.Join(Devices, "sample-device.eds"));
        File.Copy(TestFile("pdo-drive.eds"), Path.Join(Devices, "drives", "pdo-drive.eds"));
        File.Copy(TestFile("malformed.xdd"), Path.Join(Devices, "drives", "malformed.xdd"));
        File.Copy(TestFile("sample-node.dcf"), Path.Join(Devices, "nodes", "sample-node.dcf"));
        File.Copy(TestFile("convert-device.eds"), Path.Join(Devices, "vendor", "convert-device.eds"));
        File.WriteAllLines(
            Path.Join(Devices, "nodes", "unnamed-node.dcf"),
            File.ReadLines(TestFile("sample-node.dcf")).Where(l => !l.StartsWith("NodeName=", StringComparison.Ordinal)));
        File.WriteAllText(
            Path.Join(Devices, "edsdcf-check.json"),
            "{ \"severity\": { \"PDO004\": \"warning\" }, \"exclude\": [ \"vendor/**\" ] }");
    }

    /// <summary>Answers every file dialog with one path.</summary>
    private sealed class PathPicker : IFilePickerService
    {
        public string? Path { get; set; }

        public Task<string?> PickDeviceDescriptionAsync() => Task.FromResult(Path);

        public Task<IReadOnlyList<string>> PickConfigurationsAsync() => Task.FromResult<IReadOnlyList<string>>(Path is null ? [] : [Path]);

        public Task<string?> PickSaveLocationAsync(string suggestedFileName, DeviceDescriptionFormat? format = null) => Task.FromResult(Path);

        public Task<string?> PickReportLocationAsync(string suggestedFileName, IReadOnlyList<ReportFormat> formats) => Task.FromResult(Path);

        public Task<string?> PickFolderAsync() => Task.FromResult(Path);

        public Task<string?> PickPdoTestsAsync() => Task.FromResult(Path);

        public Task<string?> PickPdoTestsLocationAsync(string suggestedPath) => Task.FromResult(Path);

        public Task<string?> PickMigrationRulesAsync() => Task.FromResult(Path);

        public Task<string?> PickMigrationRulesLocationAsync(string suggestedPath) => Task.FromResult(Path);
    }
}
