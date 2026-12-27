using PeripheralBattery.Native;

namespace PeripheralBattery.Providers;

/// <summary>CompX 17-byte report protocol shared by ATK/VXE/Pulsar/AULA F75-style 2.4 GHz receivers.</summary>
public sealed class CompxProvider : IHidProvider
{
    public string Name => "CompX";

    public Task<IReadOnlyList<BatteryReading>> PollAsync(IReadOnlyList<HidDeviceInfo> devices, CancellationToken ct)
        => Task.Run<IReadOnlyList<BatteryReading>>(() => Poll(devices, ct), ct);

    private static bool IsCandidate(HidDeviceInfo d)
    {
        if (d.OutputLen != 17) return false;
        if (d.Vid == 0x3554 && d.Pid == 0xFA09) return true; // shared 2.4 GHz receiver (AULA / LEOBOG / CompX)
        return d.Vid == 0x373B && d.Pid is 0x101A or 0x101B or 0x1278; // ATK / VXE / Pulsar mice
    }

    private List<BatteryReading> Poll(IReadOnlyList<HidDeviceInfo> devices, CancellationToken ct)
    {
        var readings = new List<BatteryReading>();
        foreach (var group in devices.Where(IsCandidate).GroupBy(d => d.GroupKey))
        {
            ct.ThrowIfCancellationRequested();
            var device = group.FirstOrDefault(d => d.UsagePage == 0xFF02 && d.Usage == 0x0002 && d.OutputLen == 17)
                         ?? group.First();
            using var handle = HidNative.Open(device.Path);
            if (handle is null) continue;
            var request = new byte[17];
            request[0] = 0x08;
            request[1] = 0x04;
            int sum = 0;
            for (int i = 0; i < 16; i++) sum += request[i];
            request[16] = (byte)((0x55 - sum) & 0xFF);
            if (!handle.Write(request)) continue;
            for (int attempt = 0; attempt < 12; attempt++)
            {
                ct.ThrowIfCancellationRequested();
                var reply = handle.Read(17, attempt == 0 ? 700 : 60);
                if (reply is null || reply.Length < 17) continue;
                if (reply[0] != 0x08 || reply[1] != 0x04) continue;
                int check = 0;
                for (int i = 0; i < 16; i++) check += reply[i];
                if (((0x55 - check) & 0xFF) != reply[16]) continue;
                if (reply[6] is > 100 or 0) continue;
                string name = string.IsNullOrWhiteSpace(device.Product) ? "CompX Wireless Device" : device.Product;
                readings.Add(new BatteryReading($"compx:{device.Vid:X4}:{device.Pid:X4}:{device.GroupKey}", name, reply[6], reply[7] != 0, true, "CompX", DeviceKind.Keyboard));
                break;
            }
        }
        return readings;
    }
}
