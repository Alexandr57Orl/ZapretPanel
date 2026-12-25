using System;
using System.IO;
using System.Windows.Media;
using System.Linq;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Net;
using System.Net.NetworkInformation;
using System.Diagnostics;
using System.Threading.Tasks;

partial class PanelApp
{
    Window games;
    GameTrace trace;
    Process game;
    readonly DispatcherTimer monitor = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
    readonly Dictionary<string, DateTime> seen = new Dictionary<string, DateTime>();
    readonly Dictionary<string, List<int>> samples = new Dictionary<string, List<int>>();
    ComboBox apps, servers;
    TextBlock gameInfo, lastPing, gameSummary;
    ListBox measurements;
    Button watch;
    bool measuring;
    DateTime nextCleanup, sessionStart;
    void Cleanup()
    {
        var now = DateTime.UtcNow;
        if (now < nextCleanup)
            return;
        nextCleanup = now.AddMinutes(10);
        if (games != null && sessionStart != default(DateTime) && now - sessionStart >= TimeSpan.FromHours(48))
        {
            seen.Clear();
            samples.Clear();
            servers.Items.Clear();
            measurements.Items.Clear();
            sessionStart = now;
        }
        try
        {
            DateTime cutoff = now.AddHours(-48);
            DeleteReports(Reports(cutoff));
            if (reportCache.RemoveAll(r => r.Utc <= cutoff) > 0)
            {
                UpdateSuggestions();
                UpdatePlan();
                if (!archive)
                    ShowRecords();
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
    class AppItem
    {
        public string Name; public int Id; public bool Visible;
        public override string ToString()
        {
            return Name + "   ·   " + Id;
        }
    }
    void FillGames()
    {
        var items = new List<AppItem>();
        int self;
        using (var proc = Process.GetCurrentProcess())
            self = proc.Id;
        foreach (Process p in Process.GetProcesses())
            using (p)
            {
                try
                {
                    if (p.Id != self && p.SessionId != 0)
                        items.Add(new AppItem { Id = p.Id, Name = p.ProcessName, Visible = p.MainWindowHandle != IntPtr.Zero });
                }
                catch { }
            }
        apps.ItemsSource = items.OrderByDescending(x => x.Visible).ThenBy(x => x.Name).ToList();
        apps.SelectedIndex = -1;
    }
    void EndMonitor()
    {
        monitor.Stop();
        if (trace != null)
        {
            trace.Dispose();
            trace = null;
            LiveIndicators();
        }
        if (game != null)
        {
            game.Dispose();
            game = null;
        }
        if (games == null)
            return;
        watch.Content = "Начать замеры";
        apps.IsEnabled = true;
        gameInfo.Text = "Замеры остановлены. Результаты остаются до нового замера или закрытия окна.";
    }
    void StartMonitor()
    {
        if (trace != null)
        {
            EndMonitor();
            return;
        }
        if (comparing)
        {
            gameInfo.Text = "Сначала завершите сравнение профилей.";
            return;
        }
        var app = apps.SelectedItem as AppItem;
        if (app == null)
        {
            gameInfo.Text = "Выберите процесс запущенной игры.";
            return;
        }
        if (!AdminPage("game"))
            return;
        try
        {
            game = Process.GetProcessById(app.Id);
            if (game.ProcessName != app.Name || game.HasExited)
                throw new Exception("Обновите список процессов.");
            trace = new GameTrace(app.Id);
            LiveIndicators();
            sessionStart = DateTime.UtcNow;
            seen.Clear();
            samples.Clear();
            servers.Items.Clear();
            measurements.Items.Clear();
            gameSummary.Text = "Ожидаем сетевые события…";
            lastPing.Text = "—";
            gameInfo.Text = "Идёт поиск адресов. Откройте онлайн-матч.";
            apps.IsEnabled = false;
            watch.Content = "Остановить";
            monitor.Start();
        }
        catch (Exception e) { EndMonitor(); gameInfo.Text = e.Message; }
    }
    static object Numbers(List<int> data, string mode = "")
    {
        var good = data.Where(t => t >= 0).OrderBy(t => t).ToArray();
        int n = good.Length;
        string med = n == 0 ? "—" : ((good[n / 2] + good[(n - 1) / 2]) / 2).ToString();
        string high = n == 0 ? "—" : good[(int)Math.Ceiling(n * .95) - 1].ToString();
        return new
        {
            Mode = mode,
            Med = n > 0 ? med + " мс" : med,
            High = n > 0 ? high + " мс" : high,
            Loss = (data.Count - n) + "/" + data.Count
        };
    }
    string GameMode()
    {
        bool ownedRunning = owned != null && !owned.HasExited;
        bool external, tunnel;
        ReadMeasurementMode(ownedRunning, out external, out tunnel);
        string mode = ownedRunning ? EngineName + " · " + Short(running) : external ? "Внешний winws" : "Без Zapret";
        return mode + (tunnel ? " + Happ" : "");
    }
    string ModeTitle(string mode)
    {
        string key = mode.EndsWith(" + Happ") ? mode.Substring(0, mode.Length - 7) : mode;
        return names.Contains(key) ? Short(key) + mode.Substring(key.Length) : mode;
    }
    void DisplaySamples()
    {
        measurements.Items.Clear();
        string prefix = servers.SelectedItem + "|";
        foreach (var pair in samples.Where(p => p.Key.StartsWith(prefix)))
            measurements.Items.Add(Numbers(pair.Value, ModeTitle(pair.Key.Substring(prefix.Length))));
    }
    async Task MeasureGame()
    {
        if (measuring || trace == null)
            return;
        measuring = true;
        var current = trace;
        try
        {
            if (game.HasExited || current.Ended)
            {
                EndMonitor();
                gameInfo.Text = "Игра или сессия мониторинга завершилась.";
                return;
            }
            var active = current.Drain();
            var now = DateTime.UtcNow;
            foreach (var key in seen.Where(k => now - k.Value > TimeSpan.FromSeconds(20)).Select(k => k.Key).ToList())
            {
                seen.Remove(key);
                servers.Items.Remove(key);
            }
            foreach (var pair in active.OrderByDescending(x => x.Value).Take(24))
            {
                if (!seen.ContainsKey(pair.Key))
                    servers.Items.Add(pair.Key);
                seen[pair.Key] = now;
            }
            if (servers.SelectedIndex < 0 && servers.Items.Count > 0)
                servers.SelectedIndex = 0;
            string endpoint = servers.SelectedItem as string;
            if (endpoint == null)
            {
                lastPing.Text = "—";
                gameSummary.Text = "Нет активных адресов";
                gameInfo.Text = "Ждём TCP или UDP выбранного процесса. Локальные адреса прокси не показываются.";
                return;
            }
            string mode = GameMode();
            gameSummary.Text = ModeTitle(mode);
            int count;
            active.TryGetValue(endpoint, out count);
            if (count == 0)
            {
                gameInfo.Text = "Нет новых отправок к этому адресу. Можно выбрать другой.";
                lastPing.Text = "—";
                return;
            }
            gameInfo.Text = "За последний интервал отправок к адресу — " + count + ".  Активных адресов — " + seen.Count;
            int ms = -1;
            try
            {
                using (var probe = new Ping())
                {
                    var reply = await probe.SendPingAsync(IPAddress.Parse(endpoint.Substring(4)), 1200);
                    if (reply.Status == IPStatus.Success)
                        ms = (int)reply.RoundtripTime;
                }
            }
            catch (PingException) { }
            if (trace != current || endpoint != servers.SelectedItem as string || GameMode() != mode || comparing)
                return;
            lastPing.Text = ms < 0 ? "Нет ответа" : ms + " мс";
            string group = endpoint + "|" + mode;
            if (!samples.ContainsKey(group))
            {
                if (samples.Count >= 256)
                    samples.Remove(samples.Keys.First());
                samples[group] = new List<int>();
            }
            var list = samples[group];
            list.Add(ms);
            if (list.Count > 120)
                list.RemoveAt(0);
            DisplaySamples();
        }
        catch (Exception e) { if (trace == current) { EndMonitor(); gameInfo.Text = e.Message; } }
        finally { measuring = false; }
    }
    void Games(bool preview = false)
    {
        if (games != null)
        {
            workspace.Content = gamesBody;
            return;
        }
        games = new Window
        {
            Title = "Zapret  /  Игровые замеры",
            Background = w.Background,
            Foreground = w.Foreground,
            FontSize = 14,
            FontFamily = w.FontFamily,
            Width = 745,
            Height = 590,
            MinWidth = 720,
            MinHeight = 540,
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        };
        Dark(games);
        games.Resources.MergedDictionaries.Add(w.Resources);
        var body = new DockPanel { Margin = new Thickness(24) };
        games.Content = body;
        var top = new StackPanel();
        DockPanel.SetDock(top, Dock.Top);
        body.Children.Add(top);
        top.Children.Add(new TextBlock { Text = "Игровые замеры", FontSize = 22, FontWeight = FontWeights.SemiBold });
        top.Children.Add(new TextBlock { Text = "Выберите процесс игры. В начале списка — приложения с окнами.", Margin = new Thickness(0, 8, 0, 12) });
        var row = new DockPanel();
        top.Children.Add(row);
        watch = new Button { Content = "Начать замеры", Background = Color("#BCA6FF"), Foreground = Color("#201630"), Margin = new Thickness(10, 0, 0, 0) };
        watch.Click += delegate
        {
            StartMonitor();
        };
        DockPanel.SetDock(watch, Dock.Right);
        row.Children.Add(watch);
        var refresh = new Button { Content = "Обновить", Margin = new Thickness(10, 0, 0, 0) };
        refresh.Click += delegate
        {
            if (trace == null)
                FillGames();
            else
                gameInfo.Text = "Сначала остановите замеры.";
        };
        DockPanel.SetDock(refresh, Dock.Right);
        row.Children.Add(refresh);
        apps = new ComboBox { Tag = "Выберите игру", Padding = new Thickness(10, 8, 10, 8), MaxDropDownHeight = 330 };
        row.Children.Add(apps);
        top.Children.Add(new TextBlock { Text = "Адрес подключения   ·   выберите игровой сервер, если он известен", Margin = new Thickness(0, 18, 0, 8) });
        servers = new ComboBox { Tag = "Ожидание подключений", MaxDropDownHeight = 280, Padding = new Thickness(10, 8, 10, 8) };
        top.Children.Add(servers);
        servers.SelectionChanged += delegate
        {
            lastPing.Text = "—";
            DisplaySamples();
        };
        var state = new DockPanel { Margin = new Thickness(0, 16, 0, 6) };
        top.Children.Add(state);
        lastPing = new TextBlock { Text = "—", FontSize = 22, Foreground = Color("#65E1C1") };
        DockPanel.SetDock(lastPing, Dock.Right);
        state.Children.Add(lastPing);
        gameSummary = new TextBlock { Text = "Замеры выключены", FontSize = 19 };
        state.Children.Add(gameSummary);
        gameInfo = new TextBlock { Text = "Смените режим Zapret в главном окне, чтобы сравнить результаты.", TextWrapping = TextWrapping.Wrap, MinHeight = 42 };
        top.Children.Add(gameInfo);
        top.Children.Add(new ContentControl { ContentTemplate = (DataTemplate)w.Resources["gameHead"], Content = "header" });
        var hint = new TextBlock { Text = "Последние 120 проверок ICMP для выбранного адреса. P95 — задержка, которую не превысили 95% ответов. Пропуск ответа не означает потерю пакета в игре. Смена режима может прервать матч.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0), Foreground = Color("#ACADBF") };
        DockPanel.SetDock(hint, Dock.Bottom);
        body.Children.Add(hint);
        measurements = new ListBox { ItemTemplate = (DataTemplate)w.Resources["gameRow"], Background = Color("#1A1B23") };
        body.Children.Add(measurements);
        games.Closed += delegate
        {
            EndMonitor();
            samples.Clear();
            seen.Clear();
            servers.Items.Clear();
            apps.ItemsSource = null;
            games = null;
            gameInfo = lastPing = gameSummary = null;
            measurements = null;
            watch = null;
            apps = servers = null;
        };
        FillGames();
        if (!preview)
        {
            games.Content = null;
            body.Margin = new Thickness(0);
            gamesBody = body;
            workspace.Content = body;
            return;
        }
        apps.ItemsSource = new[] { "Game   ·   1234" };
        apps.SelectedIndex = 0;
        servers.Items.Add("UDP 192.0.2.1");
        servers.SelectedIndex = 0;
        gameSummary.Text = "ALT11";
        lastPing.Text = "40 мс";
        watch.Content = "Остановить";
        measurements.Items.Add(Numbers(new List<int> { 30, 40, 50, 45, 35 }, "ALT11"));
        measurements.Items.Add(Numbers(new List<int> { 30, 40, 50, -1, 42 }, "Без Zapret"));
        games.Content = null;
        body.Resources = games.Resources;
        body.Background = w.Background;
        System.Windows.Documents.TextElement.SetForeground(body, w.Foreground);
        System.Windows.Documents.TextElement.SetFontSize(body, 14);
        body.Measure(new Size(725, 545));
        body.Arrange(new Rect(0, 0, 725, 545));
        body.UpdateLayout();
        var image = new System.Windows.Media.Imaging.RenderTargetBitmap(725, 545, 96, 96, PixelFormats.Pbgra32);
        image.Render(body);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
        using (var f = File.Create("game.png"))
            encoder.Save(f);
        games = null;
    }
}







