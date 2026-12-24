using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

partial class PanelApp
{
    static readonly string[] serviceIds = { "discord", "youtube", "chatgpt", "telegramStatus" };
    static readonly string[] defaultsHosts = { "discord.com", "www.youtube.com", "chatgpt.com", "telegram.org" };
    static readonly string[] defaultsTitles = { "Discord", "YouTube", "ChatGPT", "Telegram" };
    string[] serviceHosts = defaultsHosts;
    bool autoServices, followAi, checkingServices;
    int serviceGeneration;

    static string ProbeColor(string result)
    {
        if (result.Contains("HTTP 2"))
            return "#7CE5C6";
        if (result.Contains("HTTP "))
            return "#FFCA80";
        return "#FF9199";
    }
    static string ShortProbe(string result, long elapsed)
    {
        int i = result.IndexOf("HTTP ", StringComparison.Ordinal);
        if (i < 0)
            return result.StartsWith("DNS ·") ? "Ошибка DNS" : result.Contains("TLS") ? "Ошибка TLS" : result.Contains("тайм-аут") ? "Тайм-аут" : "Нет соединения";
        string code = result.Substring(i + 5, 3);
        string status = code.StartsWith("2") ? "Доступен" : code.StartsWith("3") ? "Переход" : "HTTP " + code;
        return status + " · " + elapsed + " мс";
    }
    string[] CurrentHosts()
    {
        return ResolveServices(serviceHosts, followAi && relay != null ? activeZones : null);
    }
    static string[] ResolveServices(string[] serviceHosts, string[] activeZones)
    {
        var hosts = (string[])serviceHosts.Clone();
        if (activeZones != null)
        {
            var match = aiZones.FirstOrDefault(z => activeZones.Contains(z[0]));
            if (match != null)
                hosts[2] = match[0];
        }
        return hosts;
    }
    void ServiceLabels(string[] hosts, string status)
    {
        for (int i = 0; i < 4; i++)
        {
            string id = serviceIds[i], host = hosts[i];
            int index = Array.IndexOf(defaultsHosts, host);
            int ai = Array.FindIndex(aiZones, z => z[0] == host);
            var title = Label(id + "Name");
            title.Text = index >= 0 ? defaultsTitles[index] : ai >= 0 ? aiNames[ai] : host;
            title.ToolTip = host;
            Ui<Border>(id + "Icon").Visibility = host == defaultsHosts[i] ? Visibility.Visible : Visibility.Collapsed;
            title.Width = host == defaultsHosts[i] ? 73 : 105;
            var label = Label(id);
            label.Text = status == "Нет замера" ? "—" : status;
            label.ToolTip = host;
            label.Foreground = Color("#B5B6CE");
        }
    }
    async void RefreshServices()
    {
        int generation = ++serviceGeneration;
        checkingServices = false;
        ServiceLabels(CurrentHosts(), "Нет замера");
        Label("probeInfo").Text = autoServices ? "Ожидаем обновления подключения…" : "Для нового замера нажмите «Проверить»";
        Modes();
        if (!autoServices)
            return;
        await Task.Delay(1500);
        if (closed || quitting || generation != serviceGeneration)
            return;
        if (switching || aiBusy || comparing || recovering || changingEngine)
        {
            Label("probeInfo").Text = "После завершения операции нажмите «Проверить»";
            return;
        }
        await Probe();
    }
    async Task Probe()
    {
        int generation = ++serviceGeneration;
        checkingServices = true;
        var hosts = CurrentHosts();
        try
        {
            Modes();
            ServiceLabels(hosts, "Проверяем…");
            Label("probeInfo").Text = "Проверяем DNS и HTTPS без входа…";
            var times = new long[hosts.Length];
            var results = await Task.WhenAll(hosts.Select(async (host, index) =>
            {
                var timer = System.Diagnostics.Stopwatch.StartNew();
                string answer = await Diagnose(host);
                times[index] = timer.ElapsedMilliseconds;
                return answer;
            }));
            if (closed || generation != serviceGeneration)
                return;
            for (int i = 0; i < 4; i++)
            {
                var label = Label(serviceIds[i]);
                string result = results[i];
                label.Text = ShortProbe(result, times[i]);
                label.Foreground = Color(ProbeColor(result));
                label.ToolTip = hosts[i] + " · всего " + times[i] + " мс · " + result + "\n" + Advice(result);
            }
            Label("probeInfo").Text = "Проверено в " + DateTime.Now.ToString("HH:mm:ss") + " · " +
             (results.Any(r => r.Contains("HTTP 403")) ? "403 · Сайт отклонил запрос панели. Проверьте в браузере." : "DNS и HTTPS без входа · Подробности при наведении");
        }
        catch (Exception e)
        {
            if (!closed && generation == serviceGeneration)
            {
                ServiceLabels(hosts, "Нет замера");
                Label("probeInfo").Text = "Проверка не завершена. Повторите позже.";
                Log("probe " + e.GetType().Name);
            }
        }
        finally { if (!closed && generation == serviceGeneration) { checkingServices = false; Modes(); } }
    }
    void ReadServiceSettings()
    {
        string path = AiPath("services.ini");
        try
        {
            if (File.Exists(path))
            {
                var lines = File.ReadAllLines(path);
                if (lines.Length == 6)
                {
                    serviceHosts = lines.Take(4).Select(Domain).ToArray();
                    autoServices = lines[4] == "1";
                    followAi = lines[5] == "1";
                }
            }
        }
        catch (Exception e) { Log("services " + e.GetType().Name); }
        ServiceLabels(CurrentHosts(), "Нет замера");
    }
    void ServiceSettings(StackPanel other)
    {
        string path = AiPath("services.ini");
        var box = new StackPanel();
        other.Children.Add(PanelCard(box));
        box.Children.Add(CardTitle("Доступность сервисов"));
        box.Children.Add(UiText("Четыре домена на главной. Укажите адреса без https:// и пути."));
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
        box.Children.Add(grid);
        var fields = serviceHosts.Select(host => UiInput("Домен для проверки HTTPS")).ToArray();
        for (int i = 0; i < 4; i++)
        {
            fields[i].Text = serviceHosts[i];
            fields[i].Margin = new Thickness(0, 6, 8, 4);
            grid.Children.Add(fields[i]);
        }
        var follow = Option("При активном AI DNS показывать первый выбранный AI-сервис в третьем поле", followAi);
        var auto = Option("Проверять сайты после переключения Zapret, Happ или AI DNS", autoServices);
        box.Children.Add(follow);
        box.Children.Add(auto);
        var save = UiButton("Сохранить");
        var reset = UiButton("По умолчанию");
        Primary(save);
        box.Children.Add(ActionRow(save, reset));
        var msg = StatusLine("Изменения вступят в силу после сохранения.");
        box.Children.Add(msg);
        reset.Click += delegate
        {
            for (int i = 0; i < 4; i++)
                fields[i].Text = defaultsHosts[i];
            auto.IsChecked = follow.IsChecked = false;
            msg.Text = "Нажмите «Сохранить», чтобы применить.";
        };
        save.Click += delegate
        {
            try
            {
                var hosts = fields.Select(field => Domain(field.Text)).ToArray();
                File.WriteAllLines(path, hosts.Concat(new[] { auto.IsChecked == true ? "1" : "0", follow.IsChecked == true ? "1" : "0" }));
                serviceHosts = hosts;
                autoServices = auto.IsChecked == true;
                followAi = follow.IsChecked == true;
                msg.Text = "Список сохранён.";
                Notify(msg.Text, Feedback.Success);
                RefreshServices();
            }
            catch (Exception e) { msg.Text = e.Message; }
        };
    }
}
