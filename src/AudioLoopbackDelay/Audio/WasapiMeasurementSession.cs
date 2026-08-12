using System.Buffers.Binary;
using System.Diagnostics;
using AudioLoopbackDelay.Core;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace AudioLoopbackDelay.Audio;

internal sealed class WasapiMeasurementSession : MeasurementSessionBase
{
    private readonly MeasurementSettings settings;
    private readonly MMDevice outputDevice;
    private readonly MMDevice inputDevice;
    private readonly WasapiOut output;
    private readonly WasapiCapture capture;
    private readonly SignalWaveProvider signalProvider;
    private long outputStartTimestamp;
    private long captureStartTimestamp;
    private bool started;

    public WasapiMeasurementSession(MeasurementSettings settings)
        : base(settings)
    {
        this.settings = settings;
        using var enumerator = new MMDeviceEnumerator();
        outputDevice = enumerator.GetDevice(settings.OutputDeviceId);
        inputDevice = enumerator.GetDevice(settings.InputDeviceId);

        signalProvider = new SignalWaveProvider(
            settings.SampleRate,
            Math.Max(1, outputDevice.AudioClient.MixFormat.Channels),
            Math.Min(settings.OutputChannel, Math.Max(0, outputDevice.AudioClient.MixFormat.Channels - 1)),
            settings.SignalLevelDbFs,
            ReferenceBuffer);
        output = new WasapiOut(outputDevice, AudioClientShareMode.Shared, true, settings.BufferMilliseconds);
        output.Init(signalProvider);

        capture = new WasapiCapture(inputDevice, true, settings.BufferMilliseconds);
        capture.WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(
            settings.SampleRate,
            Math.Max(1, inputDevice.AudioClient.MixFormat.Channels));
        capture.DataAvailable += OnDataAvailable;
        capture.RecordingStopped += OnRecordingStopped;
        output.PlaybackStopped += OnPlaybackStopped;
    }

    public override string BackendDescription =>
        $"WASAPI 共享 · {settings.BufferMilliseconds} ms · 启动时间校正";

    public static IReadOnlyList<AudioDeviceInfo> EnumerateDevices(DataFlow flow)
    {
        using var enumerator = new MMDeviceEnumerator();
        return enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active)
            .Select(device => new AudioDeviceInfo(device.ID, device.FriendlyName, device.AudioClient.MixFormat.Channels))
            .ToArray();
    }

    protected override void StartAudio()
    {
        captureStartTimestamp = Stopwatch.GetTimestamp();
        capture.StartRecording();
        outputStartTimestamp = Stopwatch.GetTimestamp();
        output.Play();
        TimelineOffsetSamples = (outputStartTimestamp - captureStartTimestamp) *
            settings.SampleRate / (double)Stopwatch.Frequency;
        started = true;
    }

    protected override void StopAudio()
    {
        if (!started)
        {
            return;
        }

        output.Stop();
        capture.StopRecording();
        started = false;
    }

    protected override void DisposeAudio()
    {
        capture.DataAvailable -= OnDataAvailable;
        capture.RecordingStopped -= OnRecordingStopped;
        output.PlaybackStopped -= OnPlaybackStopped;
        capture.Dispose();
        output.Dispose();
        inputDevice.Dispose();
        outputDevice.Dispose();
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs args)
    {
        try
        {
            var format = capture.WaveFormat;
            var frameCount = args.BytesRecorded / format.BlockAlign;
            var mono = new float[frameCount];
            var inputChannel = Math.Min(settings.InputChannel, format.Channels - 1);
            var source = args.Buffer.AsSpan(0, args.BytesRecorded);
            for (var frame = 0; frame < frameCount; frame++)
            {
                var byteOffset = (frame * format.BlockAlign) + (inputChannel * format.BitsPerSample / 8);
                mono[frame] = ReadSample(source, byteOffset, format.BitsPerSample, format.Encoding);
            }

            CaptureBuffer.Write(mono);
        }
        catch (Exception exception)
        {
            ReportFailure(exception);
        }
    }

    private static float ReadSample(ReadOnlySpan<byte> source, int offset, int bits, WaveFormatEncoding encoding)
    {
        if (encoding == WaveFormatEncoding.IeeeFloat && bits == 32)
        {
            return BinaryPrimitives.ReadSingleLittleEndian(source.Slice(offset, 4));
        }

        return bits switch
        {
            16 => BinaryPrimitives.ReadInt16LittleEndian(source.Slice(offset, 2)) / 32768f,
            24 => ReadInt24(source.Slice(offset, 3)) / 8_388_608f,
            32 => BinaryPrimitives.ReadInt32LittleEndian(source.Slice(offset, 4)) / 2_147_483_648f,
            _ => 0
        };
    }

    private static int ReadInt24(ReadOnlySpan<byte> source)
    {
        var value = source[0] | (source[1] << 8) | (source[2] << 16);
        return (value & 0x800000) != 0 ? value | unchecked((int)0xFF000000) : value;
    }

    private void OnPlaybackStopped(object? sender, StoppedEventArgs args)
    {
        if (started && args.Exception is not null)
        {
            ReportFailure(args.Exception);
        }
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs args)
    {
        if (started && args.Exception is not null)
        {
            ReportFailure(args.Exception);
        }
    }
}
