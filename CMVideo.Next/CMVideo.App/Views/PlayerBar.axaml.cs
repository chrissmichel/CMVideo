using Avalonia.Controls;
using CMVideo.App.Skinning;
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

    private void ShowLayout(Skin? skin)
    {
        if (skin is null) return;
        string name = Layouts.ContainsKey(skin.Layout) ? skin.Layout : "Wave";
        if (name == _shown) return;
        _shown = name;
        LayoutHost.Content = Layouts[name]();
    }
}
