using CMVideo.Core.Library;

namespace CMVideo.Core.Playback;

public enum RepeatMode { Off, All, One }

/// <summary>
/// The list of songs being played and the rules for what comes next. It makes no sound itself,
/// which is what lets every rule here be tested.
/// </summary>
public sealed class PlayQueue(Random? random = null)
{
    private readonly Random _random = random ?? Random.Shared;
    private List<Track> _tracks = [];
    private List<int> _order = []; // positions in _tracks, in the order they will be played
    private int _position = -1;    // index into _order
    private bool _shuffle;

    public event Action? Changed;

    public IReadOnlyList<Track> Tracks => _tracks;
    public int CurrentIndex => _position < 0 ? -1 : _order[_position];
    public Track? Current => _position < 0 ? null : _tracks[CurrentIndex];
    public RepeatMode Repeat { get; set; }

    /// <summary>The songs after the current one, in the order they will play.</summary>
    public IReadOnlyList<Track> Upcoming(int most) =>
        _position < 0 ? [] : _order.Skip(_position + 1).Take(most).Select(i => _tracks[i]).ToList();

    public bool Shuffle
    {
        get => _shuffle;
        set
        {
            if (_shuffle == value) return;
            _shuffle = value;
            BuildOrder(CurrentIndex);
            Changed?.Invoke();
        }
    }

    public void Load(IEnumerable<Track> tracks, int startIndex = 0)
    {
        _tracks = tracks.ToList();
        BuildOrder(_tracks.Count == 0 ? -1 : Math.Clamp(startIndex, 0, _tracks.Count - 1));
        Changed?.Invoke();
    }

    public void JumpTo(int index)
    {
        if (index < 0 || index >= _tracks.Count) return;
        if (_shuffle) BuildOrder(index);
        else _position = index;
        Changed?.Invoke();
    }

    /// <summary>The user pressed Next: always moves on, even when repeating one song.</summary>
    public Track? Next() => Advance();

    /// <summary>A song finished by itself: repeat-one plays it again.</summary>
    public Track? TrackEnded() => Repeat == RepeatMode.One ? Current : Advance();

    public Track? Previous()
    {
        if (_position < 0) return null;
        if (_position > 0) _position--;
        else if (Repeat == RepeatMode.All) _position = _order.Count - 1;
        Changed?.Invoke();
        return Current;
    }

    private Track? Advance()
    {
        if (_position < 0) return null;
        if (_position + 1 < _order.Count)
        {
            _position++;
        }
        else if (Repeat == RepeatMode.All)
        {
            // A new shuffled lap gets a new order.
            if (_shuffle) BuildOrder(_random.Next(_tracks.Count));
            else _position = 0;
        }
        else
        {
            return null; // end of the queue: stay on the last song
        }

        Changed?.Invoke();
        return Current;
    }

    private void BuildOrder(int current)
    {
        _order = Enumerable.Range(0, _tracks.Count).ToList();
        if (current < 0)
        {
            _position = -1;
            return;
        }

        if (!_shuffle)
        {
            _position = current;
            return;
        }

        _order.RemoveAt(current);
        for (int i = _order.Count - 1; i > 0; i--)
        {
            int j = _random.Next(i + 1);
            (_order[i], _order[j]) = (_order[j], _order[i]);
        }
        _order.Insert(0, current);
        _position = 0;
    }
}
