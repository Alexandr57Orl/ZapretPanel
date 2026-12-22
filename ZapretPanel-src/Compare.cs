using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Diagnostics;
using System.Globalization;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Net.NetworkInformation;

partial class PanelApp
{
    bool comparing;
    CancellationTokenSource cancellation;
    Window dialog;
    TextBlock progress, summary;
    ListBox ranking;
    Button begin, choose, clear;
    List<Score> scores;
    enum TestScope
    {
        Quick, Full, Successful
    }
    TestScope testScope;
    readonly List<Button> scopeButtons = new List<Button>();
    TextBlock planHint;
    static string NetworkLabel(Snapshot state)
    {
        return state == null || String.IsNullOrEmpty(state.Key) ? "Без привязки" : "Сеть " + state.Key;
    }
    string CurrentNetwork
    {
        get
        {
            return NetworkLabel(current);
        }
    }
    List<string> SuccessfulProfiles(string network)
    {
        if (!network.StartsWith("Сеть "))
            return new List<string>();
        var rows = RecentReports().Take(100).SelectMany(r => r.Rows).Where(s => s.Network == network);
        return Rank(rows, 0).Where(s => s.Ok > 0).Select(s => s.Name).ToList();
    }
    List<string> TestPlan(TestScope scope, List<string> winners)
    {
        if (scope == TestScope.Full)
            return names.ToList();
        if (scope == TestScope.Successful)
            return winners;
        return new[] { Selected }.Concat(winners).Concat(names.Where(favorites.Contains))
         .Concat(names).Where(names.Contains).Distinct().Take(5).ToList();
    }
    void UpdatePlan()
    {
        if (planHint == null)
            return;
        var repeat = SuccessfulProfiles(CurrentNetwork);
        if (testScope == TestScope.Successful && repeat.Count == 0)
            testScope = TestScope.Quick;
        var plan = TestPlan(testScope, repeat);
        for (int i = 0; i < scopeButtons.Count; i++)
        {
            var b = scopeButtons[i];
            b.IsEnabled = !comparing && (i != (int)TestScope.Successful || repeat.Count > 0);
            b.Background = Color(i == (int)testScope ? "#44375F" : "#262732");
            b.Foreground = Color(i == (int)testScope ? "#E2D6FF" : "#BEC0D0");
        }
        planHint.Text = testScope == TestScope.Full ? "Все профили выбранного ядра." :
         testScope == TestScope.Successful ? "Профили с успешными запросами в этой сети за 48 часов." :
         repeat.Count > 0 ? "Сначала выбранный профиль и лидеры этой сети, затем избранные и остальные." : "До пяти профилей. Сначала выбранный и избранные, затем остальные по списку.";
        begin.Content = comparing ? "Отменить тест" : "Проверить " + plan.Count + " из " + names.Count;
        begin.ToolTip = comparing ? null : String.Join("\n", plan.Select(Short));
    }
    void AddScopeControls(DockPanel parent)
    {
        var footer = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        DockPanel.SetDock(footer, Dock.Bottom);
        parent.Children.Add(footer);
        var bar = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(0, 0, -6, 6) };
        foreach (var title in new[] { "Быстрый тест", "Полный тест", "Только успешные" })
        {
            var scope = (TestScope)scopeButtons.Count;
            var button = new Button { Content = title, Padding = new Thickness(6, 7, 6, 7), Margin = new Thickness(0, 0, 6, 0) };
            button.Click += delegate
            {
                testScope = scope;
                UpdatePlan();
            };
            if (scope == TestScope.Successful)
            {
                button.ToolTip = "Нужны успешные запросы в этой сети за последние 48 часов.";
                ToolTipService.SetShowOnDisabled(button, true);
            }
            scopeButtons.Add(button);
            bar.Children.Add(button);
        }
        footer.Children.Add(bar);
        planHint = UiText("");
        footer.Children.Add(planHint);
        testScope = TestScope.Quick;
        UpdatePlan();
    }
    static readonly string[] urls ={
  "https://discord.com/","https://discord.com/api/v10/gateway",
  "https://www.youtube.com/","https://i.ytimg.com/vi/aqz-KE-bpKQ/hqdefault.jpg"
 };
    class Score
    {
        public string Name;
        public int Discord, Youtube, Median, Runs, Completed, Timed, View, Latest, Previous = -1;
        public long TimeTotal;
        public string Network;
        public string Points
        {
            get
            {
                return Rate(this, View).ToString();
            }
        }
        public string Change
        {
            get
            {
                return Previous < 0 ? "—" : Latest == Previous ? "0" : (Latest > Previous ? "↑ " : "↓ ") + Math.Abs(Latest - Previous);
            }
        }
        public string Attempts
        {
            get
            {
                return Runs.ToString();
            }
        }
        public string Mean
        {
            get
            {
                return Timed == 0 ? "—" : Median + " мс";
            }
        }
        public bool Failed;
        public string Title
        {
            get
            {
                return Short(Name);
            }
        }
        public string Ds
        {
            get
            {
                return Failed ? "—" : Discord + "/4";
            }
        }
        public string Yt
        {
            get
            {
                return Failed ? "—" : Youtube + "/4";
            }
        }
        public string Total
        {
            get
            {
                return Failed ? "Ошибка" : Ok + "/8";
            }
        }
        public string Latency
        {
            get
            {
                return Ok > 0 ? Median + " мс" : "—";
            }
        }
        public int Ok
        {
            get
            {
                return Discord + Youtube;
            }
        }
        public override string ToString()
        {
            string n = Short(Name);
            if (Failed)
                return n.PadRight(25) + "Ошибка запуска";
            return String.Format("{0,-25}{1,3}/4       {2,3}/4      {3,3}/8       {4,6}", n, Discord, Youtube, Ok, Ok > 0 ? Median.ToString() : "—");
        }
    }
    static List<Score> SortResults(IEnumerable<Score> items)
    {
        return items.OrderByDescending(x => x.Ok).ThenBy(x => x.Failed).ThenBy(x => x.Median).ThenBy(x => x.Name).ToList();
    }
    void Report()
    {
        scores = SortResults(scores);
        ranking.ItemsSource = scores;
        var top = scores.FirstOrDefault();
        clear.IsEnabled = !comparing;
        choose.IsEnabled = !comparing && top != null && top.Ok > 0;
        if (top == null)
        {
            summary.Text = "Готово к сравнению";
            return;
        }
        if (top.Ok == 0)
        {
            summary.Text = "Пока нет успешных подключений";
            return;
        }
        summary.Text = (comparing ? "Лидирует  ·  " : "Лучший  ·  ") + Short(top.Name) + "    " + top.Ok + "/8    " + top.Median + " мс";
        if (!comparing)
            ranking.SelectedIndex = 0;
    }
    const string Header = "Profile;Discord;YouTube;MedianMs;Failed;Network";
    string ReportDir
    {
        get
        {
            return Path.Combine(Path.GetDirectoryName(config), modern ? "Tests-v2" : "Tests");
        }
    }
    static bool ReportPath(string dir, string path)
    {
        return Path.GetDirectoryName(path) == dir &&
         System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(path), @"^\d{8}-\d{6}\.csv$") &&
         (File.GetAttributes(Path.GetDirectoryName(dir)) & FileAttributes.ReparsePoint) == 0 &&
         (File.GetAttributes(dir) & FileAttributes.ReparsePoint) == 0 &&
         (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0;
    }
    bool OwnReport(string path)
    {
        return ReportPath(ReportDir, path) && File.ReadLines(path).FirstOrDefault() == Header;
    }
    List<string> Reports(DateTime? expiredBefore = null)
    {
        var files = new List<string>();
        if (!Directory.Exists(ReportDir))
            return files;
        foreach (string path in Directory.GetFiles(ReportDir, "*.csv"))
        {
            try
            {
                if ((!expiredBefore.HasValue || File.GetLastWriteTimeUtc(path) <= expiredBefore.Value) && OwnReport(path))
                    files.Add(path);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return files;
    }
    int DeleteReports(IEnumerable<string> paths)
    {
        int deleted = 0;
        foreach (var path in paths)
        {
            try
            {
                if (OwnReport(path))
                {
                    File.Delete(path);
                    deleted++;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return deleted;
    }
    void ClearReports()
    {
        if (comparing)
            return;
        try
        {
            var files = Reports();
            if (files.Count > 0 && Notice(dialog,
             "Удалить все сохранённые отчёты сравнения профилей? Файлов — " + files.Count + ".\n\nВосстановить их из панели нельзя. История service.bat и игровые замеры сохранятся.",
             "Очистка отчётов", "Удалить отчёты") == false)
                return;
            int count = DeleteReports(files);
            ReadHistory();
            UpdatePlan();
            SetFilter(0);
            LastReport();
            Report();
            progress.Text = files.Count == 0 ? "Нет доступных отчётов для удаления." :
             count == files.Count ? "Удалено отчётов — " + count + "." : "Удалено " + count + " из " + files.Count + ". Проверьте доступ к файлам.";
        }
        catch (Exception e) { progress.Text = "Ошибка очистки. " + e.Message; }
    }
    void StoreReport(string network, List<Score> results)
    {
        string dir = ReportDir;
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".csv");
        var lines = new List<string> { Header };
        lines.AddRange(results.Select(s => String.Join(";", s.Name, s.Discord, s.Youtube, s.Median, s.Failed, network)));
        File.WriteAllLines(path + ".tmp", lines, System.Text.Encoding.UTF8);
        File.Move(path + ".tmp", path);
        foreach (var row in results)
            row.Network = network;
        reportCache.Insert(0, new SavedComparison { Utc = DateTime.UtcNow, Rows = results.ToList() });
    }
    void LastReport()
    {
        scores = new List<Score>();
        var last = RecentReports().FirstOrDefault();
        if (last == null)
            return;
        scores = new List<Score>(last.Rows);
        progress.Text = "Последнее сравнение  ·  " + last.Utc.ToLocalTime().ToString("dd.MM.yyyy HH:mm") + "  ·  " + scores.Count + " из " + names.Count + "  ·  " + scores[0].Network;
    }
    void CompareWindow(bool preview = false)
    {
        if (dialog != null)
        {
            dialog.Activate();
            return;
        }
        dialog = new Window
        {
            Title = "Zapret  /  Сравнение профилей",
            Width = 820,
            Height = 675,
            MinWidth = 740,
            MinHeight = 575,
            Background = w.Background,
            Foreground = w.Foreground,
            FontFamily = w.FontFamily,
            FontSize = 14,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        Dark(dialog);
        dialog.Resources.MergedDictionaries.Add(w.Resources);
        var body = new DockPanel { Margin = new Thickness(24) };
        dialog.Content = body;
        var header = new StackPanel();
        DockPanel.SetDock(header, Dock.Top);
        body.Children.Add(header);
        summary = new TextBlock { FontSize = 21, FontWeight = FontWeights.SemiBold, Foreground = Color("#65E1C1"), TextWrapping = TextWrapping.Wrap };
        header.Children.Add(summary);
        AddFilters(header);
        header.Children.Add(UiText((Tunnel() ? "Сначала отключите Happ. " : "") + "Тест переключает Zapret и может прервать связь. Запросы идут без системного прокси.", 13, "#FFCA80"));
        progress = new TextBlock { Text = "Профилей для проверки  ·  " + names.Count, Margin = new Thickness(0, 14, 0, 12), TextWrapping = TextWrapping.Wrap };
        header.Children.Add(progress);
        tableHead = new ContentControl { Content = "header" };
        header.Children.Add(tableHead);
        var buttons = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
        DockPanel.SetDock(buttons, Dock.Bottom);
        body.Children.Add(buttons);
        choose = new Button { Content = AutoStartProfile ? "Для ручного запуска" : "Выбрать профиль", Margin = new Thickness(12, 0, 0, 0) };
        clear = new Button { Content = "Очистить отчёты", Foreground = Color("#FFB6AD"), Margin = new Thickness(12, 0, 0, 0), ToolTip = "Удалить все CSV-отчёты сравнения профилей этой панели" };
        clear.Click += delegate
        {
            ClearReports();
        };
        DockPanel.SetDock(clear, Dock.Right);
        buttons.Children.Add(clear);
        DockPanel.SetDock(choose, Dock.Right);
        buttons.Children.Add(choose);
        begin = new Button { Background = Color("#BCA6FF"), Foreground = Color("#201630"), FontWeight = FontWeights.SemiBold };
        buttons.Children.Add(begin);
        AddScopeControls(body);
        ranking = new ListBox { ItemTemplate = (DataTemplate)w.Resources["rankingRow"], Background = Color("#1A1B23") };
        body.Children.Add(ranking);
        SetFilter(0);
        try
        {
            LastReport();
        }
        catch { scores = new List<Score>(); progress.Text = "Прошлый отчёт не удалось прочитать."; }
        Report();
        choose.Click += delegate
        {
            var picked = ranking.SelectedItem as Score;
            if (picked == null || Hits(picked, view) == 0)
            {
                progress.Text = "Выберите профиль с успешными подключениями.";
                return;
            }
            profiles.SelectedIndex = ProfileIndex(picked.Name);
            if (Selected != picked.Name)
                return;
            Reveal();
            dialog.Close();
            Note(AutoStartProfile ? "Для ручного запуска сохранён " + Short(picked.Name) + ". Автоподбор включён." : "Выбран " + Short(picked.Name) + ". Применится при следующем запуске.");
        };
        begin.Click += async delegate { if (comparing) cancellation.Cancel(); else if (!Admin()) { dialog.Close(); await w.Dispatcher.InvokeAsync(() => AdminPage("library")); } else await Compare(); };
        dialog.Closing += (s, e) => { if (comparing) { e.Cancel = true; cancellation.Cancel(); progress.Text = "Останавливаем тест…"; } };
        if (preview)
        {
            scopeButtons[(int)TestScope.Full].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (testScope != TestScope.Full || !begin.Content.ToString().Contains(names.Count + " из " + names.Count))
                throw new Exception("Full plan UI");
            scopeButtons[(int)TestScope.Quick].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!begin.Content.ToString().Contains("5 из ") || scopeButtons[(int)TestScope.Successful].IsEnabled)
                throw new Exception("Quick plan UI");
            SwitchReport(1);
            dialog.Content = null;
            body.Resources = dialog.Resources;
            body.Background = w.Background;
            System.Windows.Documents.TextElement.SetForeground(body, w.Foreground);
            System.Windows.Documents.TextElement.SetFontSize(body, 14);
            body.Measure(new Size(765, 580));
            body.Arrange(new Rect(0, 0, 765, 580));
            body.UpdateLayout();
            var image = new System.Windows.Media.Imaging.RenderTargetBitmap(765, 580, 96, 96, PixelFormats.Pbgra32);
            image.Render(body);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
            using (var f = File.Create("ranking.png"))
                encoder.Save(f);
        }
        else
        {
            dialog.Owner = w;
            Frame(dialog);
            dialog.ShowDialog();
        }
        dialog = null;
        filters.Clear();
        scopeButtons.Clear();
        planHint = null;
        if (!preview)
        {
            progress = summary = explanation = null;
            ranking = null;
            begin = choose = clear = null;
            tableHead = null;
            scores = null;
        }
    }
    static HttpWebRequest ComparisonRequest(string url)
    {
        // Separate HTTP connections prevent reuse between profiles.
        var request = (HttpWebRequest)WebRequest.Create(url);
        request.Proxy = null;
        request.KeepAlive = false;
        request.AllowAutoRedirect = false;
        request.Timeout = 4500;
        request.ReadWriteTimeout = 4500;
        request.ConnectionGroupName = Guid.NewGuid().ToString();
        return request;
    }
    void TestComparisonPlans()
    {
        var active = SuccessfulProfiles("Сеть TEST");
        if (active.Count != 3 || active[0] != names[1] || SuccessfulProfiles("Сеть другая").Count != 0 ||
           SuccessfulProfiles("Без привязки").Count != 0)
            throw new Exception("Network shortlist");
        var quick = TestPlan(TestScope.Quick, active);
        if (quick.Count != 5 || quick.Distinct().Count() != 5 || quick[0] != Selected || quick[1] != names[1] ||
           !TestPlan(TestScope.Full, active).SequenceEqual(names) || !TestPlan(TestScope.Successful, active).SequenceEqual(active))
            throw new Exception("Comparison modes");
        var extra = names.Last();
        bool added = favorites.Add(extra);
        try
        {
            if (!TestPlan(TestScope.Quick, new List<string>()).Contains(extra))
                throw new Exception("Favorite fallback");
        }
        finally { if (added) favorites.Remove(extra); }
        var sample = new SavedComparison
        {
            Utc = DateTime.UtcNow,
            Rows = new List<Score>{
   new Score{Name=names[3],Network="Сеть TEST",Failed=true},
   new Score{Name=names[4],Network="Сеть TEST"},
   new Score{Name=names[5],Network="Сеть OTHER",Discord=4,Youtube=4}
  }
        };
        reportCache.Insert(0, sample);
        if (!SuccessfulProfiles("Сеть TEST").SequenceEqual(active))
            throw new Exception("Unsuccessful or foreign profiles");
        reportCache.Remove(sample);
        var expired = new SavedComparison { Utc = DateTime.UtcNow.AddHours(-49), Rows = reportCache[0].Rows };
        reportCache.Insert(0, expired);
        if (Aggregate(1).Any(s => s.Runs != 1))
            throw new Exception("Expired comparison");
        reportCache.Remove(expired);
        var request = ComparisonRequest(urls[0]);
        if (request.Proxy != null || request.KeepAlive || request.AllowAutoRedirect)
            throw new Exception("Comparison route");
        using (var cancelled = new CancellationTokenSource())
        {
            cancelled.Cancel();
            try
            {
                Measure("https://127.0.0.1/", cancelled.Token);
                throw new Exception("Ignored cancellation");
            }
            catch (OperationCanceledException) { }
        }
        Console.WriteLine("Quick, full, successful, favorites, network isolation, expiry, proxy and cancellation OK");
    }
    static int Measure(string url, CancellationToken token)
    {
        var request = ComparisonRequest(url);
        using (token.Register(request.Abort))
        {
            try
            {
                token.ThrowIfCancellationRequested();
                var sw = Stopwatch.StartNew();
                using (var response = (HttpWebResponse)request.GetResponse())
                {
                    if ((int)response.StatusCode / 100 != 2)
                        return -1;
                    using (var stream = response.GetResponseStream())
                        if (stream.ReadByte() < 0)
                            return -1;
                    return (int)sw.ElapsedMilliseconds;
                }
            }
            catch (WebException ex) { if (ex.Response != null) ex.Response.Dispose(); return -1; }
            catch (IOException) { return -1; }
            finally { request.ServicePoint.CloseConnectionGroup(request.ConnectionGroupName); }
        }
    }
    static Score Evaluate(string name, List<int> samples)
    {
        var times = samples.Where(x => x >= 0).OrderBy(x => x).ToArray();
        int n = times.Length;
        return new Score
        {
            Name = name,
            Discord = samples.Where((x, i) => i % 4 < 2 && x >= 0).Count(),
            Youtube = samples.Where((x, i) => i % 4 >= 2 && x >= 0).Count(),
            Median = n == 0 ? 0 : (times[(n - 1) / 2] + times[n / 2]) / 2
        };
    }
    async Task<Score> MeasureProfile(string name, CancellationToken token)
    {
        string args;
        try
        {
            args = Arguments(name);
        }
        catch { return new Score { Name = name, Failed = true }; }
        StartEngine(args);
        await Task.Delay(1300, token);
        var data = new List<int>();
        for (int round = 0; round < 2; round++)
        {
            if (await Task.Run(() => VpnState(), token) != VPN.Off)
                throw new Exception("Обнаружен Happ. Тест остановлен.");
            token.ThrowIfCancellationRequested();
            if (owned.HasExited)
                return new Score { Name = name, Failed = true };
            data.AddRange(await Task.WhenAll(urls.Select(url => Task.Run(() => Measure(url, token), token))));
            token.ThrowIfCancellationRequested();
            if (round == 0)
                await Task.Delay(350, token);
        }
        return owned.HasExited ? new Score { Name = name, Failed = true } : Evaluate(name, data);
    }
    async Task Compare()
    {
        if (current != null && current.Vpn != VPN.Off)
        {
            progress.Text = "Сначала отключите Happ в главном окне.";
            return;
        }
        var original = owned;
        string previous = original != null && !original.HasExited ? running : null;
        string network = CurrentNetwork;
        var plan = TestPlan(testScope, SuccessfulProfiles(network));
        if (plan.Count == 0)
        {
            UpdatePlan();
            progress.Text = "Нет свежих успешных проверок для этой сети.";
            return;
        }
        string result = "";
        ++revision;
        comparing = true;
        if (networkView != null)
            networkView.Resume();
        SetFilter(0);
        timer.Stop();
        toggle.Enabled = false;
        cancellation = new CancellationTokenSource();
        var token = cancellation.Token;
        UpdatePlan();
        scores = new List<Score>();
        Report();
        progress.Text = "Проверяем подключение…";
        try
        {
            var state = await Inspect();
            token.ThrowIfCancellationRequested();
            if (state.Vpn != VPN.Off)
                throw new Exception("Сначала отключите Happ в главном окне.");
            if (original == null && state.External)
                throw new Exception("Сначала остановите внешний winws.");
            if (NetworkLabel(state) != network)
                throw new Exception("Сеть изменилась. Проверьте список профилей и повторите тест.");
            await VerifyLaunch(EnginePrefix);
            token.ThrowIfCancellationRequested();
            await StopOwnedAsync();
            for (int i = 0; i < plan.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                await Task.Run((Action)RequireFree, token);
                token.ThrowIfCancellationRequested();
                progress.Text = String.Format("{0} из {1}   ·   {2}   ·   {3}", i + 1, plan.Count, Short(plan[i]), network);
                var score = await MeasureProfile(plan[i], token);
                await StopOwnedAsync();
                if (await Task.Run(() => VpnState(), token) != VPN.Off)
                    throw new Exception("Изменилось состояние Happ. Повторите тест.");
                scores.Add(score);
                Report();
                if (i + 1 < plan.Count || previous != null)
                    await Task.Delay(300, token);
            }
            if (network != "Без привязки" && network != NetworkLabel(await Inspect()))
                network = "Сеть изменилась";
            token.ThrowIfCancellationRequested();
            StoreReport(network, scores);
            archive = false;
            UpdateSuggestions();
            ShowRecords();
            result = "Проверено " + plan.Count + " из " + names.Count + "  ·  " + network + "  ·  отчёт сохранён";
        }
        catch (OperationCanceledException) { result = "Тест отменён. Неполные результаты не сохранены."; scores.Clear(); }
        catch (Exception ex) { result = "Тест прерван. " + ex.Message; scores.Clear(); }
        // Cancellation during a delay or a request can leave the test process running.
        try
        {
            if (owned != null && owned != original)
                await StopOwnedAsync();
            if (previous != null && owned == null)
            {
                await Task.Run((Action)RequireFree);
                StartEngine(Arguments(previous));
                running = previous;
            }
        }
        catch (Exception e) { result += " Не удалось завершить переключение. " + e.Message; }
        finally
        {
            comparing = false;
            if (networkView != null)
                networkView.Resume();
            cancellation.Dispose();
            UpdatePlan();
            SetFilter(0);
            progress.Text = result;
            Report();
            Update();
            timer.Start();
        }
    }
}











