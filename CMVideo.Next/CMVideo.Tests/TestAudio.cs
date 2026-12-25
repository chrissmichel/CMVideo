namespace CMVideo.Tests;

internal static class TestAudio
{
    /// <summary>Writes a square picture, orange over purple.</summary>
    public static void WriteCover(string path)
    {
        using var bitmap = new SkiaSharp.SKBitmap(600, 600);
        using (var canvas = new SkiaSharp.SKCanvas(bitmap))
        {
            canvas.Clear(SkiaSharp.SKColors.Purple);
            using var paint = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.Orange };
            canvas.DrawRect(0, 0, 600, 300, paint);
        }
        using var file = File.Create(path);
        bitmap.Encode(file, SkiaSharp.SKEncodedImageFormat.Png, 90);
    }

    /// <summary>Writes a quiet 440 Hz mono WAV. The volume may change along the way, from 0 at the start to 1 at the end.</summary>
    public static void WriteWav(string path, double seconds, Func<double, double>? volume = null)
    {
        const int rate = 44100;
        int samples = (int)(rate * seconds);
        using var w = new BinaryWriter(File.Create(path));
        w.Write("RIFF"u8); w.Write(36 + samples * 2); w.Write("WAVEfmt "u8);
        w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2);
        w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(samples * 2);
        for (int i = 0; i < samples; i++)
            w.Write((short)(Math.Sin(i * 2 * Math.PI * 440 / rate) * 3000 * (volume?.Invoke(i / (double)samples) ?? 1)));
    }
}
