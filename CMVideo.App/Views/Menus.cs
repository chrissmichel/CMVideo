using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CMVideo.App.Controls;
using CMVideo.App.Motion;
using CMVideo.App.Playback;
using CMVideo.App.Services;
using CMVideo.App.ViewModels;
using CMVideo.Core.Library;

namespace CMVideo.App.Views;

/// <summary>
/// Every right-click menu. The window passes on each request, and what lies under the pointer
/// decides which menu opens. A shortcut does what the same row in the menu would, so both
/// always agree. How menus look is in Styles/Controls.axaml.
/// </summary>
public sealed class Menus
{
    /// <summary>One row. Without something to do it is a heading, and without text a line.</summary>
    private sealed record Entry(string Text = "", Action? Act = null, KeyAction? Action = null, KeyGesture? Keys = null, bool IsChosen = false);

    private static readonly Entry Line = new();
    private const double OpenTime = 160;
    private readonly MainWindow _window;
    private IReadOnlyList<Entry> _entries = [];

    public Menus(MainWindow window)
    {
        _window = window;
        Attach(window);
    }

    /// <summary>The mini player gets the same menus.</summary>
    public void Attach(Window window) => window.AddHandler(InputElement.ContextRequestedEvent, OnRequested);

    /// <summary>The menu that is open, or was last.</summary>
    public ContextMenu? Current { get; private set; }
    public bool IsOpen => Current?.IsOpen == true;

    private MainViewModel Main => (MainViewModel)_window.DataContext!;

