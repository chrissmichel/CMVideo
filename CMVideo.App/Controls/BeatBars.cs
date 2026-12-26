using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CMVideo.App.Playback;

namespace CMVideo.App.Controls;

/// <summary>Three small bars that move with the low, middle and high sounds of the song that is playing.</summary>
public sealed class BeatBars : Control
{
    public static readonly StyledProperty<SpectrumAnalyzer?> SpectrumProperty = AvaloniaProperty.Register<BeatBars, SpectrumAnalyzer?>(nameof(Spectrum));
    public static readonly StyledProperty<bool> IsPlayingProperty = AvaloniaProperty.Register<BeatBars, bool>(nameof(IsPlaying));
    public static readonly StyledProperty<IBrush?> FillProperty = AvaloniaProperty.Register<BeatBars, IBrush?>(nameof(Fill));
    private const double Bar = 3, Gap = 2, Tall = 14, FrameTime = 1 / 30.0;

    private static readonly double[] Resting = [0.45, 0.85, 0.6];
    private readonly double[] _heights = [.. Resting];
    // Not the screen's own rhythm: following a 180 Hz monitor would cost far more than three small bars are worth.
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromSeconds(FrameTime) };

    public BeatBars() => _timer.Tick += (_, _) => Move();

    static BeatBars() => AffectsRender<BeatBars>(SpectrumProperty, IsPlayingProperty, FillProperty);

    public SpectrumAnalyzer? Spectrum { get => GetValue(SpectrumProperty); set => SetValue(SpectrumProperty, value); }
    public bool IsPlaying { get => GetValue(IsPlayingProperty); set => SetValue(IsPlayingProperty, value); }
    public IBrush? Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }

    protected override Size MeasureOverride(Size available) => new(3 * Bar + 2 * Gap, Tall);

    public override void Render(DrawingContext context)
    {
        for (int i = 0; i < 3; i++)
            context.FillRectangle(Fill ?? Brushes.Black, new Rect(i * (Bar + Gap), Tall * (1 - _heights[i]), Bar, Tall * _heights[i]));
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsPlayingProperty || change.Property == IsVisibleProperty) StartOrStop();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        StartOrStop();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _timer.Stop();
    }

    private void StartOrStop() => _timer.IsEnabled = IsPlaying && IsVisible && this.IsAttachedToVisualTree();

    private void Move()
    {
        if (Motion.Motions.IsCalm || !IsEffectivelyVisible || Spectrum is not { } spectrum) return; // the page may be hidden for now
        spectrum.Update(FrameTime);
        (_heights[0], _heights[1], _heights[2]) = (Height(spectrum.Bass), Height(spectrum.Middle), Height(spectrum.Treble));
        InvalidateVisual();

        static double Height(float level) => 0.15 + 0.85 * Math.Clamp(level * 1.25, 0, 1);
    }
}
