using CMVideo.App.Services;
using CMVideo.Core.Library;
using CMVideo.Core.Lyrics;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CMVideo.App.ViewModels;

public sealed partial class LyricRow(LyricLine line) : ObservableObject
{
    [ObservableProperty] private bool _isCurrent;

    public string Text => line.Text;
    public TimeSpan? Time => line.Time;
    public bool CanJump => Time is not null && Text.Length > 0;
}

/// <summary>
/// The words of the song that is playing. They are only looked for while the lyrics are open:
/// a song whose lyrics nobody opens is never sent anywhere.
/// </summary>
public sealed partial class LyricsViewModel : ObservableObject
{
    private readonly AppServices _services;
    private readonly PlayerViewModel _player;
    private CancellationTokenSource _search = new();
    private SongLyrics? _lyrics;
    private Track? _shown;

    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private IReadOnlyList<LyricRow> _lines = [];
    [ObservableProperty] private bool _isTimed;
    [ObservableProperty] private bool _isPlain;
    [ObservableProperty] private string? _note;
    [ObservableProperty] private int _currentLine = -1;

    public LyricsViewModel(AppServices services, PlayerViewModel player)
    {
        (_services, _player) = (services, player);
        player.CurrentTrackChanged += () => _ = ShowAsync();
        player.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(player.PositionSeconds) or nameof(player.PreviewSeconds) or nameof(player.IsSeeking)) ShowPosition();
        };
    }

    /// <summary>Whether the user is dragging through the song, which the lines should follow closely.</summary>
    public bool IsBeingDragged => _player.IsSeeking;

    partial void OnIsOpenChanged(bool value) => _ = ShowAsync();

    /// <summary>Looks again, after the setting for it changed.</summary>
    public void Refresh()
    {
        _shown = null;
        _ = ShowAsync();
    }

    /// <summary>Follows the song, or the user dragging through it.</summary>
    private void ShowPosition()
    {
        if (!IsTimed || _lyrics is null) return;
        double seconds = _player.IsSeeking ? _player.PreviewSeconds : _player.PositionSeconds;
        int line = _lyrics.LineAt(TimeSpan.FromSeconds(seconds + 0.15)); // singing starts a moment before we notice
        if (line == CurrentLine) return;
        if (CurrentLine >= 0 && CurrentLine < Lines.Count) Lines[CurrentLine].IsCurrent = false;
        if (line >= 0) Lines[line].IsCurrent = true;
        CurrentLine = line;
    }

    public void JumpTo(LyricRow row)
    {
        if (row is { CanJump: true, Time: { } time }) _player.SeekToCommand.Execute(time.TotalSeconds);
    }

    private async Task ShowAsync()
    {
        var track = _player.CurrentTrack;
        if (!IsOpen || track == _shown) return;
        _search.Cancel();
        _search = new CancellationTokenSource();
        var cancel = _search.Token;
        Show(null, track is null ? "Play a song to see its lyrics here." : null);
        _shown = track;
        if (track is null) return;

        bool online = _services.Settings.LookUpLyrics;
        var search = Task.Run(() => _services.Lyrics.FindAsync(track, online, cancel), cancel);
        try
        {
            if (await Task.WhenAny(search, Task.Delay(300, cancel)) != search && !cancel.IsCancellationRequested) Note = "Looking for the lyrics...";
            var answer = await search;
            if (cancel.IsCancellationRequested) return;
            if (answer.WasUnreachable) _shown = null; // try again the next time they are opened
            Show(answer.Lyrics, answer switch
            {
                { Lyrics.IsTimed: true } => $"From {answer.Lyrics.Source}. Choose a line to jump to it.",
                { Lyrics: not null } => $"From {answer.Lyrics.Source}. These lyrics have no timing, so they do not follow the song.",
                { WasUnreachable: true } => "Couldn't reach the lyrics services.",
                _ when !online => "No lyrics are saved with this song, and looking them up is turned off in Settings.",
                _ => "No lyrics were found for this song. If you have them, put an .lrc file with the same name next to the song."
            });
        }
        catch (OperationCanceledException)
        {
            // Another song started, or the lyrics were closed.
        }
    }

    private void Show(SongLyrics? lyrics, string? note)
    {
        _lyrics = lyrics;
        CurrentLine = -1;
        Lines = lyrics?.Lines.Select(l => new LyricRow(l)).ToList() ?? [];
        (IsTimed, IsPlain, Note) = (lyrics?.IsTimed == true, lyrics?.IsTimed == false, note);
        ShowPosition();
    }
}
