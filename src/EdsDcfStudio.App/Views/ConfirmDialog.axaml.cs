using Avalonia.Controls;
using Avalonia.Interactivity;

namespace EdsDcfStudio.App.Views;

/// <summary>
/// A question with two answers; closes with <see langword="true"/> for the confirming one. The
/// caller supplies the texts, already translated.
/// </summary>
public sealed partial class ConfirmDialog : Window
{
    public ConfirmDialog() => InitializeComponent();

    public string? Message
    {
        get => MessageText.Text;
        set => MessageText.Text = value;
    }

    public string? ConfirmText
    {
        get => ConfirmButton.Content as string;
        set => ConfirmButton.Content = value;
    }

    public string? CancelText
    {
        get => CancelButton.Content as string;
        set => CancelButton.Content = value;
    }

    private void OnConfirm(object? sender, RoutedEventArgs e) => Close(true);

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
