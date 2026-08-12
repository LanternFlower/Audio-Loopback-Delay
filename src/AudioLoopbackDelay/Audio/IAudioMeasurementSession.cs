using AudioLoopbackDelay.Core;

namespace AudioLoopbackDelay.Audio;

internal interface IAudioMeasurementSession : IDisposable
{
    event EventHandler<DelayMeasurement>? MeasurementAvailable;
    event EventHandler<Exception>? Failed;

    string BackendDescription { get; }
    void Start();
    void Stop();
}
