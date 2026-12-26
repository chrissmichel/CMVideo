using CMVideo.App.Playback;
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
}
