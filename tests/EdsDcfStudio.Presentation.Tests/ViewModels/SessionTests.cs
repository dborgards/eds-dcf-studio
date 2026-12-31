using EdsDcfStudio.Core.Settings;
using EdsDcfStudio.Presentation.ViewModels;

namespace EdsDcfStudio.Presentation.Tests.ViewModels;

public sealed class SessionTests : IDisposable
{
    private readonly string _directory = Path.Join(Path.GetTempPath(), "EdsDcfStudio.Tests", Guid.NewGuid().ToString("N"));

    public SessionTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private static string Eds => Harness.TestFile("sample-device.eds");

    private static string Dcf => Harness.TestFile("sample-node.dcf");

    // A second run of the application: new view models on what the first one stored.
    private static Harness NextRun(Harness previous) => new(stored: previous.Store.Current);

    [Fact]
    public async Task The_next_run_gets_the_same_tabs_in_the_same_order_with_the_same_one_in_front_and_view()
    {
        var first = new Harness();
        await first.Main.OpenFileAsync(Eds);
        await first.Main.OpenFileAsync(Dcf);
        first.Main.Documents[0].IsTableView = true;
        first.Main.ActiveDocument = first.Main.Documents[0];

        Harness second = NextRun(first);
        await second.Main.RestoreSessionAsync();

        second.Main.Documents.Select(d => d.Title).Should().Equal("sample-device.eds", "sample-node.dcf");
        second.Main.ActiveDocument.Should().BeSameAs(second.Main.Documents[0]);
        second.Main.Documents.Select(d => d.IsTableView).Should().Equal(true, false);
        second.Main.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task Restoring_does_not_reorder_the_recent_files()
    {
        var first = new Harness();
        await first.Main.OpenFileAsync(Eds);
        await first.Main.OpenFileAsync(Dcf);
        IReadOnlyList<string> recent = first.Store.Current.RecentFiles;

        Harness second = NextRun(first);
        await second.Main.RestoreSessionAsync();

        second.Store.Current.RecentFiles.Should().Equal(recent);
    }

    [Fact]
    public async Task A_missing_file_is_skipped_and_the_others_open()
    {
        string gone = Path.Join(_directory, "gone.eds");
        File.Copy(Eds, gone);
        var first = new Harness();
        await first.Main.OpenFileAsync(gone);
        await first.Main.OpenFileAsync(Dcf);
        File.Delete(gone);

        Harness second = NextRun(first);
        await second.Main.RestoreSessionAsync();

        second.Main.Documents.Select(d => d.Title).Should().Equal("sample-node.dcf");
        second.Main.StatusText.Should().Be("Files from the last session that could not be opened: 1.");
        second.Main.IsBusy.Should().BeFalse();
        second.Store.Current.Session!.Documents.Should().ContainSingle();
    }

    [Fact]
    public async Task A_file_that_cannot_be_read_is_skipped_and_the_others_open()
    {
        string damaged = Path.Join(_directory, "damaged.eds");
        File.Copy(Eds, damaged);
        var first = new Harness();
        await first.Main.OpenFileAsync(damaged);
        await first.Main.OpenFileAsync(Dcf);
        File.WriteAllText(damaged, "not an eds file");

        Harness second = NextRun(first);
        await second.Main.RestoreSessionAsync();

        second.Main.Documents.Select(d => d.Title).Should().Equal("sample-node.dcf");
        second.Main.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task A_new_unsaved_document_is_not_remembered()
    {
        var first = new Harness();
        await first.Main.OpenFileAsync(Dcf);
        first.Main.NewDevice.ProductName = "Valve PV-16";
        first.Main.NewDevice.VendorName = "Test Vendor";
        first.Main.NewDevice.CreateCommand.Execute(null);
        first.Main.ActiveDocument!.IsNew.Should().BeTrue();

        first.Store.Current.Session!.Documents.Select(d => Path.GetFileName(d.FilePath)).Should().Equal("sample-node.dcf");

        Harness second = NextRun(first);
        await second.Main.RestoreSessionAsync();

        second.Main.Documents.Should().ContainSingle().Which.Title.Should().Be("sample-node.dcf");
    }

    [Fact]
    public async Task Closing_a_document_removes_it_from_the_saved_session()
    {
        Harness harness = new();
        await harness.Main.OpenFileAsync(Eds);
        await harness.Main.OpenFileAsync(Dcf);

        harness.Main.CloseDocumentCommand.Execute(harness.Main.Documents[1]);
        harness.Store.Current.Session!.Documents.Select(d => Path.GetFileName(d.FilePath)).Should().Equal("sample-device.eds");
        harness.Store.Current.Session!.ActiveFile.Should().EndWith("sample-device.eds");

        harness.Main.CloseDocumentCommand.Execute(harness.Main.Documents[0]);
        harness.Store.Current.Session.Should().BeNull();
    }

    [Fact]
    public async Task A_start_up_file_comes_after_the_session_and_in_front()
    {
        var first = new Harness();
        await first.Main.OpenFileAsync(Eds);

        Harness second = NextRun(first);
        await second.Main.RestoreSessionAsync([Dcf]);

        second.Main.Documents.Select(d => d.Title).Should().Equal("sample-device.eds", "sample-node.dcf");
        second.Main.ActiveDocument.Should().BeSameAs(second.Main.Documents[1]);
    }

    [Fact]
    public async Task A_start_up_file_that_is_part_of_the_session_is_brought_to_front_not_opened_twice()
    {
        var first = new Harness();
        await first.Main.OpenFileAsync(Eds);
        await first.Main.OpenFileAsync(Dcf);

        Harness second = NextRun(first);
        await second.Main.RestoreSessionAsync([Eds]);

        second.Main.Documents.Should().HaveCount(2);
        second.Main.ActiveDocument.Should().BeSameAs(second.Main.Documents[0]);
    }

    [Fact]
    public async Task Without_a_session_a_start_up_file_is_just_opened()
    {
        var harness = new Harness();

        await harness.Main.RestoreSessionAsync([Dcf]);

        harness.Main.Documents.Should().ContainSingle();
    }

    [Fact]
    public async Task A_path_the_platform_rejects_is_skipped_and_the_start_up_file_still_opens()
    {
        string invalid = "bad\0path.eds";
        var stored = new AppSettings
        {
            Session = new SessionState
            {
                Documents = [new SessionDocument { FilePath = invalid }, new SessionDocument { FilePath = Dcf }],
                ActiveFile = invalid,
            },
        };
        var harness = new Harness(stored: stored);

        await harness.Main.RestoreSessionAsync([Eds]);

        harness.Main.Documents.Select(d => d.Title).Should().Equal("sample-node.dcf", "sample-device.eds");
        harness.Main.ActiveDocument!.Title.Should().Be("sample-device.eds");
        harness.Main.StatusText.Should().Be("Files from the last session that could not be opened: 1.", "the start-up file does not hide it");
    }

    [Fact]
    public async Task A_start_up_file_that_fails_keeps_its_own_message()
    {
        string gone = Path.Join(_directory, "gone.eds");
        string broken = Path.Join(_directory, "broken.eds");
        File.WriteAllText(broken, "this is not a device description");
        var stored = new AppSettings
        {
            Session = new SessionState { Documents = [new SessionDocument { FilePath = gone }, new SessionDocument { FilePath = Dcf }] },
        };
        var reference = new Harness();
        await reference.Main.OpenFileAsync(broken);
        var harness = new Harness(stored: stored);

        await harness.Main.RestoreSessionAsync([broken]);

        harness.Main.Documents.Select(d => d.Title).Should().Equal("sample-node.dcf");
        harness.Main.StatusText.Should().Be(reference.Main.StatusText).And.NotContain("last session");
    }

    [Fact]
    public async Task Several_start_up_files_open_in_the_order_given_and_the_last_one_is_in_front()
    {
        var harness = new Harness();

        await harness.Main.RestoreSessionAsync([Dcf, "", "  ", Eds]);

        harness.Main.Documents.Select(d => d.Title).Should().Equal("sample-node.dcf", "sample-device.eds");
        harness.Main.ActiveDocument.Should().BeSameAs(harness.Main.Documents[1]);
    }

    [Fact]
    public async Task A_start_up_file_named_twice_opens_once()
    {
        var harness = new Harness();

        await harness.Main.RestoreSessionAsync([Eds, Dcf, Eds]);

        harness.Main.Documents.Should().HaveCount(2);
        harness.Main.ActiveDocument.Should().BeSameAs(harness.Main.Documents[0]);
    }

    [Fact]
    public async Task A_start_up_file_that_fails_does_not_keep_the_others_from_opening()
    {
        string broken = Path.Join(_directory, "broken.eds");
        File.WriteAllText(broken, "this is not a device description");
        var harness = new Harness();

        await harness.Main.RestoreSessionAsync([broken, Dcf]);

        harness.Main.Documents.Select(d => d.Title).Should().Equal("sample-node.dcf");
    }

    [Fact]
    public async Task A_start_up_file_that_fails_keeps_its_message_when_a_later_one_opens()
    {
        string broken = Path.Join(_directory, "broken.eds");
        File.WriteAllText(broken, "this is not a device description");
        var reference = new Harness();
        await reference.Main.OpenFileAsync(broken);
        var harness = new Harness();

        await harness.Main.RestoreSessionAsync([broken, Dcf]);

        harness.Main.StatusText.Should().Be(reference.Main.StatusText);
    }

    [Fact]
    public void Files_asked_for_during_the_restore_open_after_it_and_do_not_hide_what_it_skipped()
    {
        string gone = Path.Join(_directory, "gone.eds");
        var stored = new AppSettings
        {
            Session = new SessionState { Documents = [new SessionDocument { FilePath = gone }, new SessionDocument { FilePath = Dcf }] },
        };
        var restoring = new TaskCompletionSource();
        var harness = new Harness(stored: stored, documents: new HookedDocuments((_, _, _) => restoring.Task));

        // As in the application: one thread. The restore waits at its first file until the other
        // files have been asked for; a file read that is quick enough would otherwise let the
        // restore finish before the second line runs.
        SingleThread.Run(() =>
        {
            Task restore = harness.Main.RestoreSessionAsync();
            Task first = harness.Main.OpenFilesAsync([Eds]);
            Task second = harness.Main.OpenFilesAsync([Dcf]);
            restoring.SetResult();
            return Task.WhenAll(restore, first, second);
        });

        harness.Main.Documents.Select(d => d.Title).Should().Equal("sample-node.dcf", "sample-device.eds");
        harness.Main.ActiveDocument!.Title.Should().Be("sample-node.dcf", "the last batch asked for ends in front");
        harness.Main.StatusText.Should().Be("Files from the last session that could not be opened: 1.");
    }

    [Fact]
    public async Task A_start_up_file_that_fails_keeps_its_message_when_files_handed_over_meanwhile_open()
    {
        string broken = Path.Join(_directory, "broken.eds");
        File.WriteAllText(broken, "this is not a device description");
        var reference = new Harness();
        await reference.Main.OpenFileAsync(broken);
        var restoring = new TaskCompletionSource();
        var harness = new Harness(documents: new HookedDocuments((_, _, _) => restoring.Task));

        // The start-up file waits until the other file has been handed over: "meanwhile" for sure.
        SingleThread.Run(() =>
        {
            Task restore = harness.Main.RestoreSessionAsync([broken]);
            Task handedOver = harness.Main.OpenFilesAsync([Dcf]);
            restoring.SetResult();
            return Task.WhenAll(restore, handedOver);
        });

        harness.Main.Documents.Select(d => d.Title).Should().Equal("sample-node.dcf");
        harness.Main.StatusText.Should().Be(reference.Main.StatusText);
    }

    [Fact]
    public void The_view_chosen_while_the_session_comes_back_stays_in_front()
    {
        var stored = new AppSettings
        {
            Session = new SessionState { Documents = [new SessionDocument { FilePath = Eds }, new SessionDocument { FilePath = Dcf }], ActiveFile = Eds },
        };
        var restoring = new TaskCompletionSource();
        var harness = new Harness(stored: stored, documents: new HookedDocuments((_, _, _) => restoring.Task));

        SingleThread.Run(() =>
        {
            Task restore = harness.Main.RestoreSessionAsync();
            harness.Main.SwitchViewCommand.Execute(ShellView.Folder);
            restoring.SetResult();
            return restore;
        });

        harness.Main.ActiveView.Should().Be(ShellView.Folder);
        harness.Main.Documents.Select(d => d.Title).Should().Equal("sample-device.eds", "sample-node.dcf");
        harness.Main.ActiveDocument!.Title.Should().Be("sample-device.eds");
    }

    [Fact]
    public async Task Files_asked_for_later_report_themselves()
    {
        string gone = Path.Join(_directory, "gone.eds");
        var stored = new AppSettings { Session = new SessionState { Documents = [new SessionDocument { FilePath = gone }] } };
        var harness = new Harness(stored: stored);
        await harness.Main.RestoreSessionAsync();

        await harness.Main.OpenFilesAsync([Eds]);

        harness.Main.StatusText.Should().NotContain("last session");
        harness.Main.ActiveDocument!.Title.Should().Be("sample-device.eds");
    }

    // A message loop in miniature: continuations run on the calling thread, in the order posted.
    private sealed class SingleThread : SynchronizationContext
    {
        private readonly System.Collections.Concurrent.BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = [];

        public static void Run(Func<Task> work)
        {
            SynchronizationContext? previous = Current;
            var context = new SingleThread();
            SetSynchronizationContext(context);
            try
            {
                Task task = work();
                task.ContinueWith(_ => context._queue.CompleteAdding(), TaskScheduler.Default);
                foreach ((SendOrPostCallback callback, object? state) in context._queue.GetConsumingEnumerable())
                {
                    callback(state);
                }

                task.GetAwaiter().GetResult();
            }
            finally
            {
                SetSynchronizationContext(previous);
            }
        }

        public override void Post(SendOrPostCallback d, object? state) => _queue.Add((d, state));
    }

    [Fact]
    public async Task The_New_page_the_user_opened_meanwhile_stays()
    {
        var first = new Harness();
        await first.Main.OpenFileAsync(Eds);
        await first.Main.OpenFileAsync(Dcf);

        Harness second = NextRun(first);
        Task restore = second.Main.RestoreSessionAsync();
        second.Main.IsCreating = true;
        await restore;

        second.Main.Documents.Should().HaveCount(2);
        second.Main.IsCreating.Should().BeTrue();
    }
}
