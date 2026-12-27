using PeripheralBattery.Native;

namespace PeripheralBattery.Providers;

/// <summary>2.4 GHz headset status frames: newer HUB protocol (55 10 ...) and the legacy 55 65 01 exchange.</summary>
public sealed class XiberiaProvider : IHidProvider
{
    private const ushort Vid = 0x36F9;

    public string Name => "Xiberia";

    public Task<IReadOnlyList<BatteryReading>> PollAsync(IReadOnlyList<HidDeviceInfo> devices, CancellationToken ct)
        => Task.Run<IReadOnlyList<BatteryReading>>(() => Poll(devices, ct), ct);

    private static bool IsCandidate(HidDeviceInfo d)
        => d.Vid == Vid && d.UsagePage == 0xFF90 && d.Usage == 0x0001 && d.OutputLen >= 64 && d.InputLen >= 64;

    private List<BatteryReading> Poll(IReadOnlyList<HidDeviceInfo> devices, CancellationToken ct)
    {
        var readings = new List<BatteryReading>();
        foreach (var group in devices.Where(IsCandidate).GroupBy(d => d.GroupKey))
        {
            ct.ThrowIfCancellationRequested();
            var device = group.First();
            string product = group.Select(d => d.Product).FirstOrDefault(p => !string.IsNullOrWhiteSpace(p)) ?? "";
            string name = string.IsNullOrWhiteSpace(product) ? "XIBERIA Headset" : product;
            using var handle = HidNative.Open(device.Path);
            if (handle is null) continue;
            string key = $"xiberia:{device.Pid:X4}:{device.GroupKey}";
            var reading = TryHubProtocol(handle, key, name, ct) ?? TryLegacyProtocol(handle, key, name, product, ct);
            if (reading is not null) readings.Add(reading);
        }
        return readings;
    }

    // HUB protocol: 55 10 01 (status) → 55 10 01 <len> <connected> <volStep> <volValue> <level> ...
    // Falls back to the dedicated battery query 55 10 09 01 01 → 55 10 09 01 <level>.
    private static BatteryReading? TryHubProtocol(HidHandle handle, string key, string name, CancellationToken ct)
    {
        var status = new byte[64];
        status[0] = 0x55;
        status[1] = 0x10;
        status[2] = 0x01;
        status[3] = 0x00;
        if (handle.Write(status))
        {
            for (int attempt = 0; attempt < 4; attempt++)
            {
                ct.ThrowIfCancellationRequested();
                var reply = handle.Read(64, 250);
                if (reply is null || reply.Length < 8 || reply[0] != 0x55 || reply[1] != 0x10 || reply[2] != 0x01) continue;
                if (reply[4] == 0) return null; // link reports disconnected
                int level = reply[7];
                if (level is > 0 and <= 100) return new BatteryReading(key, name, level, false, true, "Xiberia", DeviceKind.Headset);
            }
        }

        var query = new byte[64];
        query[0] = 0x55;
        query[1] = 0x10;
        query[2] = 0x09;
        query[3] = 0x01;
        query[4] = 0x01;
        if (!handle.Write(query)) return null;
        for (int attempt = 0; attempt < 4; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            var reply = handle.Read(64, 250);
            if (reply is null || reply.Length < 5 || reply[0] != 0x55 || reply[1] != 0x10 || reply[2] != 0x09 || reply[3] != 0x01) continue;
            int level = reply[4];
            if (level is > 0 and <= 100) return new BatteryReading(key, name, level, false, true, "Xiberia", DeviceKind.Headset);
        }
        return null;
    }

    // Legacy protocol: 55 65 01 → 55 65 <level> <state>.
    private static BatteryReading? TryLegacyProtocol(HidHandle handle, string key, string name, string product, CancellationToken ct)
    {
        string lower = product.ToLowerInvariant();
        bool isT7 = lower.Contains("t7") || lower.Contains("crociris");
        var request = new byte[64];
        request[0] = 0x55;
        request[1] = 0x65;
        request[2] = 0x01;
        if (!handle.Write(request)) return null;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            var reply = handle.Read(64, 400);
            if (reply is null || reply.Length < 4 || reply[0] != 0x55 || reply[1] != 0x65) continue;
            int level = reply[2];
            int state = reply[3];
            int? value = null;
            bool charging = false;
            if (isT7)
            {
                // 55 65 01 <percent>: byte 2 echoes the device index, the percentage is byte 3.
                if (reply[2] != 0x01 || state > 100) continue;
                value = state;
            }
            else
            {
                // K03S and other headsets: state 02 = battery, state 00 (level > 1) = charging with unverified level.
                if (state == 0x02 && level is > 0 and <= 100) { value = level; charging = false; }
                else if (state == 0x00 && level > 1) { value = null; charging = true; }
                else if (state == 0x03 && level is > 0 and <= 100) { value = level; charging = true; }
                else if (state == 0x04 && level is > 0 and <= 100) { value = level; charging = false; }
                else if (state == 0x26) { value = null; charging = false; }
                else continue; // echo (55 65 00 00 / 55 65 01 00) or unknown state
            }
            return new BatteryReading(key, name, value, charging, true, "Xiberia", DeviceKind.Headset);
        }
        return null;
    }
}
