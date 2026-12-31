using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EdsDcfStudio.App.Controls;
using EdsDcfStudio.App.Views;
using EdsDcfStudio.Core.Diagnostics;
using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Core.Settings;
using EdsDcfStudio.Core.Templates;
using EdsDcfStudio.Presentation.Services;
using EdsDcfStudio.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace EdsDcfStudio.App.Tests;

public sealed class MainWindowTests : IDisposable
{
    private readonly string _settingsDirectory =
        Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    private string SettingsFile => Path.Join(_settingsDirectory, "settings.json");

    public void Dispose()
    {
        Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
        if (Directory.Exists(_settingsDirectory))
        {
            Directory.Delete(_settingsDirectory, recursive: true);
        }
    }

    private (MainWindow Window, MainWindowViewModel ViewModel) ShowWindow(IFilePickerService? picker = null)
    {
        IServiceCollection registered = App.ConfigureServices(Application.Current!, () => null, SettingsFile);
        if (picker is not null)
        {
            registered.AddSingleton(picker);
        }

        ServiceProvider services = registered.BuildServiceProvider();
        MainWindowViewModel viewModel = services.GetRequiredService<MainWindowViewModel>();
        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages.Single(l => l.Tag == "en");

        var window = new MainWindow { DataContext = viewModel };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, viewModel);
    }

    [AvaloniaTheory]
    [InlineData("Regular")]
    [InlineData("SemiBold")]
    [InlineData("Bold")]
    public void The_monospaced_typeface_is_bundled(string weight)
    {
        Application.Current!.TryFindResource("StudioMonoFont", out object? resource).Should().BeTrue();

        FontFamily family = resource.Should().BeOfType<FontFamily>().Subject;
        family.FamilyNames[0].Should().Be("JetBrains Mono NL", "the bundled face comes before the platform's");
        family.Key!.Source.OriginalString.Should().Contain("Assets/Fonts");
        AssetLoader.Exists(new Uri($"avares://EdsDcfStudio/Assets/Fonts/JetBrainsMonoNL-{weight}.ttf")).Should().BeTrue();
    }

    private static string TestFile(string fileName) => Path.Join(AppContext.BaseDirectory, "TestData", fileName);

    private static string? Text(Window window, string name) => window.FindControl<TextBlock>(name)!.Text;

    [AvaloniaFact]
    public async Task The_actions_of_the_object_are_behind_one_button_and_greyed_out_while_they_cannot_run()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(TestFile("sample-device.eds"));
        viewModel.ActiveDocument!.GoTo(0x1017, null);
        Dispatcher.UIThread.RunJobs();
        Button button = window.FindControl<Button>("ObjectActionsButton")!;
        button.Flyout!.ShowAt(button);
        Dispatcher.UIThread.RunJobs();
        MenuItem[] items = [.. ((MenuFlyout)button.Flyout).Items.OfType<MenuItem>()];
        MenuItem Entry(string header) => items.Single(i => (string?)i.Header == header);

        items.Where(i => i.IsVisible).Select(i => i.Header).Should().Equal(
            "Rename", "Add sub-object…", "Duplicate…", "Move…", "Copy", "Paste objects", "Find and replace…", "Remove");
        Entry("Duplicate…").IsEffectivelyEnabled.Should().BeTrue();
        Entry("Add sub-object…").IsEffectivelyEnabled.Should().BeFalse("a variable has no sub-objects");

        Entry("Rename").Command!.Execute(null);
        viewModel.ActiveDocument.SelectedEntry!.NameField.IsEditing.Should().BeTrue();
        viewModel.ActiveDocument.SelectedEntry.NameField.Cancel();
        Entry("Find and replace…").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        viewModel.ReplaceForm.Should().NotBeNull();
    }

    [AvaloniaFact]
    public async Task The_search_field_opens_the_search_for_objects_and_functions_and_the_list_has_its_own_filter()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(TestFile("sample-device.eds"));
        Dispatcher.UIThread.RunJobs();
        Button field = window.FindControl<Button>("SearchButton")!;
        TextBox filter = window.FindControl<TextBox>("SearchBox")!;
        filter.GetVisualAncestors().OfType<Border>().Should().Contain(b => b.Name == "ObjectDictionary");

        field.Command!.Execute(field.CommandParameter);
        Dispatcher.UIThread.RunJobs();

        viewModel.Palette.IsOpen.Should().BeTrue();
        window.FindControl<TextBox>("PaletteInput")!.IsFocused.Should().BeTrue();
    }

    [AvaloniaFact]
    public void Without_a_document_the_window_offers_to_create_or_open_one()
    {
        (MainWindow window, _) = ShowWindow();

        window.Title.Should().Be("EdsDcf Studio");
        window.Icon.Should().NotBeNull();
        window.FindControl<Image>("BrandMark")!.Source.Should().NotBeNull();
        window.FindControl<Grid>("WelcomePanel")!.IsVisible.Should().BeTrue();
        window.FindControl<Button>("WelcomeNewButton")!.IsEffectivelyVisible.Should().BeTrue();
        window.FindControl<Button>("WelcomeOpenButton")!.IsEffectivelyVisible.Should().BeTrue();
        window.FindControl<TextBox>("SearchBox")!.IsEffectivelyVisible.Should().BeFalse();
        window.FindControl<Button>("SearchButton")!.IsEffectivelyVisible.Should().BeTrue("functions are found without a file too");
        window.FindControl<Button>("SaveButton")!.IsEffectivelyVisible.Should().BeTrue("Save has one place");
        window.FindControl<Button>("SaveButton")!.IsEffectivelyEnabled.Should().BeFalse("there is nothing to save");
        Text(window, "OpenButtonText").Should().Be("Open…");
    }

    [AvaloniaFact]
    public async Task An_opened_file_fills_the_tree_and_the_detail_pane_follows_the_selection()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();

        await viewModel.OpenFileAsync(TestFile("sample-device.eds"));
        Dispatcher.UIThread.RunJobs();

        window.Title.Should().Be("sample-device.eds – EdsDcf Studio");
        window.FindControl<Grid>("WelcomePanel")!.IsVisible.Should().BeFalse();
        TreeView tree = window.FindControl<TreeView>("ObjectTree")!;
        tree.ItemCount.Should().Be(3);
        window.FindControl<StackPanel>("DetailCard")!.IsVisible.Should().BeFalse();
        window.FindControl<Border>("UnsavedBadge")!.IsVisible.Should().BeFalse();

        tree.SelectedItem = viewModel.ActiveDocument!.Areas[1].Children[0];
        Dispatcher.UIThread.RunJobs();

        viewModel.ActiveDocument.SelectedEntry!.Name.Should().Be("Valve Setpoint");
        window.FindControl<StackPanel>("DetailCard")!.IsVisible.Should().BeTrue();
        Text(window, "StatusText").Should().Be("sample-device.eds · 7 objects");
    }

    [AvaloniaFact]
    public async Task The_detail_card_shows_the_other_notation_the_bit_length_and_the_value_range()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();

        await viewModel.OpenFileAsync(TestFile("sample-nodeid.dcf"));
        Dispatcher.UIThread.RunJobs();
        viewModel.ActiveDocument!.SelectedRow = viewModel.ActiveDocument.Rows.Single(r => r.IndexText == "0x2000");
        Dispatcher.UIThread.RunJobs();

        StackPanel card = window.FindControl<StackPanel>("DetailCard")!;
        card.IsVisible.Should().BeTrue();
        string[] texts = [.. card.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? string.Empty)];
        texts.Should().Contain("16 bit").And.Contain("-32768 … 32767");
        texts.Should().Contain("-1000").And.Contain("0xFC18", "the limit is shown in the other notation, in muted style");
        texts.Should().Contain("1000").And.Contain("0x3E8");

        viewModel.ActiveDocument.SelectedRow = viewModel.ActiveDocument.Rows.Single(r => r.IndexText == "0x2001");
        Dispatcher.UIThread.RunJobs();

        texts = [.. card.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? string.Empty)];
        texts.Should().Contain("$NODEID+0x200").And.Contain("0x205 · 517");
        window.FindControl<Button>("CopyMenuButton")!.IsEffectivelyVisible.Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task The_overview_shows_a_card_for_each_section_of_the_file()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();

        await viewModel.OpenFileAsync(TestFile("sample-sections.eds"));
        Dispatcher.UIThread.RunJobs();

        ItemsControl cards = window.FindControl<ItemsControl>("SectionCards")!;
        cards.ItemCount.Should().Be(7);
        window.GetVisualDescendants().OfType<TextBlock>()
            .Select(t => t.Text)
            .Should().Contain(["Supported modules", "Comments", "VendorExtras", "Digital input module · 1.2 · DIM-8"]);
    }

    private static void Press(Window window, Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, PhysicalKeyFor(key), null);
        Dispatcher.UIThread.RunJobs();
    }

    private static PhysicalKey PhysicalKeyFor(Key key) => key switch
    {
        Key.K => PhysicalKey.K,
        Key.F => PhysicalKey.F,
        Key.F8 => PhysicalKey.F8,
        Key.Enter => PhysicalKey.Enter,
        Key.Escape => PhysicalKey.Escape,
        Key.Down => PhysicalKey.ArrowDown,
        Key.Up => PhysicalKey.ArrowUp,
        _ => PhysicalKey.None,
    };

    private static void Type(Window window, string text)
    {
        window.KeyTextInput(text);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public async Task Ctrl_K_opens_the_palette_and_typing_an_index_then_Enter_selects_the_object()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(TestFile("sample-node.dcf"));
        Dispatcher.UIThread.RunJobs();
        Grid overlay = window.FindControl<Grid>("PaletteOverlay")!;
        TextBox input = window.FindControl<TextBox>("PaletteInput")!;
        overlay.IsVisible.Should().BeFalse();

        Press(window, Key.K, RawInputModifiers.Control);

        overlay.IsVisible.Should().BeTrue();
        input.IsFocused.Should().BeTrue("typing starts at once");
        window.FindControl<ListBox>("PaletteList")!.ItemCount.Should().BeGreaterThan(3, "the commands are listed");

        Type(window, "1018");

        input.Text.Should().Be("1018");
        ListBox list = window.FindControl<ListBox>("PaletteList")!;
        list.SelectedIndex.Should().Be(0);
        ((PaletteItemViewModel)list.SelectedItem!).Address.Should().Be("0x1018");

        Press(window, Key.Down);
        viewModel.Palette.SelectedItem!.Address.Should().Be("0x1018:00");
        Press(window, Key.Up);
        Press(window, Key.Enter);

        overlay.IsVisible.Should().BeFalse();
        viewModel.ActiveDocument!.SelectedEntry!.FullAddress.Should().Be("0x1018");
        window.FindControl<TreeView>("ObjectTree")!.SelectedItem.Should().BeSameAs(viewModel.ActiveDocument.SelectedEntry);
    }

    [AvaloniaFact]
    public async Task The_palette_goes_to_a_sub_object_in_the_table_too()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(TestFile("sample-node.dcf"));
        viewModel.ActiveDocument!.IsTableView = true;
        Dispatcher.UIThread.RunJobs();

        Press(window, Key.K, RawInputModifiers.Control);
        Type(window, "0x1018:01");
        Press(window, Key.Enter);

        window.FindControl<ListBox>("ObjectRows")!.SelectedItem.Should().BeSameAs(viewModel.ActiveDocument.SelectedEntry);
        viewModel.ActiveDocument.SelectedRow!.FullAddress.Should().Be("0x1018:01");
    }

    [AvaloniaFact]
    public async Task Esc_closes_the_palette_and_the_focus_returns_to_where_it_was()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(TestFile("sample-node.dcf"));
        Dispatcher.UIThread.RunJobs();
        TextBox search = window.FindControl<TextBox>("SearchBox")!;
        search.Focus();
        Dispatcher.UIThread.RunJobs();
        search.IsFocused.Should().BeTrue();

        Press(window, Key.K, RawInputModifiers.Control);
        window.FindControl<Grid>("PaletteOverlay")!.IsVisible.Should().BeTrue();
        search.IsFocused.Should().BeFalse();

        Press(window, Key.Escape);

        window.FindControl<Grid>("PaletteOverlay")!.IsVisible.Should().BeFalse();
        search.IsFocused.Should().BeTrue();
        viewModel.Palette.IsOpen.Should().BeFalse();
    }

    [AvaloniaFact]
    public void A_click_on_the_backdrop_closes_the_palette_and_a_click_on_a_command_runs_it()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        Press(window, Key.K, RawInputModifiers.Control);
        Type(window, "new");
        ListBox list = window.FindControl<ListBox>("PaletteList")!;
        list.ItemCount.Should().Be(3, "the way to a new version matches too, but a device cannot be made from a file that is not open");

        window.MouseDown(new Point(10, 10), MouseButton.Left);
        window.MouseUp(new Point(10, 10), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        viewModel.Palette.IsOpen.Should().BeFalse("the point is on the dimmed window, outside the card");
        viewModel.IsCreating.Should().BeFalse();

        Press(window, Key.K, RawInputModifiers.Control);
        Type(window, "new");
        Control row = list.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "New…");
        Point center = row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), window)!.Value;
        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        viewModel.Palette.IsOpen.Should().BeFalse();
        viewModel.IsCreating.Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task Ctrl_F_focuses_the_search_box_and_selects_its_text()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(TestFile("sample-node.dcf"));
        viewModel.ActiveDocument!.SearchText = "heartbeat";
        Dispatcher.UIThread.RunJobs();
        TextBox search = window.FindControl<TextBox>("SearchBox")!;
        search.IsFocused.Should().BeFalse();

        Press(window, Key.F, RawInputModifiers.Control);

        search.IsFocused.Should().BeTrue();
        search.SelectedText.Should().Be("heartbeat");
    }

    [AvaloniaFact]
    public async Task The_problems_panel_folds_down_to_its_header_and_opens_again()
    {
        string file = Path.Join(_settingsDirectory, "folded.eds");
        Directory.CreateDirectory(_settingsDirectory);
        string text = File.ReadAllText(TestFile("sample-device.eds")).ReplaceLineEndings("\n");
        int cut = text.IndexOf("[1018sub0]", StringComparison.Ordinal);
        File.WriteAllText(file, text[..cut] + text[text.IndexOf("[OptionalObjects]", StringComparison.Ordinal)..]);
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(file);
        Dispatcher.UIThread.RunJobs();
        Button collapse = window.FindControl<Button>("CollapseProblemsButton")!;
        Button expand = window.FindControl<Button>("ExpandProblemsButton")!;
        Control body = window.FindControl<Control>("ProblemBody")!;
        Control panel = body.FindAncestorOfType<Border>()!;
        body.IsEffectivelyVisible.Should().BeTrue();
        expand.IsEffectivelyVisible.Should().BeFalse();
        double open = panel.Bounds.Height;

        collapse.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();

        viewModel.Settings.ProblemsCollapsed.Should().BeTrue();
        body.IsEffectivelyVisible.Should().BeFalse();
        collapse.IsEffectivelyVisible.Should().BeFalse();
        expand.IsEffectivelyVisible.Should().BeTrue();
        window.FindControl<Control>("IssueSummary")!.IsEffectivelyVisible.Should().BeTrue("the count stays in sight");
        panel.Bounds.Height.Should().BeLessThan(open);

        expand.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();

        body.IsEffectivelyVisible.Should().BeTrue();
        panel.Bounds.Height.Should().Be(open);
    }

    [AvaloniaFact]
    public async Task The_problems_panel_groups_and_filters_and_its_headers_cannot_be_chosen()
    {
        string file = Path.Join(_settingsDirectory, "problems.eds");
        Directory.CreateDirectory(_settingsDirectory);
        string text = File.ReadAllText(TestFile("sample-device.eds")).ReplaceLineEndings("\n");
        int cut = text.IndexOf("[1018sub0]", StringComparison.Ordinal);
        File.WriteAllText(file, text[..cut] + text[text.IndexOf("[OptionalObjects]", StringComparison.Ordinal)..]);
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(file);
        Dispatcher.UIThread.RunJobs();
        DocumentViewModel document = viewModel.ActiveDocument!;
        ListBox list = window.FindControl<ListBox>("IssueList")!;
        window.FindControl<Control>("ProblemToolbar")!.IsEffectivelyVisible.Should().BeTrue();
        list.ItemCount.Should().Be(document.Issues.Count);

        document.Grouping = ProblemGrouping.Rule;
        Dispatcher.UIThread.RunJobs();

        list.ItemCount.Should().Be(document.Issues.Count + document.Problems.OfType<ProblemGroupViewModel>().Count());
        ListBoxItem header = list.GetVisualDescendants().OfType<ListBoxItem>().First(i => i.DataContext is ProblemGroupViewModel);
        header.IsHitTestVisible.Should().BeFalse();
        header.Focusable.Should().BeFalse();
        ListBoxItem finding = list.GetVisualDescendants().OfType<ListBoxItem>().First(i => i.DataContext is ValidationIssueViewModel);
        finding.IsHitTestVisible.Should().BeTrue();

        document.SelectedIssue = document.Issues[0];
        document.Grouping = ProblemGrouping.Severity;
        Dispatcher.UIThread.RunJobs();
        document.SelectedIssue.Should().BeSameAs(document.Issues[0], "regrouping keeps the chosen finding");
        list.SelectedItem.Should().BeSameAs(document.Issues[0]);

        window.FindControl<TextBox>("ProblemFilterBox")!.Text = "no such finding";
        Dispatcher.UIThread.RunJobs();
        list.IsVisible.Should().BeFalse();
        window.FindControl<TextBlock>("ProblemNoMatch")!.IsEffectivelyVisible.Should().BeTrue();
        window.FindControl<TextBlock>("IssueSummary")!.Text.Should().StartWith("0 of 2 shown");
    }

    [AvaloniaFact]
    public async Task Choosing_a_finding_brings_its_card_into_sight_in_a_scrolled_inspector()
    {
        string file = Path.Join(_settingsDirectory, "scrolled.eds");
        Directory.CreateDirectory(_settingsDirectory);
        string text = File.ReadAllText(TestFile("sample-device.eds")).ReplaceLineEndings("\n");
        int cut = text.IndexOf("[1018sub0]", StringComparison.Ordinal);
        File.WriteAllText(file, text[..cut] + text[text.IndexOf("[OptionalObjects]", StringComparison.Ordinal)..]);
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(file);
        DocumentViewModel document = viewModel.ActiveDocument!;
        document.GoTo(0x1018, null);
        ScrollViewer inspector = window.FindControl<ScrollViewer>("InspectorScroll")!;
        inspector.Height = 60;
        Dispatcher.UIThread.RunJobs();
        inspector.Offset = new Vector(0, 40);
        Dispatcher.UIThread.RunJobs();
        inspector.Offset.Y.Should().BeGreaterThan(0, "the inspector has more than fits and is scrolled down");

        document.SelectedIssue = document.VisibleIssues[0];
        Dispatcher.UIThread.RunJobs();

        inspector.Offset.Y.Should().Be(0, "the card is the first thing in the inspector");
        window.FindControl<Control>("FindingCard")!.IsEffectivelyVisible.Should().BeTrue();

        // Filtering or grouping around the finding that stays chosen is not a choice.
        inspector.Offset = new Vector(0, 40);
        Dispatcher.UIThread.RunJobs();
        document.Grouping = ProblemGrouping.Rule;
        document.ProblemFilterText = document.SelectedIssue!.Message[..3];
        Dispatcher.UIThread.RunJobs();

        document.SelectedIssue.Should().NotBeNull();
        inspector.Offset.Y.Should().BeGreaterThan(0, "reading the details is not undone by a filter");

        // Going to the same finding again brings the card back.
        document.GoToSelectedIssue();
        Dispatcher.UIThread.RunJobs();

        inspector.Offset.Y.Should().Be(0);
    }

    [AvaloniaFact]
    public async Task The_finding_card_leads_with_the_plain_texts_and_keeps_the_technical_facts_in_closed_details()
    {
        string file = Path.Join(_settingsDirectory, "plain.eds");
        Directory.CreateDirectory(_settingsDirectory);
        string text = File.ReadAllText(TestFile("sample-device.eds")).ReplaceLineEndings("\n");
        int cut = text.IndexOf("[1018sub0]", StringComparison.Ordinal);
        File.WriteAllText(file, text[..cut] + text[text.IndexOf("[OptionalObjects]", StringComparison.Ordinal)..]);
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(file);
        Dispatcher.UIThread.RunJobs();
        DocumentViewModel document = viewModel.ActiveDocument!;

        ValidationIssueViewModel finding = document.Issues.First(i => i.HasPlainText);
        document.SelectedIssue = finding;
        Dispatcher.UIThread.RunJobs();

        window.FindControl<TextBlock>("FindingPlainTitle")!.Text.Should().Be(finding.PlainTitle);
        window.FindControl<TextBlock>("FindingExplanation")!.Text.Should().Be(finding.Explanation);
        window.FindControl<TextBlock>("FindingAction")!.Text.Should().Be(finding.Action);
        window.FindControl<TextBlock>("FindingPlainTitle")!.IsEffectivelyVisible.Should().BeTrue();
        Expander details = window.FindControl<Expander>("FindingDetails")!;
        details.IsExpanded.Should().BeFalse("the plain text comes first and the technical facts are one step behind");
        window.FindControl<Button>("CopyFindingButton")!.IsEffectivelyVisible.Should().BeTrue("the buttons stay outside the details");

        details.IsExpanded = true;
        Dispatcher.UIThread.RunJobs();

        TextBlock message = window.FindControl<TextBlock>("FindingMessage")!;
        message.Text.Should().Be(finding.Message);
        message.IsEffectivelyVisible.Should().BeTrue();
        message.GetVisualAncestors().Should().Contain(details, "the raw message is part of the details");
        window.FindControl<TextBlock>("FindingRuleCode")!.Text.Should().Be(finding.Code);
    }

    [AvaloniaFact]
    public async Task A_finding_without_plain_text_shows_its_details_open()
    {
        string file = Path.Join(_settingsDirectory, "raw.eds");
        Directory.CreateDirectory(_settingsDirectory);
        File.WriteAllText(file, File.ReadAllText(TestFile("sample-device.eds")));
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(file);
        Dispatcher.UIThread.RunJobs();
        DocumentViewModel document = viewModel.ActiveDocument!;

        document.SelectedIssue = new ValidationIssueViewModel(
            new EdsDcfNet.Validation.ValidationIssue("FileInfo.FileName", "A message of a rule the studio has no text for", "NOPE999", EdsDcfNet.Validation.ValidationSeverity.Error));
        Dispatcher.UIThread.RunJobs();

        window.FindControl<Control>("FindingCard")!.IsEffectivelyVisible.Should().BeTrue();
        window.FindControl<Control>("FindingPlainTitle")!.IsEffectivelyVisible.Should().BeFalse();
        window.FindControl<Expander>("FindingDetails")!.IsExpanded.Should().BeTrue();
        TextBlock message = window.FindControl<TextBlock>("FindingMessage")!;
        message.IsEffectivelyVisible.Should().BeTrue();
        message.Text.Should().Be("A message of a rule the studio has no text for");
        window.FindControl<TextBlock>("FindingRuleCode")!.Text.Should().Be("NOPE999");
    }

    [AvaloniaFact]
    public async Task The_inspector_shows_a_card_for_the_chosen_finding_that_can_be_closed()
    {
        string file = Path.Join(_settingsDirectory, "card.eds");
        Directory.CreateDirectory(_settingsDirectory);
        string text = File.ReadAllText(TestFile("sample-device.eds")).ReplaceLineEndings("\n");
        int cut = text.IndexOf("[1018sub0]", StringComparison.Ordinal);
        File.WriteAllText(file, text[..cut] + text[text.IndexOf("[OptionalObjects]", StringComparison.Ordinal)..]);
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(file);
        Dispatcher.UIThread.RunJobs();
        DocumentViewModel document = viewModel.ActiveDocument!;
        Control card = window.FindControl<Control>("FindingCard")!;
        card.IsEffectivelyVisible.Should().BeFalse("no finding is chosen");

        ValidationIssueViewModel finding = document.Issues.First(i => i.HasRule && i.HasLine);
        document.SelectedIssue = finding;
        Dispatcher.UIThread.RunJobs();

        card.IsEffectivelyVisible.Should().BeTrue();
        window.FindControl<TextBlock>("FindingRuleTitle")!.Text.Should().Be(finding.RuleTitle);
        window.FindControl<TextBlock>("FindingReference")!.IsEffectivelyVisible.Should().Be(finding.HasSpecReference);
        Button show = window.FindControl<Button>("ShowInSourceButton")!;
        show.IsEffectivelyVisible.Should().BeTrue();
        window.FindControl<Button>("CopyFindingButton")!.IsEffectivelyVisible.Should().BeTrue();

        show.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        document.ShowSource.Should().BeTrue();

        window.FindControl<Button>("CloseFindingButton")!.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        card.IsEffectivelyVisible.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task F8_and_Shift_F8_go_to_the_object_of_the_next_and_previous_finding()
    {
        string file = Path.Join(_settingsDirectory, "findings.eds");
        Directory.CreateDirectory(_settingsDirectory);
        string text = File.ReadAllText(TestFile("sample-device.eds")).ReplaceLineEndings("\n");
        int cut = text.IndexOf("[1018sub0]", StringComparison.Ordinal);
        File.WriteAllText(file, text[..cut] + text[text.IndexOf("[OptionalObjects]", StringComparison.Ordinal)..]);
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(file);
        Dispatcher.UIThread.RunJobs();

        // The model validation and the raw-text validator both notice it, with different rules.
        viewModel.ActiveDocument!.Issues.Should().HaveCount(2).And.OnlyContain(i => i.ObjectIndex == 0x1018, "the object promises sub-objects it does not have");

        Press(window, Key.F8);

        viewModel.ActiveDocument.SelectedEntry!.IndexText.Should().Be("0x1018");
        window.FindControl<ListBox>("IssueList")!.SelectedItem.Should().BeSameAs(viewModel.ActiveDocument.Issues[0]);

        viewModel.ActiveDocument.GoTo(0x1017, null);
        Press(window, Key.F8, RawInputModifiers.Shift);

        viewModel.ActiveDocument.SelectedEntry!.IndexText.Should().Be("0x1018");
    }

    private async Task<(MainWindow Window, DocumentViewModel Document)> OpenBrokenAsync(string name)
    {
        string file = Path.Join(_settingsDirectory, name);
        Directory.CreateDirectory(_settingsDirectory);
        string text = File.ReadAllText(TestFile("sample-device.eds")).ReplaceLineEndings("\n");
        int cut = text.IndexOf("[1018sub0]", StringComparison.Ordinal);
        File.WriteAllText(file, text[..cut] + text[text.IndexOf("[OptionalObjects]", StringComparison.Ordinal)..]);
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(file);
        Dispatcher.UIThread.RunJobs();
        return (window, viewModel.ActiveDocument!);
    }

    private static FindingMark MarkOf(Control root, ObjectTreeNodeViewModel node)
        => root.GetVisualDescendants().OfType<FindingMark>().First(m => ReferenceEquals(m.DataContext, node));

    private static bool IsMarked(FindingMark mark)
        => mark.FindControl<Control>("ErrorMark")!.IsEffectivelyVisible || mark.FindControl<Control>("WarningMark")!.IsEffectivelyVisible;

    [AvaloniaFact]
    public async Task Entries_with_findings_carry_a_mark_in_the_tree_and_in_the_table_and_the_others_do_not()
    {
        (MainWindow window, DocumentViewModel document) = await OpenBrokenAsync("marks.eds");
        document.Issues.Should().NotBeEmpty();
        Control tree = window.FindControl<Control>("ObjectTree")!;
        ObjectEntryViewModel broken = document.Entries.Single(e => e.Index == 0x1018 && !e.IsSubObject);
        ObjectEntryViewModel clean = document.Entries.Single(e => e.Index == 0x1000);

        broken.HasFindings.Should().BeTrue();
        FindingMark brokenMark = MarkOf(tree, broken);
        IsMarked(brokenMark).Should().BeTrue();
        brokenMark.FindControl<Control>("ErrorMark")!.IsEffectivelyVisible.Should().Be(broken.HasErrors);
        ToolTip.GetTip(brokenMark.FindControl<Control>("Mark")!).Should().Be(broken.FindingsText);
        IsMarked(MarkOf(tree, clean)).Should().BeFalse();
        MarkOf(tree, clean).Bounds.Width.Should().Be(brokenMark.Bounds.Width, "the mark keeps its place, so rows align");
        IsMarked(MarkOf(tree, document.Areas[0])).Should().BeTrue("the communication area holds the finding");

        document.IsTableView = true;
        Dispatcher.UIThread.RunJobs();
        Control rows = window.FindControl<Control>("ObjectRows")!;

        IsMarked(MarkOf(rows, broken)).Should().BeTrue();
        IsMarked(MarkOf(rows, clean)).Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task The_inspector_lists_the_findings_of_the_selected_object_and_choosing_one_shows_its_card_also_when_the_panel_hides_it()
    {
        (MainWindow window, DocumentViewModel document) = await OpenBrokenAsync("details.eds");
        Control section = window.FindControl<Control>("EntryFindings")!;
        section.IsEffectivelyVisible.Should().BeFalse("nothing is selected");

        document.GoTo(0x1000, null);
        Dispatcher.UIThread.RunJobs();
        section.IsEffectivelyVisible.Should().BeFalse("the object has no findings");

        document.GoTo(0x1018, null);
        Dispatcher.UIThread.RunJobs();
        section.IsEffectivelyVisible.Should().BeTrue();
        ItemsControl list = window.FindControl<ItemsControl>("EntryFindingList")!;
        list.ItemCount.Should().Be(document.SelectedEntryIssues.Count);
        Button first = list.GetVisualDescendants().OfType<Button>().First();
        first.IsEffectivelyVisible.Should().BeTrue();
        window.FindControl<Control>("FindingCard")!.IsEffectivelyVisible.Should().BeFalse();

        // Hide every finding in the panel; the details still list and can choose them.
        document.ProblemFilterText = "no such finding";
        Dispatcher.UIThread.RunJobs();
        document.VisibleIssues.Should().BeEmpty();
        first.Command!.Execute(first.CommandParameter);
        Dispatcher.UIThread.RunJobs();

        document.SelectedIssue.Should().BeSameAs(first.CommandParameter);
        window.FindControl<Control>("FindingCard")!.IsEffectivelyVisible.Should().BeTrue();
        section.IsEffectivelyVisible.Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task A_finding_chosen_in_the_panel_stays_chosen_when_the_filter_takes_its_row_away()
    {
        (MainWindow window, DocumentViewModel document) = await OpenBrokenAsync("kept.eds");
        ListBox list = window.FindControl<ListBox>("IssueList")!;
        ValidationIssueViewModel chosen = document.VisibleIssues[0];
        ValidationIssueViewModel other = document.VisibleIssues.First(i => i.Message != chosen.Message);
        list.SelectedItem = chosen;
        Dispatcher.UIThread.RunJobs();
        document.SelectedIssue.Should().BeSameAs(chosen);

        // The list keeps rows, but not the chosen one.
        document.ProblemFilterText = other.Message;
        Dispatcher.UIThread.RunJobs();

        document.VisibleIssues.Should().NotBeEmpty().And.NotContain(chosen);
        document.SelectedIssue.Should().BeSameAs(chosen, "a row that leaves the list is not a choice of the user");
        window.FindControl<Control>("FindingCard")!.IsEffectivelyVisible.Should().BeTrue();

        document.ProblemFilterText = string.Empty;
        Dispatcher.UIThread.RunJobs();

        list.SelectedItem.Should().BeSameAs(chosen, "the row is back and marked again");
    }

    [AvaloniaFact]
    public async Task The_filter_offers_entries_with_findings_when_the_validation_found_some()
    {
        (MainWindow window, DocumentViewModel document) = await OpenBrokenAsync("filter.eds");
        document.Filter.OffersFindings.Should().BeTrue();
        Button button = window.FindControl<Button>("FilterButton")!;
        button.Flyout!.ShowAt(button);
        Dispatcher.UIThread.RunJobs();
        CheckBox option = button.Flyout.Should().BeAssignableTo<FlyoutBase>().Subject is Flyout { Content: Control content }
            ? content.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Name == "FindingsFilter")
            : throw new InvalidOperationException("The filter has no content.");
        option.IsEffectivelyVisible.Should().BeTrue();

        document.Filter.FindingsOnly = true;
        Dispatcher.UIThread.RunJobs();

        document.Rows.Should().OnlyContain(r => r.HasFindings);
        option.IsChecked.Should().BeTrue();
        button.Flyout.Hide();
    }

    [AvaloniaFact]
    public async Task The_problems_panel_has_a_button_that_exports_a_report()
    {
        string file = Path.Join(_settingsDirectory, "node.dcf");
        Directory.CreateDirectory(_settingsDirectory);
        File.Copy(Path.Join(AppContext.BaseDirectory, "TestData", "sample-node.dcf"), file);
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(file);
        Dispatcher.UIThread.RunJobs();

        Button button = window.FindControl<Button>("ExportReportButton")!;

        button.IsEffectivelyVisible.Should().BeTrue();
        button.Command.Should().BeSameAs(viewModel.ExportReportCommand);
        ToolTip.GetTip(button).Should().Be("Export all findings as a report (HTML, Markdown, PDF, SARIF or JSON), including those hidden by the filter");
        button.GetVisualDescendants().OfType<StrokeIcon>().Should().ContainSingle();
    }

    [AvaloniaFact]
    public async Task The_problems_panel_names_the_device_profile_and_offers_the_validation_options()
    {
        var service = new EdsDcfStudio.Core.Documents.DeviceDocumentService();
        EdsDcfStudio.Core.Documents.DeviceDocument created = service.CreateFromTemplate(
            EdsDcfStudio.Core.Templates.DeviceTemplates.All.Single(t => t.Id == "cia401"),
            new EdsDcfStudio.Core.Templates.NewDeviceOptions("Vendor", "Product"));
        string file = Path.Join(_settingsDirectory, "io.eds");
        Directory.CreateDirectory(_settingsDirectory);
        File.WriteAllText(file, service.GetSourceText(created));
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(file);
        Dispatcher.UIThread.RunJobs();

        Border chip = window.FindControl<Border>("ProfileChip")!;
        chip.IsEffectivelyVisible.Should().BeTrue();
        chip.GetVisualDescendants().OfType<TextBlock>().Single().Text.Should().Be("CiA 401");
        ToolTip.GetTip(chip).Should().Be("Checked against device profile CiA 401");

        Button button = window.FindControl<Button>("ValidationOptionsButton")!;
        button.IsEffectivelyVisible.Should().BeTrue();
        button.Flyout!.ShowAt(button);
        Dispatcher.UIThread.RunJobs();
        Control content = button.Flyout.Should().BeOfType<Flyout>().Subject.Content.Should().BeAssignableTo<Control>().Subject;
        CheckBox profile = content.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Name == "CheckProfileOption");
        CheckBox reader = content.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Name == "ReaderDiagnosticsOption");
        profile.IsChecked.Should().BeTrue();
        reader.IsChecked.Should().BeTrue();

        profile.IsChecked = false;
        Dispatcher.UIThread.RunJobs();

        viewModel.Settings.CheckDeviceProfile.Should().BeFalse();
        viewModel.ActiveDocument!.ValidationOptions.CheckProfile.Should().BeFalse();
        chip.IsEffectivelyVisible.Should().BeTrue("the profile stays named");
        chip.Classes.Should().Contain("muted", "and is shown as not checked");
        button.Flyout.Hide();
    }

    // The sample node without vendor and product name, in a folder of its own, with a configuration file beside it when asked.
    private string BrokenNodeWithConfiguration(string? json)
    {
        string folder = Path.Join(_settingsDirectory, "project");
        Directory.CreateDirectory(folder);
        string file = Path.Join(folder, "node.dcf");
        File.WriteAllLines(
            file,
            File.ReadLines(TestFile("sample-node.dcf"))
                .Where(l => !l.StartsWith("VendorName=", StringComparison.Ordinal) && !l.StartsWith("ProductName=", StringComparison.Ordinal)));
        if (json is not null)
        {
            File.WriteAllText(Path.Join(folder, "edsdcf-check.json"), json);
        }

        return file;
    }

    [AvaloniaFact]
    public async Task The_problems_panel_shows_no_configuration_chip_when_there_is_none()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(BrokenNodeWithConfiguration(null));
        Dispatcher.UIThread.RunJobs();

        window.FindControl<Button>("RulesChipButton")!.IsEffectivelyVisible.Should().BeFalse();
        window.FindControl<TextBlock>("RulesNotice")!.IsEffectivelyVisible.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task The_problems_panel_names_the_project_configuration_and_lists_the_rules_it_changes()
    {
        string file = BrokenNodeWithConfiguration("""{ "severity": { "MND002": "none", "OBJ010": "error" } }""");
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(file);
        Dispatcher.UIThread.RunJobs();

        Button button = window.FindControl<Button>("RulesChipButton")!;
        button.IsEffectivelyVisible.Should().BeTrue();
        button.GetVisualDescendants().OfType<TextBlock>().Single().Text.Should().Be("edsdcf-check.json");
        ToolTip.GetTip(button).Should().Be("Project configuration: " + Path.Join(Path.GetDirectoryName(file)!, "edsdcf-check.json"));
        window.FindControl<TextBlock>("RulesNotice")!.IsEffectivelyVisible.Should().BeFalse();

        button.Flyout!.ShowAt(button);
        Dispatcher.UIThread.RunJobs();
        Control content = button.Flyout.Should().BeOfType<Flyout>().Subject.Content.Should().BeAssignableTo<Control>().Subject;
        content.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "RulesSummary").Text.Should().Be("Rules changed for this file: 2");
        content.GetVisualDescendants().OfType<ItemsControl>().Single(c => c.Name == "RuleChangeList").ItemCount.Should().Be(2);
        string[] texts = [.. content.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? string.Empty)];
        texts.Should().Contain(["MND002", "OBJ010", "off", "error"]);
        button.Flyout.Hide();
    }

    [AvaloniaFact]
    public async Task The_problems_panel_names_the_data_sheet_a_configuration_is_checked_against()
    {
        // Alone in its folder: the EDS it names is not there.
        string file = BrokenNodeWithConfiguration(null);
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(file);
        Dispatcher.UIThread.RunJobs();

        Button button = window.FindControl<Button>("DataSheetChipButton")!;
        Border chip = window.FindControl<Border>("DataSheetChip")!;
        button.IsEffectivelyVisible.Should().BeTrue();
        chip.Classes.Should().Contain("muted").And.NotContain("accent");
        ToolTip.GetTip(button).Should().Be("Not checked against the EDS: sample-device.eds is not in the folder of this DCF");

        button.Flyout!.ShowAt(button);
        Dispatcher.UIThread.RunJobs();
        Control content = button.Flyout.Should().BeOfType<Flyout>().Subject.Content.Should().BeAssignableTo<Control>().Subject;
        content.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ChooseDataSheetButton").IsEffectivelyVisible.Should().BeTrue();
        content.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "UseNamedDataSheetButton").IsEffectivelyVisible.Should().BeFalse("nothing was chosen");
        button.Flyout.Hide();

        File.Copy(TestFile("sample-device.eds"), Path.Join(Path.GetDirectoryName(file)!, "sample-device.eds"));
        viewModel.ValidateCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        chip.Classes.Should().Contain("accent").And.NotContain("muted");
    }

    [AvaloniaFact]
    public async Task The_buttons_of_the_data_sheet_flyout_choose_a_file_and_give_it_up()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow(new OneFilePicker(TestFile("sample-device.eds")));
        await viewModel.OpenFileAsync(BrokenNodeWithConfiguration(null));
        Dispatcher.UIThread.RunJobs();
        Button chip = window.FindControl<Button>("DataSheetChipButton")!;

        Click("ChooseDataSheetButton");
        (viewModel.ActiveDocument!.DataSheetState.IsChosen, viewModel.ActiveDocument.DataSheetState.IsChecked).Should().Be((true, true));

        Click("UseNamedDataSheetButton");
        (viewModel.ActiveDocument.DataSheetState.IsChosen, viewModel.ActiveDocument.DataSheetState.IsChecked).Should().Be((false, false));

        window.DataContext = null;
        Click("ChooseDataSheetButton");
        Click("UseNamedDataSheetButton");
        viewModel.ActiveDocument.DataSheetState.IsChosen.Should().BeFalse("the window belongs to nothing any more");

        void Click(string name)
        {
            chip.Flyout!.ShowAt(chip);
            Dispatcher.UIThread.RunJobs();
            var content = (Control)((Flyout)chip.Flyout).Content!;
            content.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            chip.Flyout.IsOpen.Should().BeFalse();
        }
    }

    /// <summary>Answers every dialog that opens a file with one path.</summary>
    private sealed class OneFilePicker(string path) : IFilePickerService
    {
        public Task<string?> PickDeviceDescriptionAsync() => Task.FromResult<string?>(path);

        public Task<string?> PickSaveLocationAsync(string suggestedFileName, DeviceDescriptionFormat? format = null, bool orCounterpart = false) => throw new NotSupportedException();

        public Task<string?> PickReportLocationAsync(string suggestedFileName, IReadOnlyList<ReportFormat> formats) => throw new NotSupportedException();

        public Task<string?> PickFolderAsync() => throw new NotSupportedException();

        public Task<string?> PickFolderToAllowAsync(string? startFolder) => throw new NotSupportedException();

        public Task<IReadOnlyList<string>> PickConfigurationsAsync() => throw new NotSupportedException();

        public Task<string?> PickDbcAsync() => throw new NotSupportedException();

        public Task<string?> PickMigrationRulesAsync() => throw new NotSupportedException();

        public Task<string?> PickMigrationRulesLocationAsync(string suggestedPath) => throw new NotSupportedException();

        public Task<string?> PickPdoTestsAsync() => throw new NotSupportedException();

        public Task<string?> PickPdoTestsLocationAsync(string suggestedPath) => throw new NotSupportedException();
    }

    [AvaloniaFact]
    public async Task The_problems_panel_announces_an_invalid_configuration_in_plain_sight()
    {
        string file = BrokenNodeWithConfiguration("{ broken");
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(file);
        Dispatcher.UIThread.RunJobs();

        TextBlock notice = window.FindControl<TextBlock>("RulesNotice")!;
        notice.IsEffectivelyVisible.Should().BeTrue();
        notice.Text.Should().Contain(Path.Join(Path.GetDirectoryName(file)!, "edsdcf-check.json")).And.Contain(viewModel.ActiveDocument!.ProjectRulesState.Notice.Split("Reason: ")[1]);
        window.FindControl<Border>("RulesChip")!.Classes.Should().Contain("warning");
    }

    [AvaloniaFact]
    public void Create_stays_in_reach_and_leads_to_the_field_it_refuses()
    {
        (MainWindow window, _) = ShowWindow();
        window.Height = 600;
        window.FindControl<Button>("NewButton")!.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        NewDeviceView page = window.FindControl<NewDeviceView>("NewDevicePanel")!;
        Button create = page.FindControl<Button>("CreateButton")!;
        ScrollViewer scroller = page.FindControl<ScrollViewer>("FormScroller")!;
        page.FindControl<ItemsControl>("BitRateList")!.ItemCount.Should().Be(8);
        page.FindControl<TextBox>("TxPdosBox")!.Text.Should().Be("0");
        scroller.ScrollToEnd();
        Dispatcher.UIThread.RunJobs();
        IsInSight(page.FindControl<TextBox>("VendorNameBox")!).Should().BeFalse("the form is longer than the window");

        Point at = create.TranslatePoint(new Point(10, 10), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        page.IsVisible.Should().BeTrue();
        IsInSight(page.FindControl<TextBlock>("VendorNameError")!).Should().BeTrue();

        bool IsInSight(Control control)
        {
            double top = control.TranslatePoint(default, scroller)!.Value.Y;
            return top >= 0 && top + control.Bounds.Height <= scroller.Bounds.Height;
        }
    }

    [AvaloniaFact]
    public void New_leads_through_the_specification_page_to_an_unsaved_device()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        NewDeviceView page = window.FindControl<NewDeviceView>("NewDevicePanel")!;
        page.IsVisible.Should().BeFalse();

        window.FindControl<Button>("NewButton")!.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();

        page.IsVisible.Should().BeTrue();
        window.FindControl<Grid>("WelcomePanel")!.IsVisible.Should().BeFalse();
        ListBox templates = page.FindControl<ListBox>("TemplateList")!;
        templates.ItemCount.Should().Be(DeviceTemplates.All.Count);

        templates.SelectedIndex = DeviceTemplates.All.ToList().FindIndex(t => t.Id == "cia408");
        TextBlock refusal = page.FindControl<TextBlock>("VendorNameError")!;
        refusal.IsEffectivelyVisible.Should().BeFalse();
        page.FindControl<Button>("CreateButton")!.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        refusal.IsEffectivelyVisible.Should().BeTrue();
        refusal.Text.Should().Be("Enter the vendor name. CiA 306 requires it in the file.");

        page.FindControl<TextBox>("VendorNameBox")!.Text = "Example Hydraulics";
        page.FindControl<TextBox>("ProductNameBox")!.Text = "Valve PV-16";
        TextBox orderCode = page.FindControl<TextBox>("OrderCodeBox")!;
        orderCode.IsEffectivelyVisible.Should().BeTrue();
        orderCode.Text = "PV-16-24";
        page.FindControl<Button>("CreateButton")!.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();

        page.IsVisible.Should().BeFalse();
        window.FindControl<Grid>("DocumentPanel")!.IsVisible.Should().BeTrue();
        window.FindControl<Border>("UnsavedBadge")!.IsVisible.Should().BeTrue();
        window.FindControl<Button>("SaveButton")!.IsEffectivelyEnabled.Should().BeTrue();
        viewModel.ActiveDocument!.Document.DeviceInfo.ProductName.Should().Be("Valve PV-16");
        viewModel.ActiveDocument.Document.DeviceInfo.OrderCode.Should().Be("PV-16-24");
        viewModel.ActiveDocument.Document.ObjectDictionary.Objects.Should().ContainKey(0x6300, "the CiA 408 template was chosen");
    }

    [AvaloniaFact]
    public void The_language_is_chosen_from_a_menu_of_flags_and_switches_at_run_time()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        Button button = window.FindControl<Button>("LanguageButton")!;
        LanguageFlag flag = button.Content.Should().BeOfType<LanguageFlag>().Subject;
        flag.Language.Should().Be("en");

        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages.Single(l => l.Tag == "de");
        Dispatcher.UIThread.RunJobs();

        flag.Language.Should().Be("de");
        Text(window, "OpenButtonText").Should().Be("Öffnen…");
        window.FindControl<TextBox>("SearchBox")!.PlaceholderText.Should().Be("Nach Index oder Name filtern");
        Text(window, "StatusText").Should().Be("Bereit");

        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages.Single(l => l.Tag == "ja");
        Dispatcher.UIThread.RunJobs();

        Text(window, "OpenButtonText").Should().Be("開く…");

        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages[0];
        Dispatcher.UIThread.RunJobs();

        flag.Language.Should().BeNull("the system entry shows a globe, not a flag");
    }

    [AvaloniaFact]
    public void The_theme_follows_the_system_until_one_is_chosen_and_switches_at_run_time()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        StrokeIcon icon = window.FindControl<Button>("ThemeButton")!.Content.Should().BeOfType<StrokeIcon>().Subject;

        Application.Current!.RequestedThemeVariant.Should().Be(ThemeVariant.Default);
        viewModel.Settings.SelectedTheme.Preference.Should().Be(ThemePreference.System);
        var systemIcon = icon.Data;
        systemIcon.Should().NotBeNull("the button shows the icon of the current choice");

        viewModel.Settings.SelectedTheme = viewModel.Settings.Themes.Single(t => t.Preference == ThemePreference.Dark);
        Dispatcher.UIThread.RunJobs();

        Application.Current.RequestedThemeVariant.Should().Be(ThemeVariant.Dark);
        window.ActualThemeVariant.Should().Be(ThemeVariant.Dark);
        icon.Data.Should().NotBeNull().And.NotBeSameAs(systemIcon);

        viewModel.Settings.SelectedTheme = viewModel.Settings.Themes.Single(t => t.Preference == ThemePreference.Light);
        Dispatcher.UIThread.RunJobs();

        window.ActualThemeVariant.Should().Be(ThemeVariant.Light);
    }

    [AvaloniaFact]
    public void A_chosen_language_and_theme_are_still_in_place_after_a_restart()
    {
        (MainWindow first, MainWindowViewModel viewModel) = ShowWindow();
        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages.Single(l => l.Tag == "it");
        viewModel.Settings.SelectedTheme = viewModel.Settings.Themes.Single(t => t.Preference == ThemePreference.Dark);
        first.Close();

        ServiceProvider services = App.ConfigureServices(Application.Current!, () => null, SettingsFile).BuildServiceProvider();
        var second = new MainWindow { DataContext = services.GetRequiredService<MainWindowViewModel>() };
        second.Show();
        Dispatcher.UIThread.RunJobs();

        Text(second, "OpenButtonText").Should().Be("Apri…");
        Application.Current!.RequestedThemeVariant.Should().Be(ThemeVariant.Dark);
    }

    [AvaloniaFact]
    public void The_about_panel_shows_the_running_build()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();

        var about = new AboutView { DataContext = viewModel.About };
        var host = new Window { Content = about };
        host.Show();
        Dispatcher.UIThread.RunJobs();

        about.FindControl<SelectableTextBlock>("VersionText")!.Text.Should().Be(viewModel.About.Version).And.NotBeNullOrWhiteSpace();
        about.FindControl<SelectableTextBlock>("CommitText")!.Text.Should().NotBeNullOrWhiteSpace();
        about.FindControl<HyperlinkButton>("SponsorLink")!.NavigateUri.Should().Be(new Uri("https://github.com/sponsors/dborgards"));
        about.FindControl<HyperlinkButton>("ManualLink")!.Command.Should().BeSameAs(viewModel.About.OpenManualCommand);
        viewModel.About.UiFrameworkVersion.Should().MatchRegex(@"^\d+\.\d+", "the Avalonia version is reported");
        Text(window, "VersionLabel").Should().Be(viewModel.About.Version, "the status bar shows the version at a glance");
    }

    [AvaloniaTheory]
    [InlineData("de")]
    [InlineData("en")]
    public void The_manual_is_part_of_the_application(string language)
        => UserManual.Find(AppContext.BaseDirectory, language).Should().NotBeNull();

    [AvaloniaFact]
    public void F1_opens_the_manual()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();

        window.KeyBindings.Single(b => b.Gesture.Equals(new KeyGesture(Key.F1))).Command
            .Should().BeSameAs(viewModel.About.OpenManualCommand);
    }

    [AvaloniaFact]
    public async Task The_about_panel_offers_the_report_of_a_crash_until_it_is_deleted()
    {
        CrashReportFile file = CrashReportFile.Beside(SettingsFile);
        file.TryWrite(App.ReadInfo(), new InvalidOperationException("broken"), DateTimeOffset.Now).Should().BeTrue();
        (_, MainWindowViewModel viewModel) = ShowWindow();
        var about = new AboutView { DataContext = viewModel.About };
        var host = new Window { Content = about };
        host.Show();
        Dispatcher.UIThread.RunJobs();

        Border card = about.FindControl<Border>("CrashCard")!;
        card.IsVisible.Should().BeTrue();
        about.FindControl<Button>("CopyCrashButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        (await host.Clipboard!.TryGetTextAsync()).Should().Contain("System.InvalidOperationException: broken");

        about.FindControl<Button>("DeleteCrashButton")!.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();

        card.IsVisible.Should().BeFalse();
        File.Exists(file.FilePath).Should().BeFalse();
    }

    [AvaloniaFact]
    public void The_application_menu_names_the_application_and_opens_the_about_panel()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        var app = (App)Application.Current!;
        app.ConfigureApplicationMenu(Presentation.Localization.Localizer.Current!, window.ShowAbout);

        NativeMenuItem about = NativeMenu.GetMenu(app)!.Items.OfType<NativeMenuItem>().Single();
        about.Header.Should().Be("About EdsDcf Studio");

        viewModel.Settings.SelectedLanguage = viewModel.Settings.Languages.Single(l => l.Tag == "de");
        about.Header.Should().Be("Über EdsDcf Studio");

        about.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        window.FindControl<Button>("AboutButton")!.Flyout!.IsOpen.Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task Each_file_gets_a_tab_and_a_tab_keeps_its_selection_while_another_is_in_front()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        ListBox tabs = window.FindControl<ListBox>("DocumentTabs")!;
        tabs.IsEffectivelyVisible.Should().BeFalse("there is nothing to switch between yet");

        await viewModel.OpenFileAsync(TestFile("sample-device.eds"));
        await viewModel.OpenFileAsync(TestFile("sample-node.dcf"));
        Dispatcher.UIThread.RunJobs();

        tabs.IsEffectivelyVisible.Should().BeTrue();
        tabs.ItemCount.Should().Be(2);
        tabs.SelectedIndex.Should().Be(1);
        TreeView tree = window.FindControl<TreeView>("ObjectTree")!;
        DocumentViewModel node = viewModel.ActiveDocument!;
        tree.SelectedItem = node.Areas[0].Children[1];
        Dispatcher.UIThread.RunJobs();
        string selected = node.SelectedEntry!.IndexText;

        tabs.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();

        window.Title.Should().Be("sample-device.eds – EdsDcf Studio");
        viewModel.ActiveDocument!.SelectedEntry.Should().BeNull("nothing was selected in this document");
        window.FindControl<StackPanel>("DetailCard")!.IsVisible.Should().BeFalse();

        tabs.SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();

        node.SelectedEntry.Should().NotBeNull("switching tabs must not cost a document its selection");
        node.SelectedEntry!.IndexText.Should().Be(selected);
        window.FindControl<StackPanel>("DetailCard")!.IsVisible.Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task The_welcome_page_lists_the_files_used_last()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        window.FindControl<StackPanel>("RecentPanel")!.IsVisible.Should().BeFalse();

        await viewModel.OpenFileAsync(TestFile("sample-device.eds"));
        await viewModel.CloseDocumentCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        window.FindControl<Grid>("WelcomePanel")!.IsVisible.Should().BeTrue();
        window.FindControl<StackPanel>("RecentPanel")!.IsVisible.Should().BeTrue();
        window.FindControl<ItemsControl>("RecentList")!.ItemCount.Should().Be(1);
    }

    [AvaloniaFact]
    public async Task Opening_the_same_file_twice_at_once_gives_one_tab()
    {
        (_, MainWindowViewModel viewModel) = ShowWindow();
        string file = TestFile("sample-device.eds");

        // Both loads are under way before either one finishes, as with a double drop.
        bool[] opened = await Task.WhenAll(viewModel.OpenFileAsync(file), viewModel.OpenFileAsync(file));

        opened.Should().Equal(true, true);
        viewModel.Documents.Should().ContainSingle();
    }

    [AvaloniaFact]
    public async Task The_table_takes_the_place_of_the_tree_and_shares_its_selection()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(TestFile("sample-node.dcf"));
        Dispatcher.UIThread.RunJobs();
        ListBox rows = window.FindControl<ListBox>("ObjectRows")!;
        rows.IsEffectivelyVisible.Should().BeFalse("a document opens with the tree");
        window.FindControl<TextBlock>("RowSummary")!.IsEffectivelyVisible.Should().BeFalse();

        window.FindControl<RadioButton>("TableViewButton")!.IsChecked = true;
        Dispatcher.UIThread.RunJobs();

        viewModel.ActiveDocument!.IsTableView.Should().BeTrue();
        rows.IsEffectivelyVisible.Should().BeTrue();
        rows.ItemCount.Should().Be(10);
        window.FindControl<TreeView>("ObjectTree")!.IsEffectivelyVisible.Should().BeFalse();
        window.FindControl<ScrollViewer>("DeviceSummary")!.IsEffectivelyVisible.Should().BeFalse();
        window.FindControl<RadioButton>("TreeViewButton")!.IsChecked.Should().BeFalse();
        Text(window, "RowSummary").Should().Be("10 of 10 entries");

        rows.SelectedIndex = 5;
        Dispatcher.UIThread.RunJobs();

        viewModel.ActiveDocument.SelectedEntry!.Name.Should().Be("Vendor ID");
        window.FindControl<StackPanel>("DetailCard")!.IsVisible.Should().BeTrue();

        window.FindControl<RadioButton>("TreeViewButton")!.IsChecked = true;
        Dispatcher.UIThread.RunJobs();

        viewModel.ActiveDocument.IsTableView.Should().BeFalse();
        window.FindControl<TreeView>("ObjectTree")!.IsEffectivelyVisible.Should().BeTrue();
        viewModel.ActiveDocument.SelectedEntry!.Name.Should().Be("Vendor ID", "switching the view must not cost the selection");
    }

    [AvaloniaFact]
    public async Task The_message_of_an_empty_table_stands_below_its_column_headers()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(TestFile("sample-node.dcf"));
        DocumentViewModel document = viewModel.ActiveDocument!;
        document.IsTableView = true;
        document.SearchText = "no such object";
        Dispatcher.UIThread.RunJobs();

        Grid header = window.FindControl<Grid>("ObjectTableHeader")!;
        TextBlock message = window.FindControl<TextBlock>("TableEmpty")!;
        message.IsEffectivelyVisible.Should().BeTrue();
        window.FindControl<TextBlock>("TreeEmpty")!.IsEffectivelyVisible.Should().BeFalse();
        Rect headerBounds = new(header.TranslatePoint(default, window)!.Value, header.Bounds.Size);
        Rect messageBounds = new(message.TranslatePoint(default, window)!.Value, message.Bounds.Size);
        messageBounds.Intersects(headerBounds).Should().BeFalse($"{messageBounds} is over {headerBounds}");
        messageBounds.Top.Should().BeGreaterThanOrEqualTo(headerBounds.Bottom);

        document.IsTableView = false;
        Dispatcher.UIThread.RunJobs();

        message.IsEffectivelyVisible.Should().BeFalse();
        window.FindControl<TextBlock>("TreeEmpty")!.IsEffectivelyVisible.Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task A_column_header_sorts_the_table_and_the_filter_button_counts_the_choices()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(TestFile("sample-node.dcf"));
        DocumentViewModel document = viewModel.ActiveDocument!;
        document.IsTableView = true;
        Dispatcher.UIThread.RunJobs();
        Grid header = window.FindControl<Grid>("ObjectTableHeader")!;
        Button name = header.Children.OfType<Button>().ElementAt(2);
        window.FindControl<Border>("FilterCount")!.IsVisible.Should().BeFalse();

        name.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();

        document.SortColumn.Should().Be(ObjectTableColumn.Name);
        ListBox rows = window.FindControl<ListBox>("ObjectRows")!;
        ((ObjectEntryViewModel)rows.Items[0]!).Name.Should().Be("Control Word");

        rows.SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        document.SelectedEntry!.Name.Should().Be("Device Type");

        name.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();

        rows.SelectedItem.Should().BeSameAs(document.SelectedEntry, "sorting must not cost the row its highlight");

        document.SearchText = "word";
        Dispatcher.UIThread.RunJobs();
        document.SearchText = string.Empty;
        Dispatcher.UIThread.RunJobs();

        rows.SelectedItem.Should().BeNull("the search hid the object, so the selection went with it");

        // The record has no access type, its sub-objects do: its row goes, its object stays.
        ObjectEntryViewModel record = document.Rows.Single(r => r.Name == "Identity Object");
        rows.SelectedItem = record;
        Dispatcher.UIThread.RunJobs();
        document.Filter.AccessTypes[0].IsSelected = true;
        Dispatcher.UIThread.RunJobs();
        rows.SelectedItem.Should().BeNull();
        document.Filter.AccessTypes[0].IsSelected = false;
        Dispatcher.UIThread.RunJobs();

        rows.SelectedItem.Should().BeNull("the hidden row was given up: it is not a target behind the table");
        document.SelectedEntry.Should().BeNull();

        document.Filter.AccessTypes[0].IsSelected = true;
        document.Filter.PdoMappableOnly = true;
        Dispatcher.UIThread.RunJobs();

        window.FindControl<Border>("FilterCount")!.IsVisible.Should().BeTrue();
        rows.ItemCount.Should().Be(2);
        Text(window, "RowSummary").Should().Be("2 of 10 entries");
    }

    [AvaloniaFact]
    public async Task The_source_pane_appears_when_toggled_and_shows_the_lines_of_the_file()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(TestFile("sample-node.dcf"));
        Dispatcher.UIThread.RunJobs();
        Border pane = window.FindControl<Border>("SourcePane")!;
        ToggleButton button = window.FindControl<ToggleButton>("SourceButton")!;

        pane.IsEffectivelyVisible.Should().BeFalse("the source is off when a document opens");
        button.IsChecked.Should().BeFalse();

        button.Command!.Execute(button.CommandParameter);
        Dispatcher.UIThread.RunJobs();

        viewModel.ActiveDocument!.ShowSource.Should().BeTrue("the button is the document's state");
        button.IsChecked.Should().BeTrue();
        pane.IsEffectivelyVisible.Should().BeTrue();
        pane.Bounds.Width.Should().BeGreaterThan(200);
        ListBox lines = window.FindControl<ListBox>("SourceLines")!;
        lines.ItemCount.Should().Be(File.ReadAllLines(TestFile("sample-node.dcf")).Length);
        lines.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).Should().Contain("[FileInfo]");
        window.FindControl<TextBlock>("SourceSummary")!.Text.Should().Be($"Lines: {lines.ItemCount}");
        window.FindControl<TextBlock>("SourcePreviewNote")!.IsEffectivelyVisible.Should().BeFalse();

        RadioButton overview = window.FindControl<RadioButton>("OverviewButton")!;
        overview.Command!.Execute(overview.CommandParameter);
        Dispatcher.UIThread.RunJobs();

        button.IsChecked.Should().BeFalse();
        pane.IsEffectivelyVisible.Should().BeFalse();
        viewModel.ActiveDocument.ShowSource.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task The_source_takes_the_place_of_the_file_overview_beside_the_tree()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(TestFile("sample-node.dcf"));
        DocumentViewModel document = viewModel.ActiveDocument!;
        Dispatcher.UIThread.RunJobs();
        ScrollViewer overview = window.FindControl<ScrollViewer>("DeviceSummary")!;
        Border pane = window.FindControl<Border>("SourcePane")!;
        Border tree = window.FindControl<Border>("ObjectDictionary")!;
        Control findings = window.FindControl<ListBox>("IssueList")!.FindAncestorOfType<Border>()!;
        Rect centre = overview.Bounds;

        document.ShowSource = true;
        Dispatcher.UIThread.RunJobs();

        overview.IsEffectivelyVisible.Should().BeFalse("the source says what the overview says");
        pane.Bounds.Should().Be(centre, "the source stands where the overview was");
        tree.Bounds.Width.Should().Be(320);
        findings.IsEffectivelyVisible.Should().BeTrue();
        findings.Bounds.Top.Should().Be(pane.Bounds.Bottom, "the findings stay under the centre");

        document.ShowSource = false;
        Dispatcher.UIThread.RunJobs();

        overview.IsEffectivelyVisible.Should().BeTrue();
        overview.Bounds.Should().Be(centre);
    }

    [AvaloniaFact]
    public async Task Beside_the_table_the_source_has_a_pane_of_its_own_and_follows_a_change_of_view()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(TestFile("sample-node.dcf"));
        DocumentViewModel document = viewModel.ActiveDocument!;
        document.IsTableView = true;
        document.ShowSource = true;
        Dispatcher.UIThread.RunJobs();
        ScrollViewer overview = window.FindControl<ScrollViewer>("DeviceSummary")!;
        Border pane = window.FindControl<Border>("SourcePane")!;
        Border table = window.FindControl<Border>("ObjectDictionary")!;

        overview.IsEffectivelyVisible.Should().BeFalse();
        pane.Bounds.Width.Should().BeGreaterThan(200);
        pane.Bounds.Left.Should().BeGreaterThan(table.Bounds.Right - 1, "the pane is to the right of the table");
        double tableWidth = table.Bounds.Width;

        document.IsTableView = false;
        Dispatcher.UIThread.RunJobs();

        overview.IsEffectivelyVisible.Should().BeFalse("the source is still on");
        table.Bounds.Width.Should().Be(320);
        pane.Bounds.Left.Should().BeApproximately(table.Bounds.Right, 8, "the source is next to the tree now");
        pane.Bounds.Width.Should().BeGreaterThan(tableWidth - 320 - 8, "no empty column is left beside it");

        document.ShowSource = false;
        Dispatcher.UIThread.RunJobs();

        overview.IsEffectivelyVisible.Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task Selecting_an_object_marks_its_lines_and_clicking_a_line_selects_the_object()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(TestFile("sample-node.dcf"));
        DocumentViewModel document = viewModel.ActiveDocument!;
        document.ShowSource = true;
        Dispatcher.UIThread.RunJobs();
        ListBox lines = window.FindControl<ListBox>("SourceLines")!;

        document.GoTo(0x1018, 1);
        Dispatcher.UIThread.RunJobs();

        document.Source!.Lines.Count(l => l.IsHighlighted).Should().Be(7);
        lines.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("highlighted")).Should().NotBeEmpty();

        // The list's own selection is the chosen line, and it selects the object.
        lines.SelectedItem = document.Source.Lines.Single(l => l.Text == "[6040]");
        Dispatcher.UIThread.RunJobs();

        document.SelectedEntry!.FullAddress.Should().Be("0x6040");
        window.FindControl<TreeView>("ObjectTree")!.SelectedItem.Should().BeSameAs(document.SelectedEntry);
    }

    [AvaloniaFact]
    public void A_new_document_says_that_its_source_is_a_preview()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        viewModel.NewCommand.Execute(null);
        viewModel.NewDevice.ProductName = "Valve";
        viewModel.NewDevice.VendorName = "Test Vendor";
        viewModel.NewDevice.CreateCommand.Execute(null);
        viewModel.ActiveDocument!.ShowSource = true;
        Dispatcher.UIThread.RunJobs();

        window.FindControl<TextBlock>("SourcePreviewNote")!.IsEffectivelyVisible.Should().BeTrue();
        window.FindControl<ListBox>("SourceLines")!.ItemCount.Should().BeGreaterThan(20);
    }
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Dragging_the_edge_of_the_inspector_resizes_it_and_leaves_no_gap(bool table)
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(TestFile("sample-node.dcf"));
        DocumentViewModel document = viewModel.ActiveDocument!;
        document.IsTableView = table;
        Dispatcher.UIThread.RunJobs();
        Border inspector = window.FindControl<Border>("Inspector")!;
        Control splitter = window.FindControl<Control>("InspectorSplitter")!;
        Control centre = table ? window.FindControl<Border>("ObjectDictionary")! : window.FindControl<ScrollViewer>("DeviceSummary")!;

        foreach (double by in new[] { 90d, -150d, 5000d, -5000d })
        {
            double before = inspector.Bounds.Width;
            Point at = splitter.TranslatePoint(new Point(2, 100), window)!.Value;
            window.MouseDown(at, MouseButton.Left);
            window.MouseMove(new Point(at.X + by, at.Y));
            window.MouseUp(new Point(at.X + by, at.Y), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();

            (by > 0 ? before - inspector.Bounds.Width : inspector.Bounds.Width - before).Should().BeGreaterThan(0, "the inspector follows the pointer");
            inspector.Bounds.Width.Should().BeGreaterThanOrEqualTo(260);
            Point right = centre.TranslatePoint(new Point(centre.Bounds.Width, 0), window)!.Value;
            Point left = inspector.TranslatePoint(new Point(0, 0), window)!.Value;
            (left.X - right.X).Should().BeInRange(0, 9, "only the splitters are between the centre and the inspector");
            centre.Bounds.Width.Should().BeGreaterThanOrEqualTo(300);
        }
    }

    [AvaloniaFact]
    public async Task The_inspector_leaves_room_for_the_table_and_the_source_beside_it()
    {
        (MainWindow window, MainWindowViewModel viewModel) = ShowWindow();
        await viewModel.OpenFileAsync(TestFile("sample-node.dcf"));
        DocumentViewModel document = viewModel.ActiveDocument!;
        document.IsTableView = true;
        document.ShowSource = true;
        Dispatcher.UIThread.RunJobs();
        Border inspector = window.FindControl<Border>("Inspector")!;
        Border splitter = window.FindControl<Border>("InspectorSplitter")!;
        Border pane = window.FindControl<Border>("SourcePane")!;
        Border table = window.FindControl<Border>("ObjectDictionary")!;

        Point at = splitter.TranslatePoint(new Point(2, 100), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseMove(new Point(at.X - 5000, at.Y));
        window.MouseUp(new Point(at.X - 5000, at.Y), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        table.Bounds.Width.Should().BeGreaterThanOrEqualTo(320);
        pane.Bounds.Width.Should().BeGreaterThanOrEqualTo(220);
        Point right = inspector.TranslatePoint(new Point(inspector.Bounds.Width, 0), window)!.Value;
        right.X.Should().BeLessThanOrEqualTo(window.ClientSize.Width, "the inspector stays inside the window");
    }

}
