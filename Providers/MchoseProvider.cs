using PeripheralBattery.Native;

namespace PeripheralBattery.Providers;

/// <summary>MCHOSE 2.4 GHz receivers: 13 4A keyboards, K99, 0x0900 V2 mice, 0x06 feature mice, A5, headsets.</summary>
public sealed class MchoseProvider : IHidProvider
{
    private static readonly int[] Kb13Pids = [0x2001, 0x2004];
    private static readonly int[] Mouse06Pids = [0x100A, 0x100B, 0x100C, 0x1001, 0x4015, 0x4016, 0x4018, 0x4019, 0x4021, 0x4023];
    private static readonly int[] MouseV2Pids = [0x1014, 0x1015, 0x1018, 0x101D, 0x4026, 0x4027, 0x4028, 0x4029, 0x402A,
        0x4030, 0x4031, 0x4032, 0x4033, 0x4034, 0x4035, 0x4036, 0x4037, 0x4038];
    private static readonly int[] A5Pids = [0xF013, 0xF015, 0xF017, 0xF018, 0xF019];
    private static readonly int[] RealtekPids = [0x1020, 0x0031, 0x0011];

    public string Name => "MCHOSE";

    public Task<IReadOnlyList<BatteryReading>> PollAsync(IReadOnlyList<HidDeviceInfo> devices, CancellationToken ct)
        => Task.Run<IReadOnlyList<BatteryReading>>(() => Poll(devices, ct), ct);

    private List<BatteryReading> Poll(IReadOnlyList<HidDeviceInfo> devices, CancellationToken ct)
    {
        var readings = new List<BatteryReading>();
        PollKb13(devices, readings, ct);
        PollK99(devices, readings, ct);
        PollMouseV2(devices, readings, ct);
        PollMouse06(devices, readings, ct);
        PollA5(devices, readings, ct);
        PollHeadsets(devices, readings, ct);
        return readings;
    }

    private static string PickName(HidDeviceInfo device, string fallback)
        => string.IsNullOrWhiteSpace(device.Product) ? fallback : device.Product;

    // ---- 13 4A 20-byte keyboard frame ------------------------------------------------

