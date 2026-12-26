using System.Runtime.InteropServices;
using Avalonia.Data.Converters;
using Avalonia.Input;

namespace CMVideo.App.Controls;

/// <summary>Writes keys the way they are printed on the keyboard, such as Ctrl+C.</summary>
public static class KeyText
{
    public static readonly IValueConverter Converter = new FuncValueConverter<KeyGesture?, string>(Format);

    public static string Format(KeyGesture? keys)
    {
        if (keys is null) return "";
        string text = Name(keys.Key);
        if (keys.KeyModifiers.HasFlag(KeyModifiers.Shift)) text = "Shift+" + text;
        if (keys.KeyModifiers.HasFlag(KeyModifiers.Alt)) text = "Alt+" + text;
        if (keys.KeyModifiers.HasFlag(KeyModifiers.Control)) text = "Ctrl+" + text;
        return text;
    }

    private static string Name(Key key) => key switch
    {
        Key.Enter => "Enter",
        Key.Back => "Backspace",
        Key.PageUp => "Page Up",
        Key.PageDown => "Page Down",
        >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(),
        Key.OemSemicolon => Printed(0xBA), Key.OemPlus => "Plus", Key.OemComma => Printed(0xBC), Key.OemMinus => "Minus",
        Key.OemPeriod => Printed(0xBE), Key.OemQuestion => Printed(0xBF), Key.OemTilde => Printed(0xC0), Key.OemOpenBrackets => Printed(0xDB),
        Key.OemPipe => Printed(0xDC), Key.OemCloseBrackets => Printed(0xDD), Key.OemQuotes => Printed(0xDE), Key.OemBackslash => Printed(0xE2),
        _ => key.ToString()
    };

    /// <summary>These keys differ between countries, so ask Windows what is on this keyboard.</summary>
    private static string Printed(uint virtualKey)
    {
        const uint toCharacter = 2, character = 0x7FFF; // the highest bit only marks accents
        uint found = MapVirtualKey(virtualKey, toCharacter) & character;
        return found > ' ' ? ((char)found).ToString() : "?";
    }

    [DllImport("user32.dll", EntryPoint = "MapVirtualKeyW")]
    private static extern uint MapVirtualKey(uint code, uint kind);
}
