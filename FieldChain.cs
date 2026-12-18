using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace TrayAccordion;

/// The app-wide field-navigation rule for panels with several text
/// fields (Mac version v1.11.1, PanelTextField): Tab and Enter move
/// to the next field, Shift+Tab and Shift+Enter move back to the
/// previous one, and the chain cycles at both ends. The keys are
/// always swallowed, so no tab character lands in the text and
/// Avalonia's own focus navigation never wanders off the form.
///
/// Enter only joins the chain on single-line fields (AcceptsReturn
/// == false); a multi-line editor keeps Enter for newlines.
public static class FieldChain
{
    public static void Attach(params TextBox[] fields) =>
        Attach((IReadOnlyList<TextBox>)fields);

    public static void Attach(IReadOnlyList<TextBox> fields)
    {
        for (var i = 0; i < fields.Count; i++)
        {
            var index = i;
            var box = fields[i];
            box.AddHandler(InputElement.KeyDownEvent, (_, e) =>
            {
                // Key.Enter and Key.Return are the same value in
                // Avalonia; checking Enter covers both.
                var isTab = e.Key == Key.Tab;
                var isEnter = e.Key == Key.Enter && !box.AcceptsReturn;
                if (!isTab && !isEnter) return;
                e.Handled = true;
                var back = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
                var target = back
                    ? (index - 1 + fields.Count) % fields.Count
                    : (index + 1) % fields.Count;
                fields[target].Focus();
                fields[target].SelectAll();
            }, RoutingStrategies.Tunnel);
        }
    }
}