    /// <summary>A shortcut pressed while a menu is open chooses its row, and Escape closes it.</summary>
    public bool Press(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Current?.Close();
            return true;
        }
        if (e.KeyModifiers == KeyModifiers.None && e.Key is Key.Enter or Key.Space or Key.Up or Key.Down or Key.Left or Key.Right or Key.Home or Key.End) return false; // these move through the menu
        if (Main.Shortcuts.Find(e.Key, e.KeyModifiers) is not { } action || _entries.FirstOrDefault(x => x.Action == action) is not { Act: { } act }) return false;
        Current?.Close();
        act();
        return true;
    }

    /// <summary>Does it to what is selected, or else to the song that is playing. False when neither has such a row.</summary>
    public bool Do(KeyAction action)
    {
        var playing = Main.Player.CurrentTrack is { } track ? ForSong(track, play: null) : [];
        if (Targets().Select(ItemsFor).Append(playing).SelectMany(x => x).FirstOrDefault(x => x.Action == action) is not { Act: { } act }) return false;
        act();
        return true;
    }

    private IEnumerable<Control> Targets()
    {
        if (_window.FocusManager?.GetFocusedElement() is Control { DataContext: TrackRow or AlbumRow or SidebarItem or VideoFile or QueueRow } focused) yield return focused;
        // Pressing a button takes the focus, but the selected song still looks selected.
        foreach (var list in _window.GetVisualDescendants().OfType<ListBox>())
            if (list.Classes.Contains("songs") && list.IsEffectivelyVisible && list.SelectedItem is TrackRow && list.ContainerFromIndex(list.SelectedIndex) is { } song) yield return song;
        if (Main.IsAlbum) yield return _window.AlbumPage;
    }

    private async void OnRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (e.Handled || e.Source is not Control source) return;
        e.Handled = true;
        Point? pointer = e.TryGetPosition(TopLevel.GetTopLevel(source), out var at) ? at : null;
        if ((source as TextBox ?? source.FindAncestorOfType<TextBox>()) is { } box)
        {
            Open(source, pointer, ForText(box));
            return;
        }
        bool onVolume = source.FindAncestorOfType<PlayerBar>() is not null && source.GetSelfAndVisualAncestors().OfType<Control>().Any(c => c is DragBar { Unit: DragUnit.Percent } || c.Classes.Contains("volume"));
        if (onVolume) await Main.Settings.FindOutputsAsync();
        var bar = source.GetSelfAndVisualAncestors().OfType<DragBar>().FirstOrDefault();
        var loop = bar is { Loop: { } points } && e.TryGetPosition(bar, out var place) ? ForLoop(points, bar.ValueAt(place.X)) : [];
        Open(source, pointer, onVolume ? ForVolume() : [.. loop, .. ItemsFor(source)]);
    }

    private IEnumerable<Entry> ItemsFor(Control source) => source.DataContext switch
    {
        TrackRow row when source.FindAncestorOfType<AlbumView>() is not null => ForSong(row.Track, () => Main.AlbumPage.Play(row), offersAlbum: false),
        TrackRow row when source.FindAncestorOfType<LibraryView>() is not null => ForSong(row.Track, () => Main.Library.Play(row)),
        TrackRow row when source.FindAncestorOfType<SongView>() is not null => ForSong(row.Track, () => Main.NowPlaying.PlayUpcoming(row)),
        TrackRow row => ForSong(row.Track, () => Main.NowPlaying.PlayQueueItem(row)),
        AlbumRow album => ForAlbum(album),
        AlbumPageViewModel { Album: { } album } => ForAlbum(album, isOpen: true),
        QueueRow row => ForQueue(row),
        MainViewModel when Main.IsMini => [.. ForMini(), .. Main.Player.CurrentTrack is { } track ? ForSong(track, play: null).Prepend(Line) : []],
        SidebarItem { IsHeading: false, Kind: not SidebarKind.AllMusic } item => ForSidebar(item),
        VideoFile video => [new("Play", () => Main.PlayVideo(video), KeyAction.Play), Line, Explorer(video.Path)],
        PlayerViewModel or NowPlayingViewModel or LyricsViewModel when Main.Player.CurrentTrack is { } track => ForSong(track, play: null),
        LibraryViewModel or HiddenNote or CoverLine or SidebarItem or Crumb => ForLibrary(),
        _ => []
    };

    /// <summary>On top of the song's own menu, for the place in the song that was clicked.</summary>
    private static IEnumerable<Entry> ForLoop(SongLoop loop, double seconds)
    {
        yield return new($"Start a loop at {TimeText.Format(seconds)}", () => loop.SetStart(seconds));
        if (loop.IsSet) yield return new($"End the loop at {TimeText.Format(seconds)}", () => loop.SetEnd(seconds));
        if (loop.IsSet) yield return new("Stop looping", loop.Clear, loop.IsOn ? KeyAction.LoopPart : null);
        yield return Line;
    }

    /// <summary>Without a way to play it, the song is the one that is playing.</summary>
    private IEnumerable<Entry> ForSong(Track track, Action? play, bool offersAlbum = true)
    {
        if (play is not null) yield return new("Play", play, KeyAction.Play);
        if (play is not null) yield return new("Play next", () => Main.PlayNext([track]), KeyAction.PlayNext);
        yield return new("Add to queue", () => Main.AddToQueue([track]), KeyAction.AddToQueue);
        yield return Line;
        if (offersAlbum && Main.Library.FindAlbum(track) is { } album) yield return OpenAlbum(album);
        // The lyrics page follows the song that is playing, so for any other song this starts it.
        if (track.Path == Main.Player.CurrentTrack?.Path) yield return new("Show lyrics", _window.ShowLyrics, KeyAction.ShowLyrics);
        else if (play is not null) yield return new("Play with lyrics", () => { play(); _window.ShowLyrics(); }, KeyAction.ShowLyrics);
        yield return new("Copy title and artist", () => Copy(track), KeyAction.CopyTitle);
        yield return Explorer(track.Path);
    }

    /// <summary>One of the songs that follow. It can be put elsewhere, or taken out.</summary>
    private IEnumerable<Entry> ForQueue(QueueRow row)
    {
        var queue = Main.Queue;
        yield return new("Play now", () => queue.Play(row), KeyAction.Play);
        yield return new("Move up", () => queue.MoveBy(row, -1), KeyAction.MoveUp);
        yield return new("Move down", () => queue.MoveBy(row, 1), KeyAction.MoveDown);
        yield return new("Remove from the queue", () => queue.RemoveCommand.Execute(row), KeyAction.RemoveFromQueue);
        yield return Line;
        if (Main.Library.FindAlbum(row.Track) is { } album) yield return OpenAlbum(album);
        yield return new("Copy title and artist", () => Copy(row.Track), KeyAction.CopyTitle);
        yield return Explorer(row.Track.Path);
    }

    private IEnumerable<Entry> ForMini() =>
    [
        new("Back to the full window", () => Main.IsMini = false, KeyAction.MiniPlayer),
        new("Keep on top", () => Main.IsMiniOnTop = !Main.IsMiniOnTop, IsChosen: Main.IsMiniOnTop),
    ];

    private IEnumerable<Entry> ForAlbum(AlbumRow row, bool isOpen = false)
    {
        var tracks = row.Album.Tracks;
        foreach (var entry in ForTracks(tracks)) yield return entry;
        yield return Line;
        if (!isOpen) yield return OpenAlbum(row);
        if (LibraryFilter.CommonFolder(tracks) is not { } folder) yield break;
        if (!isOpen && Main.CanHide(folder)) yield return Hide(folder);
        yield return Explorer(tracks.Count == 1 ? tracks[0].Path : folder);
    }

    private IEnumerable<Entry> ForSidebar(SidebarItem item)
    {
        var tracks = Main.Library.TracksOf(item);
        foreach (var entry in tracks.Count > 0 ? ForTracks(tracks) : []) yield return entry;
        if (item.Path is not { } path) yield break;
        if (tracks.Count > 0) yield return Line;
        yield return item.Depth == 0 ? new("Remove from library", () => Main.RemoveFolder(path), KeyAction.RemoveFolder) : Hide(path);
        yield return Explorer(path);
    }

    private IEnumerable<Entry> ForTracks(IReadOnlyList<Track> tracks) =>
    [
        new("Play", () => Main.Player.PlayTracks(tracks, 0), KeyAction.Play),
        new("Shuffle", () => Main.Player.PlayShuffled(tracks), KeyAction.Shuffle),
        new("Play next", () => Main.PlayNext(tracks), KeyAction.PlayNext),
        new("Add to queue", () => Main.AddToQueue(tracks), KeyAction.AddToQueue),
    ];

    private IEnumerable<Entry> ForLibrary() =>
    [
        .. ForSorting(), Line,
        new("Show as"), .. Main.Library.Layouts.Select(layout => new Entry(layout, () => Main.Library.Layout = layout, IsChosen: Main.Library.Layout == layout)), Line,
        new("Add folder", () => _ = _window.PickFolderAsync(), KeyAction.AddFolder),
        new("Scan for changes", () => _ = Main.RescanAsync(), KeyAction.Rescan),
    ];

    private IEnumerable<Entry> ForSorting() =>
        [new("Sort by"), .. Enum.GetValues<AlbumSort>().Select(sort => new Entry(LibraryViewModel.NameOf(sort), () => Main.Library.Sort = sort, IsChosen: Main.Library.Sort == sort))];

    private IEnumerable<Entry> ForVolume()
    {
        var settings = Main.Settings;
        return
        [
            new(Main.Player.Volume > 0 ? "Mute" : "Unmute", () => Main.Player.ToggleMuteCommand.Execute(null), KeyAction.Mute), Line,
            new("Play music through"), .. settings.Outputs.Select(output => new Entry(output.Name, () => settings.Output = output, IsChosen: output == settings.Output)),
        ];
    }

    private static IEnumerable<Entry> ForText(TextBox box)
    {
        var (start, end) = (box.SelectionStart, box.SelectionEnd); // the box forgets them when the menu takes the focus
        Action With(Action act) => () =>
        {
            box.Focus();
            (box.SelectionStart, box.SelectionEnd) = (start, end);
            act();
        };
        if (start != end) yield return new("Cut", With(box.Cut), Keys: new KeyGesture(Key.X, KeyModifiers.Control));
        if (start != end) yield return new("Copy", With(box.Copy), Keys: new KeyGesture(Key.C, KeyModifiers.Control));
        yield return new("Paste", With(box.Paste), Keys: new KeyGesture(Key.V, KeyModifiers.Control));
        if (box.Text is { Length: > 0 }) yield return new("Select all", With(box.SelectAll), Keys: new KeyGesture(Key.A, KeyModifiers.Control));
    }

    /// <summary>The cover flies from where it is on the page, when it is there.</summary>
    private Entry OpenAlbum(AlbumRow album) => new("Open album", () => _ = _window.OpenAlbumAsync(album), KeyAction.OpenAlbum);
    private Entry Hide(string folder) => new("Hide this folder", () => Main.HideFolder(folder), KeyAction.HideFolder);
    private Entry Explorer(string path) => new("Show in File Explorer", () => Main.ShowInExplorer(path), KeyAction.ShowInExplorer);

    private async void Copy(Track track)
    {
        if ((_window.Mini ?? (TopLevel)_window).Clipboard is not { } clipboard) return;
        await clipboard.SetTextAsync($"{track.Title} - {track.Artist}");
        Main.Note.Show($"Copied: {track.Title}");
    }

    /// <summary>The order of the albums, below the button that shows it.</summary>
    public void OpenSorting(Control button) => Open(button, null, ForSorting());

    private void Open(Control source, Point? pointer, IEnumerable<Entry> entries)
    {
        _entries = entries.ToList();
        if (_entries.Count == 0) return;
        Current?.Close();
        var menu = new ContextMenu { ItemsSource = _entries.Select(Row).ToList(), Placement = pointer is null ? PlacementMode.BottomEdgeAlignedLeft : PlacementMode.Pointer };
        menu.Classes.Set("ink", Main.Settings.MenuLook == SettingsViewModel.Ink);
        menu.AddHandler(InputElement.KeyDownEvent, (_, e) => e.Handled = Press(e), RoutingStrategies.Tunnel); // an open menu keeps its keys from the window
        if (pointer is { } at) menu.Opened += (_, _) => Dispatcher.UIThread.Post(() => Grow(menu, source, at), DispatcherPriority.Loaded);
        if (pointer is not null && !Motions.IsCalm) menu.Opacity = 0; // until it starts to grow
        Current = menu;
        menu.Open(source);
    }

    private Control Row(Entry entry)
    {
        if (entry.Text.Length == 0) return new Separator();
        var item = new MenuItem { Header = entry.Text, IsEnabled = entry.Act is not null, InputGesture = entry.Keys ?? (entry.Action is { } action ? Main.Shortcuts[action] : null) };
        item.Classes.Set("heading", entry.Act is null);
        item.Classes.Set("chosen", entry.IsChosen);
        item.Click += (_, _) => entry.Act?.Invoke();
        return item;
    }

    /// <summary>Lets the menu grow out of the pointer. Menus opened from the keyboard are simply there.</summary>
    private static void Grow(ContextMenu menu, Control source, Point pointer)
    {
        if (Motions.IsCalm || TopLevel.GetTopLevel(menu) is null || TopLevel.GetTopLevel(source) is not { } window)
        {
            menu.Opacity = 1;
            return;
        }
        var corner = menu.PointToClient(window.PointToScreen(pointer)); // near an edge, the menu opens to the other side
        menu.RenderTransformOrigin = new RelativePoint(Math.Clamp(corner.X, 0, menu.Bounds.Width), Math.Clamp(corner.Y, 0, menu.Bounds.Height), RelativeUnit.Absolute);
        new Tween(menu, t =>
        {
            menu.Opacity = Math.Min(1, t * 1.5);
            menu.RenderTransform = t < 1 ? new ScaleTransform(0.96 + 0.04 * t, 0.96 + 0.04 * t) : null;
        }).Start(OpenTime, Motions.Out);
    }
}
