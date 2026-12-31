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
using EdsDcfStudio.Presentation.Localization;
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
        "nodeids", "network", "datasheet", "references", "leftbehind", "scale", "rename", "paste", "replace", "simulator", "scaling", "srdo",
        "compatibility", "migration", "migrations", "targets",
        "mainmenu", "viewbar", "actions", "canids", "identity", "allocation", "review", "examples", "darkpictures",
        "replacepattern", "saveas", "defstruct", "dbc", "srdopreview",
    ];

    private string _tag = "en";
    private readonly string _tmp = Directory.CreateTempSubdirectory("shots-").FullName;

    private static readonly PathPicker Picker = new();

    private static string TestFile(string f) => Path.Join(AppContext.BaseDirectory, "TestData", f);

    private MainWindow Show(out MainWindowViewModel vm, bool dark = false, double w = 1240, double h = 800)
    {
        Application.Current!.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        MainWindow? window = null;
        ServiceProvider services = App.ConfigureServices(Application.Current!, () => window, Path.Join(_tmp, Guid.NewGuid() + ".json"))
            .AddSingleton<IFilePickerService>(Picker).BuildServiceProvider();
        vm = services.GetRequiredService<MainWindowViewModel>();
        string tag = _tag;
        vm.Settings.SelectedLanguage = vm.Settings.Languages.Single(l => l.Tag == tag);
        window = new MainWindow { DataContext = vm, Width = w, Height = h };
        MainMenu.Attach(window, vm, services.GetRequiredService<ILocalizer>(), isMacOS: false);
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
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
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
                vm.Palette.Query = "excel";
                Save(w, "palette-words");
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
                Pump();
                w.FindControl<ScrollViewer>("InspectorScroll")!.ScrollToEnd();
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
                w.Close();
                // Wide enough for every column of the summary.
                w = Show(out vm, w: 1500);
                d = await Open(vm, TestFile("pdo-drive.eds"));
                vm.Settings.ProblemsCollapsed = true;
                d.ShowPdos = true;
                Save(w, "pdo-summary");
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

                Picker.Path = Path.Join(Out, _tag, "report-supplier.html");
                await vm.ExportReviewCommand.ExecuteAsync(ReviewExport.Supplier);
                break;

            case "nodeids":
                w = Show(out vm);
                d = await Open(vm, TestFile("pdo-drive.eds"));
                SetDefault(d, 0x1800, 1, "$NODEID+0x7A0");
                SetDefault(d, 0x1801, 1, "$NODEID+0x200");
                d.ShowNodeIds = true;
                d.GoTo(0x1800, 1);
                Save(w, scene);
                break;

            case "network":
                w = Show(out vm);
                await vm.ValidateFolderAsync(MakeNetwork());
                Save(w, scene);
                break;

            case "datasheet":
                w = Show(out vm);
                // The EDS allows less than the copy of it in the DCF.
                Copy("valve-1.0.eds", "valve-1.0.eds", t => t.Replace("HighLimit=350", "HighLimit=250", StringComparison.Ordinal));
                d = await Open(vm, Copy("machine-4711.dcf", "machine-4711.dcf"));
                d.SelectedIssue = d.Issues.First(i => i.Code == "REF006");
                Save(w, scene);
                break;

            case "references":
                w = Show(out vm);
                d = await Open(vm, TestFile("pdo-drive.eds"));
                d.GoTo(0x6041, null);
                Pump();
                w.FindControl<ScrollViewer>("InspectorScroll")!.ScrollToEnd();
                Save(w, scene);
                break;

            case "leftbehind":
                w = Show(out vm);
                d = await Open(vm, TestFile("references.dcf"));
                d.GoTo(0x2000, 1);
                d.Run(StructureAction.Move);
                d.StructureForm!.IndexText = "9";
                Save(w, "leftbehind-form");
                d.StructureForm.SubmitCommand.Execute(null);
                Save(w, scene);
                break;

            case "scale":
                w = Show(out vm);
                d = await Open(vm, TestFile("machine-4711.dcf"));
                vm.Settings.ProblemsCollapsed = true;
                d.IsTableView = true;
                d.SelectRows(d.Rows.Where(r => r.FullAddress is "0x2000" or "0x2001" or "0x2002"));
                Pump();
                d.MultiSelection!.Scaling.Factor = "1.1";
                Save(w, scene);
                break;

            case "rename":
                w = Show(out vm);
                d = await Open(vm, TestFile("machine-4711.dcf"));
                vm.Settings.ProblemsCollapsed = true;
                d.SelectRows(d.Rows.Where(r => r.FullAddress is "0x2000" or "0x2001" or "0x2002"));
                d.Run(StructureAction.Rename);
                d.StructureForm!.Name = "Valve A: {name}";
                Save(w, scene);
                break;

            case "paste":
                w = Show(out vm);
                d = await Open(vm, TestFile("machine-4711.dcf"));
                d.SelectRows(d.Rows.Where(r => r.FullAddress is "0x2000" or "0x2001" or "0x2002"));
                await vm.CopyObjectsCommand.ExecuteAsync(null);
                await vm.PasteObjectsCommand.ExecuteAsync(null);
                Save(w, scene);
                break;

            case "replace":
                w = Show(out vm);
                await Open(vm, TestFile("pdo-drive.eds"));
                vm.ReplaceCommand.Execute(null);
                vm.ReplaceForm!.Find = "actual value";
                vm.ReplaceForm.With = "feedback";
                Save(w, scene);
                break;

            case "simulator":
                w = Show(out vm);
                await Open(vm, Copy("pdo-drive.eds", "drive-2.eds", t => WithType(t, "607A", "0x0007")));
                d = await Open(vm, Copy("pdo-drive.eds", "drive-1.eds"));
                vm.Settings.ProblemsCollapsed = true;
                d.SimulatePdo();
                {
                    PdoSimulatorViewModel simulator = d.Pdos!.Simulator!;
                    simulator.FrameText = "can0  205   [6]  0F 00 E8 03 00 00";
                    simulator.TestName = _tag == "de" ? "Sollwert 1000" : "Setpoint 1000";
                    Picker.Path = Path.Join(_tmp, "drive-1.pdotests.json");
                    await simulator.AddTestCommand.ExecuteAsync(null);
                    Save(w, scene);
                    ScrollViewer scroll = w.GetVisualDescendants().OfType<ScrollViewer>().Single(v => v.Name == "SimulatorScroll");
                    scroll.ScrollToEnd();
                    Save(w, "simulator-tests");
                    scroll.ScrollToHome();
                    simulator.SelectedSource = simulator.Sources[0];
                    await simulator.Comparing;
                    simulator.FindCounterexampleCommand.Execute(null);
                    Save(w, "simulator-compare");
                }

                break;

            case "scaling":
                w = Show(out vm);
                d = await Open(vm, TestFile("pressure-valve.xdd"));
                vm.Settings.ProblemsCollapsed = true;
                d.SimulatePdo();
                d.Pdos!.Simulator!.FrameText = "FA 00 62 02 C4 09 01 00";
                Save(w, scene);
                break;

            case "srdo":
                w = Show(out vm);
                d = await Open(vm, TestFile("safety-encoder.dcf"));
                vm.Settings.ProblemsCollapsed = true;
                d.ShowSrdos = true;
                d.GoTo(0x1381, 1);
                Save(w, scene);
                break;

            case "compatibility":
                w = Show(out vm);
                await Open(vm, TestFile("valve-1.0.eds"));
                await Open(vm, TestFile("valve-2.0.eds"));
                vm.SwitchViewCommand.Execute(ShellView.Compare);
                Pump();
                await vm.Compare.Running;
                vm.Compare.RateCompatibility = true;
                await vm.Compare.Running;
                Save(w, scene);
                await vm.Compare.AddConfigurationsAsync([Copy("machine-4711.dcf", "machine-4711.dcf"), Copy("machine-4711.dcf", "machine-4712.dcf", OnlyDefaults)]);
                await vm.Compare.Running;
                vm.Compare.SelectedConfiguration = vm.Compare.Configurations[1];
                Save(w, "machines");
                break;

            case "migration":
                w = Show(out vm);
                Copy("valve-1.0.eds", "valve-1.0.eds");
                await Open(vm, Copy("machine-4711.dcf", "machine-4711.dcf"));
                await Open(vm, Copy("valve-2.0.eds", "valve-2.0.eds"));
                vm.SwitchViewCommand.Execute(ShellView.Migration);
                Pump();
                await vm.Migration.Running;
                Pump();
                vm.Migration.ShowUnchanged = true;
                vm.Migration.SelectedRow = vm.Migration.Rows.First(r => r.Address.StartsWith("0x2000", StringComparison.Ordinal));
                Pump();
                vm.Migration.RuleForm!.Factor = "10";
                vm.Migration.RuleForm.Note = _tag == "de" ? "Jetzt in 0,1 bar" : "Now in 0.1 bar";
                Save(w, scene);
                break;

            case "migrations":
                w = Show(out vm);
                Copy("valve-1.0.eds", "valve-1.0.eds");
                Picker.Configurations = [.. Enumerable.Range(4711, 3).Select(i => Copy("machine-4711.dcf", $"machine-{i}.dcf", t =>
                {
                    t = t.Replace("NodeID=5", $"NodeID={i - 4706}", StringComparison.Ordinal);
                    return i == 4712 ? OnlyDefaults(t) : t;
                }))];
                await Open(vm, Picker.Configurations[0]);
                await Open(vm, Copy("valve-2.0.eds", "valve-2.0.eds"));
                vm.SwitchViewCommand.Execute(ShellView.Migration);
                Pump();
                await vm.Migration.Running;
                await vm.Migration.AddConfigurationsCommand.ExecuteAsync(null);
                await vm.Migration.Running;
                Pump();
                {
                    // The first is decided, and its answers fit the third.
                    ListBox rows = w.FindControl<MigrationView>("MigrationPanel")!.FindControl<ListBox>("MigrationRows")!;
                    rows.SelectAll();
                    Pump();
                    vm.Migration.TakeDefaultCommand.Execute(null);
                    vm.Migration.ShareDecisionsCommand.Execute(null);
                    Pump();
                    rows.SelectedItem = vm.Migration.Rows.First(r => r.Address.StartsWith("0x2001", StringComparison.Ordinal));
                }

                Save(w, scene);
                break;

            case "targets":
                w = Show(out vm);
                d = await Open(vm, TestFile("safety-encoder.eds"));
                vm.Settings.ProblemsCollapsed = true;
                d.SelectedImportTarget = d.ImportTargets.Single(t => t.Key == "lely");
                d.ShowTargets = true;
                Pump();
                Save(w, scene);
                {
                    TargetMatrixViewModel matrix = vm.CreateTargetMatrix()!;
                    var dialog = new TargetMatrixDialog { DataContext = matrix };
                    dialog.SetRenderScaling(2);
                    _ = dialog.ShowDialog<MatrixIssue?>(w);
                    Pump();
                    matrix.Select(dialog.GetVisualDescendants().OfType<Button>().Select(b => b.DataContext).OfType<MatrixCell>().First(c => c is { Row.Target.Key: "lely", Result.Feature: "SRDO" }));
                    Save(dialog, "matrix");
                    dialog.Close();
                }

                break;

            case "mainmenu":
                w = Show(out vm);
                await Open(vm, TestFile("pdo-drive.eds"));
                OpenFlyout(w, "MenuButton");
                w.GetVisualDescendants().OfType<MenuItem>().First().Open();
                Save(w, scene);
                break;

            case "viewbar":
                w = Show(out vm);
                await Open(vm, TestFile("safety-encoder.eds"));
                OpenFlyout(w, "ExportButton");
                Save(w, "exportmenu");
                w.FindControl<Button>("ExportButton")!.Flyout!.Hide();
                OpenFlyout(w, "ReuseButton");
                Save(w, "reusemenu");
                break;

            case "actions":
                w = Show(out vm);
                d = await Open(vm, TestFile("sample-device.eds"));
                d.GoTo(0x2000, null);
                Pump();
                OpenFlyout(w, "ObjectActionsButton");
                Save(w, scene);
                break;

            case "canids":
                w = Show(out vm);
                await Open(vm, TestFile("pdo-drive.eds"));
                vm.CreateDcfCommand.Execute(null);
                vm.DcfForm!.NodeIdText = "5";
                vm.DcfForm.CreateCommand.Execute(null);
                Pump();
                d = vm.ActiveDocument!;
                vm.Settings.ProblemsCollapsed = true;
                d.ShowCanIds = true;
                Save(w, scene);
                break;

            case "identity":
                w = Show(out vm);
                await vm.ExampleCommand.ExecuteAsync("Invalid");
                vm.Settings.ProblemsCollapsed = true;
                Pump();
                w.FindControl<Border>("IdentityCard")!.BringIntoView();
                Save(w, scene);
                break;

            case "allocation":
                w = Show(out vm);
                await vm.ValidateFolderAsync(MakeNetwork());
                Pump();
                {
                    var dialog = new NetworkAllocationDialog { DataContext = vm.FolderSummary!.InspectNetwork() };
                    dialog.SetRenderScaling(2);
                    _ = dialog.ShowDialog<object?>(w);
                    Save(dialog, scene);
                    dialog.Close();
                }

                break;

            case "review":
                w = Show(out vm);
                Picker.Path = TestFile("sample-node.dcf");
                await vm.OpenReviewCommand.ExecuteAsync(null);
                Pump();
                vm.ActiveDocument!.GoTo(0x2000, null);
                Save(w, scene);
                break;

            case "examples":
                w = Show(out vm);
                w.FindControl<Control>("WelcomePanel")!.GetVisualDescendants().OfType<Expander>().Single().IsExpanded = true;
                Save(w, scene);
                break;

            case "replacepattern":
                w = Show(out vm);
                await Open(vm, TestFile("pdo-drive.eds"));
                vm.ReplaceCommand.Execute(null);
                vm.ReplaceForm!.IsPattern = true;
                vm.ReplaceForm.Find = "^(.+) actual value$";
                vm.ReplaceForm.With = "Actual $1";
                Save(w, scene);
                break;

            case "saveas":
                w = Show(out vm);
                await Open(vm, TestFile("convert-device.eds"));
                Picker.Path = Path.Join(_tmp, "convert-device.xdd");
                {
                    Task saving = vm.SaveAsCommand.ExecuteAsync(null);
                    Pump();
                    ConfirmDialog dialog = w.OwnedWindows.OfType<ConfirmDialog>().Single();
                    dialog.SetRenderScaling(2);
                    Save(dialog, scene);
                    dialog.Close(false);
                    await saving;
                }

                break;

            case "defstruct":
                w = Show(out vm);
                d = await Open(vm, TestFile("sample-device.eds"));
                AddObject(vm, "0060", "Axis Status", "DEFSTRUCT");
                AddObject(vm, "0060:01", "Position");
                AddObject(vm, "0060:02", "Temperature");
                d.GoTo(0x0060, 1);
                Save(w, scene);
                break;

            case "dbc":
                w = Show(out vm);
                await Open(vm, TestFile("pdo-drive.eds"));
                Picker.Path = Path.Join(Out, _tag, "drive.dbc");
                {
                    Task exporting = vm.ExportDbcCommand.ExecuteAsync(null);
                    Pump();
                    ConfirmDialog dialog = w.OwnedWindows.OfType<ConfirmDialog>().Single();
                    dialog.FindControl<TextBox>("InputBox")!.Text = "5";
                    dialog.SetRenderScaling(2);
                    Save(dialog, scene);
                    dialog.Close(true);
                    await exporting;

                    // An older file of the same drive, made by hand: one PDO is missing, one signal has another type.
                    string older = File.ReadAllText(Picker.Path)
                        .Replace("BO_ 517 Sample_Drive_5_RPDO1", "BO_ 1797 Pump_Heartbeat", StringComparison.Ordinal)
                        .Replace("Statusword_6041_00 : 0|16@1+", "Status : 0|8@1+", StringComparison.Ordinal)
                        .Replace("Position_actual_value_6064_00 : 16|32@1-", "Position : 16|32@1+", StringComparison.Ordinal)
                        .Replace("Temperature_2100_00 : 48|16@1- (1,0) [0|0] \"\"", "Temperature : 48|16@1- (0.1,0) [0|0] \"degC\"", StringComparison.Ordinal);
                    Picker.Path = Path.Join(_tmp, "machine.dbc");
                    File.WriteAllText(Picker.Path, older);
                    Task comparing = vm.CompareDbcCommand.ExecuteAsync(null);
                    Pump();
                    ConfirmDialog question = w.OwnedWindows.OfType<ConfirmDialog>().Single();
                    question.FindControl<TextBox>("InputBox")!.Text = "5";
                    question.Close(true);

                    // The file is read in the background.
                    for (int i = 0; i < 100 && !w.OwnedWindows.OfType<DbcComparisonDialog>().Any(); i++)
                    {
                        await Task.Delay(20);
                        Pump();
                    }

                    DbcComparisonDialog result = w.OwnedWindows.OfType<DbcComparisonDialog>().Single();
                    result.SetRenderScaling(2);
                    Save(result, "dbccompare");
                    result.Close();
                    await comparing;
                }

                break;

            case "srdopreview":
                w = Show(out vm, h: 1000);
                // As in the data sheets of real devices: the COB-IDs of SRDO 1 depend on the node-ID.
                d = await Open(vm, Copy("safety-encoder.eds", "safety-encoder.eds", t => t
                    .Replace("DefaultValue=0x00000101", "DefaultValue=0xFF+2*$NODEID", StringComparison.Ordinal)
                    .Replace("DefaultValue=0x00000102", "DefaultValue=0x100+2*$NODEID", StringComparison.Ordinal)));
                vm.Settings.ProblemsCollapsed = true;
                d.ShowSrdos = true;
                d.Srdos!.PreviewNodeId = 5;
                Save(w, scene);
                break;

            // Not in the manual, but on the website and the design page.
            case "darkpictures":
                w = Show(out vm);
                vm.Settings.SelectedTheme = vm.Settings.Themes.First(x => x.Preference.ToString() == "Dark");
                d = await Open(vm, Copy("sample-device.eds", "sample-device.eds", BreakCount));
                d.SelectedIssue = d.Issues.First(i => i.Code == "OBJ006");
                Pump();
                d.ShowSource = true;
                Save(w, "dark-finding");
                d = await Open(vm, TestFile("pdo-drive.eds"));
                vm.Settings.ProblemsCollapsed = true;
                d.IsTableView = true;
                d.Filter.PdoMappableOnly = true;
                OpenFlyout(w, "FilterButton");
                Save(w, "dark-filter");
                w.FindControl<Button>("FilterButton")!.Flyout!.Hide();
                MakeFolder();
                await vm.ValidateFolderAsync(Devices);
                Save(w, "dark-folder");
                break;

            default:
                throw new InvalidOperationException(scene);
        }

        w.Close();
        Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
    }

    private static void AddObject(MainWindowViewModel vm, string index, string name, string? objectType = null)
    {
        vm.AddObjectCommand.Execute(null);
        StructureFormViewModel form = vm.ActiveDocument!.StructureForm!;
        form.IndexText = index;
        form.Name = name;
        if (objectType is not null)
        {
            form.SelectedObjectType = objectType;
        }

        form.SubmitCommand.Execute(null);
        form.ErrorText.Should().BeNullOrEmpty();
        Pump();
    }

    private static void SetDefault(DocumentViewModel document, ushort index, byte subIndex, string value)
    {
        document.GoTo(index, subIndex);
        document.SelectedEntry!.DefaultValueField.BeginEdit();
        document.SelectedEntry.DefaultValueField.EditText = value;
        document.SelectedEntry.DefaultValueField.Commit().Should().BeTrue();
    }

    private static string WithType(string text, string section, string dataType)
    {
        text = text.ReplaceLineEndings("\n");
        int at = text.IndexOf("DataType=", text.IndexOf($"[{section}]", StringComparison.Ordinal), StringComparison.Ordinal);
        return text[..at] + "DataType=" + dataType + text[text.IndexOf('\n', at)..];
    }

    // A second machine that sets nothing of its own.
    private static string OnlyDefaults(string text)
        => string.Join('\n', text.ReplaceLineEndings("\n").Split('\n').Where(l => !l.StartsWith("ParameterValue=", StringComparison.Ordinal)));

    // Four valves on one bus: one was copied without a new node-ID, one sends with the CAN-ID of another, one is set to another bit rate.
    private string MakeNetwork()
    {
        Copy("valve-1.0.eds", "press-line/valve-1.0.eds");
        Node("valve-5.dcf", "5");
        Node("valve-6.dcf", "5");
        Node("valve-7.dcf", "7", "0x188");
        Node("valve-8.dcf", "8", baudrate: "500");
        return Path.Join(_tmp, "press-line");

        void Node(string name, string id, string? cobId = null, string baudrate = "250")
            => Copy("machine-4711.dcf", "press-line/" + name, t =>
            {
                t = t.ReplaceLineEndings("\n").Replace("NodeID=5", "NodeID=" + id, StringComparison.Ordinal)
                    .Replace("Baudrate=250", "Baudrate=" + baudrate, StringComparison.Ordinal)
                    .Replace("NodeName=Boom valve", "NodeName=" + Path.GetFileNameWithoutExtension(name), StringComparison.Ordinal);
                int at = t.IndexOf("[1800sub2]", StringComparison.Ordinal);
                return cobId is null ? t : t[..at].TrimEnd() + "\nParameterValue=" + cobId + "\n\n" + t[at..];
            });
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
            File.ReadLines(TestFile("sample-node.dcf")).Where(l => !l.StartsWith("NodeName=", StringComparison.Ordinal))
                .Select(l => l.StartsWith("NodeID=", StringComparison.Ordinal) ? "NodeID=6" : l));
        File.WriteAllText(
            Path.Join(Devices, "edsdcf-check.json"),
            "{ \"severity\": { \"PDO004\": \"warning\" }, \"exclude\": [ \"vendor/**\" ] }");
    }
}
