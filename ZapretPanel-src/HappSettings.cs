using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Net.NetworkInformation;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

partial class PanelApp
{
    class HappInfo
    {
        public string File, Source, Version;
        public bool Found
        {
            get
            {
                return File != null;
            }
        }
    }
    static HappInfo client = new HappInfo();
    static string adapterId = "", manualFile = "";
    string HappConfig
    {
        get
        {
            return Path.Combine(Path.GetDirectoryName(config), "happ.ini");
        }
    }
    static bool Same(string a, string b)
    {
        return String.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }
    static string LocalExe(string file)
    {
        if (String.IsNullOrWhiteSpace(file))
            return null;
        try
        {
            string p = Environment.ExpandEnvironmentVariables(file.Trim().Trim('"'));
            if (!Regex.IsMatch(p, @"^[A-Za-z]:[\\/]") || !Same(Path.GetFileName(p), "Happ.exe"))
                return null;
            return Path.GetFullPath(p);
        }
        catch { return null; }
    }
    static string ParseHandler(string raw)
    {
        var m = Regex.Match(raw ?? "", "^\\s*(?:\"([^\"]+)\"|([^\\s\"]+))\\s+\"?%[1lL]\"?\\s*$");
        return m.Success ? LocalExe(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value) : null;
    }
    static string Handler()
    {
        try
        {
            return ParseHandler(Registry.GetValue(@"HKEY_CLASSES_ROOT\happ\shell\open\command", "", "") as string);
        }
        catch { return null; }
    }
    static IEnumerable<KeyValuePair<string, string>> Candidates()
    {
        yield return new KeyValuePair<string, string>(Handler(), "Протокол happ://");
        foreach (string hive in new[] { "HKEY_CURRENT_USER", "HKEY_LOCAL_MACHINE" })
        {
            string path = null;
            try
            {
                path = Registry.GetValue(hive + @"\Software\Microsoft\Windows\CurrentVersion\App Paths\Happ.exe", "", "") as string;
            }
            catch { }
            yield return new KeyValuePair<string, string>(path, "Реестр Windows");
        }
        var runningFiles = new List<string>();
        foreach (Process p in Process.GetProcessesByName("Happ"))
            using (p)
            {
                try
                {
                    runningFiles.Add(p.MainModule.FileName);
                }
                catch { }
            }
        foreach (var file in runningFiles)
            yield return new KeyValuePair<string, string>(file, "Запущенный процесс");
        foreach (var dir in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.LocalApplicationData })
        {
            var folder = Environment.GetFolderPath(dir);
            if (folder.Length == 0)
                continue;
            foreach (string relative in new[] { @"Happ\Happ.exe", @"Programs\Happ\Happ.exe", @"Happ Proxy Client\Happ.exe" })
                yield return new KeyValuePair<string, string>(Path.Combine(folder, relative), "Стандартная папка");
        }
    }
    static HappInfo Identify(string path, string source)
    {
        path = LocalExe(path);
        if (path == null || !File.Exists(path))
            return null;
        try
        {
            var v = FileVersionInfo.GetVersionInfo(path);
            if (!Same(v.ProductName, "Happ") && !Same(v.FileDescription, "Happ Proxy Client") && !Same(v.ProductName, "Happ Proxy Client"))
                return null;
            return new HappInfo { File = path, Source = source, Version = String.IsNullOrWhiteSpace(v.ProductVersion) ? "не указана" : v.ProductVersion };
        }
        catch { return null; }
    }
    static HappInfo Resolve(string manual, IEnumerable<KeyValuePair<string, string>> list)
    {
        if (!String.IsNullOrEmpty(manual))
        {
            var chosen = Identify(manual, "Выбрано вручную");
            if (chosen != null)
                return chosen;
        }
        foreach (var item in list)
        {
            var result = Identify(item.Key, item.Value);
            if (result != null)
                return result;
        }
        return new HappInfo();
    }
    void Discover()
    {
        manualFile = adapterId = "";
        try
        {
            if (File.Exists(HappConfig))
            {
                var lines = File.ReadLines(HappConfig).Take(2).ToArray();
                if (lines.Length == 2)
                {
                    manualFile = lines[0];
                    adapterId = lines[1];
                }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        client = Resolve(manualFile, Candidates());
    }
    static bool Matches(string name, string description, string id, string selected)
    {
        return (!String.IsNullOrEmpty(selected) && Same(id, selected)) || Same(name, "happ-xray") ||
         Same(name, "Happ Tunnel") || Regex.IsMatch(description ?? "", @"^Happ (Tunnel|TUN|VPN)( #?\d+)?$", RegexOptions.IgnoreCase);
    }
    static bool IsHapp(NetworkInterface n)
    {
        return Matches(n.Name, n.Description, n.Id, adapterId);
    }
    static bool Tunnel()
    {
        return NetworkInterface.GetAllNetworkInterfaces().Any(n => n.OperationalStatus == OperationalStatus.Up && IsHapp(n));
    }
    static bool HappRunning()
    {
        var ps = Process.GetProcessesByName("Happ");
        foreach (var p in ps)
            p.Dispose();
        return ps.Length > 0;
    }
    static VPN VpnState()
    {
        return VpnState(Tunnel());
    }
    static VPN VpnState(bool tunnel)
    {
        if (tunnel)
            return VPN.On;
        if (!client.Found)
            return VPN.Off;
        bool pending = false;
        foreach (Process p in Process.GetProcessesByName("xray"))
            using (p)
            {
                try
                {
                    if (Same(p.MainModule.FileName, Path.Combine(Path.GetDirectoryName(client.File), @"core\xray.exe")))
                        pending = true;
                }
                catch { if (HappRunning()) pending = true; }
            }
        return pending ? VPN.Pending : VPN.Off;
    }
    // Optional local check only. No execution or connection change.
    static string InspectLinks(string file)
    {
        try
        {
            using (var stream = File.OpenRead(file))
            {
                var buf = new byte[65536 + 48];
                int keep = 0, n;
                bool on = false, off = false;
                while ((n = stream.Read(buf, keep, 65536)) > 0)
                {
                    int total = n + keep;
                    string text = System.Text.Encoding.ASCII.GetString(buf, 0, total);
                    on |= text.Contains("happ://connect");
                    off |= text.Contains("happ://disconnect");
                    if (on && off)
                        return "В файле найдены обе команды.";
                    keep = Math.Min(48, total);
                    Buffer.BlockCopy(buf, total - keep, buf, 0, keep);
                }
            }
            return "Поддержка команд не подтверждена.";
        }
        catch { return "Файл недоступен для проверки."; }
    }
    static void ValidateHapp()
    {
        if (!client.Found || Identify(client.File, client.Source) == null)
            throw new Exception("Happ не найден. Откройте настройки и выберите Happ.exe.");
    }
    static dynamic DesktopShell()
    {
        // SWC_DESKTOP, SWFO_NEEDDISPATCH. Use the user's desktop shell, not the elevated panel.
        dynamic windows = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39")));
        object loc = 0, root = 0;
        int hwnd = 0;
        dynamic desktop = windows.FindWindowSW(ref loc, ref root, 8, out hwnd, 1);
        return desktop.Document.Application;
    }
    static void SendHapp(bool connect, System.Threading.CancellationToken token)
    {
        ValidateHapp();
        string uri = connect ? "happ://connect" : "happ://disconnect";
        if (Same(client.File, Handler()))
        {
            string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            token.ThrowIfCancellationRequested();
            using (var p = Process.Start(new ProcessStartInfo(explorer, uri) { UseShellExecute = false }))
            {
            }
        }
        else
        {
            string file = client.File;
            try
            {
                var shell = DesktopShell();
                token.ThrowIfCancellationRequested();
                shell.ShellExecute(file, uri, Path.GetDirectoryName(file), "open", 1);
            }
            catch (Exception e) { throw new Exception("Не удалось передать команду через Проводник. Проверьте регистрацию happ://. " + e.Message); }
        }
    }
    void SaveHapp(string file, string id)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(config));
        string temp = HappConfig + "." + Guid.NewGuid() + ".tmp";
        try
        {
            File.WriteAllLines(temp, new[] { file, id });
            if (File.Exists(HappConfig))
                File.Replace(temp, HappConfig, null);
            else
                File.Move(temp, HappConfig);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    Window settings;
    void SettingsWindow(bool preview = false)
    {
        if (settings != null)
        {
            settings.Activate();
            return;
        }
        if (aiBox != null || switching || comparing || dialog != null)
            return;
        var box = new Window
        {
            Title = "Zapret  /  Настройки",
            Width = 640,
            Height = 550,
            MinWidth = 590,
            MinHeight = 530,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = w.Background,
            Foreground = w.Foreground,
            FontSize = 14,
            FontFamily = w.FontFamily
        };
        settings = box;
        Dark(box);
        box.Resources.MergedDictionaries.Add(w.Resources);
        var body = new DockPanel { Margin = new Thickness(24) };
        box.Content = body;
        var actions = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
        DockPanel.SetDock(actions, Dock.Bottom);
        body.Children.Add(actions);
        var save = new Button { Content = "Сохранить", Background = Color("#BCA6FF"), Foreground = Color("#201630"), IsDefault = true };
        DockPanel.SetDock(save, Dock.Right);
        actions.Children.Add(save);
        var cancel = new Button { Content = "Отмена", IsCancel = true, Margin = new Thickness(0, 0, 10, 0) };
        DockPanel.SetDock(cancel, Dock.Right);
        actions.Children.Add(cancel);
        var stack = new StackPanel();
        body.Children.Add(stack);
        stack.Children.Add(new TextBlock { Text = "Подключение Happ", FontSize = 23, FontWeight = FontWeights.SemiBold });
        var source = new TextBlock { Margin = new Thickness(0, 8, 0, 12), TextWrapping = TextWrapping.Wrap };
        stack.Children.Add(source);
        var path = new TextBox { IsReadOnly = true, Background = Color("#23242F"), Foreground = w.Foreground, BorderBrush = Color("#414252"), Padding = new Thickness(10), TextWrapping = TextWrapping.Wrap, MaxHeight = 64, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        stack.Children.Add(path);
        var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 20) };
        var open = new Button { Content = "Выбрать Happ.exe" };
        var auto = new Button { Content = "Найти автоматически", Margin = new Thickness(8, 0, 0, 0) };
        var check = new Button { Content = "Проверить", Margin = new Thickness(8, 0, 0, 0) };
        line.Children.Add(open);
        line.Children.Add(auto);
        line.Children.Add(check);
        stack.Children.Add(line);
        stack.Children.Add(new TextBlock { Text = "Адаптер туннеля", FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        var combo = new ComboBox { MaxDropDownHeight = 180 };
        stack.Children.Add(combo);
        var ids = new List<string> { "" };
        combo.Items.Add("Автоматически по имени и описанию");
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.NetworkInterfaceType != NetworkInterfaceType.Loopback))
        {
            ids.Add(nic.Id);
            combo.Items.Add(nic.Name + "  ·  " + nic.Description);
        }
        if (!ids.Contains(adapterId))
        {
            ids.Add(adapterId);
            combo.Items.Add("Сохранённый адаптер временно недоступен");
        }
        combo.SelectedIndex = ids.IndexOf(adapterId);
        stack.Children.Add(new TextBlock
        {
            Foreground = Color("#B4B5CB"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 12),
            Text = "Выбирайте вручную только виртуальный адаптер Happ. Активный адаптер считается включённым VPN и блокирует запуск Zapret."
        });
        var result = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Color("#C7B5FA") };
        stack.Children.Add(result);
        string choice = manualFile;
        HappInfo info = null;
        Action verify = () =>
        {
            info = Resolve(choice, Candidates());
            bool invalid = choice != "" && !Same(choice, info.File);
            source.Foreground = Color(info.Found ? "#70DFBD" : "#FFCA80");
            source.Text = info.Found ? "Happ " + info.Version + "   ·   " + info.Source : "Happ не найден";
            path.Text = info.File ?? "Укажите файл или запустите автообнаружение";
            save.IsEnabled = !invalid;
            if (invalid)
            {
                result.Text = "Сохранённый путь недоступен. Выберите файл заново или нажмите «Найти автоматически».";
                return;
            }
            if (!info.Found)
            {
                result.Text = "Можно использовать Zapret отдельно. Для подключения Happ выберите его исполняемый файл.";
                return;
            }
            var selected = ids[combo.SelectedIndex];
            var tunnel = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n => n.OperationalStatus == OperationalStatus.Up && Matches(n.Name, n.Description, n.Id, selected));
            string method = Same(info.File, Handler()) ? "Обработчик happ:// совпадает с файлом." : "Команды будут переданы выбранному файлу через Проводник.";
            result.Text = method + " " + (tunnel == null ? "Активный туннель не обнаружен." : "Активный туннель — " + tunnel.Name + ".") + " Проверка не меняет подключение.";
        };
        auto.Click += delegate
        {
            choice = "";
            verify();
        };
        check.Click += async delegate
        {
            verify();
            if (!info.Found)
                return;
            var current = info;
            string message = result.Text;
            check.IsEnabled = false;
            string availability = await System.Threading.Tasks.Task.Run(() => InspectLinks(current.File));
            if (info == current)
                result.Text = availability + " " + message;
            check.IsEnabled = true;
        };
        combo.SelectionChanged += delegate
        {
            if (combo.SelectedIndex >= 0)
                verify();
        };
        open.Click += delegate
        {
            var pick = new OpenFileDialog { Title = "Выберите Happ.exe", Filter = "Happ.exe|Happ.exe", CheckFileExists = true };
            if (pick.ShowDialog(box) != true)
                return;
            if (Identify(pick.FileName, "") == null)
            {
                Notice(box, "Проверьте имя и свойства приложения Happ.exe.");
                return;
            }
            choice = pick.FileName;
            verify();
        };
        save.Click += delegate
        {
            try
            {
                verify();
                if (!save.IsEnabled)
                    return;
                string id = ids[combo.SelectedIndex];
                if (id != "" && id != adapterId && Notice(box, "Использовать выбранный адаптер как признак работы Happ? Это может остановить запущенный панелью Zapret.", "Адаптер Happ", "Использовать") == false)
                    return;
                SaveHapp(choice, id);
                Discover();
                box.DialogResult = true;
            }
            catch (Exception e) { Notice(box, e.Message); }
        };
        verify();
        try
        {
            if (!preview)
            {
                box.Owner = w;
                Frame(box);
                box.ShowDialog();
            }
            else
            {
                box.Content = null;
                body.Resources = box.Resources;
                body.Background = box.Background;
                System.Windows.Documents.TextElement.SetForeground(body, w.Foreground);
                System.Windows.Documents.TextElement.SetFontSize(body, 14);
                body.Measure(new Size(620, 505));
                body.Arrange(new Rect(0, 0, 620, 505));
                body.UpdateLayout();
                var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(620, 505, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                bmp.Render(body);
                var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                using (var f = File.Create("settings.png"))
                    enc.Save(f);
            }
        }
        finally { settings = null; if (!preview) Update(); }
    }
    void TestDiscovery()
    {
        string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Тест программы\Happ.exe");
        if (ParseHandler("\"" + path + "\" \"%1\"") != path || ParseHandler("cmd /c Happ.exe \"%1\"") != null)
            throw new Exception("Handler parsing");
        if (Resolve("", new KeyValuePair<string, string>[0]).Found || !Matches("Renamed", "Happ Tunnel", "a", "") || Matches("Ethernet", "test", "b", "a"))
            throw new Exception("Detection");
        if (client.Found)
        {
            Console.WriteLine(InspectLinks(client.File));
            SaveHapp(client.File, "test-id");
            Discover();
            if (client.File != manualFile || adapterId != "test-id")
                throw new Exception("Manual override");
            SaveHapp("", "");
            Discover();
        }
        SettingsWindow(true);
        Console.WriteLine("Discovery, manual settings and missing Happ OK. Source " + client.Source);
    }
}



