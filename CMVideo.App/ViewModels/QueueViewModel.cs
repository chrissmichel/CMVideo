using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Media.Imaging;
using CMVideo.App.Controls;
using CMVideo.App.Services;
using CMVideo.Core.Library;
using CMVideo.Core.Playback;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CMVideo.App.ViewModels;

/// <summary>One row of the queue: a song, or the heading above the songs the user didn't add.</summary>
public abstract partial class QueueItem : ObservableObject
{
    /// <summary>Being dragged: a copy of it follows the pointer, and its own place stays empty.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Opacity))] private bool _isLifted;

    public abstract bool IsSong { get; }
    public double Opacity => IsLifted ? 0 : 1;
}

public sealed partial class QueueHeading : QueueItem
{
    [ObservableProperty] private string _text = "";
    public override bool IsSong => false;
}

public sealed partial class QueueRow(Track track, Func<Track, Task<Bitmap?>> loadCover) : QueueItem
{
    private bool _coverRequested;
    private Bitmap? _cover;

    public override bool IsSong => true;
    public Track Track => track;
    public string Length => TimeText.Format(track.Duration.TotalSeconds);

    /// <summary>Loads when the row is first seen.</summary>
    public Bitmap? Cover
    {
        get
        {
            if (!_coverRequested)
            {
                _coverRequested = true;
                _ = LoadAsync();
            }
            return _cover;
        }
    }

    private async Task LoadAsync()
    {
        _cover = await loadCover(track);
        if (_cover is not null) OnPropertyChanged(nameof(Cover));
    }
}

/// <summary>The queue beside the pages: the songs the user added, then the rest of what they started.</summary>
public sealed partial class QueueViewModel : ObservableObject
{
    private const int CoverWidth = 96;
    private readonly AppServices _services;
    private readonly NoteViewModel _note;
    private readonly Dictionary<(string, string), Task<Bitmap?>> _covers = [];
    private readonly QueueHeading _heading = new();

    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private QueueRow? _selected;
    [ObservableProperty] private string _topHeading = "";
    [ObservableProperty] private bool _hasAdded;
    [ObservableProperty] private bool _isEmpty = true;

    public QueueViewModel(AppServices services, PlayerViewModel player, NoteViewModel note)
    {
        (_services, Player, _note) = (services, player, note);
        player.Queue.Changed += Update;
        player.CurrentTrackChanged += Update;
        Update();
    }

    public PlayerViewModel Player { get; }
    private PlayQueue Queue => Player.Queue;

    /// <summary>The songs in the order they will play. When some were added, a heading stands before the others.</summary>
    public ObservableCollection<QueueItem> Items { get; } = [];

    [RelayCommand]
    private void Toggle() => IsOpen = !IsOpen;

    public void Play(QueueRow row) => Player.SkipTo(PlaceOf(row));

    [RelayCommand]
    private void Remove(QueueRow row)
    {
        int place = PlaceOf(row);
        if (place < 0) return;
        bool wasAdded = place < Queue.AddedCount;
        Queue.Remove(place);
        Selected = Rows.ElementAtOrDefault(Math.Min(place, Queue.UpcomingCount - 1)); // so that the next key press has a song to act on
        _note.Show($"Removed from the queue: {row.Track.Title}", undo: () => Queue.Restore([row.Track], place, wasAdded));
    }

    /// <summary>Takes out the songs the user added. The rest of the list plays on.</summary>
    [RelayCommand]
    private void Clear()
    {
        var removed = Queue.ClearAdded();
        if (removed.Count > 0) _note.Show(removed.Count == 1 ? "Removed 1 song from the queue" : $"Removed {removed.Count} songs from the queue", undo: () => Queue.Restore(removed, 0, wereAdded: true));
    }

    /// <summary>Moves a song by one place. Between the two groups it first changes from one to the other.</summary>
    public void MoveBy(QueueRow row, int step)
    {
        int place = PlaceOf(row), added = Queue.AddedCount;
        bool isAdded = place < added;
        if (place < 0) return;
        if (step < 0 && !isAdded && place == added && added > 0) MoveTo(row, place, asAdded: true);
        else if (step > 0 && isAdded && place == added - 1 && Queue.UpcomingCount > added) MoveTo(row, place, asAdded: false);
        else if (place + step >= 0 && place + step < Queue.UpcomingCount) MoveTo(row, place + step, isAdded);
    }

    public void MoveTo(QueueRow row, int place, bool asAdded)
    {
        if (PlaceOf(row) is not (>= 0 and var from)) return;
        Queue.Move(from, place, asAdded);
        Selected = Rows.ElementAtOrDefault(place);
    }

    private IEnumerable<QueueRow> Rows => Items.OfType<QueueRow>();

    /// <summary>Which of the upcoming songs a row is. 0 is the next one.</summary>
    private int PlaceOf(QueueRow row)
    {
        int place = 0;
        foreach (var other in Rows)
        {
            if (other == row) return place;
            place++;
        }
        return -1;
    }

    private void Update()
    {
        var songs = Player.HasTrack ? Queue.Upcoming(int.MaxValue) : [];
        int added = songs.Count == 0 ? 0 : Queue.AddedCount;

        // Rows are used again, so that covers and the selection stay where they are.
        var known = Rows.GroupBy(r => r.Track.Path).ToDictionary(g => g.Key, g => new Queue<QueueRow>(g));
        var items = songs.Select(QueueItem (t) => known.TryGetValue(t.Path, out var rows) && rows.TryDequeue(out var row) ? row : new QueueRow(t, LoadCoverAsync)).ToList();

        string from = songs.Skip(added).Select(t => t.Album).Distinct().Take(2).ToList() is [{ Length: > 0 } album] ? album : "";
        _heading.Text = from.Length > 0 ? $"Then from {from}" : "After that";
        (HasAdded, IsEmpty) = (added > 0, songs.Count == 0);
        TopHeading = songs.Count == 0 ? "" : added > 0 ? "You added" : from.Length > 0 ? $"Next from {from}" : "Next";
        if (added > 0 && added < songs.Count) items.Insert(added, _heading);
        Replace(items);
    }

    /// <summary>Changes only the part that is different, which keeps the list from jumping.</summary>
    private void Replace(List<QueueItem> items)
    {
        int start = 0, end = 0, most = Math.Min(items.Count, Items.Count);
        while (start < most && items[start] == Items[start]) start++;
        while (end < most - start && items[^(end + 1)] == Items[^(end + 1)]) end++;
        for (int i = Items.Count - end - 1; i >= start; i--) Items.RemoveAt(i);
        for (int i = start; i < items.Count - end; i++) Items.Insert(i, items[i]);
    }

    /// <summary>Tiny copies, one for all songs of an album.</summary>
    private Task<Bitmap?> LoadCoverAsync(Track track)
    {
        var key = (track.Album, Path.GetDirectoryName(track.Path) ?? "");
        if (_covers.TryGetValue(key, out var known)) return known;
        return _covers[key] = Load();

        async Task<Bitmap?> Load()
        {
            using var cover = await _services.Covers.LoadThumbnailAsync(track);
            return cover?.CreateScaledBitmap(new PixelSize(CoverWidth, Math.Max(1, CoverWidth * cover.PixelSize.Height / cover.PixelSize.Width)));
        }
    }
}
