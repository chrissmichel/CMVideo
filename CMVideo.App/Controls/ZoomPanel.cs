using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace CMVideo.App.Controls;

/// <summary>
/// Makes its content larger or smaller and glides to each new size. The content is laid out
/// again at every step, not just stretched, so text stays sharp and pages rearrange to fit.
/// </summary>
public sealed class ZoomPanel : LayoutTransformControl
{
    public static readonly StyledProperty<double> TargetProperty = AvaloniaProperty.Register<ZoomPanel, double>(nameof(Target), 1);

    private const double Speed = 13; // higher settles sooner

    private readonly ScaleTransform _scale = new(1, 1);
    private TimeSpan? _lastFrame;
    private bool _running;

    public ZoomPanel() => LayoutTransform = _scale;

    /// <summary>The size to reach. It may change at any moment, even in the middle of a glide.</summary>
    public double Target { get => GetValue(TargetProperty); set => SetValue(TargetProperty, value); }

    /// <summary>The size on screen right now.</summary>
    public double Current => _scale.ScaleX;

    /// <summary>Raised before each step, while the old layout is still in place.</summary>
    public event Action? Stepping;
    /// <summary>Raised after each step, when the new layout is ready but not yet drawn.</summary>
    public event Action? Stepped;
    /// <summary>The glide has ended.</summary>
    public event Action? Settled;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != TargetProperty || _running) return;
        if (TopLevel.GetTopLevel(this) is null || !IsEffectivelyVisible)
        {
            _scale.ScaleX = _scale.ScaleY = Target; // nobody is watching: no need to glide
            Stepped?.Invoke();
            Settled?.Invoke();
            return;
        }
        _running = true;
        _lastFrame = null;
        RequestFrame();
    }

    private void RequestFrame()
    {
        if (TopLevel.GetTopLevel(this) is { } top) top.RequestAnimationFrame(Step);
        else _running = false;
    }

    private void Step(TimeSpan now)
    {
        double seconds = _lastFrame is { } last ? Math.Clamp((now - last).TotalSeconds, 0.001, 0.05) : 1 / 60.0;
        _lastFrame = now;

        // Cover a fixed share of the remaining distance each moment: quick to respond, soft to
        // arrive. Using ratios makes zooming in and out feel equally fast.
        double next = Current * Math.Pow(Target / Current, 1 - Math.Exp(-seconds * Speed));
        bool arrived = Math.Abs(next / Target - 1) < 0.0015;

        Stepping?.Invoke();
        _scale.ScaleX = _scale.ScaleY = arrived ? Target : next;
        UpdateLayout();
        Stepped?.Invoke();

        if (arrived)
        {
            _running = false;
            Settled?.Invoke();
        }
        else
        {
            RequestFrame();
        }
    }
}
