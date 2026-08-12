using AudioLoopbackDelay.Core;
using NAudio.Wave;

namespace AudioLoopbackDelay.Audio;

internal sealed class AsioMeasurementSession : MeasurementSessionBase
{
    private readonly MeasurementSettings settings;
    private readonly AsioOut asio;
    private readonly SignalWaveProvider signalProvider;
    private float[] interleavedInput = [];
    private bool started;

    public AsioMeasurementSession(MeasurementSettings settings)
        : base(settings)
    {
        this.settings = settings;
        asio = new AsioOut(settings.OutputDeviceId)
        {
            AutoStop = false,
            ChannelOffset = settings.OutputChannel,
            InputChannelOffset = settings.InputChannel
        };

        if (settings.OutputChannel >= asio.DriverOutputChannelCount ||
            settings.InputChannel >= asio.DriverInputChannelCount)
        {
            var outputCount = asio.DriverOutputChannelCount;
            var inputCount = asio.DriverInputChannelCount;
            asio.Dispose();
            throw new InvalidOperationException(
                $"所选 ASIO 通道超出驱动范围。该驱动提供 {outputCount} 个输出和 {inputCount} 个输入。");
        }

        if (!asio.IsSampleRateSupported(settings.SampleRate))
        {
            asio.Dispose();
            throw new InvalidOperationException($"ASIO 驱动不支持 {settings.SampleRate} Hz 采样率。");
        }

        signalProvider = new SignalWaveProvider(
            settings.SampleRate,
            1,
            0,
            settings.SignalLevelDbFs,
            ReferenceBuffer);

        asio.AudioAvailable += OnAudioAvailable;
        asio.PlaybackStopped += OnPlaybackStopped;
        asio.InitRecordAndPlayback(signalProvider, 1, settings.SampleRate);
    }

    public override string BackendDescription =>
        $"ASIO · {asio.DriverName} · {asio.FramesPerBuffer} samples";

    public static IReadOnlyList<AudioDeviceInfo> EnumerateDevices() =>
        AsioOut.GetDriverNames()
            .Select(name => new AudioDeviceInfo(name, name))
            .ToArray();

    public void ShowControlPanel() => asio.ShowControlPanel();

    protected override void StartAudio()
    {
        asio.Play();
        started = true;
    }

    protected override void StopAudio()
    {
        if (started)
        {
            asio.Stop();
            started = false;
        }
    }

    protected override void DisposeAudio()
    {
        asio.AudioAvailable -= OnAudioAvailable;
        asio.PlaybackStopped -= OnPlaybackStopped;
        asio.Dispose();
    }

    private void OnAudioAvailable(object? sender, AsioAudioAvailableEventArgs args)
    {
        try
        {
            var needed = args.SamplesPerBuffer * args.InputBuffers.Length;
            if (interleavedInput.Length != needed)
            {
                interleavedInput = new float[needed];
            }

            args.GetAsInterleavedSamples(interleavedInput);
            var channelCount = args.InputBuffers.Length;
            var mono = new float[args.SamplesPerBuffer];
            for (var frame = 0; frame < mono.Length; frame++)
            {
                mono[frame] = interleavedInput[frame * channelCount];
            }

            CaptureBuffer.Write(mono);
        }
        catch (Exception exception)
        {
            ReportFailure(exception);
        }
    }

    private void OnPlaybackStopped(object? sender, StoppedEventArgs args)
    {
        if (started && args.Exception is not null)
        {
            ReportFailure(args.Exception);
        }
    }
}
