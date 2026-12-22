using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;

// x64 ETW consumer. No packet contents, no ETL files.
sealed class GameTrace : IDisposable
{
    const string Session = "ZapretPanel-Game-Monitor-226E1B4D";
    static Guid network = new Guid("7dd42a49-5329-4832-8dfd-43d979153a88");
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern uint StartTraceW(out ulong trace, string name, IntPtr properties);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern uint ControlTraceW(ulong trace, string name, IntPtr properties, uint code);
    [DllImport("advapi32.dll")] static extern uint EnableTraceEx2(ulong trace, ref Guid provider, uint code, byte level, ulong any, ulong all, uint timeout, IntPtr parameters);
    [DllImport("advapi32.dll", SetLastError = true)] static extern ulong OpenTraceW(IntPtr log);
    [DllImport("advapi32.dll")] static extern uint ProcessTrace(ulong[] handles, uint count, IntPtr from, IntPtr to);
    [DllImport("advapi32.dll")] static extern uint CloseTrace(ulong handle);
    delegate void Receive(IntPtr record);
    readonly Receive receive;
    readonly int pid;
    readonly Dictionary<string, int> sent = new Dictionary<string, int>();
    IntPtr props, log, name;
    ulong producer, consumer = ulong.MaxValue;
    Thread reader;
    volatile bool disposed;
    public volatile bool Ended;
    static IntPtr Zero(int size)
    {
        var ptr = Marshal.AllocHGlobal(size);
        Marshal.Copy(new byte[size], 0, ptr, size);
        return ptr;
    }
    static void Check(uint code)
    {
        if (code != 0)
            throw new Win32Exception((int)code);
    }
    public GameTrace(int processId)
    {
        pid = processId;
        receive = OnEvent;
        if (IntPtr.Size != 8)
            throw new PlatformNotSupportedException();
        try
        {
            // EVENT_TRACE_PROPERTIES: WNODE, 16 KB buffers, real-time only, flush each second.
            props = Zero(2048);
            Marshal.WriteInt32(props, 0, 2048);
            Marshal.WriteInt32(props, 44, 0x20000);
            Marshal.WriteInt32(props, 48, 16);
            Marshal.WriteInt32(props, 52, 4);
            Marshal.WriteInt32(props, 56, 64);
            Marshal.WriteInt32(props, 64, 0x100);
            Marshal.WriteInt32(props, 68, 1);
            Marshal.WriteInt32(props, 116, 120);
            ulong h;
            uint status = StartTraceW(out h, Session, props);
            if (status == 183)
            {
                // A previous instance exited without closing this private named session.
                Check(ControlTraceW(0, Session, props, 1));
                Marshal.WriteInt32(props, 0, 2048);
                Marshal.WriteInt32(props, 112, 0);
                status = StartTraceW(out h, Session, props);
            }
            Check(status);
            producer = h;
            Check(EnableTraceEx2(producer, ref network, 1, 5, 48, 0, 0, IntPtr.Zero));

            // EVENT_TRACE_LOGFILEW: LoggerName, ProcessTraceMode, EventRecordCallback.
            log = Zero(512);
            name = Marshal.StringToHGlobalUni(Session);
            Marshal.WriteIntPtr(log, 8, name);
            Marshal.WriteInt32(log, 28, 0x10000100);
            Marshal.WriteIntPtr(log, 424, Marshal.GetFunctionPointerForDelegate(receive));
            consumer = OpenTraceW(log);
            if (consumer == ulong.MaxValue)
                throw new Win32Exception(Marshal.GetLastWin32Error());
            reader = new Thread(Read) { IsBackground = true };
            reader.Start();
        }
        catch { Dispose(); throw; }
    }
    void Read()
    {
        try
        {
            ProcessTrace(new[] { consumer }, 1, IntPtr.Zero, IntPtr.Zero);
        }
        finally { Ended = true; GC.KeepAlive(receive); }
    }
    void OnEvent(IntPtr record)
    {
        if (disposed)
            return;
        int id = Marshal.ReadInt16(record, 40);
        if (id != 10 && id != 26 && id != 42 && id != 58)
            return;
        int length = id == 26 || id == 58 ? 16 : 4;
        if ((ushort)Marshal.ReadInt16(record, 86) < 8 + length)
            return;
        IntPtr data = Marshal.ReadIntPtr(record, 96);
        if (data == IntPtr.Zero || Marshal.ReadInt32(data) != pid)
            return;
        byte[] address = new byte[length];
        Marshal.Copy(IntPtr.Add(data, 8), address, 0, length);
        var ip = new IPAddress(address);
        if (ip.IsIPv4MappedToIPv6)
            ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip) || ip.IsIPv6Multicast || ip.IsIPv6LinkLocal || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any) || (length == 4 && address[0] >= 224))
            return;
        string key = (id >= 42 ? "UDP " : "TCP ") + ip;
        lock (sent)
        {
            int n;
            if (sent.TryGetValue(key, out n) || sent.Count < 256)
                sent[key] = n + 1;
        }
    }
    public Dictionary<string, int> Drain()
    {
        lock (sent)
        {
            var copy = new Dictionary<string, int>(sent);
            sent.Clear();
            return copy;
        }
    }
    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        if (producer != 0)
            ControlTraceW(producer, null, props, 1);
        if (consumer != ulong.MaxValue)
            CloseTrace(consumer);
        if (reader != null && reader.IsAlive)
            reader.Join(2000);
        if (log != IntPtr.Zero)
            Marshal.FreeHGlobal(log);
        if (name != IntPtr.Zero)
            Marshal.FreeHGlobal(name);
        if (props != IntPtr.Zero)
            Marshal.FreeHGlobal(props);
    }
}



