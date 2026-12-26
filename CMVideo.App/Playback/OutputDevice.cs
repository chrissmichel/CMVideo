using NAudio.CoreAudioApi;

namespace CMVideo.App.Playback;

/// <summary>Speakers or headphones. The Windows default has no id.</summary>
public sealed record OutputDevice(string? Id, string Name)
{
    public static readonly OutputDevice Default = new(null, "Windows default");

    public static IReadOnlyList<OutputDevice> FindAll()
    {
        try
        {
            using var devices = new MMDeviceEnumerator();
            return [Default, .. devices.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active).Select(d => new OutputDevice(d.ID, d.FriendlyName))];
        }
        catch (Exception e)
        {
            System.Diagnostics.Debug.WriteLine($"Could not list the sound devices: {e.Message}");
            return [Default];
        }
    }

    /// <summary>The device to open, or null for the Windows default, also when it is unplugged.</summary>
    internal static MMDevice? Open(string? id)
    {
        if (id is null) return null;
        try
        {
            using var devices = new MMDeviceEnumerator();
            var device = devices.GetDevice(id);
            return device.State == DeviceState.Active ? device : null;
        }
        catch (Exception e)
        {
            System.Diagnostics.Debug.WriteLine($"Sound device not found: {e.Message}");
            return null;
        }
    }
}
