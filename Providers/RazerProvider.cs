using PeripheralBattery.Native;

namespace PeripheralBattery.Providers;

/// <summary>Razer Synapse feature reports: 90-byte payload behind report id 0, power class 0x07.</summary>
public sealed class RazerProvider : IHidProvider
{
    private const ushort Vid = 0x1532;
    private const byte Ok = 0x02;

    private const string KnownData =
        "0528:3F:BlackShark V2 Pro (2020)|0555:3F:BlackShark V2 Pro (2023)|0556:3F:BlackShark V2 Pro (2023)|0557:3F:BlackShark V2 Pro (2023)|00A4:1F:Mouse Dock Pro|0290:9F:DeathStalker V2 Pro|0292:1F:DeathStalker V2 Pro|0296:9F:DeathStalker V2 Pro TKL|0298:1F:DeathStalker V2 Pro TKL|0271:9F:BlackWidow V3 Mini HyperSpeed|0258:1F:BlackWidow V3 Mini HyperSpeed|02BA:9F:BlackWidow V4 Mini HyperSpeed|02B9:1F:BlackWidow V4 Mini HyperSpeed|02D5:9F:BlackWidow V4 Tenkeyless HyperSpeed|02D7:1F:BlackWidow V4 Tenkeyless HyperSpeed|001F:FF:Naga Epic|0024:FF:Mamba (2012)|0025:FF:Mamba (2012)|0032:FF:Ouroboros|003E:FF:Naga Epic Chroma|003F:FF:Naga Epic Chroma|0044:FF:Mamba|0045:FF:Mamba|0059:3F:Lancehead|005A:3F:Lancehead|0062:1F:Atheris|006F:1F:Lancehead Wireless|0070:1F:Lancehead Wireless|0072:3F:Mamba Wireless|0073:3F:Mamba Wireless|0077:1F:Pro Click|0080:1F:Pro Click|007A:FF:Viper Ultimate|007B:FF:Viper Ultimate|007C:3F:DeathAdder V2 Pro|007D:3F:DeathAdder V2 Pro|0083:FF:Basilisk X HyperSpeed|0086:1F:Basilisk Ultimate|0088:1F:Basilisk Ultimate|008F:1F:Naga Pro|0090:1F:Naga Pro|0094:1F:Orochi V2|009A:1F:Pro Click Mini|009C:1F:DeathAdder V2 X HyperSpeed|009E:1F:Viper Mini SE|009F:1F:Viper Mini SE|00A5:1F:Viper V2 Pro|00A6:1F:Viper V2 Pro|00A7:1F:Naga V2 Pro|00A8:1F:Naga V2 Pro|00AA:1F:Basilisk V3 Pro|00AB:1F:Basilisk V3 Pro|00AF:1F:Cobra Pro|00B0:1F:Cobra Pro|00B3:1F:HyperPolling Dongle|00B4:1F:Naga V2 HyperSpeed|00B6:1F:DeathAdder V3 Pro|00B7:1F:DeathAdder V3 Pro|00B8:1F:Viper V3 HyperSpeed|00B9:1F:Basilisk V3 X HyperSpeed|00BE:1F:DeathAdder V4 Pro|00BF:1F:DeathAdder V4 Pro|00C0:1F:Viper V3 Pro|00C1:1F:Viper V3 Pro|00C2:1F:DeathAdder V3 Pro|00C3:1F:DeathAdder V3 Pro|00C4:1F:DeathAdder V3 HyperSpeed|00C5:1F:DeathAdder V3 HyperSpeed|00C7:1F:Pro Click V2 Vertical Edition|00C8:1F:Pro Click V2 Vertical Edition|00CC:1F:Basilisk V3 Pro 35K|00CD:1F:Basilisk V3 Pro 35K|00D0:1F:Pro Click V2|00D1:1F:Pro Click V2|00D3:1F:Basilisk Mobile|00D4:1F:Basilisk Mobile|00D6:1F:Basilisk V3 Pro 35K Phantom Green|00D7:1F:Basilisk V3 Pro 35K Phantom Green|025A:3F:BlackWidow V3 Pro|025C:9F:BlackWidow V3 Pro";

