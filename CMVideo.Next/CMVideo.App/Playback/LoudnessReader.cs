using NAudio.Wave;

namespace CMVideo.App.Playback;

/// <summary>Reads a whole song and notes how loud it is along the way, for drawing its graph.</summary>
public static class LoudnessReader
{
    /// <summary>How many levels describe a song. Always the same, so one song's graph can turn into another's.</summary>
    public const int Count = 120;
    private const int Fine = Count * 2;

    /// <summary>Levels from 0 to 255, where 255 is the loudest moment of this song.</summary>
    public static byte[] Read(string path, CancellationToken cancel)
    {
        using var reader = new AudioFileReader(path);
        int channels = reader.WaveFormat.Channels, rate = reader.WaveFormat.SampleRate;
        long total = Math.Max(1, (long)(reader.TotalTime.TotalSeconds * rate));
        var energy = new double[Fine];
        var counted = new long[Fine];
        var buffer = new float[rate / 2 * channels];

        long position = 0;
        int read;
        while ((read = reader.Read(buffer.AsSpan())) > 0)
        {
            cancel.ThrowIfCancellationRequested();
            for (int i = 0; i + channels <= read; i += channels, position++)
            {
                float mono = 0;
                for (int c = 0; c < channels; c++) mono += buffer[i + c];
                mono /= channels;
                int part = (int)Math.Min(Fine - 1, position * Fine / total);
                energy[part] += mono * mono;
                counted[part]++;
            }
        }

        double Level(int part) => Math.Sqrt(energy[part] / Math.Max(1, counted[part]));
        var levels = Enumerable.Range(0, Count).Select(i => (Level(2 * i) + Level(2 * i + 1)) / 2).ToArray();
        double loudest = Math.Max(1e-6, levels.Max());
        return levels.Select(l => (byte)Math.Round(255 * l / loudest)).ToArray();
    }
}
