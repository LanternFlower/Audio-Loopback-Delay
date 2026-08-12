namespace AudioLoopbackDelay.Audio;

internal sealed record MeasurementSettings(
    AudioBackendKind Backend,
    string OutputDeviceId,
    string InputDeviceId,
    int OutputChannel,
    int InputChannel,
    int SampleRate,
    int BufferMilliseconds,
    int MaximumDelayMilliseconds,
    double SignalLevelDbFs);
