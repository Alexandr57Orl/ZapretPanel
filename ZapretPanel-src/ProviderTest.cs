using System;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Text;
using System.Text.RegularExpressions;

partial class PanelApp
{
    class ProviderResult
    {
        public int Index, Success, Elapsed, Status;
        public string Description()
        {
            return dnsNames[Index] + " " + (Success > 0 ? Success + "/2  " + (Elapsed / Success) + " мс" : Status > 0 ? "HTTP " + Status : "нет ответа");
        }
    }
    static ProviderResult PickProvider(ProviderResult[] tests)
    {
        return tests.Where(t => t.Success > 0).OrderByDescending(t => t.Success).ThenBy(t => t.Elapsed / t.Success).FirstOrDefault();
    }
    static bool InternetAddress(IPAddress address)
    {
        if (address == null || address.AddressFamily != AddressFamily.InterNetwork)
            return false;
        byte[] a = address.GetAddressBytes();
        return a[0] > 0 && a[0] < 224 && a[0] != 10 && a[0] != 127 &&
         !(a[0] == 100 && a[1] >= 64 && a[1] < 128) && !(a[0] == 169 && a[1] == 254) &&
         !(a[0] == 172 && a[1] >= 16 && a[1] <= 31) && !(a[0] == 192 && (a[1] == 168 || a[1] == 0 || a[1] == 88)) &&
         !(a[0] == 198 && (a[1] == 18 || a[1] == 19 || a[1] == 51 && a[2] == 100)) && !(a[0] == 203 && a[1] == 0 && a[2] == 113);
    }
    static async Task<int> CheckEndpoint(TcpClient connection, string host, IPAddress address)
    {
        await connection.ConnectAsync(address, 443);
        using (var tls = new SslStream(connection.GetStream(), false))
        {
            await tls.AuthenticateAsClientAsync(host);
            var data = Encoding.ASCII.GetBytes("HEAD / HTTP/1.1\r\nHost: " + host + "\r\nConnection: close\r\nUser-Agent: ZapretPanel/2.1\r\n\r\n");
            await tls.WriteAsync(data, 0, data.Length);
            var line = new byte[512];
            int length = 0;
            while (length < line.Length)
            {
                int n = await tls.ReadAsync(line, length, line.Length - length);
                if (n == 0)
                    break;
                length += n;
                if (Array.IndexOf(line, (byte)10, 0, length) >= 0)
                    break;
            }
            var m = Regex.Match(Encoding.ASCII.GetString(line, 0, length), @"^HTTP/1\.[01] ([1-5]\d\d)\b");
            return m.Success ? int.Parse(m.Groups[1].Value) : 0;
        }
    }
    static async Task<ProviderResult> ProbeProvider(int index, string host)
    {
        var result = new ProviderResult { Index = index };
        for (int round = 0; round < 2; round++)
        {
            var watch = Stopwatch.StartNew();
            try
            {
                var addr = await Bounded(Task.Run(() => AnswerAddress(Exchange(dnsUrls[index], Question(host)))), 6500);
                if (!InternetAddress(addr))
                    continue;
                using (var connection = new TcpClient(AddressFamily.InterNetwork))
                {
                    int code = await Bounded(CheckEndpoint(connection, host, addr), 5500);
                    result.Status = code;
                    if (code >= 200 && code < 400)
                    {
                        result.Success++;
                        result.Elapsed += (int)watch.ElapsedMilliseconds;
                    }
                }
            }
            catch (IOException) { }
            catch (SocketException) { }
            catch (TimeoutException) { }
            catch (System.ComponentModel.Win32Exception) { }
            catch (System.Security.Authentication.AuthenticationException) { }
            catch (InvalidDataException) { }
        }
        return result;
    }
}
