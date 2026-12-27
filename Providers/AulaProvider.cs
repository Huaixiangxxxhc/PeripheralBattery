using PeripheralBattery.Native;

namespace PeripheralBattery.Providers;

/// <summary>AULA 2.4 GHz receivers: headset/mouse status frames and the SC580 SE feature report.</summary>
public sealed class AulaProvider : IHidProvider
{
    private byte sequence;

    public string Name => "AULA";

    public Task<IReadOnlyList<BatteryReading>> PollAsync(IReadOnlyList<HidDeviceInfo> devices, CancellationToken ct)
        => Task.Run<IReadOnlyList<BatteryReading>>(() => Poll(devices, ct), ct);

    private List<BatteryReading> Poll(IReadOnlyList<HidDeviceInfo> devices, CancellationToken ct)
    {
        var readings = new List<BatteryReading>();
        PollA7Pro(devices, readings, ct);
        PollF108(devices, readings, ct);
        PollV9Max(devices, readings, ct);
        PollSc580(devices, readings, ct);
        PollSonix(devices, readings, ct);
        return readings;
    }

    // Sonix 2.4 GHz receivers (0C45:FEFE / 0C45:FEFC): 33-byte HFD frame on FF60:0061.
    // Request: 00 AA 10 18 00 00 00 01 00 ...; reply: [report id] 55 10 18 ... payload[17] = level, payload[18] = power.
    private static void PollSonix(IReadOnlyList<HidDeviceInfo> devices, List<BatteryReading> readings, CancellationToken ct)
    {
        var groups = devices.Where(d => d.Vid == 0x0C45 && d.Pid is 0xFEFE or 0xFEFC
                         && d.OutputLen == 33 && d.InputLen >= 33
                         && ((d.UsagePage == 0xFF60 && d.Usage == 0x0061) || (d.UsagePage == 0xFF80 && d.Usage == 0x0001)))
                     .GroupBy(d => d.GroupKey);
        foreach (var group in groups)
        {
            ct.ThrowIfCancellationRequested();
            var device = group.First();
            using var handle = HidNative.Open(device.Path);
            if (handle is null) continue;
            var request = new byte[33];
            request[1] = 0xAA;
            request[2] = 0x10;
            request[3] = 0x18;
            request[7] = 0x01;
            if (!handle.Write(request)) continue;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                ct.ThrowIfCancellationRequested();
                var reply = handle.Read(33, 200);
                if (reply is null || reply.Length < 28) continue;
                int h = reply[0] == 0x55 ? 0 : (reply[1] == 0x55 ? 1 : -1);
                if (h < 0 || reply.Length < h + 27) continue;
                if (reply[h + 1] != 0x10 || reply[h + 2] != 0x18 || reply[h + 6] != 0x01) continue;
                int level = reply[h + 25];
                int power = reply[h + 26];
                if (level > 100 || power > 2) continue;
                bool charging = power is 1 or 2;
                readings.Add(new BatteryReading($"aula:sonix:{device.GroupKey}", DisplayName(device, "AULA Keyboard"),
                    level, charging, true, "AULA", DeviceKind.Keyboard));
                break;
            }
        }
    }

    private static string DisplayName(HidDeviceInfo device, string fallback)
        => string.IsNullOrWhiteSpace(device.Product) ? fallback : device.Product;

    // 38A6:0001 — "55 65 01" → "55 65 <percent> <power>"; power 0 = wired (full), 2 = battery.
    private static void PollA7Pro(IReadOnlyList<HidDeviceInfo> devices, List<BatteryReading> readings, CancellationToken ct)
    {
        foreach (var group in devices.Where(d => d.Vid == 0x38A6 && d.Pid == 0x0001
                     && d.UsagePage == 0xFF90 && d.Usage == 0x0001 && d.OutputLen >= 64
                     && d.Product.Trim().Equals("aula-a7pro", StringComparison.OrdinalIgnoreCase))
                 .GroupBy(d => d.GroupKey))
        {
            ct.ThrowIfCancellationRequested();
            var device = group.First();
            using var handle = HidNative.Open(device.Path);
            if (handle is null) continue;
            var request = new byte[64];
            request[0] = 0x55;
            request[1] = 0x65;
            request[2] = 0x01;
            if (!handle.Write(request)) continue;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                var reply = handle.Read(64, 500);
                if (reply is null || reply.Length < 4 || reply[0] != 0x55 || reply[1] != 0x65) continue;
                int level = reply[2];
                int power = reply[3];
                if (level > 100 || power is not (0 or 2)) continue;
                readings.Add(new BatteryReading($"aula:a7pro:{device.GroupKey}", DisplayName(device, "AULA A7Pro Headset"),
                    power == 0 ? 100 : level, power == 0, true, "AULA", DeviceKind.Headset));
                break;
            }
        }
    }

    // 05AC:024F interface 3 — 33-byte output report, reply "20 01 00 <level> ... <sum>".
    private static void PollF108(IReadOnlyList<HidDeviceInfo> devices, List<BatteryReading> readings, CancellationToken ct)
    {
        foreach (var group in devices.Where(d => d.Vid == 0x05AC && d.Pid == 0x024F && d.InterfaceNumber == 3
                     && d.UsagePage == 0xFF60 && d.Usage == 0x0061 && d.OutputLen == 33
                     && d.Product.Trim().Equals("F108Pro Dongle", StringComparison.OrdinalIgnoreCase))
                 .GroupBy(d => d.GroupKey))
        {
            ct.ThrowIfCancellationRequested();
            var device = group.First();
            using var handle = HidNative.Open(device.Path);
            if (handle is null) continue;
            var request = new byte[33];
            request[1] = 0x20;
            request[2] = 0x01;
            request[32] = 0x21;
            if (!handle.Write(request)) continue;
            for (int attempt = 0; attempt < 4; attempt++)
            {
                var reply = handle.Read(33, 150);
                if (reply is null || reply.Length < 32) continue;
                var frame = reply.Length >= 33 && reply[0] == 0 ? reply.AsSpan(1, 32) : reply.AsSpan(0, 32);
                if (frame[0] != 0x20 || frame[1] != 0x01 || frame[2] != 0x00) continue;
                int sum = 0;
                for (int i = 0; i < 31; i++) sum += frame[i];
                if ((sum & 0xFF) != frame[31] || frame[3] > 100) continue;
                readings.Add(new BatteryReading($"aula:f108:{device.GroupKey}", "AULA F108 Pro", frame[3], false, true, "AULA", DeviceKind.Keyboard));
                break;
            }
        }
    }

    // 320F:22A0 receiver / 22B7 cable — 32-byte report id 4 frames, command 0x1a returns level/charging state.
    private static void PollV9Max(IReadOnlyList<HidDeviceInfo> devices, List<BatteryReading> readings, CancellationToken ct)
    {
        var candidates = devices.Where(d => d.Vid == 0x320F && d.Pid is 0x22A0 or 0x22B7
                                       && d.UsagePage == 0xFF1C && d.Usage == 0x0092 && d.OutputLen >= 32).ToList();
        if (candidates.Count == 0) return;
        var device = candidates.FirstOrDefault(d => d.Pid == 0x22B7) ?? candidates[0];
        using var handle = HidNative.Open(device.Path);
        if (handle is null) return;
        if (!SendV9Frame(handle, 0x01, 400, p => p.Length > 2 && p[2] == 0x01, ct)) return;
        if (!SendV9Frame(handle, 0x1A, 600, p => p.Length > 7 && (p[2] == 0x1A || p[2] == 0x00) && p[4] == 0 && p[5] == 0, ct, out var answer))
            return;
        SendV9Frame(handle, 0x02, 300, p => p.Length > 2 && p[2] == 0x02, ct);
        int level = answer[7];
        if (level is < 1 or > 100) return;
        bool charging = answer[8] is 1 or 2;
        readings.Add(new BatteryReading($"aula:v9max:{device.GroupKey}", "AULA V9 Max+", level, charging, true, "AULA", DeviceKind.Mouse));
    }

    private static bool SendV9Frame(HidHandle handle, byte command, int timeoutMs, Func<byte[], bool> match, CancellationToken ct)
        => SendV9Frame(handle, command, timeoutMs, match, ct, out _);

    private static bool SendV9Frame(HidHandle handle, byte command, int timeoutMs, Func<byte[], bool> match,
        CancellationToken ct, out byte[] payload)
    {
        payload = [];
        var frame = new byte[32];
        frame[0] = 0x04;
        frame[3] = command;
        if (!handle.Write(frame)) return false;
        var deadline = Environment.TickCount64 + timeoutMs;
        while (Environment.TickCount64 < deadline)
        {
            ct.ThrowIfCancellationRequested();
            var reply = handle.Read(64, 100);
            if (reply is null || reply.Length < 4 || reply[0] != 0x04) continue;
            var body = reply[1..];
            // Link-status notifications (aa .. aa) mean the wireless link dropped.
            if (body.Length > 7 && body[0] == 0xAA && body[2] == 0xAA && body[7] != 0xFF) return false;
            if (match(body)) { payload = body; return true; }
        }
        return false;
    }

    // 248D:5B5F — 33-byte feature report, report id 0x0C, sensor marker "M057".
    private void PollSc580(IReadOnlyList<HidDeviceInfo> devices, List<BatteryReading> readings, CancellationToken ct)
    {
        foreach (var group in devices.Where(d => d.Vid == 0x248D && d.Pid == 0x5B5F
                     && d.UsagePage == 0xFF00 && d.Usage == 0x0001 && d.FeatureLen >= 33)
                 .GroupBy(d => d.GroupKey))
        {
            ct.ThrowIfCancellationRequested();
            var device = group.First();
            using var handle = HidNative.Open(device.Path);
            if (handle is null) continue;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                sequence = (byte)(sequence % 255 + 1);
                var request = new byte[33];
                request[0] = 0x0C;
                request[1] = 0x01;
                request[2] = 0x20;
                request[3] = 0x00;
                request[4] = sequence;
                if (!handle.SetFeature(request)) continue;
                Thread.Sleep(10);
                bool parsed = false;
                for (int read = 0; read < 5 && !parsed; read++)
                {
                    var reply = new byte[33];
                    if (!handle.GetFeature(reply)) { Thread.Sleep(10); continue; }
                    if (reply[0] != 0x0C || reply[2] != 0x20 || reply[3] != 0x00) { Thread.Sleep(10); continue; }
                    if (reply[8] != (byte)'M' || reply[9] != (byte)'0' || reply[10] != (byte)'5' || reply[11] != (byte)'7') { Thread.Sleep(10); continue; }
                    if (reply[0x0F] != 0x25 || reply[0x12] > 100 || reply[0x13] > 2 || reply[0x15] == 0) { Thread.Sleep(10); continue; }
                    bool charging = reply[0x13] is 1 or 2;
                    int level = reply[0x13] == 2 ? 100 : reply[0x12];
                    readings.Add(new BatteryReading($"aula:sc580:{device.GroupKey}", DisplayName(device, "AULA SC580 SE"), level, charging, true, "AULA", DeviceKind.Mouse));
                    parsed = true;
                }
                if (parsed) break;
            }
        }
    }
}
