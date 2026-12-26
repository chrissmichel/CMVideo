using Avalonia;
using Avalonia.Controls;
using CMVideo.App.Services;
using CMVideo.App.ViewModels;

namespace CMVideo.App.Controls;

/// <summary>A tooltip that ends with the keys that do the same, as they are set right now.</summary>
public static class KeyTip
{
    public static readonly AttachedProperty<string?> TextProperty = AvaloniaProperty.RegisterAttached<Control, string?>("Text", typeof(KeyTip));
    public static readonly AttachedProperty<KeyAction?> ActionProperty = AvaloniaProperty.RegisterAttached<Control, KeyAction?>("Action", typeof(KeyTip));

    static KeyTip()
    {
        TextProperty.Changed.AddClassHandler<Control>((control, _) => Update(control));
        ToolTip.ToolTipOpeningEvent.AddClassHandler<Control>((control, _) => Update(control));
    }

    public static string? GetText(Control control) => control.GetValue(TextProperty);
    public static void SetText(Control control, string? value) => control.SetValue(TextProperty, value);
    public static KeyAction? GetAction(Control control) => control.GetValue(ActionProperty);
    public static void SetAction(Control control, KeyAction? value) => control.SetValue(ActionProperty, value);

    private static void Update(Control control)
    {
        if (GetText(control) is not { } text) return;
        var keys = GetAction(control) is { } action && TopLevel.GetTopLevel(control)?.DataContext is MainViewModel main ? main.Shortcuts[action] : null;
        ToolTip.SetTip(control, keys is null ? text : $"{text} ({KeyText.Format(keys)})");
    }
}
