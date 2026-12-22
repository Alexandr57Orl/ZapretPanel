using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Collections.Generic;
using Microsoft.Win32;

partial class PanelApp
{
    bool recovering;
    string lastTest = "Проверок пока нет", lastComponents = "Не проверены";
    readonly Queue<string> activity = new Queue<string>();
    static readonly Regex eventRule = new Regex(@"^(notification (Info|Success|Warning|Failure) (profile|auto|happ|zapret|settings)|startup|switch (Happ|Zapret|finished)|confirm disconnect|zapret-(on|off)|happ-(on|off)|dns (enabled \d{1,2}|released|cleanup incomplete)|recovery (started|complete|failed)|dispatcher delay \d+ ms|probe \w+Exception|poll \w+Exception|failed (zapret-on|zapret-off|happ-on|happ-off)? \w+Exception|state vpn=(On|Off|Pending) winws=(True|False) owned=(True|False))$");
    void Remember(string message)
    {
        if (!eventRule.IsMatch(message))
            return;
        if (activity.Count >= 60)
            activity.Dequeue();
        activity.Enqueue(DateTime.Now.ToString("HH:mm:ss") + "   " + message);
    }
    void WatchUi()
    {
        var watch = Stopwatch.StartNew();
        var pulse = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        pulse.Tick += delegate
        {
            long ms = watch.ElapsedMilliseconds;
            watch.Restart();
            if (ms >= 4500 && ms < 120000)
                Log("dispatcher delay " + ms + " ms");
        };
        Action sync = () =>
        {
            pulse.IsEnabled = w.IsVisible && w.WindowState != WindowState.Minimized;
            watch.Restart();
        };
        w.IsVisibleChanged += delegate
        {
            sync();
        };
        w.StateChanged += delegate
        {
            sync();
        };
        w.Closed += delegate
        {
            pulse.Stop();
        };
        sync();
    }
    static string Digest(string file)
    {
        using (var stream = File.OpenRead(file))
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
    }
    string VerifyFiles(string prefix)
    {
        var bad = new List<string>();
        foreach (var pair in componentHashes)
        {
            if (!pair.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                continue;
            string file = PathOf(pair.Key);
            try
            {
                if (!File.Exists(file) || (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0 || Digest(file) != pair.Value)
                    bad.Add(pair.Key);
            }
            catch (IOException) { bad.Add(pair.Key); }
            catch (UnauthorizedAccessException) { bad.Add(pair.Key); }
        }
        return String.Join(", ", bad);
    }
    async Task VerifyLaunch(string prefix)
    {
        string bad = await Bounded(Task.Run(() => VerifyFiles(prefix)), 10000);
        if (bad != "")
            throw new Exception("Файлы отсутствуют или отличаются от комплекта 2.1. Восстановите их из исходного архива.\n\n" + bad);
    }
    static string ProxyAndPorts()
    {
        var ip = IPGlobalProperties.GetIPGlobalProperties();
        bool port = ip.GetActiveUdpListeners().Concat(ip.GetActiveTcpListeners()).Any(e => e.Port == 53);
        var proxy = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Internet Settings", "ProxyEnable", 0);
        return "Порт 53   ·   " + (port ? "есть слушатель" : "свободен") + "      /      Ручной прокси Windows   ·   " + (Convert.ToInt32(proxy) == 1 ? "включён" : "выключен");
    }
    string SafeReport()
    {
        var version = Convert.ToString(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuild", ""));
        var b = new StringBuilder("ZapretPanel " + BuildTag + "   /   Windows x64   " + (Regex.IsMatch(version, @"^\d{4,6}$") ? version : "—"));
        b.AppendLine().AppendLine("Ядро   " + EngineName + (modern ? "  ·  YouTube WS " + wsMode : "")).AppendLine("Zapret   " + (owned != null ? "панель" : current == null ? "проверка" : current.External ? "внешний" : "выключен"));
        string key = owned == null ? Selected : running;
        if (key != null && Regex.IsMatch(key, @"^general( \((ALT\d{0,2}|EXP|SIMPLE FAKE( ALT[23]?)?|FAKE TLS AUTO( ALT[23]?)?)\))?$"))
            b.AppendLine("Профиль   " + Original(key));
        b.AppendLine("Happ   " + (current == null ? "—" : current.Vpn.ToString()));
        b.AppendLine("AI DNS   " + (aiDirty ? "ошибка очистки" : relay != null ? "включён" : aiPaused ? "пауза" : "выключен"));
        b.AppendLine("Компоненты   " + lastComponents);
        b.AppendLine("Последняя проверка   " + lastTest);
        b.AppendLine().AppendLine("События текущего запуска");
        foreach (string entry in activity)
            b.AppendLine(entry);
        return b.ToString();
    }
    void CopyText(string text)
    {
        try
        {
            Clipboard.SetText(text);
            Note("Скопировано в буфер обмена.");
        }
        catch (Exception e) { Error(e); }
    }
    FrameworkElement EventPage()
    {
        var panel = Section("Журнал", "Предпросмотр отчёта для тестера. Включены только события текущего запуска, без адресов сайтов, IP, ключей и путей.");
        var preview = UiInput("Отчёт");
        preview.IsReadOnly = true;
        preview.Height = 310;
        preview.AcceptsReturn = true;
        preview.VerticalContentAlignment = VerticalAlignment.Top;
        preview.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        preview.TextWrapping = TextWrapping.Wrap;
        preview.Text = SafeReport();
        panel.Children.Add(PanelCard(preview));
        var update = UiButton("Обновить");
        var copy = UiButton("Скопировать");
        var save = UiButton("Сохранить отчёт");
        panel.Children.Add(ActionRow(update, copy, save));
        update.Click += delegate
        {
            preview.Text = SafeReport();
            preview.ScrollToEnd();
        };
        copy.Click += delegate
        {
            CopyText(preview.Text);
        };
        save.Click += delegate
        {
            try
            {
                string file = AiPath("report-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt");
                Directory.CreateDirectory(Path.GetDirectoryName(config));
                using (var output = new StreamWriter(new FileStream(file, FileMode.CreateNew, FileAccess.Write), Encoding.UTF8))
                    output.Write(preview.Text);
                Notice(w, "Отчёт сохранён на этом компьютере.\n\n" + file, "Отчёт готов");
            }
            catch (Exception e) { Error(e); }
        };
        return Scroll(panel);
    }
    static string Advice(string result)
    {
        if (result.Contains("TLS"))
            return "Проверьте системное время, сертификаты и фильтрацию HTTPS.";
        if (result.Contains("HTTP 403"))
            return "Сервер отклонил запрос панели без входа. Откройте сайт в браузере. Код 403 сам по себе не указывает на сбой DNS.";
        if (result.Contains("HTTP 451"))
            return "Сервер отклонил запрос. Проверьте сайт в браузере и сравните результат при отключённом VPN.";
        if (result.Contains("HTTP 2") || result.Contains("HTTP 3"))
            return "Сервер отвечает. Если вкладка показывает ошибку, перезапустите браузер и проверьте его настройки DNS.";
        if (!result.Contains(" / "))
            return "Проверьте сеть и DNS. Если включён AI DNS, попробуйте другого провайдера.";
        return "Проверьте настройки прокси, VPN и доступность сервиса. Проверка выполняет запрос HEAD без авторизации.";
    }
    FrameworkElement HealthPage()
    {
        var panel = Section("Диагностика", "Проверяйте сайты и локальные компоненты отдельно. Запросы к сайтам выполняются без данных входа.");
        var site = new StackPanel();
        panel.Children.Add(PanelCard(site));
        var line = new DockPanel();
        site.Children.Add(line);
        var run = UiButton("Проверить сайт");
        Primary(run);
        run.Margin = new Thickness(10, 0, 0, 0);
        DockPanel.SetDock(run, Dock.Right);
        line.Children.Add(run);
        var field = UiInput("Домен или адрес HTTPS");
        field.Text = "chatgpt.com";
        line.Children.Add(field);
        var result = UiText("DNS   /   HTTPS   /   код ответа", 15, "#C5AEFF");
        result.Margin = new Thickness(0, 12, 0, 5);
        site.Children.Add(result);
        var advice = UiText("Для полного адреса проверяется только домен. Путь и параметры не отправляются.");
        site.Children.Add(advice);
        run.Click += async delegate
        {
            if (!run.IsEnabled)
                return;
            try
            {
                string host = field.Text.Trim();
                Uri uri;
                if (Uri.TryCreate(host, UriKind.Absolute, out uri) && (uri.Scheme == "http" || uri.Scheme == "https"))
                    host = uri.Host;
                host = Domain(host);
                field.Text = host;
                run.IsEnabled = field.IsEnabled = false;
                result.Text = "Проверка…";
                advice.Text = "";
                var answer = await Diagnose(host);
                lastTest = answer;
                result.Text = answer;
                advice.Text = Advice(answer);
            }
            catch (Exception e) { result.Text = "Проверка не выполнена"; advice.Text = e.Message; }
            finally { run.IsEnabled = field.IsEnabled = true; }
        };
        var local = new StackPanel();
        panel.Children.Add(PanelCard(local));
        var inspect = UiButton("Проверить систему");
        inspect.HorizontalAlignment = HorizontalAlignment.Left;
        local.Children.Add(inspect);
        var details = UiText("Сверка файлов с комплектом 2.1, проверка локального порта DNS, прокси и состояния туннеля.");
        details.Margin = new Thickness(0, 12, 0, 0);
        local.Children.Add(details);
        inspect.Click += async delegate
        {
            inspect.IsEnabled = false;
            details.Text = "Проверяем компоненты…";
            try
            {
                string bad = await Bounded(Task.Run(() => VerifyFiles("")), 12000);
                lastComponents = bad == "" ? componentHashes.Count + " из " + componentHashes.Count + " совпадают" : "отличаются или отсутствуют   " + bad;
                details.Text = lastComponents + "\n" + await Bounded(Task.Run(() => ProxyAndPorts()), 5000) + "\nHapp   ·   " +
                 (current == null ? "нет данных" : current.Vpn == VPN.On ? "активен" : current.Vpn == VPN.Pending ? "Xray без туннеля" : "отключён") +
                 "      /      AI DNS   ·   " + aiInfo;
            }
            catch (Exception e) { details.Text = e.Message; }
            finally { inspect.IsEnabled = true; }
        };
        var repair = new StackPanel();
        panel.Children.Add(PanelCard(repair));
        var fix = UiButton("Восстановить подключение");
        fix.HorizontalAlignment = HorizontalAlignment.Left;
        fix.Foreground = Color("#FFCA80");
        repair.Children.Add(fix);
        var summary = UiText("Остановит запущенный панелью Zapret и отключит AI DNS. Другие VPN, службы и настройки адаптеров сохранятся.");
        summary.Margin = new Thickness(0, 12, 0, 0);
        repair.Children.Add(summary);
        fix.Click += async delegate { await Recover(summary); };
        var report = UiButton("Открыть отчёт в журнале →");
        report.HorizontalAlignment = HorizontalAlignment.Left;
        report.Click += delegate
        {
            Navigate("events");
        };
        panel.Children.Add(report);
        return Scroll(panel);
    }
    async Task Recover(TextBlock summary)
    {
        if (recovering || aiBusy || switching || comparing)
        {
            summary.Text = "Дождитесь завершения текущей операции.";
            return;
        }
        if (!AdminPage("health"))
            return;
        if (!Notice(w, "Остановить управляемый Zapret, удалить правила AI DNS панели, очистить кэш DNS и проверить HTTPS на chatgpt.com и www.youtube.com? Соединения могут прерваться.", "Восстановление", "Продолжить"))
            return;
        recovering = true;
        ++revision;
        Log("recovery started");
        Modes();
        try
        {
            summary.Text = "Останавливаем режимы панели…";
            if (owned != null)
                await StopForSwitch();
            if (policy != null || aiDirty || aiPaused)
            {
                if (!await ChangeAi(null, null))
                    throw new Exception(aiInfo);
            }
            else
            {
                var flush = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "ipconfig.exe"), "/flushdns") { UseShellExecute = false, CreateNoWindow = true };
                using (var p = Process.Start(flush))
                {
                    if (!await Task.Run(() => p.WaitForExit(6000)) || p.ExitCode != 0)
                        throw new IOException("Windows не подтвердила очистку кэша.");
                }
            }
            summary.Text = "Проверяем доступность сервисов…";
            var tests = await Task.WhenAll(Diagnose("chatgpt.com"), Diagnose("www.youtube.com"));
            summary.Text = "Режимы панели выключены.\nChatGPT   " + tests[0] + "\nYouTube   " + tests[1];
            Log("recovery complete");
        }
        catch (Exception e) { Log("recovery failed"); summary.Text = "Восстановление не завершено. " + e.Message; }
        finally { transition = null; recovering = false; current = null; Modes(); Update(); RefreshServices(); }
    }
}
