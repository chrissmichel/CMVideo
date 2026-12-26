using Avalonia.Input;

namespace CMVideo.App.Services;

/// <summary>Everything that can have a keyboard shortcut.</summary>
public enum KeyAction
{
    Play, PlayNext, AddToQueue, Shuffle, OpenAlbum, ShowLyrics, CopyTitle, ShowInExplorer, HideFolder, RemoveFolder,
    MoveUp, MoveDown, RemoveFromQueue,
    PlayPause, NextSong, PreviousSong, LoopPart, Queue, MiniPlayer, VolumeUp, VolumeDown, Mute,
    Search, OpenFile, AddFolder, Rescan, FullScreen, Settings, ZoomIn, ZoomOut, ResetZoom
}

public sealed record KeyActionInfo(KeyAction Action, string Group, string Name, string Keys);

/// <summary>
/// The keys for every action. The menus, the keyboard and the settings page all read this one
/// table. To add an action, add it here and do its work in Views/Menus.cs or MainWindow.
/// </summary>
public sealed class Shortcuts(AppSettings settings)
{
    public static readonly IReadOnlyList<KeyActionInfo> All =
    [
        new(KeyAction.Play, "The selected song, album or folder", "Play", "Enter"),
        new(KeyAction.PlayNext, "The selected song, album or folder", "Play next", "Alt+N"),
        new(KeyAction.AddToQueue, "The selected song, album or folder", "Add to queue", "Alt+Q"),
        new(KeyAction.Shuffle, "The selected song, album or folder", "Shuffle", "Alt+S"),
        new(KeyAction.OpenAlbum, "The selected song, album or folder", "Open album", "Alt+A"),
        new(KeyAction.ShowLyrics, "The selected song, album or folder", "Show lyrics", "Alt+L"),
        new(KeyAction.CopyTitle, "The selected song, album or folder", "Copy title and artist", "Ctrl+C"),
        new(KeyAction.ShowInExplorer, "The selected song, album or folder", "Show in File Explorer", "Alt+E"),
        new(KeyAction.HideFolder, "The selected song, album or folder", "Hide folder", "Alt+H"),
        new(KeyAction.RemoveFolder, "The selected song, album or folder", "Remove folder from library", ""),
        new(KeyAction.MoveUp, "The selected song, album or folder", "Move up in the queue", "Alt+Up"),
        new(KeyAction.MoveDown, "The selected song, album or folder", "Move down in the queue", "Alt+Down"),
        new(KeyAction.RemoveFromQueue, "The selected song, album or folder", "Remove from the queue", "Delete"),

        new(KeyAction.PlayPause, "Player", "Play or pause", "Space"),
        new(KeyAction.NextSong, "Player", "Next song", "Ctrl+Right"),
        new(KeyAction.PreviousSong, "Player", "Previous song", "Ctrl+Left"),
        new(KeyAction.LoopPart, "Player", "Loop a part: start, end, off", "Ctrl+L"),
        new(KeyAction.Queue, "Player", "Open or close the queue", "Ctrl+Q"),
        new(KeyAction.MiniPlayer, "Player", "Mini player, or back from it", "Ctrl+Shift+M"),
        new(KeyAction.VolumeUp, "Player", "Louder", "Ctrl+Up"),
        new(KeyAction.VolumeDown, "Player", "Quieter", "Ctrl+Down"),
        new(KeyAction.Mute, "Player", "Mute", "Ctrl+M"),

        new(KeyAction.Search, "App", "Search", "Ctrl+F"),
        new(KeyAction.OpenFile, "App", "Play a file", "Ctrl+O"),
        new(KeyAction.AddFolder, "App", "Add a folder", "Ctrl+Shift+O"),
        new(KeyAction.Rescan, "App", "Scan for changes", "F5"),
        new(KeyAction.FullScreen, "App", "Full screen", "F11"),
        new(KeyAction.Settings, "App", "Open or close settings", "Ctrl+OemComma"),
        new(KeyAction.ZoomIn, "App", "Zoom in", "Ctrl+OemPlus"),
        new(KeyAction.ZoomOut, "App", "Zoom out", "Ctrl+OemMinus"),
        new(KeyAction.ResetZoom, "App", "Reset zoom", "Ctrl+D0"),
    ];

