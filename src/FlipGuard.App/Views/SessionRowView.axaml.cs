using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using FlipGuard.App.ViewModels;

namespace FlipGuard.App.Views;

internal sealed partial class SessionRowView : UserControl
{
    private static readonly TimeSpan CopiedFor = TimeSpan.FromSeconds(1.5);

    public SessionRowView() => InitializeComponent();

    private async void OnCopy(object? sender, RoutedEventArgs e)
    {
        if (sender is Button button && DataContext is SessionRow row && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(row.Summary);

            // SetCurrentValue keeps the binding, so a later change of the language still reaches the button.
            button.SetCurrentValue(ContentProperty, row.Text.Copied);
            await Task.Delay(CopiedFor);
            button.SetCurrentValue(ContentProperty, row.Text.Copy);
        }
    }
}
