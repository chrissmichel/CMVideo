using CMVideo.Core.Library;

namespace CMVideo.Core.Playback;

public enum RepeatMode { Off, All, One }

/// <summary>
/// The list of songs being played and the rules for what comes next. It makes no sound itself,
/// which is what lets every rule here be tested.
/// </summary>
public sealed class PlayQueue(Random? random = null)
{
    /// <summary>One place in the queue. The same song can be in it more than once.</summary>
    private sealed class Item(Track track)
    {
        public Track Track => track;

        /// <summary>Put here by the user, rather than being part of the list they started.</summary>
        public bool WasAdded { get; set; }
    }

    private readonly Random _random = random ?? Random.Shared;
    private List<Item> _items = [];
    private List<Item> _order = []; // the same items in the order they will be played
    private int _position = -1;     // index into _order
    private bool _shuffle;

    public event Action? Changed;

    public IReadOnlyList<Track> Tracks { get; private set; } = [];
    public int CurrentIndex => _position < 0 ? -1 : _items.IndexOf(_order[_position]);
    public Track? Current => _position < 0 ? null : _order[_position].Track;
    public RepeatMode Repeat { get; set; }

    /// <summary>The songs after the current one, in the order they will play.</summary>
    public IReadOnlyList<Track> Upcoming(int most) => _order.Skip(_position + 1).Take(_position < 0 ? 0 : most).Select(i => i.Track).ToList();

    public int UpcomingCount => _position < 0 ? 0 : _order.Count - _position - 1;

    /// <summary>How many of the next songs the user added. They play before the rest.</summary>
    public int AddedCount => _order.Skip(_position + 1).TakeWhile(i => i.WasAdded).Count();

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
        _items = tracks.Select(t => new Item(t)).ToList();
        BuildOrder(_items.Count == 0 ? -1 : Math.Clamp(startIndex, 0, _items.Count - 1));
        ItemsChanged();
    }

    public void JumpTo(int index)
    {
        if (index < 0 || index >= _items.Count) return;
        if (_shuffle) BuildOrder(index);
        else _position = index;
        Changed?.Invoke();
    }

    /// <summary>Goes straight to one of the upcoming songs. 0 is the next one.</summary>
    public void SkipTo(int place)
    {
        if (place < 0 || place >= UpcomingCount) return;
        _position += place + 1;
        Changed?.Invoke();
    }

    /// <summary>Puts songs right after the current one.</summary>
    public void PlayNext(IEnumerable<Track> tracks) => Insert(tracks, 0, areAdded: true);

    /// <summary>Puts songs after the ones the user added before, and before the rest of the list.</summary>
    public void Append(IEnumerable<Track> tracks) => Insert(tracks, AddedCount, areAdded: true);

    /// <summary>Takes out one of the upcoming songs. 0 is the next one.</summary>
    public void Remove(int place)
    {
        if (place < 0 || place >= UpcomingCount) return;
        var item = _order[_position + 1 + place];
        _order.Remove(item);
        _items.Remove(item);
        ItemsChanged();
    }

    /// <summary>Takes out every upcoming song the user added, and returns them.</summary>
    public IReadOnlyList<Track> ClearAdded()
    {
        var added = _order.GetRange(_position + 1, AddedCount);
        if (added.Count == 0) return [];
        _order.RemoveRange(_position + 1, added.Count);
        _items = _items.Except(added).ToList();
        ItemsChanged();
        return added.Select(i => i.Track).ToList();
    }

    /// <summary>Puts songs back that were taken out, as near to their old place as there is one.</summary>
    public void Restore(IReadOnlyList<Track> tracks, int place, bool wereAdded)
    {
        if (_position < 0) return;
        Insert(tracks, wereAdded ? Math.Min(place, AddedCount) : Math.Clamp(place, AddedCount, UpcomingCount), wereAdded);
    }

    /// <summary>Moves one of the upcoming songs to another place among them, and says which group it then belongs to.</summary>
    public void Move(int from, int to, bool asAdded = false)
    {
        if (Math.Min(from, to) < 0 || Math.Max(from, to) >= UpcomingCount) return;
        int first = _position + 1;
        var item = _order[first + from];
        _order.RemoveAt(first + from);
        _order.Insert(first + to, item);
        // The added songs always come first, so only between the two groups is there a choice.
        bool before = to == 0 || _order[first + to - 1].WasAdded, after = first + to + 1 < _order.Count && _order[first + to + 1].WasAdded;
        item.WasAdded = after || (before && asAdded);
        if (!_shuffle) _items = [.. _order];
        ItemsChanged();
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

    private void Insert(IEnumerable<Track> tracks, int place, bool areAdded)
    {
        var added = tracks.Select(t => new Item(t) { WasAdded = areAdded }).ToList();
        if (added.Count == 0) return;
        if (_position < 0)
        {
            Load(added.Select(i => i.Track));
            return;
        }
        // Beside the current song in the plain list too, so they stay close to it when shuffle is turned off.
        _items.InsertRange(CurrentIndex + 1 + (_shuffle ? 0 : place), added);
        _order.InsertRange(_position + 1 + place, added);
        ItemsChanged();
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
            if (_shuffle) BuildOrder(_random.Next(_items.Count));
            else _position = 0;
        }
        else
        {
            return null; // end of the queue: stay on the last song
        }

        Changed?.Invoke();
        return Current;
    }

    private void ItemsChanged()
    {
        Tracks = _items.Select(i => i.Track).ToList();
        Changed?.Invoke();
    }

    private void BuildOrder(int current)
    {
        _order = [.. _items];
        _position = current;
        if (current < 0 || !_shuffle) return;

        var first = _order[current];
        _order.RemoveAt(current);
        for (int i = _order.Count - 1; i > 0; i--)
        {
            int j = _random.Next(i + 1);
            (_order[i], _order[j]) = (_order[j], _order[i]);
        }
        _order.Insert(0, first);
        _position = 0;
    }
}
