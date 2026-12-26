using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CMVideo.App.Controls;
using CMVideo.App.Playback;
using CMVideo.App.Services;
using CMVideo.App.ViewModels;
using NAudio.Wave;
using Xunit;

namespace CMVideo.Tests;

public class LoopTests
{
    private static LoopRange Range(double start, double end) => new(TimeSpan.FromSeconds(start), TimeSpan.FromSeconds(end));

    [Fact]
    public void Points_are_set_with_one_button_in_either_order()
    {
        double now = 20;
        double? jumpedTo = null;
        var loop = new SongLoop(() => now);
        loop.Changed += from => jumpedTo = from;

        loop.PressCommand.Execute(null);
        Assert.Equal((20.0, null, true, false), (loop.Start, loop.End, loop.IsWaiting, loop.IsOn));
        Assert.Null(jumpedTo); // the first point only marks the place

        now = 20.2;
        loop.PressCommand.Execute(null);
        Assert.True(loop.IsWaiting); // a double click is no loop

        now = 12;
        loop.PressCommand.Execute(null);
        Assert.Equal((12.0, 20.0, 12.0), (loop.Start, loop.End, jumpedTo));

        loop.PressCommand.Execute(null);
        Assert.False(loop.IsSet);
        Assert.Null(loop.Range);
    }

