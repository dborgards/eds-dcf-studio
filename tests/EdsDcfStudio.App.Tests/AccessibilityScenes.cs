using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Presentation.Localization;
using EdsDcfStudio.Presentation.Services;
using EdsDcfStudio.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace EdsDcfStudio.App.Tests;

/// <summary>The screens the accessibility tests go through: every view, form, side pane and flyout.</summary>
internal sealed class AccessibilityScenes : IDisposable
{
    public static readonly string[] All =
    [
        "welcome", "overview", "finding", "table", "multi", "source", "pdo", "srdo", "simulator", "scaling", "profile", "nodeids", "canids", "targets", "identity", "overviewtable", "export", "reuse", "menu", "actions", "edit", "choice", "add", "new", "dcf", "insert", "paste", "replace",
        "references", "folder", "compare", "compatibility", "machines", "migration", "migrations", "palette", "functions", "theme", "language", "about", "filter", "options", "datasheet",
    ];

    private readonly string _root = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    public AccessibilityScenes() => Directory.CreateDirectory(_root);

    public PathPicker Picker { get; } = new();

    public MainWindow Window { get; private set; } = null!;

    public MainWindowViewModel ViewModel { get; private set; } = null!;

    /// <summary>What is to be looked at: the window, or the content of the flyout that is open.</summary>
    public Control Root { get; private set; } = null!;

    public void Dispose()
    {
        Window?.Close();
        Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
        Directory.Delete(_root, recursive: true);
    }

    public static void Pump()
    {
        for (int i = 0; i < 3; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }

        Dispatcher.UIThread.RunJobs();
    }

    private static string TestFile(string name) => Path.Join(AppContext.BaseDirectory, "TestData", name);

    // Two errors and a changed value: something to find in the folder and in the comparison.
    private string Broken()
    {
        string path = Path.Join(_root, "devices", "broken-device.eds");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllLines(path, File.ReadLines(TestFile("sample-device.eds"))
            .Where(l => !l.StartsWith("VendorName=", StringComparison.Ordinal))
            .Select(l => l.StartsWith("DefaultValue=", StringComparison.Ordinal) ? "DefaultValue=7" : l));
        return path;
    }

    // The next version of a drive: a position without a sign, and the test cases of the first version beside it.
    private string PdoVersion()
    {
        string path = Path.Join(_root, "drive-2.eds");
        File.WriteAllText(path, File.ReadAllText(TestFile("pdo-drive.eds")).Replace("0x607A0020", "0x60710020", StringComparison.OrdinalIgnoreCase));
        File.WriteAllText(Path.Join(_root, "drive-2.pdotests.json"), """
            { "pdoTests": 1, "tests": [
              { "name": "Enabled", "pdo": "RPDO1", "frame": "0F 00 01 00 00 00", "expected": [ { "object": "0x6040:00", "value": "15" } ] },
              { "name": "Target", "pdo": "RPDO1", "frame": "0F 00 01 00 00 00", "expected": [ { "object": "0x607A:00", "value": "1" } ] } ] }
            """);
        return path;
    }

    public async Task ShowAsync(string scene, bool dark = false)
    {
        Application.Current!.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        ServiceProvider services = App.ConfigureServices(Application.Current!, () => Window, Path.Join(_root, "settings.json")).AddSingleton<IFilePickerService>(Picker).BuildServiceProvider();
        ViewModel = services.GetRequiredService<MainWindowViewModel>();
        ViewModel.Settings.SelectedLanguage = ViewModel.Settings.Languages.Single(l => l.Tag == "en");
        ViewModel.Settings.SelectedTheme = ViewModel.Settings.Themes.Single(t => t.Preference.ToString() == (dark ? "Dark" : "Light"));
        Window = new MainWindow { DataContext = ViewModel, Width = 1240, Height = 900 };
        MainMenu.Attach(Window, ViewModel, services.GetRequiredService<ILocalizer>(), isMacOS: false);
        Window.Show();
        Root = Window;
        Pump();
        await PrepareAsync(scene);
        Pump();
    }

