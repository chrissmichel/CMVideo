using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CMVideo.App.Playback;

public sealed record LoopRange(TimeSpan Start, TimeSpan End);

/// <summary>
/// The part of a song that plays over and over, between two points the user sets. Setting the
/// second point starts it. This only keeps the points; the players do the jumping.
/// </summary>
public sealed partial class SongLoop(Func<double> position) : ObservableObject
{
    /// <summary>In seconds. Anything closer together is a double click, not a loop.</summary>
    public const double Shortest = 0.5;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsSet), nameof(IsWaiting), nameof(Tip))] private double? _start;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsOn), nameof(IsWaiting), nameof(Tip))] private double? _end;

    /// <summary>Raised after the points changed, with the place to play from if it should change too.</summary>
    public event Action<double?>? Changed;

    /// <summary>Raised when the second point has just been set.</summary>
    public event Action? Started;

    public bool IsSet => Start is not null;
    public bool IsWaiting => Start is not null && End is null;
    public bool IsOn => End is not null;
    public LoopRange? Range => Start is { } start && End is { } end ? new(TimeSpan.FromSeconds(start), TimeSpan.FromSeconds(end)) : null;
    public string Tip => IsOn ? "Stop looping this part" : IsWaiting ? "Set the end of the loop" : "Loop a part: set where it starts, then where it ends";

    /// <summary>One button for everything: the first point, the second point, and off again.</summary>
    [RelayCommand]
    private void Press()
    {
        if (IsOn) Clear();
        else if (IsWaiting) SetEnd(position());
        else SetStart(position());
    }

    public void SetStart(double seconds)
    {
        if (End - seconds < Shortest) End = null; // past the old end: a new loop begins here
        Start = seconds;
        Changed?.Invoke(IsOn ? seconds : null);
    }

    /// <summary>The points may be set in either order: the earlier one is where the loop starts.</summary>
    public void SetEnd(double seconds)
    {
        if (Start is not { } first || Math.Abs(seconds - first) < Shortest) return;
        (Start, End) = (Math.Min(first, seconds), Math.Max(first, seconds));
        Changed?.Invoke(Start);
        Started?.Invoke();
    }

    /// <summary>Moves the second point of a loop that is already playing, which plays on.</summary>
    public void MoveEnd(double seconds)
    {
        if (!IsOn || seconds - Start < Shortest) return;
        End = seconds;
        Changed?.Invoke(null);
    }

    public void Clear()
    {
        if (!IsSet) return;
        (Start, End) = (null, null);
        Changed?.Invoke(null);
    }
}
