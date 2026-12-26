using Avalonia;
using Avalonia.Animation.Easings;
using Avalonia.Controls;

namespace CMVideo.App.Motion;

/// <summary>
/// Calls a function with a value going from 0 to 1, once per screen refresh. Starting again
/// replaces the run before it, so the caller only has to remember where things stand now.
/// In a hidden window nothing is drawn, so there it goes straight to the end.
/// </summary>
public sealed class Tween(Func<TopLevel?> window, Action<double> step)
{
    private int _run;

    public Tween(Visual owner, Action<double> step) : this(() => TopLevel.GetTopLevel(owner), step) { }

    public bool IsRunning { get; private set; }

    public void Start(double milliseconds, Easing easing, double delay = 0, Action? done = null)
    {
        int run = ++_run;
        if (window() is not { IsVisible: true } top || milliseconds <= 0)
        {
            Finish();
            return;
        }

        IsRunning = true;
        TimeSpan? began = null;
        top.RequestAnimationFrame(Frame);

        void Frame(TimeSpan now)
        {
            if (run != _run) return;
            began ??= now;
            double t = ((now - began.Value).TotalMilliseconds - delay) / milliseconds;
            if (t >= 1)
            {
                Finish();
                return;
            }
            if (t > 0) step(easing.Ease(t));
            top.RequestAnimationFrame(Frame);
        }

        void Finish()
        {
            IsRunning = false;
            step(1);
            done?.Invoke();
        }
    }

    /// <summary>Stops where it is.</summary>
    public void Stop()
    {
        _run++;
        IsRunning = false;
    }
}
