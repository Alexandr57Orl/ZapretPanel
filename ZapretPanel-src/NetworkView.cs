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
    class NetworkView
    {
        readonly PanelApp app;
        readonly Window window;
        readonly Grid body = new Grid { Margin = new Thickness(22) };
        readonly DispatcherTimer pulse = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        readonly Stopwatch elapsed = Stopwatch.StartNew();
        readonly List<Sample> points = new List<Sample>(120);
        readonly Plot latency, traffic;
        readonly TextBlock[] fields = new TextBlock[4];
        readonly TextBlock status = new TextBlock { Foreground = Color("#ACAEC3"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly TextBlock errors = new TextBlock { Foreground = Color("#ACAEC3"), Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
        readonly TextBlock rates = new TextBlock { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        readonly Button pause = new Button { Content = "Пауза", Margin = new Thickness(10, 0, 0, 0) };
        NetworkInterface nic;
        IPAddress gateway;
        IPv4InterfaceStatistics before;
        double lastTime;
        bool busy, paused, closed;
        int generation;
        public NetworkView(PanelApp owner, bool preview)
        {
            app = owner;
            window = new Window
            {
                Title = "Zapret  /  Мониторинг сети",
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
            var reset = new Button { Content = "Сбросить" };
            DockPanel.SetDock(reset, Dock.Right);
            row.Children.Add(reset);
            var title = new StackPanel();
            title.Children.Add(new TextBlock { Text = "Мониторинг сети", FontSize = 22, FontWeight = FontWeights.SemiBold });
            title.Children.Add(status);
            row.Children.Add(title);
            body.Children.Add(row);
            var cards = new UniformGrid { Columns = 4, Margin = new Thickness(0, 14, -8, 0) };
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
            latency = new Plot(points, false);
            traffic = new Plot(points, true);
            Graph(2, latency, "Задержка, мс", "1.1.1.1", "Шлюз");
            Graph(3, traffic, "Трафик", "Приём", "Отдача");
            Grid.SetRow(errors, 4);
            body.Children.Add(errors);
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
        void Graph(int row, Plot plot, string heading, string a, string b)
        {
            var panel = new DockPanel();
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
        }
        public void Close()
        {
            window.Close();
        }
        public void Open()
        {
            window.Content = null;
            body.Margin = new Thickness(0);
            app.workspace.Content = body;
            Refresh();
        }
        void Clear()
        {
            points.Clear();
            before = null;
            nic = null;
            foreach (var f in fields)
                f.Text = "—";
            rates.Text = "Трафик";
            errors.Text = "";
            latency.InvalidateVisual();
            traffic.InvalidateVisual();
        }
        void Refresh()
        {
            generation++;
            before = null;
            pulse.Stop();
            if (closed)
                return;
            if (paused || app.page != "network" || app.w.WindowState == WindowState.Minimized || !app.w.IsVisible || app.comparing)
            {
                status.Text = "Сбор приостановлен";
                return;
            }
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
                if (nic == null || before == null || points.Count % 15 == 0)
                {
                    var adapter = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up &&
                     (n.NetworkInterfaceType == NetworkInterfaceType.Ethernet || n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) &&
                     !IsHapp(n))
                     .OrderByDescending(n => n.Name == "Ethernet").FirstOrDefault(n => n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork));
                    if (adapter == null)
                    {
                        status.Text = "Нет активного Ethernet или Wi-Fi со шлюзом IPv4";
                        before = null;
                        return;
                    }
                    var gw = adapter.GetIPProperties().GatewayAddresses.First(g => g.Address.AddressFamily == AddressFamily.InterNetwork).Address;
                    if (nic != null && (nic.Id != adapter.Id || !gw.Equals(gateway)))
                        Clear();
                    nic = adapter;
                    gateway = gw;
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
            catch (Exception e) { if (!closed) { status.Text = e.Message; before = null; } }
            finally { busy = false; }
        }
        void Push(Sample p)
        {
            if (points.Count == 120)
                points.RemoveAt(0);
            points.Add(p);
        }
        void Render(string adapter, string mode)
        {
            var p = points.Last();
            status.Text = adapter + "   /   " + mode + "    ·    " + points.Count + " из 120 замеров    ·    каждые 2 с";
            fields[0].Text = DelayText(p.Internet);
            fields[1].Text = DelayText(p.Local);
            double jitter = Jitter(points);
            fields[2].Text = jitter < 0 ? "—" : jitter.ToString("0.#") + " мс";
            int missed = points.Count(s => s.Internet < 0);
            fields[3].Text = ((double)missed / points.Count).ToString("P1") + "  ·  " + missed;
            rates.Text = "↓  " + Speed(p.Rx) + "      ↑  " + Speed(p.Tx);
            errors.Text = "Ошибки адаптера — " + points.Sum(s => s.Errors) + "    ·    Отброшено — " + points.Sum(s => s.Drops) + "    ·    Жёлтая линия — смена режима или пауза\nICMP не измеряет потери в игре. Туннель может сам отвечать на ping.";
            latency.InvalidateVisual();
            traffic.InvalidateVisual();
        }
        public void Test()
        {
            if (Jitter(new List<Sample> { new Sample { Internet = 10 }, new Sample { Internet = 15 } }) != 5)
                throw new Exception("Jitter");
            for (int i = 0; i < 140; i++)
                Push(new Sample { Seconds = i * 2, Mode = i < 78 ? "A" : "B", Rx = 22 + 17 * Math.Sin(i * .21), Tx = 5 + 3 * Math.Cos(i * .6), Internet = i == 84 ? -1 : 30 + i % 7 + (i == 104 ? 43 : 0), Local = 1 });
            if (points.Count != 120 || points[0].Seconds != 40)
                throw new Exception("History overflow");
            Render("Тест", "Демо");
            window.Content = null;
            body.Resources = window.Resources;
            body.Background = window.Background;
            System.Windows.Documents.TextElement.SetForeground(body, window.Foreground);
            System.Windows.Documents.TextElement.SetFontSize(body, 14);
            body.Measure(new Size(795, 630));
            body.Arrange(new Rect(0, 0, 795, 630));
            body.UpdateLayout();
            var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(795, 630, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(body);
            var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
            using (var f = System.IO.File.Create("monitor.png"))
                enc.Save(f);
            Clear();
            Console.WriteLine("Graph and 120 sample limit OK");
        }
    }
}



