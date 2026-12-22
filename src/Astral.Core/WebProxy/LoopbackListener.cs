using System.Buffers.Binary;
using System.Net;
using System.Runtime.InteropServices;

namespace Astral.Core.WebProxy;

public static class LoopbackListener
{
    private const int AddressFamilyInterNetwork = 2;
    private const int TcpTableOwnerPidListener = 3;
    private const int ErrorInsufficientBuffer = 122;
    private const int RowSize = 24;

    /// <summary>127.0.0.1 üzerindeki portu dinleyen sürecin kimliği; yoksa null.</summary>
    public static int? GetOwnerProcessId(int port)
    {
        var size = 0;
        _ = GetExtendedTcpTable(
            IntPtr.Zero, ref size, false, AddressFamilyInterNetwork, TcpTableOwnerPidListener, 0);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                var result = GetExtendedTcpTable(
                    buffer, ref size, false, AddressFamilyInterNetwork, TcpTableOwnerPidListener, 0);
                if (result == ErrorInsufficientBuffer)
                {
                    continue;
                }

                return result == 0 ? FindOwner(buffer, port) : null;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        return null;
    }

    private static int? FindOwner(IntPtr table, int port)
    {
        var loopback = BitConverter.ToUInt32(IPAddress.Loopback.GetAddressBytes());
        var count = Marshal.ReadInt32(table);
        for (var index = 0; index < count; index++)
        {
            // MIB_TCPROW_OWNER_PID: state, localAddr, localPort, remoteAddr, remotePort, pid
            var row = table + 4 + (index * RowSize);
            var address = unchecked((uint)Marshal.ReadInt32(row, 4));
            var localPort = BinaryPrimitives.ReverseEndianness(
                unchecked((ushort)Marshal.ReadInt16(row, 8)));
            if (address == loopback && localPort == port)
            {
                return Marshal.ReadInt32(row, 20);
            }
        }

        return null;
    }

    [DllImport("iphlpapi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int GetExtendedTcpTable(
        IntPtr table,
        ref int size,
        [MarshalAs(UnmanagedType.Bool)] bool order,
        int addressFamily,
        int tableClass,
        int reserved);
}
