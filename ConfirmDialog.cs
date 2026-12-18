using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace TrayAccordion;

/// A small modal OK/Cancel-style confirmation owned by the main
/// window, used where the Mac version shows an alert (deleting a
/// memo folder). Built in code; returns the user's choice through
/// ShowDialog. While it is open the caller raises the panel's
/// interaction lock so the main window's auto-hide stays out of
/// the way.
public sealed class ConfirmDialog : Window
{
    private ConfirmDialog(string title, string message, string confirmText, string cancelText)
    {
        Title = title;
        Width = 360;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Topmost = true;

        var confirm = new Button
        {
            Content = confirmText,
            Padding = new Thickness(12, 4),
            Foreground = new SolidColorBrush(Color.Parse("#C42B1C")),
            IsDefault = true,
        };
        confirm.Click += (_, _) => Close(true);
        var cancel = new Button
        {
            Content = cancelText,
            Padding = new Thickness(12, 4),
            IsCancel = true,
        };
        cancel.Click += (_, _) => Close(false);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        buttons.Children.Add(cancel);
        buttons.Children.Add(confirm);

        var stack = new StackPanel { Spacing = 14, Margin = new Thickness(16) };
        stack.Children.Add(new TextBlock
        {
            Text = message,
            FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap,
        });
        stack.Children.Add(buttons);
        Content = stack;

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close(false);
        };
    }

    public static async Task<bool> ShowAsync(
        Window owner, string title, string message, string confirmText, string cancelText)
    {
        var dialog = new ConfirmDialog(title, message, confirmText, cancelText);
        return await dialog.ShowDialog<bool>(owner);
    }
}
