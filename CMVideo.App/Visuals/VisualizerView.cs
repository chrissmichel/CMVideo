using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using CMVideo.App.Playback;
using SkiaSharp;

namespace CMVideo.App.Visuals;

/// <summary>Draws an Effect in time with the music. Uses no power while it is hidden.</summary>
public sealed class VisualizerView : Control
{
    public static readonly StyledProperty<Effect?> EffectProgramProperty =
        AvaloniaProperty.Register<VisualizerView, Effect?>(nameof(EffectProgram));
    public static readonly StyledProperty<SpectrumAnalyzer?> SpectrumProperty =
        AvaloniaProperty.Register<VisualizerView, SpectrumAnalyzer?>(nameof(Spectrum));
    public static readonly StyledProperty<IBrush?> AccentProperty =
        AvaloniaProperty.Register<VisualizerView, IBrush?>(nameof(Accent));

    private TimeSpan? _lastFrame;
    private double _time;
    private bool _frameRequested;

    static VisualizerView() => AffectsRender<VisualizerView>(EffectProgramProperty, AccentProperty);

    public Effect? EffectProgram { get => GetValue(EffectProgramProperty); set => SetValue(EffectProgramProperty, value); }
    public SpectrumAnalyzer? Spectrum { get => GetValue(SpectrumProperty); set => SetValue(SpectrumProperty, value); }
    public IBrush? Accent { get => GetValue(AccentProperty); set => SetValue(AccentProperty, value); }

    /// <summary>Frames drawn so far, for measuring smoothness.</summary>
    public int FramesDrawn { get; private set; }

    public override void Render(DrawingContext context)
    {
        if (EffectProgram is not { } effect || Spectrum is not { } spectrum || Bounds.Width < 1 || Bounds.Height < 1)
            return;

        var levels = new byte[SpectrumAnalyzer.BandCount * 2];
        for (int i = 0; i < SpectrumAnalyzer.BandCount; i++)
        {
            levels[i] = (byte)(spectrum.Bands[i] * 255);
            levels[i + SpectrumAnalyzer.BandCount] = (byte)(spectrum.Peaks[i] * 255);
        }
        var accent = (Accent as ISolidColorBrush)?.Color ?? Colors.DeepSkyBlue;
        context.Custom(new DrawEffect(new Rect(Bounds.Size), effect, levels, (float)_time,
            spectrum.Bass, spectrum.Middle, spectrum.Treble, accent));

        FramesDrawn++;
        RequestFrame(); // Render only runs while visible, so the loop stops by itself when hidden.
    }

    private void RequestFrame()
    {
        if (_frameRequested || TopLevel.GetTopLevel(this) is not { } top) return;
        _frameRequested = true;
        top.RequestAnimationFrame(now =>
        {
            _frameRequested = false;
            double seconds = _lastFrame is { } last ? Math.Clamp((now - last).TotalSeconds, 0, 0.1) : 0.016;
            _lastFrame = now;
            _time += seconds;
            Spectrum?.Update(seconds);
            InvalidateVisual();
        });
    }

    private sealed class DrawEffect(Rect bounds, Effect effect, byte[] levels, float time,
        float bass, float middle, float treble, Color accent) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public bool HitTest(Point p) => bounds.Contains(p);
        public bool Equals(ICustomDrawOperation? other) => false;
        public void Dispose() { }

        public void Render(ImmediateDrawingContext context)
        {
            if (context.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } skia) return;
            using var lease = skia.Lease();

            using var image = SKImage.FromPixelCopy(new SKImageInfo(SpectrumAnalyzer.BandCount, 2, SKColorType.Gray8, SKAlphaType.Opaque), levels);
            using var spectrum = image.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, new SKSamplingOptions(SKFilterMode.Linear));

            var uniforms = new SKRuntimeEffectUniforms(effect.Program);
            void Set(string name, SKRuntimeEffectUniform value) { if (uniforms.Contains(name)) uniforms[name] = value; }
            Set("size", new[] { (float)bounds.Width, (float)bounds.Height });
            Set("time", time);
            Set("bass", bass);
            Set("middle", middle);
            Set("treble", treble);
            Set("accent", new[] { accent.R / 255f, accent.G / 255f, accent.B / 255f });
            var children = new SKRuntimeEffectChildren(effect.Program) { ["spectrum"] = spectrum };

            using var shader = effect.Program.ToShader(uniforms, children);
            using var paint = new SKPaint { Shader = shader };
            lease.SkCanvas.DrawRect(0, 0, (float)bounds.Width, (float)bounds.Height, paint);
        }
    }
}
