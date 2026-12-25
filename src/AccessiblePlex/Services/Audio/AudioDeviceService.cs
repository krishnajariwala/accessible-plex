using NAudio.CoreAudioApi;

namespace AccessiblePlex.Services.Audio;

public sealed record AudioDeviceOption(string Id, string Name)
{
    public override string ToString() => Name;
}

public sealed class AudioDeviceService
{
    public IReadOnlyList<AudioDeviceOption> GetWindowsPlaybackDevices()
    {
        var list = new List<AudioDeviceOption>
        {
            new(string.Empty, "Windows Default Audio Device")
        };

        try
        {
            using var enumerator = new MMDeviceEnumerator();
            var devices = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
            foreach (var device in devices)
            {
                list.Add(new AudioDeviceOption(device.ID, device.FriendlyName));
            }
        }
        catch
        {
            // Return default option if CoreAudio enumeration fails.
        }

        return list;
    }
}