    private Dictionary<KeyAction, KeyGesture?> _keys = Read(settings);

    /// <summary>The keys for an action, or null when it has none.</summary>
    public KeyGesture? this[KeyAction action] => _keys[action];

    public KeyAction? Find(Key key, KeyModifiers modifiers)
    {
        key = Plain(key);
        foreach (var (action, keys) in _keys)
            if (keys is not null && keys.Key == key && keys.KeyModifiers == modifiers) return action;
        // On many keyboards the plus sign itself needs Shift.
        return key == Key.OemPlus && modifiers.HasFlag(KeyModifiers.Shift) ? Find(key, modifiers & ~KeyModifiers.Shift) : null;
    }

    /// <summary>Gives an action new keys, or none. Returns the action that had them before, which loses them.</summary>
    public KeyAction? Set(KeyAction action, KeyGesture? keys)
    {
        KeyAction? loser = null;
        if (keys is not null)
        {
            keys = new KeyGesture(Plain(keys.Key), keys.KeyModifiers);
            foreach (var (other, taken) in _keys)
                if (other != action && taken == keys) loser = other;
        }
        if (loser is { } lost) _keys[lost] = null;
        _keys[action] = keys;
        Save();
        return loser;
    }

    /// <summary>Remembers all keys as they are. Call the result to bring them back.</summary>
    public Action Remember()
    {
        var before = new Dictionary<KeyAction, KeyGesture?>(_keys);
        return () =>
        {
            _keys = before;
            Save();
        };
    }

    public void Reset()
    {
        settings.Shortcuts = [];
        _keys = Read(settings);
    }

    /// <summary>While typing, only keys that neither write nor edit text are shortcuts. Ctrl+Alt is AltGr, which writes.</summary>
    public static bool WorksWhileTyping(Key key, KeyModifiers modifiers)
    {
        if (key is >= Key.F1 and <= Key.F24) return true;
        bool control = modifiers.HasFlag(KeyModifiers.Control), alt = modifiers.HasFlag(KeyModifiers.Alt);
        if (control == alt) return false;
        return key is not (Key.A or Key.C or Key.V or Key.X or Key.Y or Key.Z or Key.Left or Key.Right or Key.Up or Key.Down
            or Key.Home or Key.End or Key.Back or Key.Delete or Key.Insert) || alt;
    }

    /// <summary>The number pad's keys count as the ones they stand for.</summary>
    private static Key Plain(Key key) => key switch
    {
        Key.Add => Key.OemPlus,
        Key.Subtract => Key.OemMinus,
        >= Key.NumPad0 and <= Key.NumPad9 => key - Key.NumPad0 + Key.D0,
        _ => key
    };

    /// <summary>Only what differs from the defaults is saved, so better defaults still reach everyone.</summary>
    private void Save() => settings.Shortcuts = All.Where(a => _keys[a.Action] != Parse(a.Keys)).ToDictionary(a => a.Action.ToString(), a => Write(_keys[a.Action]));

    private static Dictionary<KeyAction, KeyGesture?> Read(AppSettings settings) =>
        All.ToDictionary(a => a.Action, a => Parse(settings.Shortcuts.TryGetValue(a.Action.ToString(), out var own) ? own : a.Keys));

    private static string Write(KeyGesture? keys)
    {
        if (keys is null) return "";
        var parts = new List<string>();
        if (keys.KeyModifiers.HasFlag(KeyModifiers.Control)) parts.Add("Ctrl");
        if (keys.KeyModifiers.HasFlag(KeyModifiers.Alt)) parts.Add("Alt");
        if (keys.KeyModifiers.HasFlag(KeyModifiers.Shift)) parts.Add("Shift");
        return string.Join('+', [.. parts, keys.Key.ToString()]);
    }

    private static KeyGesture? Parse(string keys)
    {
        if (keys.Length == 0) return null;
        try { return KeyGesture.Parse(keys); }
        catch (ArgumentException) { return null; } // the settings file was edited by hand
    }
}
