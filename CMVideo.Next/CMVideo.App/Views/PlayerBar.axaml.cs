using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using CMVideo.App.Controls;
using CMVideo.App.Skinning;
using CMVideo.App.ViewModels;
using CMVideo.App.Views.PlayerLayouts;

namespace CMVideo.App.Views;

/// <summary>
/// The player at the bottom. Its colors and its arrangement come from the player skin alone.
/// To add an arrangement, make a view in PlayerLayouts and list it here; a skin picks it with "layout".
/// </summary>
public sealed partial class PlayerBar : UserControl
{
    private static readonly Dictionary<string, Func<Control>> Layouts = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Wave"] = () => new WaveLayout(),
        ["Orb"] = () => new OrbLayout(),
        ["Strip"] = () => new StripLayout(),
    };

    private string? _shown;

    public PlayerBar() => InitializeComponent();

    public void UseSkins(SkinPart skins)
    {
        Resources = skins.Resources;
        skins.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(SkinPart.Current)) ShowLayout(skins.Current); };
        ShowLayout(skins.Current);
    }

    /// <summary>Shows the number over the volume for a moment, after it was changed without touching it.</summary>
    public void ShowVolume() => this.GetVisualDescendants().OfType<DragBar>().FirstOrDefault(b => b.Unit == DragUnit.Percent)?.Flash();

    /// <summary>The wheel changes the volume wherever the pointer is on the player. Shift makes the steps small.</summary>
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        double notches = e.Delta.Y != 0 ? e.Delta.Y : e.Delta.X; // with Shift some systems report the wheel as sideways
        if (e.Handled || notches == 0 || DataContext is not PlayerViewModel player) return;
        player.ChangeVolume(notches * (e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 0.01 : 0.04));
        ShowVolume();
        e.Handled = true;
    }

    private void ShowLayout(Skin? skin)
    {
        if (skin is null) return;
        string name = Layouts.ContainsKey(skin.Layout) ? skin.Layout : "Wave";
        if (name == _shown) return;
        _shown = name;
        LayoutHost.Content = Layouts[name]();
    }
}
