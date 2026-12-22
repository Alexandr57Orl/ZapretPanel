using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Collections.Generic;

partial class PanelApp
{
    static readonly string[] dnsNames = { "WebShift DNS", "DNS-AI", "MagicDNS", "malw.link", "Свой DoH" };
    static readonly string[] dnsUrls = { "https://d.webshiftvpn.ru/dns-query", "https://dns.dns-ai.ru/dns-query", "https://dns.magicdns.ru/dns-query", "https://dns.malw.link/dns-query" };
    static readonly string[] aiNames = { "ChatGPT / OpenAI", "Claude", "Gemini", "Google AI Studio", "Grok", "Perplexity", "Cursor" };
    static readonly string[][] aiZones ={
  new[]{"chatgpt.com","openai.com","oaistatic.com","oaiusercontent.com"},
  new[]{"claude.ai","anthropic.com","claudeusercontent.com"},
  new[]{"gemini.google.com"},new[]{"aistudio.google.com","generativelanguage.googleapis.com"},
  new[]{"grok.com","x.ai"},new[]{"www.perplexity.ai","perplexity.ai"},new[]{"cursor.com","cursor.sh"}};
    static string Domain(string input)
    {
        string value = input.Trim().TrimEnd('.').ToLowerInvariant();
        IPAddress ip;
        if (value.Length > 253 || !Regex.IsMatch(value, @"\A(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{2,63}\z") ||
          IPAddress.TryParse(value, out ip) || Regex.IsMatch(value, @"\.(localhost|local|internal|home|lan|arpa|invalid|test)$"))
            throw new ArgumentException("Введите домен латиницей, например chatgpt.com, без пути и порта.");
        return value;
    }
    static bool Includes(string zone, string host)
    {
        return host == zone || host.EndsWith("." + zone, StringComparison.Ordinal);
    }
    static string Endpoint(string input, string[] zones)
    {
        Uri u;
        if (!Uri.TryCreate(input.Trim(), UriKind.Absolute, out u) || u.Scheme != "https" || u.UserInfo != "" || u.Fragment != "" || u.Query != "" || !u.IsDefaultPort)
            throw new ArgumentException("Укажите URL DNS-over-HTTPS без пароля и параметров, например https://dns.example.org/dns-query.");
        string host = Domain(u.Host);
        if (zones.Any(z => Includes(z, host)))
            throw new ArgumentException("Адрес провайдера попал в список перенаправления DNS.");
        return u.AbsoluteUri;
    }
    static byte[] Question(string host)
    {
        var q = new List<byte> { 0, 0, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
        foreach (string label in Domain(host).Split('.'))
        {
            q.Add((byte)label.Length);
            q.AddRange(Encoding.ASCII.GetBytes(label));
        }
        q.AddRange(new byte[] { 0, 0, 1, 0, 1 });
        return q.ToArray();
    }
    static int Word(byte[] b, int i)
    {
        return b[i] * 256 + b[i + 1];
    }
    static string ParseQuestion(byte[] b, out int end)
    {
        if (b.Length < 17 || Word(b, 4) != 1)
            throw new InvalidDataException();
        int p = 12;
        var labels = new List<string>();
        while (p < b.Length && b[p] != 0)
        {
            int n = b[p++];
            if (n > 63 || p + n >= b.Length || p + n > 266)
                throw new InvalidDataException();
            string label = Encoding.ASCII.GetString(b, p, n);
            if (label.Contains("."))
                throw new InvalidDataException();
            labels.Add(label);
            p += n;
        }
        end = p + 5;
        if (end > b.Length || Word(b, end - 2) != 1)
            throw new InvalidDataException();
        return Domain(String.Join(".", labels));
    }
    static bool HasAddress(byte[] b)
    {
        return AnswerAddress(b) != null;
    }
    static IPAddress AnswerAddress(byte[] b)
    {
        int p;
        ParseQuestion(b, out p);
        if ((b[3] & 15) != 0)
            return null;
        for (int n = Word(b, 6); n > 0; n--)
        {
            while (p < b.Length && b[p] != 0 && (b[p] & 192) == 0)
                p += 1 + b[p];
            if (p + 11 > b.Length)
                return null;
            p += b[p] == 0 ? 1 : 2;
            if (p + 10 > b.Length)
                return null;
            int size = Word(b, p + 8);
            if (p + 10 + size > b.Length)
                return null;
            if (Word(b, p) == 1 && Word(b, p + 2) == 1 && size == 4)
                return new IPAddress(b.Skip(p + 10).Take(4).ToArray());
            p += 10 + size;
        }
        return null;
    }
    static byte[] Exchange(string url, byte[] query)
    {
        int end;
        string name = ParseQuestion(query, out end);
        var b = AiHttp.Post(url, query);
        int stop;
        if (ParseQuestion(b, out stop) != name || Word(b, 0) != Word(query, 0) || (b[2] & 248) != 128 || Word(b, stop - 4) != Word(query, end - 4))
            throw new InvalidDataException();
        return b;
    }
    static int TestDoh()
    {
        int ok = 0;
        foreach (string url in dnsUrls)
        {
            try
            {
                var valid = HasAddress(Exchange(url, Question("example.org")));
                Console.WriteLine(url + " IPv4 " + valid);
                if (valid)
                    ok++;
            }
            catch (Exception e) { Console.WriteLine(url + " " + e.GetBaseException().Message); }
        }
        return ok > 0 ? 0 : 1;
    }
    class Relay : IDisposable
    {
        readonly Func<byte[], byte[]> upstream; readonly string[] zones;
        readonly SemaphoreSlim capacity = new SemaphoreSlim(20);
        readonly UdpClient udp = new UdpClient(AddressFamily.InterNetwork);
        readonly TcpListener tcp;
        volatile bool stopped;
        int requestCount;
        public int Requests
        {
            get
            {
                return Volatile.Read(ref requestCount);
            }
        }
        public Relay(string endpoint, string[] domains) : this(q => Exchange(endpoint, q), domains, 53) { }
        Relay(Func<byte[], byte[]> send, string[] domains, int port)
        {
            upstream = send;
            zones = domains;
            var address = new IPEndPoint(IPAddress.Parse("127.0.0.53"), port);
            tcp = new TcpListener(address);
            try
            {
                udp.ExclusiveAddressUse = true;
                udp.Client.Bind(address);
                tcp.ExclusiveAddressUse = true;
                tcp.Start(16);
                Task.Run((Action)UdpLoop);
                Task.Run((Action)TcpLoop);
            }
            catch { Dispose(); throw; }
        }
        public void Dispose()
        {
            stopped = true;
            udp.Close();
            tcp.Stop();
        }
        static byte[] ShortReply(byte[] q, int end, byte flags, byte error)
        {
            var b = q.Take(end).ToArray();
            b[2] = (byte)(flags | (q[2] & 1));
            b[3] = (byte)(128 | error);
            Array.Clear(b, 6, 6);
            return b;
        }
        static byte[] Reply(byte[] q, string[] allowed, bool datagram, Func<byte[], byte[]> resolve)
        {
            int end;
            string name = ParseQuestion(q, out end);
            if ((q[2] & 248) != 0 || Word(q, 6) != 0 || Word(q, 8) != 0 || !allowed.Any(z => Includes(z, name)))
                return ShortReply(q, end, 128, 5);
            try
            {
                // Forward only the question, without client identifiers or EDNS client subnet.
                byte[] clean = q.Take(end).ToArray();
                clean[10] = clean[11] = 0;
                byte[] response = resolve(clean);
                return datagram && response.Length > 512 ? ShortReply(q, end, 130, 0) : response;
            }
            catch { return ShortReply(q, end, 128, 2); }
        }
        byte[] Resolve(byte[] q)
        {
            if (stopped)
                throw new IOException();
            Interlocked.Increment(ref requestCount);
            return upstream(q);
        }
        void Dispatch(Action work)
        {
            Task.Run(() => { try { work(); } catch (Exception) { } finally { capacity.Release(); } });
        }
        void UdpLoop()
        {
            while (!stopped)
                try
                {
                    IPEndPoint peer = null;
                    byte[] q = udp.Receive(ref peer);
                    if (!IPAddress.IsLoopback(peer.Address) || q.Length > 4096 || !capacity.Wait(0))
                        continue;
                    Dispatch(() => { var b = Reply(q, zones, true, Resolve); if (!stopped) udp.Send(b, b.Length, peer); });
                }
                catch { if (!stopped) Thread.Sleep(100); }
        }
        void TcpLoop()
        {
            while (!stopped)
                try
                {
                    var client = tcp.AcceptTcpClient();
                    if (!IPAddress.IsLoopback(((IPEndPoint)client.Client.RemoteEndPoint).Address) || !capacity.Wait(0))
                    {
                        client.Close();
                        continue;
                    }
                    Dispatch(() =>
                    {
                        using (client)
                        {
                            client.ReceiveTimeout = client.SendTimeout = 3000;
                            using (var stream = client.GetStream())
                            {
                                int n = stream.ReadByte() * 256 + stream.ReadByte();
                                if (n < 17 || n > 4096)
                                    return;
                                var q = new byte[n];
                                int pos = 0;
                                var elapsed = Stopwatch.StartNew();
                                while (pos < n)
                                {
                                    int k = stream.Read(q, pos, n - pos);
                                    if (k == 0 || elapsed.ElapsedMilliseconds > 3500)
                                        return;
                                    pos += k;
                                }
                                var b = Reply(q, zones, false, Resolve);
                                stream.WriteByte((byte)(b.Length >> 8));
                                stream.WriteByte((byte)b.Length);
                                stream.Write(b, 0, b.Length);
                            }
                        }
                    });
                }
                catch { if (!stopped) Thread.Sleep(100); }
        }
        public static void Test()
        {
            var q = Question("api.chatgpt.com");
            var zones = new[] { "chatgpt.com" };
            byte[] answer = q.Concat(new byte[] { 192, 12, 0, 1, 0, 1, 0, 0, 0, 60, 0, 4, 192, 0, 2, 1 }).ToArray();
            answer[2] = 129;
            answer[7] = 1;
            if (!HasAddress(Reply(q, zones, true, _ => answer)) || Reply(Question("notchatgpt.com"), zones, true, _ => answer)[3] != 133 ||
               Reply(q, zones, true, _ => new byte[600])[2] != 131 || Reply(q, zones, true, _ => { throw new IOException(); })[3] != 130)
                throw new Exception("DNS relay");
            using (var local = new Relay(_ => answer, zones, 0))
            {
                using (var u = new UdpClient(AddressFamily.InterNetwork))
                {
                    u.Client.ReceiveTimeout = 3000;
                    var endpoint = (IPEndPoint)local.udp.Client.LocalEndPoint;
                    u.Send(q, q.Length, endpoint);
                    IPEndPoint sender = null;
                    if (!u.Receive(ref sender).SequenceEqual(answer))
                        throw new Exception("UDP response");
                }
                using (var c = new TcpClient(AddressFamily.InterNetwork))
                {
                    c.ReceiveTimeout = 3000;
                    c.Connect((IPEndPoint)local.tcp.LocalEndpoint);
                    using (var stream = c.GetStream())
                    using (var reader = new BinaryReader(stream))
                    {
                        stream.WriteByte(0);
                        stream.WriteByte((byte)q.Length);
                        stream.Write(q, 0, q.Length);
                        if (!reader.ReadBytes(reader.ReadByte() * 256 + reader.ReadByte()).SequenceEqual(answer))
                            throw new Exception("TCP response");
                    }
                }
                if (local.Requests != 2)
                    throw new Exception("Relay count");
            }
            foreach (string bad in new[] { "foo", "127.0.0.1", "*.example.com", "foo.local", "a.com;pwd", "x..com", "https://x.com/" })
            {
                try
                {
                    Domain(bad);
                    throw new Exception("Invalid domain accepted");
                }
                catch (ArgumentException) { }
            }
            foreach (string url in dnsUrls)
                Endpoint(url, zones);
            try
            {
                Endpoint("https://dns.chatgpt.com/query", zones);
                throw new Exception("Resolver loop");
            }
            catch (ArgumentException) { }
            if (!Zones(new bool[aiNames.Length], "a.example.org,example.org").SequenceEqual(new[] { "example.org" }))
                throw new Exception("Domain merging");
            Console.WriteLine("Local UDP/TCP, restricted zones, errors, DNS validation OK");
        }
    }
}
