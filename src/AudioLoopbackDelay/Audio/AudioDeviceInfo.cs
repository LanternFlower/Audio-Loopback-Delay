namespace AudioLoopbackDelay.Audio;

internal sealed record AudioDeviceInfo(string Id, string Name, int ChannelCount = 0)
{
    public override string ToString() => Name;
}
