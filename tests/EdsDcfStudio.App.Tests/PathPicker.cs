using EdsDcfStudio.Core.Documents;
using EdsDcfStudio.Core.Reports;
using EdsDcfStudio.Presentation.Services;

namespace EdsDcfStudio.App.Tests;

/// <summary>Answers every file dialog with one path.</summary>
internal sealed class PathPicker : IFilePickerService
{
    public string? Path { get; set; }

    /// <summary>The configurations to migrate together.</summary>
    public IReadOnlyList<string> Configurations { get; set; } = [];

    public Task<string?> PickDeviceDescriptionAsync() => Task.FromResult(Path);

    public Task<string?> PickSaveLocationAsync(string suggestedFileName, DeviceDescriptionFormat? format = null, bool orCounterpart = false) => Task.FromResult(Path);

    public Task<string?> PickReportLocationAsync(string suggestedFileName, IReadOnlyList<ReportFormat> formats) => Task.FromResult(Path);

    public Task<string?> PickFolderAsync() => Task.FromResult(Path);

    public Task<string?> PickFolderToAllowAsync(string? startFolder) => Task.FromResult(Path);

    public Task<string?> PickPdoTestsAsync() => Task.FromResult(Path);

    public Task<string?> PickPdoTestsLocationAsync(string suggestedPath) => Task.FromResult(Path);

    public Task<IReadOnlyList<string>> PickConfigurationsAsync() => Task.FromResult(Configurations);

    public Task<string?> PickDbcAsync() => Task.FromResult(Path);

    public Task<string?> PickMigrationRulesAsync() => Task.FromResult(Path);

    public Task<string?> PickMigrationRulesLocationAsync(string suggestedPath) => Task.FromResult(Path);
}
