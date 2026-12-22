using System;
using System.IO;
using System.Net;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Web.Script.Serialization;

class TelegramPanel : Window
{
    const string FileNameProxy = "TgWsProxy_windows.exe";
    static readonly string Bundle = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, FileNameProxy);
    const string Digest = "859575CED24C65FADFA189BEF8C75611F3F0A149633E553320434625FA84D67A";
    static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZapretPanel", "Telegram");
    static readonly string Exe = Path.Combine(Folder, FileNameProxy);
    static readonly string Config = Path.Combine(Folder, "TgWsProxy_data", "config.json");
    static string Hex(byte[] b)
    {
        return BitConverter.ToString(b).Replace("-", "");
    }
    static void Verify(string path)
    {
        using (var f = File.OpenRead(path))
        using (var sha = SHA256.Create())
            if (f.Length != 21843941 || Hex(sha.ComputeHash(f)) != Digest)
                throw new IOException("Файл отличается от релиза Flowseal 1.12.0. Запуск отменён.");
    }
    static void Prepare()
    {
        Directory.CreateDirectory(Folder);
        if (!File.Exists(Exe))
        {
            var tmp = Path.Combine(Folder, Guid.NewGuid() + ".part");
            try
            {
                if (!File.Exists(Bundle))
                    throw new IOException("Файл TgWsProxy отсутствует. Распакуй архив целиком в новую папку.");
                File.Copy(Bundle, tmp);
                Verify(tmp);
                File.Move(tmp, Exe);
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }
        Verify(Exe);
        if (!File.Exists(Config))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Config));
            var bytes = new byte[16];
            using (var rng = RandomNumberGenerator.Create())
                rng.GetBytes(bytes);
            var json = new JavaScriptSerializer().Serialize(new
            {
                host = "127.0.0.1",
                port = 1443,
                secret = Hex(bytes).ToLowerInvariant(),
                cfproxy = false,
                h2 = false,
                cfproxy_worker_enabled = false,
                cfproxy_user_domain_enabled = false,
                autostart = false,
                check_updates = false,
                verbose = false,
                log_max_mb = 1,
                pool_size = 2
            });
            using (var file = new StreamWriter(File.Open(Config, FileMode.CreateNew, FileAccess.Write)))
                file.Write(json);
        }
        CheckConfig();
    }
    static void CheckConfig()
    {
        var cfg = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(Config)) as System.Collections.Generic.Dictionary<string, object>;
        if (cfg == null || !Equals(cfg["host"], "127.0.0.1") || !Equals(cfg["port"], 1443))
            throw new IOException("В настройках TgWsProxy нужен адрес 127.0.0.1 и порт 1443.");
    }
    [DllImport("iphlpapi.dll")]
    static extern uint GetExtendedTcpTable([Out] byte[] table, ref int size, bool order, int family, int type, int reserved);
    class Snapshot
    {
        public bool busy, connected, old; public int owner; public bool ours
        {
            get
            {
                return owner != 0;
            }
        }
    }
    static Snapshot Read()
    {
        var s = new Snapshot();
        int size = 0;
        byte[] b = null;
        for (int tries = 0; tries < 4; tries++)
        {
            uint code = GetExtendedTcpTable(b, ref size, false, 2, 5, 0);
            if (code == 0)
                break;
            if (code != 122 || tries == 3)
                throw new IOException("Не удалось прочитать список TCP-соединений.");
            b = new byte[size];
        }
        for (int i = 4; i < 4 + 24 * BitConverter.ToInt32(b, 0); i += 24)
        {
            int state = BitConverter.ToInt32(b, i), port = b[i + 8] * 256 + b[i + 9], remote = b[i + 16] * 256 + b[i + 17];
            int pid = BitConverter.ToInt32(b, i + 20);
            bool listen = state == 2 && port == 1443;
            bool client = state == 5 && BitConverter.ToUInt32(b, i + 12) == 0x0100007f && (remote == 1443 || remote == 10809);
            if (!listen && !client)
                continue;
            if (listen)
                s.busy = true;
            try
            {
                using (var p = Process.GetProcessById(pid))
                {
                    if (listen && BitConverter.ToUInt32(b, i + 4) == 0x0100007f && String.Equals(p.MainModule.FileName, Exe, StringComparison.OrdinalIgnoreCase) && p.SessionId == Session)
                        s.owner = pid;
                    if (client && String.Equals(p.ProcessName, "Telegram", StringComparison.OrdinalIgnoreCase))
                    {
                        if (remote == 1443)
                            s.connected = true;
                        else
                            s.old = true;
                    }
                }
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }
        return s;
    }
    static Brush ColorOf(string hex)
    {
        return (Brush)new BrushConverter().ConvertFromString(hex);
    }
    readonly StackPanel body = new StackPanel { Margin = new Thickness(26) };
    TextBlock status, detail, operationError; Button start;
    readonly System.Windows.Threading.DispatcherTimer poll = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
    TextBlock Line(string value, int size, string color)
    {
        var line = new TextBlock { Text = value, FontSize = size, Foreground = ColorOf(color), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14) };
        body.Children.Add(line);
        return line;
    }
    static readonly int Session = Process.GetCurrentProcess().SessionId;
    static void StopProxy(int pid)
    {
        if (pid <= 0)
            return;
        using (var p = Process.GetProcessById(pid))
        {
            // Hold the original Windows process handle while checking identity and ownership.
            var handle = p.Handle;
            if (p.HasExited || p.SessionId != Session ||
               !String.Equals(p.MainModule.FileName, Exe, StringComparison.OrdinalIgnoreCase) ||
               Read().owner != pid)
                return;
            p.Kill();
            if (!p.WaitForExit(5000))
                throw new IOException("Процесс не завершился. Проверь значок в трее.");
        }
    }
    static readonly Style KeyboardFocus = (Style)System.Windows.Markup.XamlReader.Parse(@"
 <Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Control'>
  <Setter Property='Template'>
   <Setter.Value>
    <ControlTemplate TargetType='Control'>
     <Border BorderBrush='#BAABFF' BorderThickness='1' CornerRadius='9' IsHitTestVisible='False'/>
    </ControlTemplate>
   </Setter.Value>
  </Setter>
 </Style>");
    static readonly ControlTemplate DarkButton = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(@"
 <ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>
  <Border x:Name='box' Background='{TemplateBinding Background}' BorderBrush='Transparent' BorderThickness='1' CornerRadius='9'>
   <Grid>
    <Border x:Name='overlay' CornerRadius='8' Background='Transparent'/>
    <ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='Center' VerticalAlignment='Center'/>
   </Grid>
  </Border>
  <ControlTemplate.Triggers>
   <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='overlay' Property='Background' Value='#18FFFFFF'/></Trigger>
   <Trigger Property='IsPressed' Value='True'><Setter TargetName='overlay' Property='Background' Value='#30000000'/></Trigger>
   <Trigger Property='IsEnabled' Value='False'>
    <Setter TargetName='overlay' Property='Background' Value='Transparent'/>
    <Setter TargetName='box' Property='Background' Value='#252734'/>
    <Setter Property='Foreground' Value='#B2B6CF'/>
   </Trigger>
  </ControlTemplate.Triggers>
 </ControlTemplate>");
    int displayedOwner;
    bool toggling;
    Button ActionButton(string caption, string bg)
    {
        var button = new Button { Template = DarkButton, FocusVisualStyle = KeyboardFocus, Content = caption, Background = ColorOf(bg), Foreground = Brushes.White, Padding = new Thickness(14, 11, 14, 11), Margin = new Thickness(0, 0, 0, 9), FontSize = 14, FontWeight = FontWeights.SemiBold };
        body.Children.Add(button);
        return button;
    }
    TelegramPanel()
    {
        Title = "Zapret  /  Telegram Desktop";
        Width = 510;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = ColorOf("#14151D");
        Content = body;
        Line("Telegram Desktop", 24, "#F5F5FF").FontWeight = FontWeights.SemiBold;
        status = Line("Проверяем состояние…", 17, "#81CCFF");
        detail = Line("", 14, "#D6D7E5");
        Line("При первом подключении выбери «Открыть в Telegram» в меню TgWsProxy в трее и подтверди выбор.", 14, "#CFD0DF");
        operationError = Line("", 14, "#FFC788");
        operationError.Visibility = Visibility.Collapsed;
        start = ActionButton("Запустить", "#5946B6");
        Line("127.0.0.1:1443  ·  Статус обновляется каждые 3 секунды", 12, "#ABB0C4").ToolTip = "TgWsProxy  ·  Flowseal 1.12.0";
        start.Click += async delegate { await ToggleProxy(); };
        poll.Tick += delegate
        {
            RefreshStatus();
        };
        Loaded += delegate
        {
            UpdatePolling();
        };
        StateChanged += delegate
        {
            UpdatePolling();
        };
        Closed += delegate
        {
            poll.Stop();
        };
    }
    void UpdatePolling()
    {
        if (toggling || !IsVisible || WindowState == WindowState.Minimized)
        {
            poll.Stop();
            return;
        }
        RefreshStatus();
        poll.Start();
    }
    void RefreshStatus()
    {
        try
        {
            Display(Read());
        }
        catch (Exception)
        {
            status.Foreground = ColorOf("#FFC788");
            status.Text = "Не удалось проверить подключение";
            detail.Text = "Повторим проверку автоматически через 3 секунды.";
            start.Content = "Ожидание проверки…";
            start.IsEnabled = false;
        }
    }
    void Display(Snapshot s)
    {
        if (s.owner != displayedOwner)
            operationError.Visibility = Visibility.Collapsed;
        displayedOwner = s.owner;
        status.Text = s.ours ? "●  TgWsProxy запущен" : s.busy ? "Порт 1443 занят другим процессом" : "TgWsProxy выключен";
        status.Foreground = ColorOf(s.ours ? "#78E3BC" : s.busy ? "#FFC788" : "#91CFFF");
        detail.Text = s.ours ? (s.connected ? "Telegram подключён к прокси. При остановке связь прервётся, пока не сменишь прокси или не запустишь его снова." : "Локальный порт открыт. Подключение Telegram пока не обнаружено.") :
         s.busy ? "Когда порт освободится, кнопка запуска станет доступна." : "Запусти прокси, если Telegram настроен на 127.0.0.1:1443.";
        if (s.old)
            detail.Text += " Telegram использует порт 10809 (возможен Happ).";
        start.Background = ColorOf(s.ours ? "#753346" : "#5946B6");
        start.Content = s.ours ? "Остановить TgWsProxy" : s.busy ? "Запуск недоступен" : File.Exists(Exe) ? "Запустить TgWsProxy" : "Установить из комплекта и запустить";
        start.IsEnabled = s.ours || !s.busy;
    }
    async Task ToggleProxy()
    {
        toggling = true;
        poll.Stop();
        start.IsEnabled = false;
        operationError.Visibility = Visibility.Collapsed;
        try
        {
            var s = Read();
            if (displayedOwner != 0 && displayedOwner == s.owner)
            {
                start.Content = "Останавливаем…";
                status.Text = "Завершаем TgWsProxy…";
                await Task.Run(() => StopProxy(s.owner));
                s = Read();
                if (s.owner == displayedOwner)
                    throw new IOException("Прокси всё ещё работает. Проверь значок в трее.");
            }
            else if (displayedOwner == 0 && !s.busy)
            {
                start.Content = "Запускаем…";
                status.Text = File.Exists(Exe) ? "Проверяем файл…" : "Установка из комплекта и проверка SHA-256…";
                await Task.Run(() => Prepare());
                if (!IsVisible)
                    return;
                s = Read();
                if (!s.busy)
                {
                    using (Process.Start(new ProcessStartInfo(Exe) { WorkingDirectory = Folder, UseShellExecute = false }))
                    {
                    }
                    status.Text = "Ждём запуска TgWsProxy…";
                    for (int i = 0; i < 30 && !s.busy && IsVisible; i++)
                    {
                        await Task.Delay(500);
                        s = Read();
                    }
                    if (!s.busy)
                        throw new IOException("Порт пока не открыт. Проверь значок TgWsProxy в трее.");
                }
            }
            Display(s);
        }
        catch (Exception e)
        {
            if (!IsVisible)
                return;
            operationError.Text = e is IOException || e is WebException ? e.Message : "Проверь доступ к процессу и настройки TgWsProxy.";
            operationError.Visibility = Visibility.Visible;
            RefreshStatus();
        }
        finally
        {
            toggling = false;
            if (IsVisible && WindowState != WindowState.Minimized)
                poll.Start();
        }
    }
    [STAThread]
    static int Main(string[] args)
    {
        if (new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
        {
            MessageBox.Show("Открой TelegramPanel.exe без прав администратора.");
            return 1;
        }
        if (args.Length == 1 && args[0] == "--prepare")
        {
            Prepare();
            return 0;
        }
        if (args.Length == 1 && args[0] == "--check")
        {
            CheckConfig();
            Verify(Exe);
            var s = Read();
            return s.ours ? 0 : s.busy ? 2 : 3;
        }
        new Application().Run(new TelegramPanel());
        return 0;
    }
}


