using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace PeripheralBattery.Native;

public sealed record HidDeviceInfo(
    string Path,
    ushort Vid,
    ushort Pid,
    string Product,
    string Manufacturer,
    ushort UsagePage,
    ushort Usage,
    int InputLen,
    int OutputLen,
    int FeatureLen,
    int InterfaceNumber,
    int CollectionNumber,
    string GroupKey)
{
    public string Id => $"{Vid:X4}:{Pid:X4}";
}

public static class HidNative
{
    private const uint DIGCF_PRESENT = 0x02;
    private const uint DIGCF_DEVICEINTERFACE = 0x10;
    private const uint GENERIC_READ = 0x80000000;
    private const uint GENERIC_WRITE = 0x40000000;
    private const uint FILE_SHARE_READ_WRITE = 0x03;
    private const uint OPEN_EXISTING = 3;

    [StructLayout(LayoutKind.Sequential)]
    private struct SP_DEVICE_INTERFACE_DATA
    {
        public int cbSize;
        public Guid InterfaceClassGuid;
        public int Flags;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HIDD_ATTRIBUTES
    {
        public int Size;
        public ushort VendorID;
        public ushort ProductID;
        public ushort VersionNumber;
    }

    [DllImport("hid.dll")]
    private static extern void HidD_GetHidGuid(out Guid hidGuid);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_GetAttributes(SafeFileHandle handle, ref HIDD_ATTRIBUTES attributes);

