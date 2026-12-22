using System;
using System.IO;
using System.Diagnostics;
using System.Text;
using System.Runtime.InteropServices;
using System.ComponentModel;

partial class PanelApp
{
    // The .NET Framework HTTP client uses HTTP/1.1. WinHTTP can also negotiate HTTP/2.
    static class AiHttp
    {
        const string Dll = "winhttp.dll";
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Dll, CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        static extern IntPtr WinHttpOpen(string agent, int access, string proxy, string bypass, int flags);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)][DllImport(Dll, SetLastError = true)] static extern bool WinHttpSetTimeouts(IntPtr h, int dns, int connect, int send, int receive);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)][DllImport(Dll, SetLastError = true)] static extern bool WinHttpSetOption(IntPtr h, int option, ref int value, int length);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Dll, CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        static extern IntPtr WinHttpConnect(IntPtr h, string host, ushort port, int reserved);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Dll, CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        static extern IntPtr WinHttpOpenRequest(IntPtr h, string method, string path, string version, string referer, IntPtr accepts, int flags);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Dll, CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        static extern bool WinHttpSendRequest(IntPtr h, string headers, int chars, byte[] body, int length, int total, IntPtr context);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)][DllImport(Dll, SetLastError = true)] static extern bool WinHttpReceiveResponse(IntPtr h, IntPtr reserved);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Dll, CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        static extern bool WinHttpQueryHeaders(IntPtr h, int what, string name, StringBuilder value, ref int bytes, IntPtr index);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)][DllImport(Dll, SetLastError = true)] static extern bool WinHttpReadData(IntPtr h, [Out] byte[] buffer, int length, out int count);
        [DllImport(Dll)] static extern bool WinHttpCloseHandle(IntPtr h);
        static void Require(bool ok)
        {
            if (!ok)
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        static IntPtr Open()
        {
            IntPtr h = WinHttpOpen("ZapretPanel/1.0", 1, null, null, 0);
            Require(h != IntPtr.Zero);
            try
            {
                int http2 = 1;
                Require(WinHttpSetOption(h, 133, ref http2, 4));
                Require(WinHttpSetTimeouts(h, 2000, 2400, 2200, 3200));
                return h;
            }
            catch { WinHttpCloseHandle(h); throw; }
        }
        static readonly Lazy<IntPtr> session = new Lazy<IntPtr>(Open);
        static string Header(IntPtr h, int key)
        {
            int bytes = 512;
            var value = new StringBuilder(bytes / 2);
            Require(WinHttpQueryHeaders(h, key, null, value, ref bytes, IntPtr.Zero));
            return value.ToString();
        }
        public static byte[] Post(string url, byte[] question)
        {
            var uri = new Uri(url);
            IntPtr conn = WinHttpConnect(session.Value, uri.Host, 443, 0), request = IntPtr.Zero;
            Require(conn != IntPtr.Zero);
            try
            {
                request = WinHttpOpenRequest(conn, "POST", uri.PathAndQuery, null, null, IntPtr.Zero, 0x00800000);
                Require(request != IntPtr.Zero);
                int disable = 1 | 2 | 4; // Cookies, redirects and automatic authentication
                Require(WinHttpSetOption(request, 63, ref disable, 4));
                const string headers = "Accept: application/dns-message\r\nContent-Type: application/dns-message\r\n";
                var timer = Stopwatch.StartNew();
                Require(WinHttpSendRequest(request, headers, headers.Length, question, question.Length, question.Length, IntPtr.Zero));
                Require(WinHttpReceiveResponse(request, IntPtr.Zero));
                string status = Header(request, 19);
                if (status != "200")
                    throw new IOException("Сервер DNS вернул HTTP " + status + ".");
                if (!Header(request, 1).Split(';')[0].Trim().Equals("application/dns-message", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Сервер не вернул ответ DNS.");
                using (var output = new MemoryStream())
                {
                    byte[] buffer = new byte[4096];
                    int read;
                    while (true)
                    {
                        if (timer.ElapsedMilliseconds > 5500)
                            throw new TimeoutException();
                        Require(WinHttpReadData(request, buffer, buffer.Length, out read));
                        if (read == 0)
                            return output.ToArray();
                        if (output.Length + read > 65535)
                            throw new InvalidDataException();
                        output.Write(buffer, 0, read);
                    }
                }
            }
            finally
            {
                if (request != IntPtr.Zero)
                    WinHttpCloseHandle(request);
                WinHttpCloseHandle(conn);
            }
        }
    }
}
