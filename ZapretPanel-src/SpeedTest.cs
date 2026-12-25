using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

partial class PanelApp
{
    // One HTTPS stream per direction. Count only complete, acknowledged transfers.
    class SpeedTest
    {
        const string Server = "https://speed.cloudflare.com";
        const int DownloadBytes = 10000000, UploadBytes = 1000000;
        public class Result
        {
            public string When, Mode;
            public double Down, Up;
            public int Idle, Loaded, Jitter;
        }
        public volatile string Phase = "Соединяемся…";
        public volatile float Live;
        readonly CancellationToken cancel;
        readonly string group = Guid.NewGuid().ToString();
        public SpeedTest(CancellationToken token)
        {
            cancel = token;
        }

        static double Rate(int bytes, double seconds)
        {
            return bytes * 8e-6 / Math.Max(0.001, seconds);
        }

        double Transfer(int bytes, bool upload)
        {
            cancel.ThrowIfCancellationRequested();
            bool probe = bytes == 0;
            string url = upload ? "/__up" : "/__down?bytes=" + bytes;
            var request = (HttpWebRequest)WebRequest.Create(Server + url);
            request.UserAgent = "ZapretPanel/2.1";
            request.ConnectionGroupName = group + (probe ? "-timing" : "");
            request.AllowAutoRedirect = false;
            request.Timeout = request.ReadWriteTimeout = 20000;
            request.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            var buffer = new byte[65536];
            using (cancel.Register(request.Abort))
            {
                var timer = Stopwatch.StartNew();
                if (upload)
                {
                    request.Method = "POST";
                    request.ContentType = "application/octet-stream";
                    request.ContentLength = bytes;
                    request.AllowWriteStreamBuffering = false;
                    using (var stream = request.GetRequestStream())
                    {
                        for (int sent = 0; sent < bytes;)
                        {
                            int count = Math.Min(bytes - sent, buffer.Length);
                            stream.Write(buffer, 0, count);
                            sent += count;
                            Live = (float)Rate(sent, timer.Elapsed.TotalSeconds);
                        }
                    }
                }
                using (var response = (HttpWebResponse)request.GetResponse())
                {
                    if (response.StatusCode != HttpStatusCode.OK || (response.ContentType ?? "").StartsWith("text/html", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException();
                    using (var stream = response.GetResponseStream())
                    {
                        int received = 0, count;
                        while ((count = stream.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            received += count;
                            if (received > (upload ? 65536 : bytes))
                                throw new InvalidDataException();
                            if (!upload && !probe)
                                Live = (float)Rate(received, timer.Elapsed.TotalSeconds);
                        }
                        if (!upload && received != bytes)
                            throw new InvalidDataException();
                    }
                }
                return probe ? timer.Elapsed.TotalMilliseconds : Rate(bytes, timer.Elapsed.TotalSeconds);
            }
        }

        static int Median(List<double> values)
        {
            if (values.Count == 0)
                return -1;
            values.Sort();
            return (int)Math.Round((values[(values.Count - 1) / 2] + values[values.Count / 2]) / 2);
        }

        async Task<double> Measure(bool upload, List<double> samples)
        {
            Live = 0;
            Phase = upload ? "Отправка" : "Скачивание";
            var transfer = Task.Run(() => Transfer(upload ? UploadBytes : DownloadBytes, upload));
            // Discard timing requests which finish after the transfer.
            for (int i = 0; i < 10 && !transfer.IsCompleted; i++)
            {
                await Task.WhenAny(transfer, Task.Delay(150)).ConfigureAwait(false);
                if (transfer.IsCompleted || cancel.IsCancellationRequested)
                    break;
                try
                {
                    double time = Transfer(0, false);
                    if (!transfer.IsCompleted)
                        samples.Add(time);
                }
                catch (WebException error)
                {
                    if (error.Response != null)
                        error.Response.Close();
                    break;
                }
                catch (IOException) { break; }
            }
            return await transfer.ConfigureAwait(false);
        }

        public async Task<Result> Run()
        {
            try
            {
                Transfer(0, false);
                Phase = "Задержка";
                var idle = new List<double>();
                var loaded = new List<double>();
                for (int i = 0; i < 5; i++)
                    idle.Add(Transfer(0, false));
                double jitter = 0;
                for (int i = 1; i < idle.Count; i++)
                    jitter += Math.Abs(idle[i] - idle[i - 1]);
                var result = new Result { Idle = Median(idle), Jitter = (int)Math.Round(jitter / (idle.Count - 1)) };
                result.Down = await Measure(false, loaded).ConfigureAwait(false);
                result.Up = await Measure(true, loaded).ConfigureAwait(false);
                result.Loaded = Median(loaded);
                cancel.ThrowIfCancellationRequested();
                return result;
            }
            finally
            {
                var point = ServicePointManager.FindServicePoint(new Uri(Server), WebRequest.DefaultWebProxy);
                point.CloseConnectionGroup(group);
                point.CloseConnectionGroup(group + "-timing");
            }
        }
        public static void CheckCalculations()
        {
            if (Math.Abs(Rate(1000000, 2) - 4) > .001 || Median(new List<double> { 21, 100, 19, 17 }) != 20 ||
                Median(new List<double>()) != -1)
                throw new Exception("Speed calculations");
            var stopped = new SpeedTest(new CancellationToken(true));
            try
            {
                stopped.Transfer(0, false);
            }
            catch (OperationCanceledException) { return; }
            throw new Exception("Cancelled measurement started");
        }
    }

    partial class NetworkView
    {
        readonly Button historyButton = UiButton("История замеров"), startSpeed = UiButton("Проверить скорость");
        readonly Grid speedMain = new Grid();
        readonly DockPanel speedHistory = new DockPanel();
        readonly Grid speedPage = new Grid { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 12, 0, 0) };
        readonly TextBlock speedNote = UiText("Для точного замера приостановите загрузки и закройте видео.", 14, "#F6F6FC");
        readonly TextBlock phase = UiText("Мбит/с");
        readonly TextBlock reading = UiText("—", 34, "#79EBC8");
        readonly TextBlock[] speedValues = new TextBlock[5];
        readonly StackPanel historyRows = new StackPanel();
        readonly List<SpeedTest.Result> history = new List<SpeedTest.Result>();
        readonly Gauge dial = new Gauge { Width = 216, Height = 146 };
        CancellationTokenSource activeTest;
        bool historyLoaded;
        string HistoryFile
        {
            get
            {
                return app.AiPath("speed-history.json");
            }
        }

        class Gauge : FrameworkElement
        {
            double value;
            public void Set(double speed)
            {
                value = speed;
                InvalidateVisual();
            }
            static Point Position(double fraction)
            {
                double angle = (160 + fraction * 220) * Math.PI / 180;
                return new Point(108 + 97 * Math.Cos(angle), 106 + 97 * Math.Sin(angle));
            }
            protected override void OnRender(DrawingContext dc)
            {
                double fill = Math.Min(1, Math.Log10(1 + value) / 3);
                for (int i = 0; i < 55; i++)
                {
                    Brush brush = i >= fill * 55 ? Color("#343541") : Color(i < 32 ? "#79EBC8" : "#BCA6FF");
                    dc.DrawLine(new Pen(brush, 8), Position(i / 55.0), Position((i + .76) / 55.0));
                }
            }
        }

        Border SpeedCard(UIElement child)
        {
            return new Border { Style = (Style)app.w.Resources["card"], Child = child, Padding = new Thickness(16, 12, 16, 12) };
        }

        void BuildSpeedPage()
        {
            Grid.SetRow(speedPage, 3);
            body.Children.Add(speedPage);
            var main = speedMain;
            main.VerticalAlignment = VerticalAlignment.Center;
            main.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
            main.ColumnDefinitions.Add(new ColumnDefinition());
            var left = new StackPanel();
            var meter = new Grid();
            meter.Children.Add(dial);
            reading.HorizontalAlignment = phase.HorizontalAlignment = HorizontalAlignment.Center;
            reading.FontWeight = FontWeights.SemiBold;
            reading.Margin = new Thickness(0, 9, 0, 0);
            phase.Margin = new Thickness(0, 95, 0, 0);
            meter.Children.Add(reading);
            meter.Children.Add(phase);
            left.Children.Add(meter);
            startSpeed.Margin = new Thickness(10, 4, 10, 0);
            startSpeed.Background = Color("#44375F");
            startSpeed.Click += delegate
            {
                if (activeTest != null)
                    CancelSpeed();
                else
                    RunSpeed();
            };
            left.Children.Add(startSpeed);
            main.Children.Add(left);
            var right = new StackPanel { Margin = new Thickness(18, 0, 0, 0) };
            Grid.SetColumn(right, 1);
            main.Children.Add(right);
            var speeds = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
            var delays = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(0, 12, 0, 0) };
            string[] headings = { "↓  Скачивание", "↑  Отправка", "Задержка", "Под нагрузкой", "Джиттер" };
            for (int i = 0; i < headings.Length; i++)
            {
                var cell = new StackPanel();
                cell.Children.Add(UiText(headings[i]));
                speedValues[i] = UiText("—", i < 2 ? 21 : 16, i == 0 ? "#79EBC8" : i == 1 ? "#BCA6FF" : "#F6F6FC");
                speedValues[i].FontWeight = FontWeights.SemiBold;
                cell.Children.Add(speedValues[i]);
                (i < 2 ? speeds : delays).Children.Add(cell);
            }
            speedValues[2].ToolTip = "Время ответа Cloudflare по HTTPS без тестовой нагрузки.";
            speedValues[3].ToolTip = "Время ответа во время передачи данных. Прочерк означает, что замер не успел завершиться.";
            speedValues[4].ToolTip = "Средняя разница между соседними замерами задержки.";
            right.Children.Add(speeds);
            right.Children.Add(delays);
            speedNote.Margin = new Thickness(0, 12, 0, 6);
            right.Children.Add(speedNote);
            right.Children.Add(UiText("Около 11 МБ за тест. Cloudflare увидит IP подключения."));
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            historyButton.MinHeight = 30;
            historyButton.Margin = new Thickness(0);
            historyButton.Padding = new Thickness(12, 4, 12, 4);
            historyButton.Click += delegate
            {
                ShowSpeedHistory(speedHistory.Visibility != Visibility.Visible);
            };
            DockPanel.SetDock(historyButton, Dock.Right);
            header.Children.Add(historyButton);
            var heading = UiText("Скорость интернета", 16, "#F6F6FC");
            heading.FontWeight = FontWeights.SemiBold;
            DockPanel.SetDock(heading, Dock.Left);
            header.Children.Add(heading);
            header.Children.Add(UiText("    ·    speed.cloudflare.com"));
            var panel = new DockPanel();
            DockPanel.SetDock(header, Dock.Top);
            panel.Children.Add(header);
            var content = new Grid();
            content.Children.Add(main);
            content.Children.Add(speedHistory);
            panel.Children.Add(content);
            speedPage.Children.Add(SpeedCard(panel));
            var lower = speedHistory;
            var clear = UiButton("Очистить");
            clear.MinHeight = 28;
            clear.Padding = new Thickness(10, 4, 10, 4);
            clear.Margin = new Thickness(0);
            clear.Click += delegate
            {
                try
                {
                    File.Delete(HistoryFile);
                    history.Clear();
                    ShowHistoryRows();
                }
                catch (Exception) { speedNote.Text = "Не удалось удалить историю замеров."; }
            };
            var actions = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            DockPanel.SetDock(clear, Dock.Right);
            actions.Children.Add(clear);
            actions.Children.Add(UiText("Последние замеры на этом компьютере"));
            DockPanel.SetDock(actions, Dock.Top);
            lower.Children.Add(actions);
            lower.Children.Add(new ScrollViewer { Content = historyRows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            ShowSpeedHistory(false);
        }

        void ShowSpeedHistory(bool show)
        {
            if (show)
                LoadHistory();
            speedHistory.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            speedMain.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
            historyButton.Content = show ? "К спидометру" : "История замеров";
        }

        void LoadHistory()
        {
            if (historyLoaded)
                return;
            historyLoaded = true;
            try
            {
                if (File.Exists(HistoryFile) && new FileInfo(HistoryFile).Length < 65536)
                {
                    var rows = new JavaScriptSerializer().Deserialize<List<SpeedTest.Result>>(File.ReadAllText(HistoryFile));
                    history.AddRange(rows.Where(r => r != null && r.Mode != null && r.When != null && r.Down > 0 && r.Up > 0).Take(10));
                }
            }
            catch (Exception) { speedNote.Text = "Не удалось прочитать историю замеров."; }
            ShowHistoryRows();
        }
        void TestSpeedPage()
        {
            SpeedTest.CheckCalculations();
            LoadHistory();
            if (trafficGraph.Visibility != Visibility.Collapsed || delayGraph.Visibility != Visibility.Collapsed || speedPage.Visibility != Visibility.Visible || overview.Visibility != Visibility.Visible || activeTest != null)
                throw new Exception("Speed page must start idle");
            for (int i = 0; i < 11; i++)
            {
                var result = new SpeedTest.Result
                {
                    When = "25.12  14:" + (20 + i),
                    Mode = i % 2 == 0 ? "Без Zapret" : "Без Zapret + Happ",
                    Down = (i % 2 == 0 ? 85.4 : 61.5) + i,
                    Up = 67.5 + i,
                    Idle = 21,
                    Loaded = 45,
                    Jitter = 3
                };
                DisplayResult(result);
                SaveResult(result);
            }
            historyLoaded = false;
            history.Clear();
            LoadHistory();
            if (history.Count != 10 || history[0].When != "25.12  14:30" || history[9].When != "25.12  14:21")
                throw new Exception("Speed history");
            SavePreview("speed.png");
            if (speedPage.ActualHeight < 255 || speedMain.ActualHeight > speedPage.ActualHeight - 55 || startSpeed.ActualWidth < 150)
                throw new Exception("Speed page does not fit");
            historyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (speedHistory.Visibility != Visibility.Visible || speedMain.Visibility != Visibility.Collapsed)
                throw new Exception("History toggle");
            SavePreview("speed-history.png");
            historyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            using (activeTest = new CancellationTokenSource())
            {
                detailsTab.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (!activeTest.IsCancellationRequested || points.Count != 120)
                    throw new Exception("Leaving speed page must cancel the test and keep graph history");
            }
            activeTest = null;
            overviewTab.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        void ShowHistoryRows()
        {
            historyRows.Children.Clear();
            if (history.Count == 0)
                historyRows.Children.Add(UiText("Сравните результаты с Happ и без него, запустив тест в каждом режиме."));
            foreach (var r in history)
            {
                var row = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
                var time = UiText(r.When);
                time.Width = 108;
                row.Children.Add(time);
                foreach (var value in new[] { DelayText(r.Idle), "↑  " + Speed(r.Up), "↓  " + Speed(r.Down) })
                {
                    var text = UiText(value, 13, "#F6F6FC");
                    text.Width = value.Contains("↑") || value.Contains("↓") ? 125 : 70;
                    DockPanel.SetDock(text, Dock.Right);
                    row.Children.Add(text);
                }
                var mode = UiText(r.Mode, 13, "#BCA6FF");
                mode.TextWrapping = TextWrapping.NoWrap;
                mode.TextTrimming = TextTrimming.CharacterEllipsis;
                mode.ToolTip = r.Mode;
                row.Children.Add(mode);
                historyRows.Children.Add(row);
            }
        }
        void SaveResult(SpeedTest.Result result)
        {
            history.Insert(0, result);
            if (history.Count > 10)
                history.RemoveAt(10);
            ShowHistoryRows();
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(HistoryFile));
                File.WriteAllText(HistoryFile, new JavaScriptSerializer().Serialize(history));
            }
            catch (Exception) { speedNote.Text = "Тест завершён. Не удалось сохранить историю на диске."; }
        }
        bool CanRunSpeed()
        {
            return !closed && !app.closed && !app.switching && !app.comparing && !app.changingEngine &&
                app.page == "network" && speedPage.Visibility == Visibility.Visible &&
                app.w.IsVisible && app.w.WindowState != WindowState.Minimized;
        }
        void CancelSpeed()
        {
            if (activeTest != null)
                activeTest.Cancel();
        }
        void SetDial(double value)
        {
            reading.Text = value <= 0 ? "—" : value.ToString("0.##");
            dial.Set(value);
        }
        void DisplayResult(SpeedTest.Result result)
        {
            SetDial(result.Down);
            phase.Text = "↓  Мбит/с   ·   " + result.When;
            speedValues[0].Text = Speed(result.Down);
            speedValues[1].Text = Speed(result.Up);
            speedValues[2].Text = DelayText(result.Idle);
            speedValues[3].Text = DelayText(result.Loaded);
            speedValues[4].Text = DelayText(result.Jitter);
            speedNote.Text = result.Loaded > result.Idle + 100 ? "Под нагрузкой отклик заметно растёт. На время игры приостановите загрузки." :
                result.Idle >= 120 || result.Jitter >= 30 ? "В играх и звонках возможны задержки. Проверьте другой режим сети." :
                result.Up < 1 ? "Медленная отправка. Если видеозвонок прерывается, отключите камеру." :
                result.Down < 5 ? "Для видео попробуйте снизить качество воспроизведения." :
                "Скорости обычно хватает для HD-видео и звонков. Отклик в игре зависит от её сервера.";
        }
        async void RunSpeed()
        {
            if (!CanRunSpeed())
            {
                speedNote.Text = "Дождитесь окончания переключения или проверки профилей.";
                return;
            }
            LoadHistory();
            historyButton.IsEnabled = false;
            var stop = activeTest = new CancellationTokenSource();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
            startSpeed.Content = "Остановить";
            phase.Text = "Мбит/с";
            SetDial(0);
            foreach (var value in speedValues)
                value.Text = "—";
            var test = new SpeedTest(stop.Token);
            var clock = Stopwatch.StartNew();
            bool complete = false;
            try
            {
                string mode = app.GameMode();
                double current = 0;
                string previous = "";
                timer.Tick += delegate
                {
                    if (!CanRunSpeed())
                        stop.Cancel();
                    speedNote.Text = test.Phase + "   ·   " + (int)clock.Elapsed.TotalSeconds + " с";
                    if (previous != test.Phase)
                    {
                        previous = test.Phase;
                        current = 0;
                    }
                    current += (test.Live - current) * (app.Motion ? .3 : 1);
                    SetDial(current);
                };
                timer.Start();
                stop.CancelAfter(45000);
                var result = await Task.Run(() => test.Run());
                stop.Token.ThrowIfCancellationRequested();
                if (!CanRunSpeed() || mode != app.GameMode())
                {
                    speedNote.Text = "Режим изменился. Повторите замер.";
                    return;
                }
                result.When = DateTime.Now.ToString("dd.MM  HH:mm");
                result.Mode = app.ModeTitle(mode);
                DisplayResult(result);
                complete = true;
                SaveResult(result);
            }
            catch (Exception ex)
            {
                var web = ex as WebException;
                var response = web == null ? null : web.Response as HttpWebResponse;
                int statusCode = response == null ? 0 : (int)response.StatusCode;
                if (response != null)
                    response.Close();
                speedNote.Text = stop.IsCancellationRequested ? (clock.Elapsed.TotalSeconds >= 45 ? "Время проверки истекло." : "Проверка остановлена.") :
                    response != null ? "Cloudflare отклонил запрос (HTTP " + statusCode + "). Повторите позже." :
                    "Не удалось завершить тест. Проверьте соединение и доступность Cloudflare.";
            }
            finally
            {
                timer.Stop();
                historyButton.IsEnabled = true;
                activeTest = null;
                stop.Dispose();
                if (!complete)
                    SetDial(0);
                startSpeed.Content = "Проверить скорость";
            }
        }
    }
}
