using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

partial class PanelApp
{
    // A Framework GetProcessesByName call builds a managed snapshot of all processes
    // and threads. Read names once per poll instead. Never cache across polls.
    static partial class ProcessNames
    {
        const uint SnapProcess = 2;
        const int NoMoreFiles = 18;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Entry
        {
            public uint Size, Usage, Id;
            public UIntPtr Heap;
            public uint Module, Threads, Parent;
            public int Priority;
            public uint Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string Name;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern SafeFileHandle CreateToolhelp32Snapshot(uint flags, uint processId);
        // Use the native layout for offsets, but reuse one UTF-16 buffer for the
        // whole walk so the marshaler doesn't allocate a string for every process.
        static readonly int entrySize = Marshal.SizeOf(typeof(Entry));
        static readonly int nameStart = Marshal.OffsetOf(typeof(Entry), "Name").ToInt32() / sizeof(char);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool Process32First(SafeFileHandle snapshot, [In, Out] char[] entry);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool Process32Next(SafeFileHandle snapshot, [In, Out] char[] entry);

        static bool MatchesName(char[] entry, string upper)
        {
            if (entry[nameStart + upper.Length] != '\0')
                return false;
            for (int i = 0; i < upper.Length; i++)
                if (Char.ToUpperInvariant(entry[nameStart + i]) != upper[i])
                    return false;
            return true;
        }

        internal static bool Scan(out bool engine, out bool xray)
        {
            engine = xray = false;
            using (var snapshot = CreateToolhelp32Snapshot(SnapProcess, 0))
            {
                if (snapshot.IsInvalid)
                    return false;
                var entry = new char[entrySize / sizeof(char)];
                // dwSize is a little-endian DWORD. The high word is already zero.
                entry[0] = checked((char)entrySize);
                if (!Process32First(snapshot, entry))
                    return false;
                do
                {
                    if (!engine && (MatchesName(entry, "WINWS.EXE") || MatchesName(entry, "WINWS2.EXE")))
                        engine = true;
                    if (!xray && MatchesName(entry, "XRAY.EXE"))
                        xray = true;
                    if (engine && xray)
                        return true;
                } while (Process32Next(snapshot, entry));
                return Marshal.GetLastWin32Error() == NoMoreFiles;
            }
        }
    }

    // Prefix of IP_ADAPTER_ADDRESSES_LH through FirstGatewayAddress (Windows x64).
    // Periodic status and measurements only. Mode changes still use the full
    // Framework check. An incomplete native result always triggers a fallback.
    static class PollAdapters
    {
        [StructLayout(LayoutKind.Sequential, Size = 64)]
        struct ZoneIndices
        {
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Adapter
        {
            public uint Length, Index;
            public IntPtr Next, Id, Unicast, Anycast, Multicast, Dns, Suffix, Description, Name;
            public ulong PhysicalAddress;
            public uint PhysicalLength, Flags, Mtu;
            public NetworkInterfaceType Type;
            public OperationalStatus Status;
            public uint Ipv6Index;
            public ZoneIndices Zones;
            public IntPtr Prefix;
            public ulong TxSpeed, RxSpeed;
            public IntPtr Wins, Gateway;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Gateway
        {
            public uint Length, Reserved;
            public IntPtr Next, Address;
            public int Size;
        }
        [DllImport("iphlpapi.dll")]
        static extern uint GetAdaptersAddresses(uint family, uint flags, IntPtr reserved, IntPtr buffer, ref uint length);

        internal static bool Read(Snapshot state, out bool tunnel)
        {
            tunnel = false;
            const uint includeGateways = 0x80, skipUnicastAnycastMulticastDns = 0x0F;
            uint size = 32 * 1024;
            var buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                uint flags = skipUnicastAnycastMulticastDns;
                if (state != null)
                    flags |= includeGateways;
                if (GetAdaptersAddresses(0, flags, IntPtr.Zero, buffer, ref size) != 0)
                    return false;
                // A mode label needs only the tunnel flag, not the network ID.
                var names = state == null ? null : new List<string>();
                var routes = state == null ? null : new List<string>();
                for (var ptr = buffer; ptr != IntPtr.Zero;)
                {
                    if (Marshal.ReadInt32(ptr) < Marshal.SizeOf(typeof(Adapter)))
                        return false;
                    var nic = Marshal.PtrToStructure<Adapter>(ptr);
                    ptr = nic.Next;
                    if (nic.Status != OperationalStatus.Up || (state != null && nic.Type == NetworkInterfaceType.Loopback))
                        continue;
                    string id = Marshal.PtrToStringAnsi(nic.Id);
                    string name = Marshal.PtrToStringUni(nic.Name);
                    if (String.IsNullOrEmpty(id) || String.IsNullOrEmpty(name) || nic.Description == IntPtr.Zero)
                        return false;
                    bool matched = Matches(name, Marshal.PtrToStringUni(nic.Description), id, adapterId);
                    if (state == null)
                    {
                        if (!matched)
                            continue;
                        tunnel = true;
                        return true;
                    }
                    names.Add(name);
                    state.Route |= nic.Gateway != IntPtr.Zero;
                    if (matched)
                    {
                        tunnel = true;
                        continue;
                    }
                    for (var link = nic.Gateway; link != IntPtr.Zero;)
                    {
                        if (Marshal.ReadInt32(link) < Marshal.SizeOf(typeof(Gateway)))
                            return false;
                        var gateway = Marshal.PtrToStructure<Gateway>(link);
                        link = gateway.Next;
                        if (gateway.Address == IntPtr.Zero || gateway.Size < 2)
                            return false;
                        var family = (System.Net.Sockets.AddressFamily)Marshal.ReadInt16(gateway.Address);
                        if (family != System.Net.Sockets.AddressFamily.InterNetwork && family != System.Net.Sockets.AddressFamily.InterNetworkV6)
                            return false;
                        var endpoint = new IPEndPoint(family == System.Net.Sockets.AddressFamily.InterNetwork ? IPAddress.Any : IPAddress.IPv6Any, 0);
                        var address = endpoint.Serialize();
                        if (gateway.Size != address.Size)
                            return false;
                        for (int i = 2; i < gateway.Size; i++)
                            address[i] = Marshal.ReadByte(gateway.Address, i);
                        routes.Add(id + "|" + ((IPEndPoint)endpoint.Create(address)).Address);
                    }
                }
                if (state == null)
                    return true;
                state.Network = names.Count == 0 ? "Сеть недоступна" : String.Join("   /   ", names);
                state.Key = NetworkId(routes);
                return true;
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
    }

    static void ReadMeasurementMode(bool ownedRunning, out bool external, out bool tunnel)
    {
        external = false;
        bool xray;
        try
        {
            if (PollAdapters.Read(null, out tunnel) && (ownedRunning || ProcessNames.Scan(out external, out xray)))
                return;
        }
        catch (ExternalException) { }
        catch (ArgumentException) { }
        external = !ownedRunning && External();
        tunnel = Tunnel();
    }

    static bool TryPollSnapshot(out Snapshot state)
    {
        state = new Snapshot();
        bool tunnel, xray;
        try
        {
            if (!PollAdapters.Read(state, out tunnel) || !ProcessNames.Scan(out state.External, out xray))
                return false;
        }
        catch (ExternalException) { return false; }
        catch (ArgumentException) { return false; }
        state.Vpn = tunnel ? VPN.On : xray ? VpnState(false) : VPN.Off;
        return true;
    }
}
