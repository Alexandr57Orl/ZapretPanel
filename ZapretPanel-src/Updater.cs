using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

partial class PanelApp
{
    const int ArchiveLimit = 64 * 1024 * 1024;
    const string PanelFile = "ZapretPanel.exe";
    Action StartUpdates;
    static Asset Package(Release release)
    {
        if (release == null || release.draft || ReleaseVersion(release.tag_name) == null)
            return null;
        string name = "ZapretPanel-" + release.tag_name + "-Windows-x64.zip";
        return (release.assets ?? new Asset[0]).FirstOrDefault(a => a != null && a.name == name &&
         Regex.IsMatch(a.digest ?? "", @"\Asha256:[0-9a-fA-F]{64}\z"));
    }
    static void CopyLimited(Stream input, Stream output, long limit)
    {
        byte[] buffer = new byte[65536];
        int count;
        while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            if ((limit -= count) < 0)
                throw new InvalidDataException("Превышен размер файла обновления.");
            output.Write(buffer, 0, count);
        }
    }
    static byte[] ReadEntry(ZipArchive zip, string path, int limit)
    {
        var entry = zip.GetEntry("ZapretPanel/" + path);
        if (entry == null || entry.Length <= 0 || entry.Length > limit)
            throw new InvalidDataException("Неизвестный формат комплекта.");
        using (var input = entry.Open())
        using (var output = new MemoryStream())
        {
            CopyLimited(input, output, entry.Length);
            if (output.Length != entry.Length)
                throw new InvalidDataException("Неполный файл в архиве.");
            return output.ToArray();
        }
    }
    static byte[] ExtractPanel(Stream data, Asset asset, string tag)
    {
        data.Position = 0;
        using (var sha = SHA256.Create())
        {
            string actual = BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "");
            if (!String.Equals(asset.digest, "sha256:" + actual, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("SHA‑256 не совпадает. Установка отменена.");
        }
        data.Position = 0;
        using (var zip = new ZipArchive(data, ZipArchiveMode.Read, true))
        {
            var bytes = ReadEntry(zip, PanelFile, 16 * 1024 * 1024);
            // Release builds can share an assembly identity. Unload metadata after each check.
            var domain = AppDomain.CreateDomain("ReleaseCheck");
            try
            {
                var inspector = (ReleaseInspector)domain.CreateInstanceFromAndUnwrap(Assembly.GetExecutingAssembly().Location, typeof(ReleaseInspector).FullName);
                inspector.Validate(bytes, tag);
            }
            finally { AppDomain.Unload(domain); }
            return bytes;
        }
    }
    public sealed class ReleaseInspector : MarshalByRefObject
    {
        public void Validate(byte[] bytes, string tag)
        {
            var assembly = Assembly.ReflectionOnlyLoad(bytes);
            var version = assembly.GetCustomAttributesData().First(a => a.AttributeType == typeof(AssemblyInformationalVersionAttribute));
            if (assembly.GetName().Name != "ZapretPanel" || "v" + version.ConstructorArguments[0].Value != tag)
                throw new InvalidDataException("Версия EXE не совпадает с релизом.");
            using (var old = Assembly.GetExecutingAssembly().GetManifestResourceStream("components.sha256"))
            using (var next = assembly.GetManifestResourceStream("components.sha256"))
            using (var original = new StreamReader(old))
            using (var incoming = new StreamReader(next))
            {
                if (original.ReadToEnd().Replace("\r", "").TrimEnd() != incoming.ReadToEnd().Replace("\r", "").TrimEnd())
                    throw new InvalidDataException("Изменился состав компонентов. Установите полный архив со страницы релизов.");
            }
        }
    }
    static byte[] DownloadPanel(Release release, Asset asset)
    {
        string url = ReleasePage + "/download/" + release.tag_name + "/" + asset.name;
        for (int hop = 0; hop < 4; hop++)
        {
            var uri = new Uri(url);
            if (uri.Scheme != "https" || !uri.IsDefaultPort || !(uri.Host == "github.com" || uri.Host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase)))
                break;
            var request = (HttpWebRequest)WebRequest.Create(uri);
            request.AllowAutoRedirect = false;
            request.Timeout = request.ReadWriteTimeout = 15000;
            request.UserAgent = "ZapretPanel/" + BuildInfo.Version;
            using (var response = (HttpWebResponse)request.GetResponse())
            {
                if ((int)response.StatusCode >= 300 && (int)response.StatusCode < 400)
                {
                    url = new Uri(uri, response.Headers["Location"]).AbsoluteUri;
                    continue;
                }
                if (response.StatusCode != HttpStatusCode.OK || response.ContentLength > ArchiveLimit)
                    break;
                using (var data = new MemoryStream())
                using (var input = response.GetResponseStream())
                {
                    CopyLimited(input, data, ArchiveLimit);
                    return ExtractPanel(data, asset, release.tag_name);
                }
            }
        }
        throw new IOException("Не удалось загрузить архив GitHub.");
    }
    static void ReplacePanel(string target, byte[] bytes)
    {
        string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                output.Write(bytes, 0, bytes.Length);
                output.Flush(true);
            }
            File.Replace(temp, target, target + ".previous.bak");
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
