using CMVideo.App.Skinning;
using Xunit;

namespace CMVideo.Tests;

public class SkinTests
{
    [Theory]
    [InlineData("Library", "Album")]
    [InlineData("Player", "Album Wave")]
    public void Skins_of_a_part_define_the_same_things(string part, string reference)
    {
        var skins = Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "Skins", part), "*.json").Select(Skin.Load).ToList();
        var expected = skins.Single(s => s.Name == reference).Resources.Keys.Order();
        Assert.True(skins.Count >= 2);
        Assert.All(skins, s => Assert.Equal(expected, s.Resources.Keys.Order()));
    }

    [Fact]
    public void Editing_a_skin_updates_it_and_a_broken_edit_is_ignored()
    {
        string root = Directory.CreateTempSubdirectory("cmvideo-skin-").FullName;
        try
        {
            string file = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "Player")).FullName, "Mine.json");
            void Write(string color) => File.WriteAllText(file, $$"""{ "name": "Mine", "brushes": { "TextColor": "{{color}}" } }""");
            object? Shown(SkinPart p) => p.Current!.Resources["TextColor"].ToString();

            Write("#112233");
            var part = new SkinPart("Player", "Aero Orb", [Path.Combine(AppContext.BaseDirectory, "Skins"), root]);
            part.Select("Mine");
            object? first = Shown(part);
            Assert.True(part.Resources.TryGetResource("OrbFace", null, out _)); // left out, so taken from Aero Orb

            Write("#445566");
            part.Reload();
            object? second = Shown(part);
            Assert.NotEqual(first, second);

            File.WriteAllText(file, "{ \"name\": \"Mine\", \"brushes\": {");
            part.Reload();
            Assert.Equal(second, Shown(part));
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
