using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using LibVLCSharp.Shared;

namespace CMVideo.App.Playback;

/// <summary>
/// Plays video with LibVLC. VLC draws each frame into memory and we show it as an ordinary
/// picture, so buttons, menus and skins can sit on top of the video.
/// VLC is loaded the first time a video plays, so it costs nothing at startup.
/// </summary>
public sealed class VideoPlayer : ITransport, IDisposable
{
    private const uint MaxWidth = 1920;

    private readonly object _vlcLock = new();   // VLC calls, always made off the UI thread
    private readonly object _frameLock = new(); // the two frame buffers below
    private LibVLC? _vlc;
    private MediaPlayer? _player;
    private IntPtr _writing, _ready; // VLC fills one while we show the other
    private int _width, _height;
    private uint _trackWidth, _trackHeight;
    private int _framePosted;
    private double _volume = 0.7;
    private volatile bool _wantsToPlay;
    private volatile LoopRange? _loop;
    private int _isLooping; // 1 while VLC is on its way back to the start of the loop

    // VLC keeps raw pointers to these; fields stop them from being garbage collected.
    private readonly MediaPlayer.LibVLCVideoFormatCb _format;
    private readonly MediaPlayer.LibVLCVideoCleanupCb _cleanup;
    private readonly MediaPlayer.LibVLCVideoLockCb _lock;
    private readonly MediaPlayer.LibVLCVideoDisplayCb _display;

    public VideoPlayer()
    {
        _format = OnFormat;
        _cleanup = OnCleanup;
        _lock = OnLock;
        _display = OnDisplay;
    }

    public WriteableBitmap? Frame { get; private set; }

    /// <summary>Raised on the UI thread for every new picture.</summary>
    public event Action? FrameChanged;
    /// <summary>Raised on a background thread.</summary>
    public event Action? Ended;
    /// <summary>Raised on a background thread.</summary>
    public event Action<string>? Failed;

    public bool IsPlaying => _wantsToPlay;
    public TimeSpan Position => TimeSpan.FromMilliseconds(Math.Max(0, _player?.Time ?? 0));
    public TimeSpan Duration => TimeSpan.FromMilliseconds(Math.Max(0, _player?.Length ?? 0));

    public double Volume
    {
        get => _volume;
        set
        {
            _volume = Math.Clamp(value, 0, 1);
            Run(p => p.Volume = (int)(_volume * 100));
        }
    }

    public LoopRange? Loop { get => _loop; set => _loop = value; }

    public void Play(string path)
    {
        _wantsToPlay = true;
        Task.Run(() =>
        {
            try
            {
                lock (_vlcLock)
                {
                    EnsureCreated();
                    using var media = new Media(_vlc!, new Uri(path));
                    ReadTrackSize(media);
                    _player!.Play(media);
                    _player.Volume = (int)(_volume * 100);
                }
            }
            catch (Exception e)
            {
                _wantsToPlay = false;
                Failed?.Invoke(e.Message);
            }
        });
    }

    public void Pause() { _wantsToPlay = false; Run(p => p.SetPause(true)); }
    public void Resume() { _wantsToPlay = true; Run(p => p.SetPause(false)); }
    public void Stop() { _wantsToPlay = false; Run(p => p.Stop()); }
    public void Seek(TimeSpan position) => Run(p => p.Time = (long)position.TotalMilliseconds);

    public void Dispose()
    {
        lock (_vlcLock)
        {
            _player?.Stop();
            _player?.Dispose();
            _vlc?.Dispose();
            _player = null;
            _vlc = null;
        }
    }

    private void Run(Action<MediaPlayer> action)
    {
        if (_player is null) return;
        Task.Run(() =>
        {
            lock (_vlcLock)
                if (_player is { } player) action(player);
        });
    }

