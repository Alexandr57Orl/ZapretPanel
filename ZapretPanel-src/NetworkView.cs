using System;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using System.Threading.Tasks;

partial class PanelApp
{
    NetworkView networkView;
    void OpenNetwork()
    {
        if (networkView != null)
        {
            networkView.Open();
            return;
        }
        networkView = new NetworkView(this, false);
        networkView.Open();
    }
    class Sample
    {
        public double Rx, Tx, Seconds; public DateTime At;
        public int Local, Internet;
        public long Errors, Drops;
        public string Mode;
    }
    static string DelayText(int value)
    {
        return value < 0 ? "—" : value + " мс";
    }
    static string Speed(double v)
    {
        return v < 0 ? "—" : v.ToString("0.##") + " Мбит/с";
    }
    static double Jitter(List<Sample> data)
    {
        int delta = 0, n = 0;
        for (int i = 1; i < data.Count; i++)
        {
            var a = data[i - 1];
            var b = data[i];
            if (a.Internet < 0 || b.Internet < 0 || a.Mode != b.Mode || b.Seconds - a.Seconds > 5)
                continue;
            delta += Math.Abs(a.Internet - b.Internet);
            n++;
        }
        return n == 0 ? -1 : (double)delta / n;
    }
    class Plot : FrameworkElement
    {
        readonly List<Sample> data;
        readonly bool traffic;
        readonly Pen lineA, lineB, axis, marker;
        static Pen Stroke(string hex, double width)
        {
            return new Pen(Color(hex), width);
        }
        public Plot(List<Sample> values, bool speed)
        {
            data = values;
            traffic = speed;
            lineA = Stroke(speed ? "#BAA0FF" : "#69E6BE", 2);
            lineB = Stroke(speed ? "#69C5FF" : "#BBA5FF", 1.7);
            marker = Stroke("#EFB55F", 1.2);
            axis = Stroke("#333542", 1);
            ClipToBounds = true;
            MouseMove += (sender, e) =>
            {
                if (data.Count == 0 || ActualWidth < 80)
                    return;
                int length = Math.Max(15, data.Count);
                int index = (int)Math.Round((e.GetPosition(this).X - 3) * (length - 1) / (ActualWidth - 66)) - length + data.Count;
                if (index < 0 || index >= data.Count)
                {
                    ToolTip = null;
                    return;
                }
                var sample = data[index];
                ToolTip = sample.At.ToString("HH:mm:ss") + "   ·   " + sample.Mode + "\n" +
                 (traffic ? "Приём  " + Speed(sample.Rx) + "    Отдача  " + Speed(sample.Tx) :
                 "1.1.1.1   " + DelayText(sample.Internet) + "    Шлюз  " + DelayText(sample.Local));
            };
        }
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            double h = ActualHeight - 10, w = ActualWidth - 6;
            if (h <= 0 || w <= 0)
                return;
            double high = traffic ? 1 : 10;
            foreach (var p in data)
                high = Math.Max(high, traffic ? Math.Max(p.Rx, p.Tx) : Math.Max(p.Local, p.Internet));
            high = Math.Ceiling(high / (traffic ? 1 : 10)) * (traffic ? 1 : 10);
            for (int i = 0; i < 4; i++)
            {
                double y = 5 + h * i / 3;
                dc.DrawLine(axis, new Point(0, y), new Point(w - 53, y));
                var label = new FormattedText((high * (3 - i) / 3).ToString("0.#"), System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 11, Color("#A5A6BB"), VisualTreeHelper.GetDpi(this).PixelsPerDip);
                dc.DrawText(label, new Point(w - 47, y - 7));
            }
            for (int series = 0; series < 2; series++)
            {
                Point? last = null;
                var pen = series == 0 ? lineA : lineB;
                for (int i = 0; i < data.Count; i++)
                {
                    var p = data[i];
                    double x = 3 + (w - 60) * (Math.Max(15, data.Count) - data.Count + i) / (Math.Max(15, data.Count) - 1);
                    if (i > 0 && (p.Mode != data[i - 1].Mode || p.Seconds - data[i - 1].Seconds > 5))
                    {
                        if (series == 0)
                            dc.DrawLine(marker, new Point(x, 3), new Point(x, h + 6));
                        last = null;
                    }
                    double value = traffic ? (series == 0 ? p.Rx : p.Tx) : (series == 0 ? p.Internet : p.Local);
                    if (value < 0)
                    {
                        last = null;
                        if (!traffic && series == 0)
                            dc.DrawEllipse(Color("#FF8896"), null, new Point(x, h + 5), 2.6, 2.6);
                        continue;
                    }
                    var current = new Point(x, 5 + h - value * h / high);
                    if (last.HasValue)
                        dc.DrawLine(pen, last.Value, current);
                    if (!last.HasValue || i == data.Count - 1)
                        dc.DrawEllipse(pen.Brush, null, current, 2.5, 2.5);
                    last = current;
                }
            }
        }
    }
    partial class NetworkView
    {
        readonly PanelApp app;
        readonly Window window;
        readonly Grid body = new Grid { Margin = new Thickness(22) };
        readonly DispatcherTimer pulse = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        readonly Stopwatch elapsed = Stopwatch.StartNew();
        readonly List<Sample> points = new List<Sample>(120);
        readonly Plot latency, traffic;
        readonly Button overviewTab = UiButton("Обзор"), detailsTab = UiButton("Подробно");
        readonly TextBlock verdict = UiText("", 20), advice = UiText("", 14, "#F6F6FC"), local = UiText("");
        readonly TextBlock[] metrics = new TextBlock[3];
        readonly Border overview, delayGraph, trafficGraph;
        readonly Button reset = UiButton("Сбросить");
        readonly UniformGrid cards;
        readonly TextBlock activity = UiText("Активность сети", 16, "#F6F6FC");
        int recentCount;
        readonly TextBlock[] fields = new TextBlock[4];
        readonly TextBlock status = new TextBlock { Foreground = Color("#ACAEC3"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly TextBlock errors = new TextBlock { Foreground = Color("#ACAEC3"), Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
        readonly TextBlock rates = new TextBlock { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        readonly Button pause = new Button { Content = "Пауза", Margin = new Thickness(10, 0, 0, 0) };
        NetworkInterface nic;
        IPAddress gateway;
        IPv4InterfaceStatistics before;
        double lastTime, nextAdapterCheck;
        bool busy, paused, closed;
        int generation;
        public NetworkView(PanelApp owner, bool preview)
        {
            app = owner;
            window = new Window
            {
                Title = "Zapret  /  Состояние сети",
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Width = 820,
                Height = 690,
                MinWidth = 745,
                MinHeight = 590,
                Background = app.w.Background,
                Foreground = app.w.Foreground,
                FontFamily = app.w.FontFamily,
                FontSize = 14
            };
            Dark(window);
            window.Resources.MergedDictionaries.Add(app.w.Resources);
            window.Content = body;
            foreach (int size in new[] { 0, 0, 1, 1, 0 })
                body.RowDefinitions.Add(new RowDefinition { Height = size == 0 ? GridLength.Auto : new GridLength(1, GridUnitType.Star) });
            var row = new DockPanel();
            DockPanel.SetDock(pause, Dock.Right);
            row.Children.Add(pause);
            pause.ToolTip = "Приостановить или продолжить наблюдение за сетью";
            reset.ToolTip = "Очистить графики и начать оценку связи заново";
            reset.Margin = new Thickness(0);
            DockPanel.SetDock(reset, Dock.Right);
            row.Children.Add(reset);
            var tabs = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            tabs.Children.Add(overviewTab);
            tabs.Children.Add(detailsTab);
            DockPanel.SetDock(tabs, Dock.Right);
            row.Children.Add(tabs);
            var title = new StackPanel();
            title.Children.Add(new TextBlock { Text = "Состояние сети", FontSize = 22, FontWeight = FontWeights.SemiBold });
            title.Children.Add(status);
            row.Children.Add(title);
            body.Children.Add(row);
            overview = BuildOverview();
            Grid.SetRow(overview, 1);
            body.Children.Add(overview);
            cards = new UniformGrid { Columns = 4, Margin = new Thickness(0, 14, -8, 0) };
            Grid.SetRow(cards, 1);
            body.Children.Add(cards);
            string[] captions = { "1.1.1.1", "Шлюз", "Джиттер", "Без ответа" };
            for (int i = 0; i < 4; i++)
            {
                var items = new StackPanel();
                items.Children.Add(new TextBlock { Text = captions[i], Foreground = Color("#B4B5CB") });
                fields[i] = new TextBlock
                {
                    Text = "—",
                    FontSize = 19,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(0, 4, 0, 0),
                    Foreground = Color(i == 0 ? "#69E6BE" : i == 1 ? "#BBA5FF" : "#F5F5FF")
                };
                items.Children.Add(fields[i]);
                cards.Children.Add(new Border { Style = (Style)app.w.Resources["card"], Child = items, Padding = new Thickness(15, 11, 15, 11), Margin = new Thickness(0, 0, 8, 0) });
            }
            fields[2].ToolTip = "Средняя разница между соседними ответами 1.1.1.1 в одном режиме";
            fields[3].ToolTip = "Доля проверок 1.1.1.1 без ответа за показанный период";
            rates.ToolTip = "Текущий обмен данными через выбранный адаптер. Максимальная скорость тарифа здесь не измеряется.";
            latency = new Plot(points, false);
            traffic = new Plot(points, true);
            delayGraph = Graph(2, latency, "Задержка, мс", "1.1.1.1", "Шлюз");
            trafficGraph = Graph(3, traffic, "Трафик", "Приём", "Отдача");
            BuildSpeedPage();
            Grid.SetRow(errors, 4);
            body.Children.Add(errors);
            overviewTab.Click += delegate
            {
                SelectDetails(false);
            };
            detailsTab.Click += delegate
            {
                SelectDetails(true);
            };
            SelectDetails(false);
            Clear();
            pause.Click += delegate
            {
                paused = !paused;
                pause.Content = paused ? "Продолжить" : "Пауза";
                Refresh();
            };
            reset.Click += delegate
            {
                Clear();
                Refresh();
            };
            if (preview)
                return;
            pulse.Tick += delegate
            {
                Tick();
            };
            window.StateChanged += delegate
            {
                Refresh();
            };
            window.Closed += delegate
            {
                closed = true;
                Refresh();
                app.networkView = null;
            };
        }
        Border BuildOverview()
        {
            var panel = new StackPanel();
            var top = new DockPanel();
            var diagnose = UiButton("Открыть диагностику");
            diagnose.Margin = new Thickness(12, 0, 0, 0);
            diagnose.Click += delegate
            {
                app.Navigate("health");
            };
            DockPanel.SetDock(diagnose, Dock.Right);
            top.Children.Add(diagnose);
            verdict.FontWeight = FontWeights.SemiBold;
            top.Children.Add(verdict);
            panel.Children.Add(top);
            advice.Margin = new Thickness(0, 5, 0, 4);
            panel.Children.Add(advice);
            panel.Children.Add(local);
            var strip = new UniformGrid { Columns = 3, Margin = new Thickness(0, 15, 0, 0) };
            string[] names = { "Задержка", "Колебания задержки", "Ответов получено" };
            for (int i = 0; i < metrics.Length; i++)
            {
                var cell = new StackPanel();
                cell.Children.Add(UiText(names[i]));
                metrics[i] = UiText("—", 18, "#F6F6FC");
                metrics[i].FontWeight = FontWeights.SemiBold;
                cell.Children.Add(metrics[i]);
                strip.Children.Add(cell);
            }
            metrics[0].ToolTip = "Обычное время ответа проверочного сервера. Чем меньше, тем лучше.";
            metrics[1].ToolTip = "Насколько меняется время ответа от проверки к проверке.";
            metrics[2].ToolTip = "Сколько раз ответил проверочный сервер. Учитываем до 10 последних проверок в этом режиме.";
            panel.Children.Add(strip);
            return new Border { Style = (Style)app.w.Resources["card"], Child = panel, Margin = new Thickness(0, 12, 0, 0) };
        }
        void SelectDetails(bool detailed)
        {
            if (detailed)
            {
                CancelSpeed();
                ShowSpeedHistory(false);
            }
            overview.Visibility = speedPage.Visibility = detailed ? Visibility.Collapsed : Visibility.Visible;
            cards.Visibility = delayGraph.Visibility = trafficGraph.Visibility = errors.Visibility = detailed ? Visibility.Visible : Visibility.Collapsed;
            body.RowDefinitions[2].Height = detailed ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
            overviewTab.Background = Color(detailed ? "#2C2E3A" : "#44375F");
            detailsTab.Background = Color(detailed ? "#44375F" : "#2C2E3A");
            if (detailed && points.Count != 0)
                RenderDetails();
        }
        Border Graph(int row, Plot plot, string heading, string a, string b)
        {
            var panel = new DockPanel();
            if (row == 3)
            {
                activity.FontWeight = FontWeights.SemiBold;
                activity.Margin = new Thickness(0, 0, 0, 6);
                DockPanel.SetDock(activity, Dock.Top);
                panel.Children.Add(activity);
            }
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            foreach (var line in new[] { b, a })
            {
                var t = new TextBlock
                {
                    Text = "●  " + line,
                    Margin = new Thickness(16, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = Color(row == 2 ? (line == a ? "#69E6BE" : "#BBA5FF") : (line == a ? "#BAA0FF" : "#69C5FF"))
                };
                DockPanel.SetDock(t, Dock.Right);
                top.Children.Add(t);
            }
            top.Children.Add(row == 3 ? rates : new TextBlock { Text = heading, FontSize = 16, FontWeight = FontWeights.SemiBold });
            DockPanel.SetDock(top, Dock.Top);
            panel.Children.Add(top);
            panel.Children.Add(plot);
            var box = new Border { Style = (Style)app.w.Resources["card"], Child = panel, Margin = new Thickness(0, 12, 0, 0) };
            Grid.SetRow(box, row);
            body.Children.Add(box);
            return box;
        }
        public void Close()
        {
            CancelSpeed();
            window.Close();
        }
        public void Open()
        {
            window.Content = null;
            body.Margin = new Thickness(0);
            app.workspace.Content = body;
            Refresh();
        }
        void Clear(string reason = null)
        {
            points.Clear();
            activity.Text = "Активность сети";
            recentCount = 0;
            status.Text = reason == null ? "Ожидаем первые ответы…" : "Замеры недоступны";
            verdict.Text = reason == null ? "Проверяем связь…" : "Нет данных о сети";
            verdict.Foreground = Color("#B5B6CE");
            advice.Text = reason ?? "Для оценки нужны три проверки. Интервал между ними — две секунды.";
            local.Text = "";
            foreach (var metric in metrics)
                metric.Text = "—";
            before = null;
            nic = null;
            foreach (var f in fields)
                f.Text = "—";
            rates.Text = "↓  —      ↑  —";
            errors.Text = "";
            latency.InvalidateVisual();
            traffic.InvalidateVisual();
        }
        void Refresh()
        {
            generation++;
            before = null;
            pulse.Stop();
            if (!CanRunSpeed())
                CancelSpeed();
            if (closed)
                return;
            if (paused || app.page != "network" || app.w.WindowState == WindowState.Minimized || !app.w.IsVisible || app.comparing)
            {
                status.Text = "Сбор приостановлен";
                verdict.Text = "Замеры приостановлены";
                verdict.Foreground = Color("#B5B6CE");
                advice.Text = points.Count == 0 ? "Пока нет результатов." : "На экране сохранены последние результаты.";
                local.Text = "";
                return;
            }
            recentCount = 0;
            status.Text = "Обновляем данные…";
            verdict.Text = "Проверяем связь…";
            verdict.Foreground = Color("#B5B6CE");
            advice.Text = "Ждём нового замера.";
            local.Text = "";
            pulse.Start();
            Tick();
        }
        public void Resume()
        {
            Refresh();
        }
        public static async Task<int> PingTarget(IPAddress address)
        {
            try
            {
                using (var ping = new Ping())
                {
                    var result = await ping.SendPingAsync(address, 1150);
                    return result.Status == IPStatus.Success ? (int)result.RoundtripTime : -1;
                }
            }
            catch (PingException) { return -1; }
            catch (System.Net.Sockets.SocketException) { return -1; }
        }
        async void Tick()
        {
            if (busy || closed || !pulse.IsEnabled)
                return;
            busy = true;
            int version = generation;
            try
            {
                // The history stops growing at 120 points. Schedule by elapsed
                // time so a full history doesn't force an adapter scan every tick.
                if (nic == null || before == null || elapsed.Elapsed.TotalSeconds >= nextAdapterCheck)
                {
                    var adapter = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up &&
                     (n.NetworkInterfaceType == NetworkInterfaceType.Ethernet || n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) &&
                     !IsHapp(n))
                     .OrderByDescending(n => n.Name == "Ethernet").FirstOrDefault(n => n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork));
                    if (adapter == null)
                    {
                        Clear("Не нашли подключение со шлюзом IPv4. Проверьте Wi-Fi или сетевой кабель.");
                        return;
                    }
                    var gw = adapter.GetIPProperties().GatewayAddresses.First(g => g.Address.AddressFamily == AddressFamily.InterNetwork).Address;
                    if (nic != null && (nic.Id != adapter.Id || !gw.Equals(gateway)))
                        Clear();
                    nic = adapter;
                    gateway = gw;
                    nextAdapterCheck = elapsed.Elapsed.TotalSeconds + 30;
                }
                var now = elapsed.Elapsed.TotalSeconds;
                var stats = nic.GetIPv4Statistics();
                var dt = now - lastTime;
                var p = new Sample { At = DateTime.Now, Seconds = now, Rx = -1, Tx = -1, Mode = app.GameMode() };
                if (before != null && dt > 0 && dt < 5)
                {
                    p.Rx = Math.Max(0, stats.BytesReceived - before.BytesReceived) * 8e-6 / dt;
                    p.Tx = Math.Max(0, stats.BytesSent - before.BytesSent) * 8e-6 / dt;
                    p.Errors = Math.Max(0, stats.IncomingPacketsWithErrors + stats.OutgoingPacketsWithErrors - before.IncomingPacketsWithErrors - before.OutgoingPacketsWithErrors);
                    p.Drops = Math.Max(0, stats.IncomingPacketsDiscarded + stats.OutgoingPacketsDiscarded - before.IncomingPacketsDiscarded - before.OutgoingPacketsDiscarded);
                }
                before = stats;
                lastTime = now;
                var times = await Task.WhenAll(PingTarget(gateway), PingTarget(IPAddress.Parse("1.1.1.1")));
                if (generation != version || app.switching || app.comparing || p.Mode != app.GameMode())
                    return;
                p.Local = times[0];
                p.Internet = times[1];
                Push(p);
                Render(nic.Name, app.ModeTitle(p.Mode));
            }
            catch (Exception e)
            {
                if (!closed && version == generation)
                {
                    Clear("Не удалось прочитать данные подключения. Повторим проверку через две секунды.");
                    errors.Text = e.Message;
                }
            }
            finally { busy = false; }
        }
        void Push(Sample p)
        {
            if (points.Count == 0 || p.Mode != points.Last().Mode || p.Seconds - points.Last().Seconds > 5)
                recentCount = 0;
            recentCount = Math.Min(QualityWindow, recentCount + 1);
            if (points.Count == 120)
                points.RemoveAt(0);
            points.Add(p);
        }
        void RenderOverview()
        {
            var recent = points.GetRange(points.Count - recentCount, recentCount);
            var q = new ConnectionQuality(recent);
            int replies = recent.Count(s => s.Internet >= 0);
            metrics[0].Text = q.NoReply ? "—" : DelayText(q.Delay);
            metrics[1].Text = q.NoReply || q.Variation < 0 ? "—" :
                q.Variation >= 30 ? "Большие" : q.Variation >= 10 ? "Умеренные" : "Небольшие";
            metrics[2].Text = replies + " из " + recent.Count;
            verdict.Text = q.Title;
            verdict.Foreground = Color(q.Tint);
            advice.Text = q.Hint;
            local.Text = "";
            if (recent.Count < 3)
                return;

            var gatewayReplies = recent.Where(s => s.Local >= 0).ToArray();
            bool slow = gatewayReplies.Length >= 3 && gatewayReplies.Count(s => s.Local >= 30) * 2 > gatewayReplies.Length;
            if (gatewayReplies.Length == 0)
                local.Text = "Роутер не ответил на проверки. Он может их блокировать.";
            else if (slow)
                local.Text = "Роутер отвечает медленно. Проверьте сигнал Wi-Fi или подключение кабеля.";
            else if (gatewayReplies.Length < recent.Count)
                local.Text = "Роутер ответил только на часть проверок.";
            else
                local.Text = "Роутер ответил на все проверки.";

            if (q.NoReply)
                advice.Text = "Сервер проверки не отвечает. Сайты могут работать. Проверьте сервисы на главной.";
            else if (q.Missed > 0)
                advice.Text = "Часть проверок осталась без ответа. Если связь прерывается, откройте диагностику.";
            else if (q.Delay >= 100 && !slow && gatewayReplies.Length == recent.Count)
                advice.Text = "Долгий отклик в интернете. Приостановите загрузки и проверьте связь снова.";
        }
        void Render(string adapter, string mode)
        {
            RenderOverview();
            status.Text = adapter + "   /   " + mode + "    ·    каждые 2 с";
            if (delayGraph.Visibility == Visibility.Visible)
                RenderDetails();
        }
        void RenderDetails()
        {
            var p = points.Last();
            activity.Text = "Активность сети   ·   " + points[0].At.ToString("HH:mm:ss") + " — " + p.At.ToString("HH:mm:ss");
            fields[0].Text = DelayText(p.Internet);
            fields[1].Text = DelayText(p.Local);
            double jitter = Jitter(points);
            fields[2].Text = jitter < 0 ? "—" : jitter.ToString("0.#") + " мс";
            int missed = points.Count(s => s.Internet < 0);
            fields[3].Text = ((double)missed / points.Count).ToString("P1") + "  ·  " + missed;
            rates.Text = "↓  " + Speed(p.Rx) + "      ↑  " + Speed(p.Tx);
            errors.Text = points.Count + " из 120 замеров    ·    Ошибки адаптера — " + points.Sum(s => s.Errors) + "    ·    Отброшено — " + points.Sum(s => s.Drops) + "\nЖёлтая линия — смена режима или пауза. ICMP не измеряет потери в игре. Туннель может сам отвечать на ping.";
            latency.InvalidateVisual();
            traffic.InvalidateVisual();
        }
        public void Test()
        {
            if (Jitter(new List<Sample> { new Sample { Internet = 10 }, new Sample { Internet = 15 } }) != 5)
                throw new Exception("Jitter");
            for (int i = 0; i < 140; i++)
                Push(new Sample { At = DateTime.Today.AddHours(14).AddSeconds(i * 2), Seconds = i * 2, Mode = i < 78 ? "A" : "B", Rx = 22 + 17 * Math.Sin(i * .21), Tx = 5 + 3 * Math.Cos(i * .6), Internet = i == 84 ? -1 : 30 + i % 7 + (i == 104 ? 43 : 0), Local = 1 });
            if (points.Count != 120 || points[0].Seconds != 40)
                throw new Exception("History overflow");
            Render("Тест", "Демо");
            window.Content = null;
            body.Resources = window.Resources;
            body.Background = window.Background;
            System.Windows.Documents.TextElement.SetForeground(body, window.Foreground);
            System.Windows.Documents.TextElement.SetFontSize(body, 14);
            body.Margin = new Thickness(0);
            if (verdict.Text != "Отличное соединение" || metrics[2].Text != "10 из 10")
                throw new Exception("Overview quality window");
            SavePreview("monitor.png");
            TestSpeedPage();
            detailsTab.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (speedPage.Visibility != Visibility.Collapsed || trafficGraph.Visibility != Visibility.Visible || overview.Visibility != Visibility.Collapsed || delayGraph.Visibility != Visibility.Visible || points.Count != 120 || fields[0].Text != DelayText(points.Last().Internet))
                throw new Exception("Details lost history");
            SavePreview("monitor-details.png");
            overviewTab.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Push(new Sample { Seconds = 280, Mode = "C", Internet = 30 });
            RenderOverview();
            if (recentCount != 1 || verdict.Text != "Качество связи")
                throw new Exception("Mode changed");
            for (int i = 1; i <= 3; i++)
                Push(new Sample { Seconds = 280 + i * 2, Mode = "C", Internet = -1, Local = -1 });
            RenderOverview();
            if (verdict.Text != "Нет данных" || metrics[0].Text != "—")
                throw new Exception("Missing replies");
            for (int i = 0; i < 3; i++)
                Push(new Sample { Seconds = 300 + i * 2, Mode = "C", Internet = 120, Local = -1 });
            RenderOverview();
            if (recentCount != 3 || !local.Text.Contains("не ответил") || metrics[0].Text != "120 мс")
                throw new Exception("Missing gateway or gap");
            foreach (var sample in points.Skip(points.Count - 3))
                sample.Local = 60;
            RenderOverview();
            if (!local.Text.Contains("медленно"))
                throw new Exception("Slow gateway");
            Clear();
            if (metrics[2].Text != "—" || recentCount != 0 || local.Text != "")
                throw new Exception("Stale overview");
            Console.WriteLine("Network overview, details, gaps, gateway, reset and 120 sample limit OK");
        }
        void SavePreview(string file)
        {
            const int width = 720, height = 550;
            body.Measure(new Size(width, height));
            body.Arrange(new Rect(0, 0, width, height));
            body.UpdateLayout();
            if ((trafficGraph.Visibility == Visibility.Visible && traffic.ActualHeight < 60) ||
                (delayGraph.Visibility == Visibility.Visible && latency.ActualHeight < 60))
                throw new Exception("Network charts do not fit");
            var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(body);
            var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
            using (var f = System.IO.File.Create(file))
                enc.Save(f);
        }
    }
}