    private static readonly Dictionary<int, (string Name, byte Tid)> Known = ParseKnown();
    private static readonly string[] WirelessWords = ["hyperspeed", "wireless", "receiver", "dongle", "dock", "blackshark", "barracuda", "nari"];

    public string Name => "Razer";

    private static Dictionary<int, (string, byte)> ParseKnown()
    {
        var map = new Dictionary<int, (string, byte)>();
        foreach (string row in KnownData.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = row.Split(':', 3);
            map[Convert.ToInt32(parts[0], 16)] = (parts[2], Convert.ToByte(parts[1], 16));
        }
        return map;
    }

    public Task<IReadOnlyList<BatteryReading>> PollAsync(IReadOnlyList<HidDeviceInfo> devices, CancellationToken ct)
        => Task.Run<IReadOnlyList<BatteryReading>>(() => Poll(devices, ct), ct);

    private List<BatteryReading> Poll(IReadOnlyList<HidDeviceInfo> devices, CancellationToken ct)
    {
        var readings = new List<BatteryReading>();
        var candidates = devices.Where(d => d.Vid == Vid && (Known.ContainsKey(d.Pid) || HasWirelessWord(d.Product)))
            .GroupBy(d => d.Pid);
        foreach (var group in candidates)
        {
            ct.ThrowIfCancellationRequested();
            var first = group.First();
            string product = group.Select(d => d.Product).FirstOrDefault(p => !string.IsNullOrWhiteSpace(p)) ?? "";
            (string Name, byte Tid) info = Known.TryGetValue(first.Pid, out var known)
                ? known
                : (string.IsNullOrWhiteSpace(product) ? $"Razer {first.Pid:X4}" : product, (byte)0x1F);
            bool done = false;
            foreach (var device in group.Where(d => d.FeatureLen >= 90))
            {
                if (done) break;
                using var handle = HidNative.Open(device.Path);
                if (handle is null) continue;
                foreach (byte tid in new[] { info.Tid, (byte)0x1F, (byte)0x3F, (byte)0xFF, (byte)0x9F })
                {
                    if (!TryRead(handle, tid, out int? level, out bool charging) || level is null) continue;
                    string name = "Razer " + info.Name;
                    readings.Add(new BatteryReading($"razer:{first.Pid:X4}", name, level, charging, true, "Razer", DeviceKindGuess.Guess(name)));
                    done = true;
                    break;
                }
            }
        }
        return readings;
    }

    private static bool HasWirelessWord(string product)
    {
        string lower = product.ToLowerInvariant();
        return WirelessWords.Any(w => lower.Contains(w));
    }

    private static byte[] BuildRequest(byte tid, byte command)
    {
        var message = new byte[90];
        message[1] = tid;
        message[5] = 0x02;
        message[6] = 0x07;
        message[7] = command;
        byte crc = 0;
        for (int i = 2; i < 88; i++) crc ^= message[i];
        message[88] = crc;
        return message;
    }

    private static bool TryRead(HidHandle handle, byte tid, out int? level, out bool charging)
    {
        level = null;
        charging = false;
        int? raw = Query(handle, tid, 0x80);
        if (raw is null) return false;
        level = (int)Math.Round(raw.Value / 255.0 * 100);
        int? charge = Query(handle, tid, 0x84);
        charging = charge is not null and not 0;
        return true;
    }

    private static int? Query(HidHandle handle, byte tid, byte command)
    {
        var request = new byte[91];
        BuildRequest(tid, command).CopyTo(request, 1);
        for (int send = 0; send < 3; send++)
        {
            if (!handle.SetFeature(request)) return null;
            Thread.Sleep(20);
            var response = new byte[91];
            for (int read = 0; read < 4; read++)
            {
                Array.Clear(response);
                if (!handle.GetFeature(response)) break;
                // response[0] is the report id (0); the 90-byte message starts at response[1].
                if (response.Length >= 91 && response[1 + 6] == 0x07 && response[1 + 7] == command)
                {
                    if (response[1] == Ok) return response[1 + 9];
                    if (response[1] is 0x01 or 0x04 or 0x05) return null; // busy / timeout / unsupported
                }
                Thread.Sleep(10);
            }
        }
        return null;
    }
}
