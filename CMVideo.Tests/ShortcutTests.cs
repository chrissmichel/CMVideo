using Avalonia.Input;
using CMVideo.App.Services;
using Xunit;

namespace CMVideo.Tests;

public class ShortcutTests
{
    [Fact]
    public void Every_action_is_listed_once_and_no_two_start_with_the_same_keys()
    {
        Assert.Equal(Enum.GetValues<KeyAction>().Order(), Shortcuts.All.Select(a => a.Action).Order());
        var keys = Shortcuts.All.Where(a => a.Keys.Length > 0).ToList();
        Assert.Equal(keys.Count, keys.Select(a => KeyGesture.Parse(a.Keys)).Distinct().Count());
    }

    [Fact]
    public void Changed_keys_survive_a_restart_and_the_rest_is_not_saved()
    {
        string path = Path.Combine(Directory.CreateTempSubdirectory("cmvideo-keys-").FullName, "settings.json");
        var settings = new AppSettings();
        var keys = new Shortcuts(settings);
        Assert.Equal(KeyAction.PlayNext, keys.Set(KeyAction.AddToQueue, new KeyGesture(Key.N, KeyModifiers.Alt)));
        keys.Set(KeyAction.Mute, new KeyGesture(Key.OemComma, KeyModifiers.Control | KeyModifiers.Shift));
        Assert.Equal(3, settings.Shortcuts.Count);
        settings.Save(path);

        var again = new Shortcuts(AppSettings.Load(path));
        Assert.Equal(KeyAction.AddToQueue, again.Find(Key.N, KeyModifiers.Alt));
        Assert.Null(again[KeyAction.PlayNext]);
        Assert.Equal(KeyAction.Mute, again.Find(Key.OemComma, KeyModifiers.Control | KeyModifiers.Shift));
        Assert.Equal(KeyAction.PlayPause, again.Find(Key.Space, KeyModifiers.None));
        again.Reset();
        Assert.Equal(KeyAction.PlayNext, again.Find(Key.N, KeyModifiers.Alt));
    }

    [Fact]
    public void Keys_that_make_no_sense_in_the_file_mean_none()
    {
        var keys = new Shortcuts(new AppSettings { Shortcuts = { ["Mute"] = "Ctrl+Nonsense", ["NoSuchAction"] = "Q" } });
        Assert.Null(keys[KeyAction.Mute]);
        Assert.NotNull(keys[KeyAction.Search]);
    }

    [Theory]
    [InlineData(Key.Q, KeyModifiers.None, false)]
    [InlineData(Key.Q, KeyModifiers.Shift, false)]
    [InlineData(Key.C, KeyModifiers.Control, false)]
    [InlineData(Key.Q, KeyModifiers.Control | KeyModifiers.Alt, false)] // AltGr
    [InlineData(Key.Q, KeyModifiers.Alt, true)]
    [InlineData(Key.F, KeyModifiers.Control, true)]
    [InlineData(Key.F11, KeyModifiers.None, true)]
    public void Typing_is_never_interrupted(Key key, KeyModifiers modifiers, bool works) => Assert.Equal(works, Shortcuts.WorksWhileTyping(key, modifiers));
}
