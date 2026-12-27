using PeripheralBattery.Native;

namespace PeripheralBattery.Providers;

/// <summary>Logitech HID++ 2.0 battery features (unified 0x1004, status 0x1000, voltage 0x1001/0x1F20).</summary>
public sealed class LogitechProvider : IHidProvider
{
    private const ushort Vid = 0x046D;
    private const int Timeout = 500;
    private int softwareId;

    public string Name => "Logitech";

    public Task<IReadOnlyList<BatteryReading>> PollAsync(IReadOnlyList<HidDeviceInfo> devices, CancellationToken ct)
        => Task.Run<IReadOnlyList<BatteryReading>>(() => Poll(devices, ct), ct);

    private List<BatteryReading> Poll(IReadOnlyList<HidDeviceInfo> devices, CancellationToken ct)
    {
        var readings = new List<BatteryReading>();
        foreach (var group in devices.Where(IsCandidate).GroupBy(d => d.GroupKey))
        {
            ct.ThrowIfCancellationRequested();
            var longDevice = group.FirstOrDefault(d => d.UsagePage == 0xFF00 && d.Usage == 0x0002 && d.OutputLen >= 20)
                             ?? group.FirstOrDefault(d => d.UsagePage == 0xFF00 && d.OutputLen >= 20);
            if (longDevice is null) continue;
            using var handle = HidNative.Open(longDevice.Path);
            if (handle is null) continue;
            var first = group.First();
            bool receiver = IsReceiver(first.Pid, first.Product);
            var slots = receiver ? Enumerable.Range(1, 6).ToArray() : new[] { 0xFF, 0x00 };
            foreach (int slot in slots)
            {
                ct.ThrowIfCancellationRequested();
                if (ReadSlot(handle, slot, out int? level, out bool charging))
                {
                    string baseName = string.IsNullOrWhiteSpace(first.Product) ? "Logitech Device" : first.Product;
                    string name = receiver ? $"{baseName} #{slot}" : baseName;
                    readings.Add(new BatteryReading($"logitech:{first.Pid:X4}:{slot}", name, level, charging, true, "Logitech", DeviceKindGuess.Guess(name)));
                    if (!receiver) break;
                }
                else if (!receiver && slot == 0xFF)
                {
                    // Some directly attached devices answer on index 0x00 instead of 0xFF.
                }
            }
        }
        return readings;
    }

    private static bool IsCandidate(HidDeviceInfo d)
        => d.Vid == Vid && d.UsagePage == 0xFF00 && (d.Pid is >= 0xC500 and <= 0xC5FF || d.OutputLen >= 20);

    private static bool IsReceiver(int pid, string product)
        => pid is >= 0xC500 and <= 0xC5FF || product.Contains("receiver", StringComparison.OrdinalIgnoreCase);

    private bool ReadSlot(HidHandle handle, int slot, out int? level, out bool charging)
    {
        level = null;
        charging = false;
        // Root feature 0x0000, function 0 (getFeature): parameters are the feature id, big endian.
        var root = Call(handle, slot, 0x00, 0, new byte[] { 0x10, 0x04 });
        if (root is null) return false;
        var features = new (int Id, int Function, int Kind)[]
        {
            (0x1004, 1, 0), (0x1000, 0, 1), (0x1001, 0, 2), (0x1F20, 0, 2),
        };
        foreach (var (featureId, function, kind) in features)
        {
            byte index;
            if (featureId == 0x1004)
            {
                index = root.Length > 0 ? root[0] : (byte)0;
            }
            else
            {
                var found = Call(handle, slot, 0x00, 0, new byte[] { (byte)(featureId >> 8), (byte)featureId });
                if (found is null || found.Length == 0) continue;
                index = found[0];
            }
            if (index == 0) continue;
            var reply = Call(handle, slot, index, function, Array.Empty<byte>());
            if (reply is null) continue;
            var parsed = ParseBattery(featureId, reply);
            if (parsed.Level is not null || parsed.Charging)
            {
                level = parsed.Level;
                charging = parsed.Charging;
                return parsed.Level is not null || parsed.Charging;
            }
        }
        return false;
    }

    private byte[]? Call(HidHandle handle, int slot, int featureIndex, int function, byte[] parameters)
    {
        var request = new byte[20];
        request[0] = 0x11;
        request[1] = (byte)slot;
        request[2] = (byte)featureIndex;
        request[3] = (byte)((function << 4) | (0x0A + softwareId));
        softwareId = (softwareId + 1) % 6;
        parameters.CopyTo(request, 4);
        if (!handle.Write(request)) return null;
        long deadline = Environment.TickCount64 + Timeout;
        while (Environment.TickCount64 < deadline)
        {
            int remaining = (int)Math.Max(1, deadline - Environment.TickCount64);
            var reply = handle.Read(20, remaining);
            if (reply is null) return null;
            if (reply.Length < 7 || reply[0] != 0x11 || reply[1] != (byte)slot) continue;
            if ((reply[2] == 0x8F || reply[2] == 0xFF) && reply[3] == (byte)featureIndex && reply[4] == (byte)function)
                return null; // HID++ error (e.g. device asleep or feature missing)
            if (reply[2] == (byte)featureIndex && reply[3] == (byte)function)
                return reply[4..];
        }
        return null;
    }

    public static (int? Level, bool Charging) ParseBattery(int feature, byte[] p)
    {
        if (p.Length < 3) return (null, false);
        bool charging = p[2] is 1 or 2 or 3 or 4;
        if (feature == 0x1004)
        {
            if (p[0] is > 0 and <= 100) return (p[0], charging);
            if (p[0] == 0 && Grade(p[1]) is { } grade) return (grade, charging);
            return (null, false);
        }
        if (feature == 0x1000)
        {
            if (p[0] is > 0 and <= 100) return (p[0], charging);
            if (p[0] == 0 && p[2] == 3) return (100, true);
            return (null, p[0] == 0 && charging);
        }
        if (feature is 0x1001 or 0x1F20)
        {
            int mv = p[0] * 256 + p[1];
            if ((feature == 0x1F20 && (p[2] & 1) == 0) || mv is < 2500 or > 5000) return (null, false);
            bool chg = (p[2] & (feature == 0x1001 ? 0x80 : 2)) != 0;
            return (VoltageToPercent(mv), chg);
        }
        return (null, false);
    }

    private static int? Grade(int flags) => flags switch { 8 => 90, 4 => 50, 2 => 20, 1 => 5, _ => null };

    private static readonly (int Mv, int Level)[] VoltageCurve =
    [
        (4186, 100), (4067, 90), (3989, 80), (3922, 70), (3859, 60), (3811, 50),
        (3778, 40), (3751, 30), (3717, 20), (3671, 10), (3646, 5), (3579, 2), (3500, 0),
    ];

    public static int VoltageToPercent(int mv)
    {
        if (mv >= VoltageCurve[0].Mv) return 100;
        for (int i = 1; i < VoltageCurve.Length; i++)
            if (mv >= VoltageCurve[i].Mv)
                return (int)Math.Round(VoltageCurve[i].Level + (mv - VoltageCurve[i].Mv) * (double)(VoltageCurve[i - 1].Level - VoltageCurve[i].Level) / (VoltageCurve[i - 1].Mv - VoltageCurve[i].Mv), MidpointRounding.ToEven);
        return 0;
    }
}
