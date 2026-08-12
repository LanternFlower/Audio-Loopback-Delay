using NAudio.CoreAudioApi;

namespace AudioLoopbackDelay.Audio;

internal static class AudioDeviceService
{
    public static IReadOnlyList<AudioDeviceInfo> GetAsioDevices()
    {
        try
        {
            return AsioMeasurementSession.EnumerateDevices();
        }
        catch
        {
            return [];
        }
    }

    public static IReadOnlyList<AudioDeviceInfo> GetWasapiOutputs() =>
        WasapiMeasurementSession.EnumerateDevices(DataFlow.Render);

    public static IReadOnlyList<AudioDeviceInfo> GetWasapiInputs() =>
        WasapiMeasurementSession.EnumerateDevices(DataFlow.Capture);
}
