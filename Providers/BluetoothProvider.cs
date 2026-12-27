using System.Globalization;
using PeripheralBattery.Native;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;

namespace PeripheralBattery.Providers;

/// <summary>Bluetooth battery sources for paired or connected devices: the Windows device battery property and the BLE GATT battery service (0x180F).</summary>
public sealed class BluetoothBatteryProvider
{
    public string Name => "Bluetooth";

    public async Task<IReadOnlyList<BatteryReading>> PollAsync(CancellationToken ct)
    {
        var readings = new List<BatteryReading>();
        try
        {
            foreach (var item in BluetoothNative.EnumerateBatteries())
            {
                ct.ThrowIfCancellationRequested();
                readings.Add(new BatteryReading($"bt:cfg:{item.Id}", item.Name, item.Level, false, true, "Bluetooth", DeviceKindGuess.Guess(item.Name)));
            }
        }
        catch { /* CfgMgr32 unavailable */ }
        try
        {
            await PollGattAsync(readings, ct).ConfigureAwait(false);
        }
        catch { /* WinRT Bluetooth unavailable */ }
        return readings;
    }

    // ---- BLE GATT Battery Level (0x180F / 0x2A19) for connected LE devices -----------

    private static async Task PollGattAsync(List<BatteryReading> readings, CancellationToken ct)
    {
        var read = new HashSet<string>(StringComparer.Ordinal);
        string selector = BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected);
        var found = await WithTimeout(DeviceInformation.FindAllAsync(selector), 2500).ConfigureAwait(false);
        if (found is null) return;
        foreach (var info in found)
        {
            ct.ThrowIfCancellationRequested();
            string address = "";
            try
            {
                if (info.Properties.TryGetValue("System.Devices.Aep.DeviceAddress", out object? raw))
                    address = (raw as string ?? "").Replace(":", "").ToUpperInvariant();
            }
            catch { }
            BluetoothLEDevice? ble = null;
            try
            {
                ble = await WithTimeout(BluetoothLEDevice.FromIdAsync(info.Id), 1500).ConfigureAwait(false);
                if (ble is null) continue;
                var services = await WithTimeout(ble.GetGattServicesForUuidAsync(GattServiceUuids.Battery, BluetoothCacheMode.Uncached), 2000).ConfigureAwait(false);
                if (services is null || services.Status != GattCommunicationStatus.Success) continue;
                foreach (var service in services.Services)
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        var chars = await WithTimeout(service.GetCharacteristicsForUuidAsync(GattCharacteristicUuids.BatteryLevel, BluetoothCacheMode.Uncached), 1500).ConfigureAwait(false);
                        if (chars is null || chars.Status != GattCommunicationStatus.Success) continue;
                        foreach (var characteristic in chars.Characteristics)
                        {
                            var result = await WithTimeout(characteristic.ReadValueAsync(BluetoothCacheMode.Uncached), 1500).ConfigureAwait(false);
                            if (result is null || result.Status != GattCommunicationStatus.Success || result.Value is null) continue;
                            using var reader = DataReader.FromBuffer(result.Value);
                            if (result.Value.Length < 1) continue;
                            int level = reader.ReadByte();
                            if (level > 100) continue;
                            string name = string.IsNullOrWhiteSpace(ble.Name) ? (string.IsNullOrWhiteSpace(info.Name) ? "Bluetooth LE Device" : info.Name) : ble.Name;
                            string key = address.Length == 12 ? address : ble.BluetoothAddress.ToString("X12", CultureInfo.InvariantCulture);
                            if (!read.Add(key)) continue;
                            readings.Add(new BatteryReading($"bt:ble:{key}", name, level, false, true, "Bluetooth", DeviceKindGuess.Guess(name)));
                        }
                    }
                    catch { }
                }
            }
            catch { }
            finally { ble?.Dispose(); }
        }
    }

    private static async Task<T?> WithTimeout<T>(Windows.Foundation.IAsyncOperation<T> operation, int milliseconds)
    {
        try
        {
            var task = operation.AsTask();
            var finished = await Task.WhenAny(task, Task.Delay(milliseconds)).ConfigureAwait(false);
            if (finished != task) return default;
            return await task.ConfigureAwait(false);
        }
        catch { return default; }
    }
}