    private void EnsureCreated()
    {
        if (_player is not null) return;
        LibVLCSharp.Shared.Core.Initialize();
        _vlc = new LibVLC("--no-video-title-show", "--quiet");
        var player = new MediaPlayer(_vlc) { EnableHardwareDecoding = true };
        player.SetVideoFormatCallbacks(_format, _cleanup);
        player.SetVideoCallbacks(_lock, null, _display);
        player.TimeChanged += (_, e) => LoopAt(e.Time);
        player.EndReached += (_, _) => { _wantsToPlay = false; Ended?.Invoke(); };
        player.EncounteredError += (_, _) => { _wantsToPlay = false; Failed?.Invoke("This video could not be played."); };
        _player = player;
    }

    /// <summary>VLC tells the time a few times a second. Once a video has ended it can't go back, so the loop turns a little earlier.</summary>
    private void LoopAt(long time)
    {
        if (_loop is not { } loop || time < Math.Min(loop.End.TotalMilliseconds, Duration.TotalMilliseconds - 400)) return;
        if (Interlocked.Exchange(ref _isLooping, 1) == 1) return;
        Run(p =>
        {
            p.Time = (long)loop.Start.TotalMilliseconds;
            Volatile.Write(ref _isLooping, 0);
        });
    }

    /// <summary>Read before playback starts, because VLC must not be called from its own callbacks.</summary>
    private void ReadTrackSize(Media media)
    {
        (_trackWidth, _trackHeight) = (0, 0);
        if (!media.Parse(MediaParseOptions.ParseLocal, timeout: 3000).Wait(3500)) return;
        foreach (var track in media.Tracks)
            if (track.TrackType == TrackType.Video)
                (_trackWidth, _trackHeight) = (track.Data.Video.Width, track.Data.Video.Height);
    }

    private uint OnFormat(ref IntPtr opaque, IntPtr chroma, ref uint width, ref uint height, ref uint pitches, ref uint lines)
    {
        // VLC may report the padded size (1088 lines for 1080p), so prefer what the file says.
        if (_trackWidth > 0 && _trackHeight > 0)
            (width, height) = (_trackWidth, _trackHeight);

        if (width > MaxWidth)
        {
            height = (uint)Math.Round(height * (double)MaxWidth / width) & ~1u;
            width = MaxWidth;
        }

        Marshal.Copy("RV32"u8.ToArray(), 0, chroma, 4); // 32-bit BGR, what Avalonia expects
        pitches = width * 4;
        lines = height;

        lock (_frameLock)
        {
            FreeBuffers();
            (_width, _height) = ((int)width, (int)height);
            _writing = Marshal.AllocHGlobal(_width * _height * 4);
            _ready = Marshal.AllocHGlobal(_width * _height * 4);
        }
        return 1;
    }

    private void OnCleanup(ref IntPtr opaque)
    {
        lock (_frameLock) FreeBuffers();
    }

    private IntPtr OnLock(IntPtr opaque, IntPtr planes)
    {
        Marshal.WriteIntPtr(planes, _writing);
        return IntPtr.Zero;
    }

    private void OnDisplay(IntPtr opaque, IntPtr picture)
    {
        lock (_frameLock) (_writing, _ready) = (_ready, _writing);
        // If the UI is still busy with the last frame, skip this one instead of piling up.
        if (Interlocked.Exchange(ref _framePosted, 1) == 0)
            Dispatcher.UIThread.Post(ShowFrame, DispatcherPriority.Render);
    }

    private unsafe void ShowFrame()
    {
        Volatile.Write(ref _framePosted, 0);
        lock (_frameLock)
        {
            if (_ready == IntPtr.Zero) return;
            var size = new PixelSize(_width, _height);
            if (Frame is null || Frame.PixelSize != size)
                Frame = new WriteableBitmap(size, new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);

            using var target = Frame.Lock();
            int rowBytes = _width * 4;
            for (int y = 0; y < _height; y++)
                Buffer.MemoryCopy((byte*)_ready + y * rowBytes, (byte*)target.Address + y * target.RowBytes, target.RowBytes, rowBytes);
        }
        FrameChanged?.Invoke();
    }

    private void FreeBuffers()
    {
        if (_writing != IntPtr.Zero) Marshal.FreeHGlobal(_writing);
        if (_ready != IntPtr.Zero) Marshal.FreeHGlobal(_ready);
        _writing = _ready = IntPtr.Zero;
    }
}
