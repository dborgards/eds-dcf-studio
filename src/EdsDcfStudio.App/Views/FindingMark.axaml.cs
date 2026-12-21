using Avalonia.Controls;

namespace EdsDcfStudio.App.Views;

/// <summary>
/// The small warning mark of an object, sub-object or area with findings, in the colour of its
/// most severe one. The tooltip gives the counts. Without findings it is empty but keeps its width.
/// </summary>
public sealed partial class FindingMark : UserControl
{
    /// <summary>Creates the mark.</summary>
    public FindingMark() => InitializeComponent();
}
