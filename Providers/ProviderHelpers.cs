using PeripheralBattery.Native;

namespace PeripheralBattery.Providers;

public interface IHidProvider
{
    string Name { get; }
    Task<IReadOnlyList<BatteryReading>> PollAsync(IReadOnlyList<HidDeviceInfo> devices, CancellationToken ct);
}

internal static class HidIo
{
    public static byte[]? Exchange(HidHandle handle, byte[] request, int readLength, int timeoutMs, int attempts = 1)
    {
        for (int attempt = 0; attempt < attempts; attempt++)
        {
            if (!handle.Write(request)) continue;
            var reply = handle.Read(readLength, timeoutMs);
            if (reply is { Length: > 0 }) return reply;
        }
        return null;
    }

    public static bool InRange(int value, int min, int max) => value >= min && value <= max;
}
