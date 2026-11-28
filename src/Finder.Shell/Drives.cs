using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Finder.Shell;

/// <summary>Údaje o jednotkách tak, ako ich ukazuje Prieskumník.</summary>
public static class Drives
{
    private const uint ShgfiDisplayName = 0x200;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileInfo
    {
        public IntPtr Icon;
        public int IconIndex;
        public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string TypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string path, uint attributes, ref ShFileInfo info, uint size, uint flags);

    [DllImport("mpr.dll", CharSet = CharSet.Unicode)]
    private static extern int WNetGetConnection(string localName, StringBuilder remoteName, ref int length);

    /// <summary>
    /// Názov z shellu, napr. „Lokálny disk (C:)", „vsetko on 'Mac' (W:)", „Home (\\Mac)". Null, ak ho shell nevie.
    /// Pri odpojenej sieťovej jednotke môže chvíľu trvať, preto volať mimo UI vlákna.
    /// </summary>
    public static string? DisplayName(string path)
    {
        try
        {
            var info = new ShFileInfo();
            var result = SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf<ShFileInfo>(), ShgfiDisplayName);
            return result == IntPtr.Zero || string.IsNullOrWhiteSpace(info.DisplayName) ? null : info.DisplayName;
        }
        catch (Exception ex) when (ex is COMException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>UNC cesta namapovanej jednotky („Z:" → „\\Mac\Home"). Null, ak nie je sieťová.</summary>
    public static string? RemotePath(string driveRoot)
    {
        var length = 512;
        var buffer = new StringBuilder(length);
        return WNetGetConnection(driveRoot.TrimEnd('\\'), buffer, ref length) == 0 ? buffer.ToString() : null;
    }

    // ---------------------------------------------------------------- typ zbernice (externé SSD, čítačka kariet)

    private const uint IoctlStorageQueryProperty = 0x002D1400;

    [StructLayout(LayoutKind.Sequential)]
    private struct StoragePropertyQuery
    {
        public int PropertyId;   // StorageDeviceProperty = 0
        public int QueryType;    // PropertyStandardQuery = 0
        public byte AdditionalParameters;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint code, ref StoragePropertyQuery input, int inputSize,
        byte[] output, int outputSize, out int returned, IntPtr overlapped);

    private const int BusUsb = 7, BusSd = 0xC, BusMmc = 0xD, Bus1394 = 4;

    /// <summary>Je jednotka pripojená cez USB / SD / MMC / FireWire? (Externé SSD sa hlási ako pevný disk.)</summary>
    public static bool IsExternalBus(string driveRoot)
    {
        try
        {
            var letter = driveRoot.TrimEnd('\\').TrimEnd(':');
            // Prístup 0: stačí na dotaz vlastností, netreba práva správcu.
            using var handle = CreateFile($@"\\.\{letter}:", 0, 3 /* read | write share */, IntPtr.Zero, 3 /* OPEN_EXISTING */, 0, IntPtr.Zero);
            if (handle.IsInvalid) return false;
            var query = new StoragePropertyQuery();
            var output = new byte[1024];
            if (!DeviceIoControl(handle, IoctlStorageQueryProperty, ref query, Marshal.SizeOf<StoragePropertyQuery>(), output, output.Length, out var returned, IntPtr.Zero)
                || returned < 32) return false;
            // STORAGE_DEVICE_DESCRIPTOR: BusType je na posune 28.
            var bus = BitConverter.ToInt32(output, 28);
            return bus is BusUsb or BusSd or BusMmc or Bus1394;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
