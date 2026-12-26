using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EdsDcfNet.Compatibility;
using EdsDcfNet.Models;
using EdsDcfStudio.Core.Comparison;
using EdsDcfStudio.Core.Compatibility;
using EdsDcfStudio.Core.Documents;

namespace EdsDcfStudio.Presentation.ViewModels;

// Rating the differences for the machines that use the device (docs/decisions/0042-compatibility-for-machines.md).
public sealed partial class CompareViewModel
{
    /// <summary>Whom the differences can be rated for: any use of the device first, then each configuration that was added.</summary>
    public ObservableCollection<RatedConfigurationViewModel> Configurations { get; } = [];

    /// <summary>Whom the rows are rated for.</summary>
    [ObservableProperty]
    public partial RatedConfigurationViewModel? SelectedConfiguration { get; set; }

    /// <summary>Both sides describe a device, not a node: then its configurations can be asked about.</summary>
    [ObservableProperty]
    public partial bool CanRateConfigurations { get; private set; }

    // Any use of the device, unless a configuration is chosen that can be asked about.
    private RatedConfigurationViewModel Rated => CanRateConfigurations && SelectedConfiguration is { } chosen ? chosen : Configurations[0];

    /// <summary>Asks for configurations of machines and rates the differences for each.</summary>
    [RelayCommand]
    private async Task ChooseConfigurationsAsync() => await AddConfigurationsAsync(await _filePicker.PickConfigurationsAsync());

    /// <summary>Adds configurations of machines and rates the differences for each.</summary>
    /// <param name="paths">The paths of the files; one that is on the list already is not added again.</param>
    /// <returns>A task that ends when the ratings show.</returns>
    public async Task AddConfigurationsAsync(IEnumerable<string> paths)
    {
        string[] added =
        [
            .. paths.Select(Path.GetFullPath)
                .Where(p => !Configurations.Any(c => c.Path is { } known && FilePaths.AreSameFile(known, p))),
        ];
        foreach (string path in added)
        {
            Configurations.Add(new RatedConfigurationViewModel(path, _localizer));
        }

        if (added.Length > 0)
        {
            await CompareAsync();
        }
    }

    /// <summary>Takes a configuration off the list.</summary>
    [RelayCommand]
    private void RemoveConfiguration(RatedConfigurationViewModel? configuration)
    {
        if (configuration is { IsFile: true })
        {
            if (ReferenceEquals(SelectedConfiguration, configuration))
            {
                SelectedConfiguration = Configurations[0];
            }

            Configurations.Remove(configuration);
        }
    }

    // The ratings are there already; the rows show those of the chosen one.
    partial void OnSelectedConfigurationChanged(RatedConfigurationViewModel? value)
    {
        if (HasCompatibility)
        {
            ShowRating();
            ApplyFilter();
        }
    }

    private void ShowRating()
    {
        _assessment = RateCompatibility && HasResult ? Rated.Assessment : null;
        IsIncompatible = RateCompatibility && HasResult && Rated.IsBreaking;
        CompatibilityText = RenderCompatibility();
    }

    // The files are read again each time, like the sides; an open document counts as it is in the editor.
    private async Task<IReadOnlyList<ReadConfiguration>> ReadConfigurationsAsync()
    {
        List<ReadConfiguration> read = [];
        foreach (RatedConfigurationViewModel item in Configurations.Where(c => c.IsFile).ToArray())
        {
            try
            {
                DocumentViewModel? open = _open.FirstOrDefault(d => d.Document.FilePath is { } path && FilePaths.AreSameFile(path, item.Path!));
                read.Add(new ReadConfiguration(item, open?.Document ?? await _documents.OpenAsync(item.Path!), null, open is { IsModified: true }));
            }
            catch (DeviceDocumentException ex)
            {
                read.Add(new ReadConfiguration(item, null, ex));
            }
        }

        return read;
    }

    private static ConfigurationRating Rate(CompatibilityAssessment assessment, IReadOnlyList<ComparisonEntry> entries, bool isOfOtherDevice = false)
        => new(assessment, entries.CountBy(assessment.ImpactOf).ToDictionary(), isOfOtherDevice);

    private static ConfigurationRating RateFor(
        ReadConfiguration read, DeviceDocument left, DeviceDocument right, IReadOnlyList<ComparisonEntry> entries)
    {
        if (read.Error is { } error)
        {
            return new ConfigurationRating(null, new Dictionary<CompatibilityImpact, int>(), Error: l => l.Format($"Status_Error_{error.Error}", read.Item.Title, error.Message), ReadError: error.Message);
        }

        if (read.Document!.Configuration is not { } node)
        {
            return new ConfigurationRating(null, new Dictionary<CompatibilityImpact, int>(), Error: l => l["Compat_NoConfiguration"]);
        }

        (DeviceInfo device, DeviceInfo configured) = (left.DataSheet!.DeviceInfo, node.DeviceInfo);
        return Rate(
            CompatibilityAssessment.CreateFor(left, right, read.Document), entries,
            device.VendorNumber != configured.VendorNumber || device.ProductNumber != configured.ProductNumber) with
        {
            HasUnsavedChanges = read.IsModified,
        };
    }

    // A configuration as it was read, or why it could not be.
    private sealed record ReadConfiguration(RatedConfigurationViewModel Item, DeviceDocument? Document, DeviceDocumentException? Error, bool IsModified = false);
}
