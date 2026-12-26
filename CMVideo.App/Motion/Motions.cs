using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media;

namespace CMVideo.App.Motion;

/// <summary>The app's few curves and entrances, in one place so everything moves alike.</summary>
public static class Motions
{
    /// <summary>For things that appear, leave or answer the user: quick to start, soft to land.</summary>
    public static readonly Easing Out = new SplineEasing(0.23, 1, 0.32, 1);
    /// <summary>For things that change shape or place while staying in sight.</summary>
    public static readonly Easing InOut = new SplineEasing(0.77, 0, 0.175, 1);
    /// <summary>For the cover, which travels far.</summary>
    public static readonly Easing Travel = new SplineEasing(0.32, 0.72, 0, 1);
    /// <summary>For colors.</summary>
    public static readonly Easing Fade = new SplineEasing(0.25, 0.1, 0.25, 1);

    private static readonly ConditionalWeakTable<Control, Tween> Entrances = [];

    /// <summary>The user's choice in Settings.</summary>
    public static bool PreferCalm { get; set; }

    /// <summary>Whether to leave out movement and keep only fades: chosen here, or in Windows for every app.</summary>
    public static bool IsCalm => PreferCalm || !WindowsAnimates();

    /// <summary>Fades a control in, optionally rising a little. Starting again before the end is fine.</summary>
    public static void Show(Control control, double milliseconds, double rise = 0, double delay = 0)
    {
        if (IsCalm) (rise, delay) = (0, 0);
        void Step(double t)
        {
            control.Opacity = t;
            control.RenderTransform = rise > 0 && t < 1 ? new TranslateTransform(0, rise * (1 - t)) : null;
        }
        if (Entrances.TryGetValue(control, out var running)) running.Stop();
        var tween = new Tween(control, Step);
        Entrances.AddOrUpdate(control, tween);
        Step(0);
        tween.Start(milliseconds, Out, delay);
    }

    private static bool WindowsAnimates()
    {
        const uint getClientAreaAnimation = 0x1042;
        return !SystemParametersInfo(getClientAreaAnimation, 0, out int on, 0) || on != 0;
    }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    private static extern bool SystemParametersInfo(uint action, uint size, out int value, uint flags);
}