    private static void PollKb13(IReadOnlyList<HidDeviceInfo> devices, List<BatteryReading> readings, CancellationToken ct)
    {
        bool appleMchose = devices.Any(d => d.Vid == 0x05AC && d.Pid == 0x024F && d.InterfaceNumber == 1
                                            && d.UsagePage == 0xFF04 && d.Usage == 0x0002);
        var candidates = devices.Where(d =>
        {
            if (d.UsagePage != 0xFF02 || d.Usage != 0x0002) return false;
            if (d.Vid == 0x41E4 && Kb13Pids.Contains(d.Pid)) return d.OutputLen >= 20;
            if (d.Vid == 0x258A && d.Pid == 0x01BB) return d.OutputLen >= 20;
            if (d.Vid == 0x3554 && d.Pid == 0xFA09) return d.OutputLen == 20;
            return d.Vid == 0x05AC && d.Pid == 0x024F && appleMchose && d.OutputLen == 20;
        });
        foreach (var group in candidates.GroupBy(d => d.GroupKey))
        {
            ct.ThrowIfCancellationRequested();
            var device = group.First();
            using var handle = HidNative.Open(device.Path);
            if (handle is null) continue;
            var request = new byte[20];
            request[0] = 0x13;
            request[1] = 0x4A;
            request[2] = 0x01;
            request[3] = 0x00;
            int sum = 0;
            for (int i = 0; i < 19; i++) sum += request[i];
            request[19] = (byte)(sum & 0xFF);
            if (!handle.Write(request)) continue;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                var reply = handle.Read(20, 200);
                if (reply is null || reply.Length < 20) continue;
                if (reply[0] != 0x13 || reply[1] != 0x4A || reply[2] != 0x01 || reply[3] != 0x00) continue;
                int check = 0;
                for (int i = 0; i < 19; i++) check += reply[i];
                if ((check & 0xFF) != reply[19] || reply[5] is < 1 or > 100) continue;
                int hi = (reply[6] >> 4) & 0x0F;
                bool charging = hi == 1;
                string fallback = device.Vid == 0x41E4 && device.Pid == 0x2001 ? "MCHOSE K87"
                    : device.Vid == 0x41E4 && device.Pid == 0x2004 ? "MCHOSE G98 Pro"
                    : device.Vid == 0x258A ? "MCHOSE Z75S"
                    : device.Vid == 0x3554 ? "CompX 2.4 GHz Keyboard"
                    : "MCHOSE Keyboard";
                string name = PickName(device, fallback);
                if (device.Vid == 0x3554 && string.IsNullOrWhiteSpace(device.Product)) name = fallback;
                readings.Add(new BatteryReading($"mchose:kb13:{device.GroupKey}", name, reply[5], charging, true, "MCHOSE", DeviceKind.Keyboard));
                break;
            }
        }
    }

    // ---- K99 V3: 64-byte request behind report id 0x55, reply AA 05 ... -------------

    private static void PollK99(IReadOnlyList<HidDeviceInfo> devices, List<BatteryReading> readings, CancellationToken ct)
    {
        foreach (var group in devices.Where(d => d.Vid == 0x3837 && d.Pid == 0x3033
                     && ((d.UsagePage == 0x0001 && d.Usage == 0x0000) || (d.UsagePage == 0xFF31 && d.Usage == 0x0074))
                     && d.OutputLen >= 64)
                 .GroupBy(d => d.GroupKey))
        {
            ct.ThrowIfCancellationRequested();
            var device = group.First();
            using var handle = HidNative.Open(device.Path);
            if (handle is null) continue;
            var request = new byte[65];
            request[1] = 0x55;
            request[2] = 0x05;
            request[4] = 0x38;
            request[5] = 0x38;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                if (!handle.Write(request)) continue;
                var deadline = Environment.TickCount64 + 200;
                while (Environment.TickCount64 < deadline)
                {
                    ct.ThrowIfCancellationRequested();
                    var reply = handle.Read(65, 250);
                    if (reply is null || reply.Length == 0) continue;
                    if (TryParseK99(reply, out int level, out bool charging))
                    {
                        readings.Add(new BatteryReading($"mchose:k99:{device.GroupKey}", "MCHOSE K99 V3", level, charging, true, "MCHOSE", DeviceKind.Keyboard));
                        attempt = 99;
                        break;
                    }
                }
                if (attempt == 99) break;
            }
        }
    }

    private static bool TryParseK99(byte[] reply, out int level, out bool charging)
    {
        level = 0;
        charging = false;
        if (reply.Length >= 65 && reply[0] == 0x00 && reply[1] == 0xAA) reply = reply[1..];
        if (reply.Length < 64 || reply[0] != 0xAA || reply[1] != 0x05) return false;
        int size = reply[4];
        int offset = reply[5] | reply[6] << 8;
        if (size < 33 || offset != 0 || 8 + size > reply.Length) return false;
        int checksum = reply[4] + reply[5] + reply[6] + reply[7];
        for (int i = 8; i < 8 + size; i++) checksum += reply[i];
        if ((checksum & 0xFF) != reply[3]) return false;
        int raw = reply[40];
        level = raw & 0x7F;
        charging = (raw & 0x80) != 0;
        return level is >= 1 and <= 100;
    }

    // ---- V2 0x0900 mice (report id 0x4D) ---------------------------------------------

    private static void PollMouseV2(IReadOnlyList<HidDeviceInfo> devices, List<BatteryReading> readings, CancellationToken ct)
    {
        var candidates = devices.Where(d => d.Vid == 0x3837 && MouseV2Pids.Contains(d.Pid)
                                            && (d.UsagePage == 0xFF80 || d.UsagePage == 0xFF01)
                                            && d.Usage == 0x0001 && d.OutputLen >= 64);
        foreach (var group in candidates.GroupBy(d => d.GroupKey))
        {
            ct.ThrowIfCancellationRequested();
            var device = group.OrderByDescending(d => d.UsagePage == 0xFF80).First();
            using var handle = HidNative.Open(device.Path);
            if (handle is null) continue;
            var request = new byte[64];
            request[0] = 0x4D;
            request[1] = 0x01;
            request[2] = 0x01;
            request[3] = 0x10;
            request[5] = 0x09;
            byte xor = 0;
            for (int i = 2; i <= 7 + request[3]; i++) xor ^= request[i];
            request[8 + request[3]] = xor;
            if (!handle.Write(request)) continue;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                var reply = handle.Read(64, 250);
                if (reply is null || reply.Length < 16) continue;
                if (!TryParseV2(reply, device.Pid == 0x1015, out int level, out bool charging, out bool linked)) continue;
                if (!linked) break;
                string fallback = device.Pid == 0x1015 ? "MCHOSE G87 V3"
                    : device.Pid == 0x1014 ? "MCHOSE K7 V2 Ultra+"
                    : device.Pid == 0x101D ? "MCHOSE V7 Pro"
                    : "MCHOSE Mouse";
                string name = PickName(device, fallback);
                DeviceKind kind = device.Pid == 0x1015 || DeviceKindGuess.Guess(name) == DeviceKind.Keyboard ? DeviceKind.Keyboard : DeviceKind.Mouse;
                readings.Add(new BatteryReading($"mchose:v2:{device.GroupKey}", name, level, charging, true, "MCHOSE", kind));
                break;
            }
        }
    }

    private static bool TryParseV2(byte[] r, bool k87Trailer, out int level, out bool charging, out bool linked)
    {
        level = 0;
        charging = false;
        linked = false;
        if (r.Length < 16 || r[0] != 0x4D || r[1] != 0x01 || r[2] != 0x01 || r[4] != 0x00 || r[5] != 0x09) return false;
        int len = r[3];
        int end = 8 + len;
        if (len < 13 || end >= r.Length) return false;
        byte xor = 0;
        for (int i = 2; i < end; i++) xor ^= r[i];
        if (r[end] != xor) return false;
        int tail = end + 1;
        while (tail < r.Length && r[tail] == 0) tail++;
        bool trailerOk = tail == r.Length || (k87Trailer && r.Length - (end + 1) >= 3 && r[end + 1] == 0 && r[end + 2] == 0);
        if (!trailerOk) return false;
        var p = r.AsSpan(8);
        if (p[0] != 0x37 || p[1] != 0x38) return false;
        int link = p[10];
        int charge = p[11];
        int lvl = p[12];
        if (charge > 2 || lvl is < 1 or > 100) return false;
        linked = link != 0;
        level = lvl;
        charging = charge is 1 or 2;
        return true;
    }

    // ---- Classic mice: inverted 0x06 feature report ----------------------------------

    private static void PollMouse06(IReadOnlyList<HidDeviceInfo> devices, List<BatteryReading> readings, CancellationToken ct)
    {
        var candidates = devices.Where(d =>
            ((d.Vid == 0x3837 && Mouse06Pids.Contains(d.Pid)) || (d.Vid == 0x5253 && RealtekPids.Contains(d.Pid)))
            && d.UsagePage == 0xFF01 && d.Usage == 0x0001 && d.FeatureLen >= 64);
        foreach (var group in candidates.GroupBy(d => d.GroupKey))
        {
            ct.ThrowIfCancellationRequested();
            var device = group.First();
            using var handle = HidNative.Open(device.Path);
            if (handle is null) continue;
            bool bondTried = false;
            for (int round = 0; round < 2; round++)
            {
                foreach (var (report, length) in new (byte, int)[] { (0x11, 20), (0x12, 64) })
                {
                    if (TryRead06(handle, report, length, out int level, out bool charging, out int flags, out int model))
                    {
                        bool disconnected = (flags & 0x08) == 0 && (model == 0x00B1 || model == 0x4016);
                        if (disconnected) goto nextDevice;
                        string fallback = device.Pid switch
                        {
                            0x100A => "MCHOSE A7 V2 Pro", 0x100B => "MCHOSE A7 V2 Ultra", 0x4015 => "MCHOSE L7 Pro+",
                            0x4018 => "MCHOSE A7 V2 Pro", 0x4019 => "MCHOSE A7 V2 Ultra", 0x4021 => "MCHOSE A7 V2 Ultra+",
                            0x4023 => "MCHOSE A7 V2 Pro+", 0x0031 => "MCHOSE M7 Ultra", 0x0011 => "MCHOSE A7 Ultra",
                            _ => "MCHOSE Mouse"
                        };
                        string name = PickName(device, fallback);
                        DeviceKind kind = DeviceKindGuess.Guess(name) == DeviceKind.Keyboard ? DeviceKind.Keyboard : DeviceKind.Mouse;
                        readings.Add(new BatteryReading($"mchose:06:{device.GroupKey}", name, level, charging, true, "MCHOSE", kind));
                        goto nextDevice;
                    }
                }
                // Some Realtek receivers stay silent until a bond/keep-alive command is sent.
                if (!bondTried && device.Vid == 0x5253)
                {
                    bondTried = true;
                    var bond = new byte[65];
                    bond[0] = 0x11;
                    bond[1] = (byte)(0x03 ^ 0xFF);
                    Array.Fill(bond, (byte)0xFF, 2, 63);
                    handle.SetFeature(bond);
                    Thread.Sleep(120);
                    continue;
                }
                break;
            }
            nextDevice:;
        }
    }

    private static bool TryRead06(HidHandle handle, byte report, int length, out int level, out bool charging, out int flags, out int model)
    {
        level = 0;
        charging = false;
        flags = 0;
        model = 0;
        var request = new byte[65];
        request[0] = report;
        request[1] = 0x06 ^ 0xFF;
        Array.Fill(request, (byte)0xFF, 2, 63);
        if (!handle.SetFeature(request)) return false;
        Thread.Sleep(120);
        for (int read = 0; read < 4; read++)
        {
            var reply = new byte[65];
            if (!handle.GetFeature(reply)) { Thread.Sleep(20); continue; }
            if (reply[0] != report) { Thread.Sleep(20); continue; }
            bool inverted;
            if (reply[1] == (0x06 ^ 0xFF)) inverted = true;
            else if (reply[1] == 0x06) inverted = false;
            else { Thread.Sleep(20); continue; }
            var p = new byte[63];
            for (int i = 0; i < 63; i++) p[i] = inverted ? (byte)~reply[2 + i] : reply[2 + i];
            int vid = p[0] | p[1] << 8;
            if (vid is not (0x5253 or 0x3837 or 0x41E4)) return false;
            int lvl = p[9];
            if (lvl is < 1 or > 100) return false;
            level = lvl;
            charging = p[10] != 0;
            flags = p[8];
            model = p[2] | p[3] << 8;
            return true;
        }
        return false;
    }

    // ---- A5 series: 65-byte feature report, command 0x83 -----------------------------

    private static void PollA5(IReadOnlyList<HidDeviceInfo> devices, List<BatteryReading> readings, CancellationToken ct)
    {
        foreach (var group in devices.Where(d => d.Vid == 0x2023 && A5Pids.Contains(d.Pid)
                     && d.UsagePage == 0xFFFF && d.FeatureLen >= 64)
                 .GroupBy(d => d.GroupKey))
        {
            ct.ThrowIfCancellationRequested();
            var device = group.First();
            using var handle = HidNative.Open(device.Path);
            if (handle is null) continue;
            var request = new byte[65];
            request[3] = 0x02;
            request[4] = 0x02;
            request[6] = 0x83;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (!handle.SetFeature(request)) break;
                Thread.Sleep(34);
                bool parsed = false;
                for (int read = 0; read < 8 && !parsed; read++)
                {
                    var reply = new byte[65];
                    if (!handle.GetFeature(reply)) { Thread.Sleep(10); continue; }
                    if (TryParseA5(reply, out int level, out bool charging))
                    {
                        string fallback = device.Pid switch
                        {
                            0xF013 => "MCHOSE A5 Pro Max 1K", 0xF015 => "MCHOSE A5 Pro Max 4K",
                            0xF017 => "MCHOSE A5 Pro", 0xF018 => "MCHOSE A5 Pro Max",
                            _ => "MCHOSE A5 Pro"
                        };
                        readings.Add(new BatteryReading($"mchose:a5:{device.GroupKey}", PickName(device, fallback), level, charging, true, "MCHOSE", DeviceKind.Mouse));
                        parsed = true;
                    }
                    else Thread.Sleep(10);
                }
                if (parsed) break;
            }
        }
    }

    private static bool TryParseA5(byte[] r, out int level, out bool charging)
    {
        level = 0;
        charging = false;
        int at = r[0] == 0xA1 ? 0 : r[1] == 0xA1 ? 1 : -1;
        if (at < 0 || at + 8 > r.Length) return false;
        if (r[at + 4] != 0x00 || r[at + 5] != 0x83) return false;
        int lvl = r[at + 7];
        if (lvl is < 1 or > 100) return false;
        level = lvl;
        charging = r[at + 6] > 0;
        return true;
    }

    // ---- Headsets: 55 65 status and AA audio-style frames ----------------------------

    private static void PollHeadsets(IReadOnlyList<HidDeviceInfo> devices, List<BatteryReading> readings, CancellationToken ct)
    {
        var candidates = devices.Where(d => d.Vid == 0x3837
                                            && d.Pid is 0x600A or 0x6009 or 0x600D or 0x6045 or 0x6011 or 0x6013
                                            && d.OutputLen >= 64);
        foreach (var group in candidates.GroupBy(d => d.GroupKey))
        {
            ct.ThrowIfCancellationRequested();
            var all = group.ToList();
            var first = all[0];
            bool isAudioFrame = first.Pid is 0x6011 or 0x6013;
            bool isTurbo = first.Pid is 0x6009 or 0x600D;
            var device = isAudioFrame
                ? all.FirstOrDefault(d => d.UsagePage == 0xFF07 && d.Usage == 0x0222)
                : all.FirstOrDefault(d => (d.UsagePage == 0xFF90 && d.Usage == 0x0001) || (d.UsagePage == 0xFF82 && d.Usage == 0x0001));
            if (device is null) continue;
            using var handle = HidNative.Open(device.Path);
            if (handle is null) continue;
            int? level = null;
            bool charging = false;
            bool ok;
            if (isAudioFrame) ok = ReadAudio(handle, out level, out charging);
            else
            {
                ok = ReadHeadset55(handle, isTurbo, out level, out charging);
                if (!ok && first.Pid == 0x600A)
                {
                    var audioDevice = all.FirstOrDefault(d => d.UsagePage == 0xFF07 && d.Usage == 0x0222);
                    if (audioDevice is not null)
                    {
                        using var audioHandle = HidNative.Open(audioDevice.Path);
                        if (audioHandle is not null) ok = ReadAudio(audioHandle, out level, out charging);
                    }
                }
            }
            if (!ok) continue;
            string fallback = first.Pid switch
            {
                0x600A => "MCHOSE V9 Headset", 0x6009 => "MCHOSE V9 Turbo Headset", 0x600D => "MCHOSE V9 Turbo Mouse",
                0x6045 => "MCHOSE X9 Headset", 0x6011 => "MCHOSE V9 Pro 2 Headset", 0x6013 => "MCHOSE R9 Headset",
                _ => "MCHOSE Headset"
            };
            readings.Add(new BatteryReading($"mchose:hs:{first.GroupKey}", PickName(first, fallback), level, charging, true, "MCHOSE", DeviceKind.Headset));
        }
    }

    private static bool ReadHeadset55(HidHandle handle, bool turbo, out int? level, out bool charging)
    {
        level = null;
        charging = false;
        var request = new byte[64];
        request[0] = 0x55;
        request[1] = 0x65;
        request[2] = 0x01;
        if (!handle.Write(request)) return false;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            var reply = handle.Read(64, 300);
            if (reply is null || reply.Length < 4 || reply[0] != 0x55 || reply[1] != 0x65) continue;
            int lvl = reply[2];
            int state = reply[3];
            if (state == 0x26) { level = null; charging = false; return true; }
            if (turbo)
            {
                if (lvl is < 1 or > 100) continue;
                if (state == 0x02) { level = lvl; charging = true; return true; }
                if (state == 0x00) { level = lvl; charging = false; return true; }
                if (state == 0x04) { level = lvl; charging = false; return true; }
                continue;
            }
            if (lvl is < 1 or > 100) continue;
            if (state is 0x02 or 0x04) { level = lvl; charging = false; return true; }
            if (state == 0x03) { level = lvl; charging = true; return true; }
        }
        return false;
    }

    private static bool ReadAudio(HidHandle handle, out int? level, out bool charging)
    {
        level = null;
        charging = false;
        var request = new byte[64];
        request[0] = 0x55;
        request[1] = 0xAA;
        request[2] = 0x01;
        request[4] = 0x01;
        request[6] = 0x01;
        request[7] = 0x0B;
        if (!handle.Write(request)) return false;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            var report = handle.Read(64, 300);
            if (report is null || report.Length < 11 || report[0] != 0x55 || report[1] != 0xAA) continue;
            if (report[5] != 0 || report[6] != 1 || report[7] != 0x0B) continue;
            var f = report[1..];
            if (!AudioChecksumOk(f)) continue;
            if (f[3] < 3) continue;
            if (f[7] == 0) { level = null; charging = false; return true; }
            int raw = f[8];
            int lvl = raw & 0x7F;
            if (lvl is < 1 or > 100) continue;
            level = lvl;
            charging = (raw & 0x80) != 0;
            return true;
        }
        return false;
    }

    private static bool AudioChecksumOk(byte[] r)
    {
        if (r.Length < 8) return false;
        int flags = r[2];
        int length = r[3];
        if (length < 1 || r.Length < 7 + length) return false;
        int acc = flags ^ length ^ r[4] ^ r[5] ^ r[6];
        for (int i = 7; i < 7 + length - 1; i++) acc ^= r[i];
        int last = r[7 + length - 1];
        return last == (flags == 1 ? acc : 0);
    }
}