    private async Task<DocumentViewModel> OpenAsync(string path)
    {
        await ViewModel.OpenFileAsync(path);
        Pump();
        return ViewModel.ActiveDocument!;
    }

    private void OpenFlyout(string button)
    {
        Button owner = Window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == button);
        owner.Flyout!.ShowAt(owner);
        Root = owner.Flyout is Flyout { Content: Control content } ? content : (Control)((MenuFlyout)owner.Flyout).Items.OfType<MenuItem>().First().Parent!;
    }

    private async Task PrepareAsync(string scene)
    {
        DocumentViewModel document;
        switch (scene)
        {
            case "welcome":
                await OpenAsync(TestFile("sample-node.dcf"));
                ViewModel.CloseDocumentCommand.Execute(null);
                break;
            case "overview":
                (await OpenAsync(TestFile("sample-node.dcf"))).GoTo(0x1018, null);
                break;
            case "finding":
                document = await OpenAsync(Broken());
                document.SelectedIssue = document.Issues[0];
                Pump();
                document.SelectedIssue.DetailsExpanded = true;
                break;
            case "table":
                document = await OpenAsync(TestFile("pdo-drive.eds"));
                document.IsTableView = true;
                document.GoTo(0x1602, null);
                break;
            case "multi":
                document = await OpenAsync(TestFile("pdo-drive.eds"));
                document.IsTableView = true;
                Pump();
                Window.FindControl<ListBox>("ObjectRows")!.SelectAll();
                break;
            case "source":
                document = await OpenAsync(Broken());
                document.ShowSource = true;
                document.GoTo(0x1018, null);
                break;
            case "pdo":
                document = await OpenAsync(TestFile("pdo-drive.eds"));
                document.ShowPdos = true;
                document.GoTo(0x1600, 1);
                break;
            case "srdo":
                document = await OpenAsync(TestFile("safety-encoder.dcf"));
                document.ShowSrdos = true;
                document.GoTo(0x1381, 1);
                break;
            case "simulator":
                await OpenAsync(TestFile("pdo-drive.eds"));
                document = await OpenAsync(PdoVersion());
                document.SimulatePdo();
                PdoSimulatorViewModel simulator = document.Pdos!.Simulator!;
                simulator.SelectedSource = simulator.Sources[0];
                await simulator.Comparing;
                simulator.FindCounterexampleCommand.Execute(null);
                Pump();
                simulator.Values[0].Text = "70000";
                break;
            case "scaling":
                document = await OpenAsync(TestFile("pressure-valve.xdd"));
                document.SimulatePdo();
                document.Pdos!.Simulator!.FrameText = "FA 00 62 02 C4 09 01 00";
                Pump();
                document.Pdos.Simulator.Values[0].Scaled = "25.04";
                break;
            case "profile":
                ViewModel.NewCommand.Execute(null);
                ViewModel.NewDevice.SelectedTemplate = ViewModel.NewDevice.Templates.Single(t => t.Template.Id == "cia402");
                ViewModel.NewDevice.VendorName = "Vendor";
                ViewModel.NewDevice.CreateCommand.Execute(null);
                document = ViewModel.ActiveDocument!;
                document.GoTo(0x6041, null);
                document.Run(StructureAction.Remove);
                document.ShowProfile = true;
                break;
            case "nodeids":
                document = await OpenAsync(TestFile("pdo-drive.eds"));
                document.GoTo(0x1800, 1);
                document.SelectedEntry!.DefaultValueField.BeginEdit();
                document.SelectedEntry.DefaultValueField.EditText = "$NODEID+0x7F0";
                document.SelectedEntry.DefaultValueField.Commit();
                document.ShowNodeIds = true;
                break;
            case "canids":
                document = await OpenAsync(TestFile("safety-encoder.dcf"));
                document.ShowCanIds = true;
                document.CanIds!.SelectBandCommand.Execute(document.CanIds.Bands.First(b => b.Used > 0));
                break;
            case "targets":
                document = await OpenAsync(TestFile("safety-encoder.eds"));
                document.SelectedImportTarget = document.ImportTargets.Single(t => t.Key == "lely");
                document.ShowTargets = true;
                break;
            case "identity":
                document = await OpenAsync(TestFile("sample-device.eds"));
                document.GoTo(0x1018, 1);
                document.SelectedEntry!.DefaultValueField.BeginEdit();
                document.SelectedEntry.DefaultValueField.EditText = "7";
                document.SelectedEntry.DefaultValueField.Commit();
                Pump();
                Window.FindControl<Border>("IdentityCard")!.BringIntoView();
                break;
            case "overviewtable":
                document = await OpenAsync(TestFile("sample-node.dcf"));
                document.IsTableView = true;
                document.SelectPaneCommand.Execute(DocumentPane.Overview);
                break;
            case "export":
                await OpenAsync(TestFile("sample-device.eds"));
                OpenFlyout("ExportButton");
                break;
            case "reuse":
                await OpenAsync(TestFile("sample-device.eds"));
                OpenFlyout("ReuseButton");
                break;
            case "menu":
                await OpenAsync(TestFile("sample-device.eds"));
                OpenFlyout("MenuButton");
                break;
            case "actions":
                (await OpenAsync(TestFile("sample-device.eds"))).GoTo(0x1017, null);
                Pump();
                OpenFlyout("ObjectActionsButton");
                break;
            case "edit":
                document = await OpenAsync(TestFile("sample-device.eds"));
                document.GoTo(0x1017, null);
                Pump();
                ViewModel.EditSelectedCommand.Execute(null);
                Pump();
                document.SelectedEntry!.DefaultValueField.EditText = "70000";
                document.SelectedEntry.DefaultValueField.Commit();
                break;
            case "choice":
                document = await OpenAsync(TestFile("sample-device.eds"));
                document.GoTo(0x2000, null);
                Pump();
                document.SelectedEntry!.DataTypeField.BeginEditCommand.Execute(null);
                break;
            case "add":
                await OpenAsync(TestFile("sample-device.eds"));
                ViewModel.AddObjectCommand.Execute(null);
                break;
            case "new":
                ViewModel.NewCommand.Execute(null);
                ViewModel.NewDevice.VendorNumberText = "none";
                break;
            case "dcf":
                await OpenAsync(TestFile("sample-device.eds"));
                ViewModel.CreateDcfCommand.Execute(null);
                ViewModel.DcfForm!.NodeIdText = "500";
                break;
            case "insert":
                await OpenAsync(TestFile("sample-device.eds"));
                ViewModel.InsertObjectsCommand.Execute(null);
                Pump();
                InsertObjectsViewModel form = ViewModel.InsertForm!;
                form.SelectedSource = form.Sources.First(source => source.ToString().StartsWith("CiA 402", StringComparison.Ordinal));
                break;
            case "paste":
                document = await OpenAsync(TestFile("sample-device.eds"));
                document.GoTo(0x1018, null);
                await ViewModel.CopyObjectsCommand.ExecuteAsync(null);
                await ViewModel.PasteObjectsCommand.ExecuteAsync(null);
                document.StructureForm!.IndexText = "1017";
                document.StructureForm.SubmitCommand.Execute(null);
                break;
            case "replace":
                document = await OpenAsync(TestFile("sample-node.dcf"));
                document.IsTableView = true;
                document.SelectRows(document.Rows.Take(8));
                ViewModel.ReplaceCommand.Execute(null);
                ViewModel.ReplaceForm!.Find = "0";
                ViewModel.ReplaceForm.With = "word";
                break;
            case "references":
                document = await OpenAsync(TestFile("references.dcf"));
                document.GoTo(0x2000, 1);
                document.Run(StructureAction.Move);
                document.StructureForm!.IndexText = "9";
                document.StructureForm.SubmitCommand.Execute(null);
                document.GoTo(0x2000, null);
                document.Run(StructureAction.Move);
                break;
            case "folder":
                Broken();
                File.Copy(TestFile("sample-device.eds"), Path.Join(_root, "devices", "sample-device.eds"));
                File.Copy(TestFile("sample-nodeid.dcf"), Path.Join(_root, "devices", "valve-1.dcf"));
                File.Copy(TestFile("sample-nodeid.dcf"), Path.Join(_root, "devices", "valve-2.dcf"));
                await ViewModel.ValidateFolderAsync(Path.Join(_root, "devices"));
                break;
            case "compare":
                await OpenAsync(TestFile("sample-device.eds"));
                await OpenAsync(Broken());
                ViewModel.SwitchViewCommand.Execute(ShellView.Compare);
                Pump();
                await ViewModel.Compare.Running;
                Pump();
                ViewModel.Compare.SelectedRow = ViewModel.Compare.Rows[0];
                break;
            case "compatibility":
                await OpenAsync(TestFile("sample-device.eds"));
                await OpenAsync(Broken());
                ViewModel.SwitchViewCommand.Execute(ShellView.Compare);
                Pump();
                await ViewModel.Compare.Running;
                ViewModel.Compare.RateCompatibility = true;
                await ViewModel.Compare.Running;
                break;
            case "machines":
                await OpenAsync(TestFile("valve-1.0.eds"));
                await OpenAsync(TestFile("valve-2.0.eds"));
                ViewModel.SwitchViewCommand.Execute(ShellView.Compare);
                Pump();
                await ViewModel.Compare.Running;
                ViewModel.Compare.RateCompatibility = true;
                await ViewModel.Compare.AddConfigurationsAsync([TestFile("machine-4711.dcf"), TestFile("sample-node.dcf")]);
                ViewModel.Compare.SelectedConfiguration = ViewModel.Compare.Configurations[1];
                break;
            case "migration":
                await OpenAsync(TestFile("machine-4711.dcf"));
                await OpenAsync(TestFile("valve-2.0.eds"));
                ViewModel.SwitchViewCommand.Execute(ShellView.Migration);
                Pump();
                await ViewModel.Migration.Running;
                Pump();
                ViewModel.Migration.SelectedRow = ViewModel.Migration.Rows.First(r => r.IsOpen);
                Pump();
                ViewModel.Migration.TakeOtherCommand.Execute(null);
                await ViewModel.Migration.RuleForm!.ApplyCommand.ExecuteAsync(null);
                break;
            case "migrations":
                await OpenAsync(TestFile("machine-4711.dcf"));
                await OpenAsync(TestFile("valve-2.0.eds"));
                ViewModel.SwitchViewCommand.Execute(ShellView.Migration);
                Pump();
                Picker.Configurations = [TestFile("machine-4711.dcf"), TestFile("sample-node.dcf")];
                await ViewModel.Migration.AddConfigurationsCommand.ExecuteAsync(null);
                break;
            case "palette":
                await OpenAsync(TestFile("sample-device.eds"));
                ViewModel.OpenPaletteCommand.Execute(null);
                Pump();
                ViewModel.Palette.Query = "10";
                break;
            case "functions":
                await OpenAsync(TestFile("sample-device.eds"));
                ViewModel.OpenPaletteCommand.Execute(null);
                Pump();
                ViewModel.Palette.Query = "PDF";
                break;
            case "theme":
                OpenFlyout("ThemeButton");
                break;
            case "language":
                OpenFlyout("LanguageButton");
                break;
            case "about":
                OpenFlyout("AboutButton");
                break;
            case "filter":
                await OpenAsync(TestFile("pdo-drive.eds"));
                OpenFlyout("FilterButton");
                break;
            case "options":
                await OpenAsync(TestFile("pdo-drive.eds"));
                OpenFlyout("ValidationOptionsButton");
                break;
            case "datasheet":
                await OpenAsync(TestFile("sample-node.dcf"));
                OpenFlyout("DataSheetChipButton");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(scene), scene, null);
        }
    }
}
