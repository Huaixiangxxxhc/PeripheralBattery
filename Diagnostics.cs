using System.Diagnostics;
using System.Text;
using PeripheralBattery.Native;
using PeripheralBattery.Providers;

namespace PeripheralBattery;

/// <summary>One-shot diagnostic dump (`PeripheralBattery.exe --diagnostics out.txt`) for troubleshooting device support.</summary>
internal static class Diagnostics
{
    public static async Task RunAsync(string outputPath)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"PeripheralBattery diagnostics {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine($"OS: {Environment.OSVersion.VersionString}, 64-bit: {Environment.Is64BitProcess}");
        sb.AppendLine();

        List<HidDeviceInfo> devices;
        try { devices = HidNative.Enumerate(); }
        catch (Exception ex)
        {
            sb.AppendLine("HID enumerate failed: " + ex.Message);
            devices = [];
        }
        sb.AppendLine($"HID devices: {devices.Count}");
        foreach (var d in devices.OrderBy(d => d.Vid).ThenBy(d => d.Pid))
        {
            sb.AppendLine($"  {d.Vid:X4}:{d.Pid:X4} iface={d.InterfaceNumber} up={d.UsagePage:X4} usage={d.Usage:X4} " +
                          $"in={d.InputLen} out={d.OutputLen} feat={d.FeatureLen} '{d.Product}' [{d.GroupKey}]");
        }
        sb.AppendLine();

        IHidProvider[] providers =
        [
            new LogitechProvider(), new RazerProvider(), new CompxProvider(),
            new XiberiaProvider(), new AulaProvider(), new MchoseProvider()
        ];
        foreach (var provider in providers)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                var readings = await provider.PollAsync(devices, cts.Token).ConfigureAwait(false);
                sb.AppendLine($"[{provider.Name}] {readings.Count} reading(s) in {sw.ElapsedMilliseconds} ms");
                foreach (var r in readings)
                    sb.AppendLine($"  {r.Key} | {r.Name} | {r.Level?.ToString() ?? "null"}% | charging={r.Charging} | online={r.Online}");
            }
            catch (Exception ex)
            {
                sb.AppendLine($"[{provider.Name}] FAILED: {ex.GetType().Name}: {ex.Message}");
            }
        }
        sb.AppendLine();

        var bluetooth = new BluetoothBatteryProvider();
        var swB = Stopwatch.StartNew();
        try
        {
            var readings = await bluetooth.PollAsync(CancellationToken.None).ConfigureAwait(false);
            sb.AppendLine($"[Bluetooth] {readings.Count} reading(s) in {swB.ElapsedMilliseconds} ms");
            foreach (var r in readings)
                sb.AppendLine($"  {r.Key} | {r.Name} | {r.Level?.ToString() ?? "null"}% | charging={r.Charging} | online={r.Online}");
        }
        catch (Exception ex)
        {
            sb.AppendLine($"[Bluetooth] FAILED: {ex.GetType().Name}: {ex.Message}");
        }

        try
        {
            var classic = BluetoothNative.EnumerateBatteries();
            sb.AppendLine($"Windows Bluetooth battery nodes: {classic.Count}");
            foreach (var item in classic)
                sb.AppendLine($"  {item.Mac} | {item.Name} | {item.Level}% | {item.Id}");
        }
        catch (Exception ex)
        {
            sb.AppendLine("BluetoothNative enumerate failed: " + ex.Message);
        }

        await File.WriteAllTextAsync(outputPath, sb.ToString(), Encoding.UTF8).ConfigureAwait(false);
    }
}