    [DllImport("hid.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool HidD_GetProductString(SafeFileHandle handle, byte[] buffer, int bufferLength);

    [DllImport("hid.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool HidD_GetManufacturerString(SafeFileHandle handle, byte[] buffer, int bufferLength);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_GetPreparsedData(SafeFileHandle handle, out IntPtr preparsedData);

    [DllImport("hid.dll")]
    private static extern bool HidD_FreePreparsedData(IntPtr preparsedData);

    [DllImport("hid.dll")]
    private static extern int HidP_GetCaps(IntPtr preparsedData, IntPtr capabilities);

    [DllImport("hid.dll", SetLastError = true)]
    public static extern bool HidD_SetFeature(SafeFileHandle handle, byte[] buffer, int bufferLength);

    [DllImport("hid.dll", SetLastError = true)]
    public static extern bool HidD_GetFeature(SafeFileHandle handle, byte[] buffer, int bufferLength);

    [DllImport("hid.dll", SetLastError = true)]
    public static extern bool HidD_GetInputReport(SafeFileHandle handle, byte[] buffer, int bufferLength);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevsW(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiEnumDeviceInterfaces(IntPtr deviceInfoSet, IntPtr deviceInfoData, ref Guid interfaceClassGuid, uint memberIndex, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr deviceInfoSet, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData, IntPtr deviceInterfaceDetailData, int detailSize, out int requiredSize, IntPtr deviceInfoData);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool WriteFile(SafeFileHandle handle, byte[] buffer, uint count, out uint written, IntPtr overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool ReadFile(SafeFileHandle handle, byte[] buffer, uint count, out uint read, IntPtr overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool CancelIoEx(SafeFileHandle handle, IntPtr overlapped);

    public static HidHandle? Open(string path)
    {
        var handle = CreateFileW(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            handle.Dispose();
            return null;
        }
        return new HidHandle(handle);
    }

    public static List<HidDeviceInfo> Enumerate()
    {
        var result = new List<HidDeviceInfo>();
        HidD_GetHidGuid(out var hidGuid);
        var set = SetupDiGetClassDevsW(ref hidGuid, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
        if (set == IntPtr.Zero || set == new IntPtr(-1)) return result;
        try
        {
            for (uint index = 0; ; index++)
            {
                var data = new SP_DEVICE_INTERFACE_DATA { cbSize = Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>() };
                if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref hidGuid, index, ref data))
                {
                    if (Marshal.GetLastWin32Error() == 259) break; // ERROR_NO_MORE_ITEMS
                    continue;
                }
                SetupDiGetDeviceInterfaceDetailW(set, ref data, IntPtr.Zero, 0, out int required, IntPtr.Zero);
                if (required <= 0) continue;
                IntPtr detail = Marshal.AllocHGlobal(required);
                try
                {
                    Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                    if (!SetupDiGetDeviceInterfaceDetailW(set, ref data, detail, required, out _, IntPtr.Zero)) continue;
                    string path = Marshal.PtrToStringUni(detail + 4) ?? "";
                    if (path.Length == 0) continue;
                    var info = Probe(path);
                    if (info is not null) result.Add(info);
                }
                finally { Marshal.FreeHGlobal(detail); }
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
        return result;
    }

    private static HidDeviceInfo? Probe(string path)
    {
        using var handle = Open(path);
        if (handle is null) return null;
        var attributes = new HIDD_ATTRIBUTES { Size = Marshal.SizeOf<HIDD_ATTRIBUTES>() };
        if (!HidD_GetAttributes(handle.Raw, ref attributes)) return null;
        string product = ReadString(handle.Raw, HidD_GetProductString);
        string manufacturer = ReadString(handle.Raw, HidD_GetManufacturerString);
        ushort usagePage = 0, usage = 0;
        int input = 0, output = 0, feature = 0;
        if (HidD_GetPreparsedData(handle.Raw, out IntPtr preparsed))
        {
            try
            {
                IntPtr caps = Marshal.AllocHGlobal(512);
                try
                {
                    for (int i = 0; i < 512; i++) Marshal.WriteByte(caps, i, 0);
                    if (HidP_GetCaps(preparsed, caps) >= 0)
                    {
                        usage = (ushort)Marshal.ReadInt16(caps, 0);
                        usagePage = (ushort)Marshal.ReadInt16(caps, 2);
                        input = (ushort)Marshal.ReadInt16(caps, 4);
                        output = (ushort)Marshal.ReadInt16(caps, 6);
                        feature = (ushort)Marshal.ReadInt16(caps, 8);
                    }
                }
                finally { Marshal.FreeHGlobal(caps); }
            }
            finally { HidD_FreePreparsedData(preparsed); }
        }
        string[] parts = path.Split('#');
        string top = parts.Length > 1 ? parts[1] : "";
        string instance = parts.Length > 2 ? parts[2] : path;
        int mi = 0, col = 0;
        foreach (string token in top.Split('&'))
        {
            if (token.StartsWith("mi_", StringComparison.OrdinalIgnoreCase))
                int.TryParse(token[3..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out mi);
            else if (token.StartsWith("col", StringComparison.OrdinalIgnoreCase))
                int.TryParse(token[3..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out col);
        }
        string groupKey = $"{attributes.VendorID:X4}:{attributes.ProductID:X4}:{instance.ToLowerInvariant()}";
        return new HidDeviceInfo(path, attributes.VendorID, attributes.ProductID, product, manufacturer,
            usagePage, usage, input, output, feature, mi, col, groupKey);
    }

    private static string ReadString(SafeFileHandle handle, Func<SafeFileHandle, byte[], int, bool> getter)
    {
        var buffer = new byte[256];
        if (!getter(handle, buffer, buffer.Length)) return "";
        int length = 0;
        while (length + 1 < buffer.Length && (buffer[length] != 0 || buffer[length + 1] != 0)) length += 2;
        return Encoding.Unicode.GetString(buffer, 0, length).Trim();
    }
}

public sealed class HidHandle : IDisposable
{
    private readonly SafeFileHandle handle;
    private bool disposed;

    internal HidHandle(SafeFileHandle handle) => this.handle = handle;
    public SafeFileHandle Raw => handle;
    public bool IsOpen => !disposed && !handle.IsInvalid && !handle.IsClosed;

    public bool SetFeature(byte[] data)
    {
        if (!IsOpen) return false;
        return HidNative.HidD_SetFeature(handle, data, data.Length);
    }

    public bool GetFeature(byte[] data)
    {
        if (!IsOpen) return false;
        return HidNative.HidD_GetFeature(handle, data, data.Length);
    }

    public bool GetInputReport(byte[] data)
    {
        if (!IsOpen) return false;
        return HidNative.HidD_GetInputReport(handle, data, data.Length);
    }

    public bool Write(byte[] data)
    {
        if (!IsOpen) return false;
        return HidNative.WriteFile(handle, data, (uint)data.Length, out uint written, IntPtr.Zero) && written == data.Length;
    }

    public byte[]? Read(int length, int timeoutMs)
    {
        if (!IsOpen) return null;
        byte[] buffer = new byte[length];
        var task = Task.Run(() =>
        {
            uint read = 0;
            bool ok = HidNative.ReadFile(handle, buffer, (uint)length, out read, IntPtr.Zero);
            return (ok, read);
        });
        if (!task.Wait(timeoutMs))
        {
            HidNative.CancelIoEx(handle, IntPtr.Zero);
            try { task.Wait(200); } catch { /* handle closed */ }
            return null;
        }
        if (!task.Result.ok || task.Result.read == 0) return null;
        var result = new byte[task.Result.read];
        Buffer.BlockCopy(buffer, 0, result, 0, result.Length);
        return result;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        handle.Dispose();
    }
}
