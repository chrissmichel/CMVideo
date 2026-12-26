using System.Diagnostics;
using System.Text.Json;
using CMVideo.Core.Playback;

namespace CMVideo.App.Services;

/// <summary>What was playing, and where in the song, so that the app can carry on after a restart.</summary>
public sealed record LastSong(SavedQueue Queue, double Seconds);

/// <summary>Keeps it in a small file of its own, because it is written far more often than the settings.</summary>
public sealed class LastSongFile(string path)
{
    private readonly object _lock = new();
    private int _asked, _written;

    public LastSong? Load()
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<LastSong>(File.ReadAllText(path)) : null;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"The last song could not be read: {e.Message}");
            return null;
        }
    }

    /// <summary>Writes in the background. Wait for the result when the app is about to close.</summary>
    public Task Save(LastSong song)
    {
        int number = Interlocked.Increment(ref _asked);
        return Task.Run(() =>
        {
            lock (_lock)
            {
                if (number < _written) return; // a newer one was faster
                _written = number;
                try
                {
                    File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(song));
                    File.Move(path + ".tmp", path, overwrite: true);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    Debug.WriteLine($"The last song could not be saved: {e.Message}");
                }
            }
        });
    }
}