    [Fact]
    public void The_sound_turns_back_at_the_very_sample()
    {
        string path = Path.Combine(Path.GetTempPath(), $"cmvideo-loop-{Guid.NewGuid():N}.wav");
        try
        {
            const int rate = 44100;
            using (var writer = new WaveFileWriter(path, WaveFormat.CreateIeeeFloatWaveFormat(rate, 2)))
                for (int i = 0; i < 3 * rate; i++)
                {
                    writer.WriteSample(i / (4f * rate)); // every moment of the song has its own value
                    writer.WriteSample(-i / (4f * rate));
                }

            using var source = new SongSource(path, new SpectrumAnalyzer()) { Loop = Range(1, 1.6) };
            source.Seek(TimeSpan.FromSeconds(0.9));
            var heard = new List<int>();
            var buffer = new float[2 * 1000]; // does not fit evenly into the loop
            while (heard.Count < 3 * rate)
            {
                Assert.Equal(buffer.Length, source.Read(buffer));
                for (int i = 0; i < buffer.Length; i += 2) heard.Add((int)Math.Round(buffer[i] * 4 * rate));
            }

            int length = (int)(0.6 * rate), fade = (int)(0.005 * rate) + 2, first = (int)(0.1 * rate);
            for (int i = 0; i < heard.Count; i++)
            {
                int at = i < first ? (int)(0.9 * rate) + i : rate + (i - first) % length;
                int fromTurn = Math.Min((i - first + length) % length, length - 1 - (i - first + length) % length);
                if (i >= first && fromTurn <= fade) Assert.True(heard[i] <= at + 2); // softened, so that it doesn't click
                else Assert.InRange(heard[i], at - 2, at + 2);
            }
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void A_loop_to_the_end_never_ends()
    {
        string path = Path.Combine(Path.GetTempPath(), $"cmvideo-loop-{Guid.NewGuid():N}.wav");
        try
        {
            TestAudio.WriteWav(path, 1);
            using var source = new SongSource(path, new SpectrumAnalyzer()) { Loop = Range(0.4, 5) }; // the tag may claim it is longer
            var buffer = new float[4096];
            for (int i = 0; i < 100; i++) Assert.Equal(buffer.Length, source.Read(buffer));
            source.Loop = null;
            int rest = 0;
            while (source.Read(buffer) > 0) rest++;
            Assert.InRange(rest, 0, 60);
        }
        finally { File.Delete(path); }
    }

    private static async Task Play(TestWindow w)
    {
        w.Main.Library.Play(w.Main.Library.Albums[0].Tracks[0]); // three seconds long
        await w.Until(() => w.Main.Player.PositionSeconds > 0, "the song plays");
    }

    [Fact]
    public Task The_second_point_starts_the_loop_and_another_song_ends_it() => TestWindow.Run(async w =>
    {
        var player = w.Main.Player;
        await Play(w);
        player.SeekToCommand.Execute(0.8);
        await w.Settle(4);
        w.Window.KeyPressQwerty(PhysicalKey.L, RawInputModifiers.Control);
        double start = Assert.NotNull(player.Loop.Start);
        Assert.InRange(start, 0.7, 1.4);

        await w.Until(() => player.PositionSeconds > start + 0.6, "the song reaches the second point");
        w.Click(w.Middle(w.Named<Button>("LoopPart")));
        Assert.True(player.Loop.IsOn);
        Assert.InRange(player.PositionSeconds, start - 0.001, start + 0.3); // back at the first point at once

        double end = player.Loop.End!.Value, last = 0;
        int turns = 0;
        for (int i = 0; i < 70; i++)
        {
            await w.Settle(1);
            Assert.InRange(player.PositionSeconds, start - 0.05, end + 0.05);
            if (player.PositionSeconds < last - 0.2) turns++;
            last = player.PositionSeconds;
        }
        Assert.True(turns >= 2, $"It turned {turns} times.");
        Assert.True(player.IsPlaying);
        w.Screenshot("loop");

        player.SeekToCommand.Execute(end + 0.3);
        Assert.InRange(player.PositionSeconds, start - 0.001, start + 0.3);

        player.NextCommand.Execute(null);
        Assert.False(player.Loop.IsSet);
        await w.Until(() => player.PositionSeconds > end, "the next song plays past the old loop");
    });

    [Fact]
    public Task Setting_the_end_while_paused_starts_playing() => TestWindow.Run(async w =>
    {
        var player = w.Main.Player;
        await Play(w);
        player.PlayPauseCommand.Execute(null);
        player.Loop.SetStart(1);
        player.Loop.SetEnd(2);
        Assert.True(player.IsPlaying);
        Assert.InRange(player.PositionSeconds, 0.999, 1.3);
        player.PlayPauseCommand.Execute(null);
        player.Loop.MoveEnd(2.5);
        Assert.False(player.IsPlaying); // moving a point leaves it paused
    });

    [Fact]
    public Task Marks_can_be_dragged_and_a_click_on_one_still_seeks() => TestWindow.Run(async w =>
    {
        var player = w.Main.Player;
        await Play(w);
        player.PlayPauseCommand.Execute(null);
        var (loop, graph) = (player.Loop, w.Named<SongGraph>("Graph"));
        loop.SetStart(1);
        loop.SetEnd(2);
        player.PlayPauseCommand.Execute(null);
        await w.Settle(4);
        Point At(double seconds) => graph.TranslatePoint(new Point(graph.Bounds.Width * seconds / graph.Maximum, 20), w.Window)!.Value;

        w.Window.MouseMove(At(2));
        Assert.Equal("SizeWestEast", graph.Cursor?.ToString());
        w.Window.MouseDown(At(2), MouseButton.Left);
        w.Window.MouseMove(At(2.5));
        await w.Settle(10);
        Assert.Equal("0:02", w.Window.GetVisualDescendants().OfType<DragNumber>().Single().Text);
        Assert.Equal(2, loop.End); // only when it is let go
        w.Window.MouseUp(At(2.5), MouseButton.Left);
        Assert.Equal(2.5, loop.End!.Value, 2);

        w.Window.MouseDown(At(1), MouseButton.Left);
        w.Window.MouseMove(At(2.9)); // can't pass the end
        w.Window.MouseUp(At(2.9), MouseButton.Left);
        Assert.Equal(2, loop.Start!.Value, 2);
        Assert.Equal(2, player.PositionSeconds, 2);

        w.Window.MouseMove(At(0.5));
        Assert.Equal("Hand", graph.Cursor?.ToString());
        w.Click(At(0.5));
        Assert.Equal(0.5, player.PositionSeconds, 2);
        w.Click(At(2));
        Assert.Equal((2.0, 2.0), (Math.Round(loop.Start!.Value, 2), Math.Round(player.PositionSeconds, 2)));
    });

    [Fact]
    public Task The_menu_on_the_track_sets_points_where_it_was_clicked() => TestWindow.Run(async w =>
    {
        await Play(w);
        var graph = w.Named<SongGraph>("Graph");
        async Task Choose(double seconds, string start)
        {
            var at = graph.TranslatePoint(new Point(graph.Bounds.Width * seconds / graph.Maximum, 20), w.Window)!.Value;
            w.Window.MouseDown(at, MouseButton.Right);
            w.Window.MouseUp(at, MouseButton.Right);
            await w.Settle(4);
            var item = w.Window.Menus.Current!.ItemsSource!.OfType<MenuItem>().First(i => ((string)i.Header!).StartsWith(start));
            item.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            w.Window.Menus.Current!.Close();
            await w.Settle(2);
        }
        await Choose(1, "Start a loop at 0:01");
        await Choose(2, "End the loop at 0:0");
        Assert.Equal((1.0, 2.0), (Math.Round(w.Main.Player.Loop.Start!.Value, 1), Math.Round(w.Main.Player.Loop.End!.Value, 1)));
        await Choose(1.5, "Stop looping");
        Assert.False(w.Main.Player.Loop.IsSet);
    });

    [Theory]
    [InlineData("Aero", "Orb")]
    [InlineData("Midnight", "Strip")]
    public Task Every_player_has_the_button(string library, string player) => TestWindow.Run(async w =>
    {
        w.UseSkins(library, w.Services.Skins.Player.Skins.First(s => s.Layout == player).Name);
        await Play(w);
        w.Main.Player.Loop.SetStart(1);
        w.Main.Player.Loop.SetEnd(2);
        await w.Settle(6);
        w.Screenshot($"loop-{player}");
        w.Click(w.Middle(w.Named<Button>("LoopPart")));
        Assert.False(w.Main.Player.Loop.IsSet);
    });
}
