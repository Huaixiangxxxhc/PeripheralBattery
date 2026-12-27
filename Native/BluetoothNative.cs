using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace PeripheralBattery.Native;

/// <summary>Reads the Bluetooth battery property that Windows exposes on paired classic/BLE device nodes.</summary>
public static class BluetoothNative
{
    private const uint CM_GETIDLIST_FILTER_ENUMERATOR = 0x00000001;
    private const uint CM_GETIDLIST_FILTER_PRESENT = 0x00000100;
    private const uint CR_SUCCESS = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct DEVPROPKEY
    {
        public Guid fmtid;
        public uint pid;
    }

    private static DEVPROPKEY BatteryKey = new()
    {
        fmtid = new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"), pid = 2
    };

    private static DEVPROPKEY NameKey = new()
    {
        fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 14
    };

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_ID_List_SizeW(out uint length, string? filter, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_ID_ListW(string? filter, char[] buffer, uint length, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Locate_DevNodeW(out uint devInst, string deviceId, uint flags);

    [DllImport("cfgmgr32.dll")]
    private static extern int CM_Get_DevNode_PropertyW(uint devInst, ref DEVPROPKEY key, out uint propertyType,
        byte[]? buffer, ref uint size, uint flags);

    public sealed record ClassicBattery(string Id, string Name, int Level, string Mac);

    public static List<ClassicBattery> EnumerateBatteries()
    {
        var result = new List<ClassicBattery>();
        foreach (string enumerator in new[] { "BTHENUM", "BTHLE" })
        {
            foreach (string id in ListDeviceIds(enumerator))
            {
                try
                {
                    if (CM_Locate_DevNodeW(out uint devInst, id, 0) != CR_SUCCESS) continue;
                    if (!TryReadBattery(devInst, out int level)) continue;
                    string name = ReadString(devInst, NameKey);
                    if (string.IsNullOrWhiteSpace(name)) name = "Bluetooth Device";
                    result.Add(new ClassicBattery(id, name, level, ExtractMac(id)));
                }
                catch { /* device vanished while enumerating */ }
            }
        }
        return result;
    }

    private static List<string> ListDeviceIds(string enumerator)
    {
        var ids = new List<string>();
        uint flags = CM_GETIDLIST_FILTER_ENUMERATOR | CM_GETIDLIST_FILTER_PRESENT;
        if (CM_Get_Device_ID_List_SizeW(out uint chars, enumerator, flags) != CR_SUCCESS || chars == 0) return ids;
        var buffer = new char[chars];
        if (CM_Get_Device_ID_ListW(enumerator, buffer, chars, flags) != CR_SUCCESS) return ids;
        int start = 0;
        for (int i = 0; i < buffer.Length; i++)
        {
            if (buffer[i] != '\0') continue;
            if (i > start) ids.Add(new string(buffer, start, i - start));
            start = i + 1;
        }
        return ids;
    }

    private static bool TryReadBattery(uint devInst, out int level)
    {
        level = 0;
        uint size = 0;
        int status = CM_Get_DevNode_PropertyW(devInst, ref BatteryKey, out _, null, ref size, 0);
        if (size == 0 || size > 16) return false;
        var buffer = new byte[size];
        if (CM_Get_DevNode_PropertyW(devInst, ref BatteryKey, out uint type, buffer, ref size, 0) != CR_SUCCESS) return false;
        int value = type switch
        {
            0x11 when buffer.Length >= 1 => buffer[0],          // DEVPROP_TYPE_BYTE
            0x12 when buffer.Length >= 2 => BitConverter.ToUInt16(buffer, 0),
            0x13 when buffer.Length >= 4 => BitConverter.ToInt32(buffer, 0),
            _ => -1
        };
        if (value is < 0 or > 100) return false;
        level = value;
        return true;
    }

    private static string ReadString(uint devInst, DEVPROPKEY key)
    {
        uint size = 0;
        if (CM_Get_DevNode_PropertyW(devInst, ref key, out _, null, ref size, 0) != CR_SUCCESS || size == 0 || size > 2048)
            return "";
        var buffer = new byte[size];
        if (CM_Get_DevNode_PropertyW(devInst, ref key, out uint type, buffer, ref size, 0) != CR_SUCCESS) return "";
        if (type != 0x12 && type != 0x13) return ""; // only string properties
        return System.Text.Encoding.Unicode.GetString(buffer, 0, (int)Math.Min(size, (uint)buffer.Length)).TrimEnd('\0');
    }

    private static readonly Regex BthEnumMac = new(@"&([0-9A-Fa-f]{12})_C", RegexOptions.Compiled);
    private static readonly Regex BthLeMac = new(@"DEV_([0-9A-Fa-f]{12})", RegexOptions.Compiled);

    public static string ExtractMac(string deviceId)
    {
        var match = BthEnumMac.Match(deviceId);
        if (!match.Success) match = BthLeMac.Match(deviceId);
        return match.Success ? match.Groups[1].Value.ToUpperInvariant() : "";
    }
}
