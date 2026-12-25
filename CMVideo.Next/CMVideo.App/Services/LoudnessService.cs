using CMVideo.App.Playback;
using CMVideo.Core.Library;

namespace CMVideo.App.Services;

/// <summary>
/// Measures songs in the background and remembers the result, so each file is read only once.
/// The newest request goes first: that is what the user is looking at now.
/// </summary>
public sealed class LoudnessService(AppDatabase database) : IDisposable
{
    private const int Workers = 2; // reading a song keeps a processor core busy, so leave the rest alone

    private readonly LinkedList<Job> _waiting = new();
    private readonly Dictionary<string, Job> _jobs = new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationTokenSource _stop = new();
    private int _working;

    private sealed record Job(Track Track, TaskCompletionSource<Loudness?> Result);

    /// <summary>The song's levels, or null when the file can't be read.</summary>
    public async Task<Loudness?> GetAsync(Track track)
    {
        // Known songs don't have to wait in line behind new ones.
        if (await Task.Run(() => database.LoadLoudness(track)) is { } saved) return saved.Length == 0 ? null : new Loudness(saved, wasSaved: true);
        return await Task.Run(() => IsOnlyOnline(track.Path)) ? null : await MeasureAsync(track);
    }

    /// <summary>Files that OneDrive keeps online would be downloaded by reading them. A graph is not worth that.</summary>
    private static bool IsOnlyOnline(string path)
    {
        const FileAttributes recallOnDataAccess = (FileAttributes)0x400000;
        try { return (File.GetAttributes(path) & (recallOnDataAccess | FileAttributes.Offline)) != 0; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; } // reading it will tell
    }

    private Task<Loudness?> MeasureAsync(Track track)
    {
        lock (_waiting)
        {
            if (_jobs.TryGetValue(track.Path, out var job))
            {
                if (_waiting.Remove(job)) _waiting.AddFirst(job);
                return job.Result.Task;
            }
            job = new Job(track, new TaskCompletionSource<Loudness?>(TaskCreationOptions.RunContinuationsAsynchronously));
            _jobs[track.Path] = job;
            _waiting.AddFirst(job);
            if (_working < Workers)
            {
                _working++;
                new Thread(Work) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Loudness" }.Start();
            }
            return job.Result.Task;
        }
    }

    public void Dispose() => _stop.Cancel();

    private void Work()
    {
        while (true)
        {
            Job job;
            lock (_waiting)
            {
                if (_waiting.First is not { } next || _stop.IsCancellationRequested)
                {
                    _working--;
                    return;
                }
                job = next.Value;
                _waiting.RemoveFirst();
            }

            Loudness? found = null;
            try { found = Measure(job.Track); }
            catch (Exception e)
            {
                // One unreadable file should cost one graph, not the worker.
                System.Diagnostics.Debug.WriteLine($"No loudness for {job.Track.Path}: {e.Message}");
            }
            lock (_waiting) _jobs.Remove(job.Track.Path);
            job.Result.SetResult(found);
        }
    }

    private Loudness? Measure(Track track)
    {
        byte[] levels = [];
        try { levels = LoudnessReader.Read(track.Path, _stop.Token); }
        catch (Exception e) when (e is not (OperationCanceledException or IOException))
        {
            System.Diagnostics.Debug.WriteLine($"Can't measure {track.Path}: {e.Message}"); // saved as empty: don't try again
        }
        database.SaveLoudness(track, levels);
        return levels.Length == 0 ? null : new Loudness(levels, wasSaved: false);
    }
}

/// <summary>How loud a song is along the way, ready to draw.</summary>
public sealed class Loudness(byte[] levels, bool wasSaved)
{
    /// <summary>Heights from 0 to 1. The curve brings out quiet and loud passages, as the ear does.</summary>
    public double[] Heights { get; } = levels.Select(l => Math.Pow(l / 255.0, 1.7)).ToArray();

    public bool WasSaved { get; } = wasSaved;
}
