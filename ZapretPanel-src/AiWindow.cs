using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

partial class PanelApp
{
    static string[] Zones(bool[] selected, string extra)
    {
        var all = aiZones.Where((z, i) => selected[i]).SelectMany(z => z).Concat(extra.Split(new[] { ' ', ',', ';', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries).Select(Domain)).Distinct().ToArray();
        if (all.Length == 0 || all.Length > 32)
            throw new Exception("Выберите от 1 до 32 доменов.");
        return all.Where(x => !all.Any(y => x != y && Includes(y, x))).ToArray();
    }
    static string HttpStatus(int code)
    {
        if (code == 403)
            return "HTTP 403 · проверьте в браузере";
        if (code == 451)
            return "HTTP " + code + " · доступ ограничен";
        if (code == 429)
            return "HTTP 429 · лимит запросов";
        if (code == 401)
            return "HTTP 401 · нужен вход";
        return "HTTP " + code + (code >= 500 ? " · ошибка сервера" : code >= 400 ? " · запрос отклонён" : code >= 300 ? " · перенаправление" : " · есть ответ");
    }
    static async Task<string> Diagnose(string host)
    {
        var watch = Stopwatch.StartNew();
        try
        {
            var addresses = await Bounded(Task.Run(() => Dns.GetHostAddresses(host)), 4500);
            if (addresses.Length == 0 || addresses.All(ip => IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any)))
                return "DNS · нет внешнего адреса";
        }
        catch (TimeoutException) { return "DNS · время ожидания истекло"; }
        catch { return "DNS · адрес не найден"; }
        string prefix = "DNS " + watch.ElapsedMilliseconds + " мс   /   ";
        var req = (HttpWebRequest)WebRequest.Create("https://" + host + "/");
        req.Method = "HEAD";
        req.Proxy = null;
        req.AllowAutoRedirect = false;
        req.Timeout = req.ReadWriteTimeout = 5500;
        try
        {
            using (var res = (HttpWebResponse)await Bounded(req.GetResponseAsync(), 6000))
                return prefix + HttpStatus((int)res.StatusCode);
        }
        catch (WebException e)
        {
            using (var res = e.Response as HttpWebResponse)
            {
                if (res != null)
                    return prefix + HttpStatus((int)res.StatusCode);
                if (e.Status == WebExceptionStatus.TrustFailure || e.Status == WebExceptionStatus.SecureChannelFailure)
                    return prefix + "ошибка TLS";
                return prefix + "нет соединения HTTPS";
            }
        }
        catch (TimeoutException) { req.Abort(); return prefix + "тайм-аут HTTPS"; }
        catch { return prefix + "сбой HTTPS"; }
    }
    bool resumeAi;
    void AiWindow(bool preview = false)
    {
        if (aiBox != null)
        {
            aiBox.Activate();
            return;
        }
        if (switching || comparing || settings != null || dialog != null)
            return;
        var box = new Window
        {
            Title = "Zapret  /  AI DNS",
            Width = 750,
            Height = Math.Min(730, SystemParameters.WorkArea.Height - 28),
            MinWidth = 680,
            MinHeight = 450,
            FontSize = 14,
            FontFamily = w.FontFamily,
            Background = w.Background,
            Foreground = w.Foreground,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        aiBox = box;
        box.Resources.MergedDictionaries.Add(w.Resources);
        var body = new DockPanel { Margin = new Thickness(24, 16, 24, 20) };
        box.Content = body;
        var footer = new StackPanel();
        DockPanel.SetDock(footer, Dock.Bottom);
        body.Children.Add(footer);
        var state = UiText("", 14, "#7CE5C6");
        state.Margin = new Thickness(0, 10, 0, 12);
        footer.Children.Add(state);
        var restart = new Border
        {
            Background = Color("#302845"),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 9, 12, 9),
            Margin = new Thickness(0, 0, 0, 12),
            Child = UiText("Если сайт не открывается, полностью закройте браузер и запустите его снова.", 13, "#E2D6FF")
        };
        footer.Children.Add(restart);
        var bar = new DockPanel();
        footer.Children.Add(bar);
        var toggleDns = UiButton("Включить AI DNS");
        toggleDns.Background = Color("#BCA6FF");
        toggleDns.Foreground = Color("#211833");
        toggleDns.Margin = new Thickness(0);
        DockPanel.SetDock(toggleDns, Dock.Right);
        bar.Children.Add(toggleDns);
        var check = UiButton("Проверить сайты");
        var best = UiButton("Подобрать DNS");
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        bar.Children.Add(actions);
        actions.Children.Add(check);
        actions.Children.Add(best);
        var panel = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
        body.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = panel });
        panel.Children.Add(UiText("DNS для нейросетей", 23, "#F5F4FF"));
        var intro = UiText("Только выбранные домены и поддомены во всех приложениях с системным DNS. Провайдер видит эти имена. При работе Happ включается пауза.");
        intro.Margin = new Thickness(0, 5, 0, 15);
        panel.Children.Add(intro);
        var providers = new System.Windows.Controls.Primitives.UniformGrid { Columns = 5 };
        var providerButtons = dnsNames.Select(x => UiButton(x)).ToArray();
        panel.Children.Add(providers);
        var custom = UiInput("https://dns.example.org/dns-query");
        custom.Margin = new Thickness(0, 8, 0, 0);
        panel.Children.Add(custom);
        var report = UiText("Подбор проверит DNS и HTTPS первого домена без изменения настроек Windows.");
        report.Margin = new Thickness(0, 8, 0, 12);
        panel.Children.Add(report);
        var list = new StackPanel();
        panel.Children.Add(new Border { Background = Color("#1B1C25"), CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 7, 14, 9), Child = list });
        var choices = new List<CheckBox>();
        var labels = new List<TextBlock>();
        Action<string, string> add = (title, tip) =>
        {
            var row = new DockPanel { Height = 32 };
            list.Children.Add(row);
            var pick = new CheckBox { Content = title, ToolTip = tip, Foreground = w.Foreground, VerticalAlignment = VerticalAlignment.Center, Width = 194, VerticalContentAlignment = VerticalAlignment.Center };
            choices.Add(pick);
            row.Children.Add(pick);
            var label = UiText(tip.Split(',')[0]);
            label.TextWrapping = TextWrapping.NoWrap;
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            labels.Add(label);
            row.Children.Add(label);
        };
        for (int i = 0; i < aiNames.Length; i++)
            add(aiNames[i], String.Join(", ", aiZones[i]));
        var more = UiInput("Домены через запятую, без https://");
        more.Margin = new Thickness(0, 4, 0, 0);
        var extraTitle = UiText("Свои домены через запятую");
        extraTitle.Margin = new Thickness(0, 10, 0, 0);
        panel.Children.Add(extraTitle);
        panel.Children.Add(more);
        var slot = new ComboBox { ItemsSource = new[] { "Набор 1", "Набор 2", "Набор 3" }, SelectedIndex = 0, Width = 132, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(10, 8, 10, 8) };
        var remember = UiButton("Запомнить выбор");
        var useSet = UiButton("Загрузить набор");
        var sets = ActionRow(slot, remember, useSet);
        panel.Children.Add(sets);
        var hint = UiText("HTTP 403 означает отказ на запрос панели без входа. Проверьте сайт в браузере. Это не доказывает сбой DNS. Собственный DNS браузера может обходить правила Windows.");
        hint.Margin = new Thickness(0, 9, 0, 0);
        panel.Children.Add(hint);
        int index = 0;
        bool checking = false, leaving = false;
        Action<int> select = i =>
        {
            index = i;
            custom.Visibility = i == 4 ? Visibility.Visible : Visibility.Collapsed;
            for (int j = 0; j < 5; j++)
            {
                providerButtons[j].Background = Color(j == index ? "#463867" : "#282A37");
                providerButtons[j].Foreground = Color(j == index ? "#E2D6FF" : "#C6C7DB");
            }
        };
        for (int j = 0; j < 5; j++)
        {
            int n = j;
            providers.Children.Add(providerButtons[j]);
            providerButtons[j].Click += delegate
            {
                select(n);
            };
        }
        string file = AiPath("ai-dns.ini");
        string[] prefs = null;
        try
        {
            if (File.Exists(file))
                prefs = File.ReadAllLines(file);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        if (prefs == null || prefs.Length != 4 || !int.TryParse(prefs[0], out index) || index < 0 || index > 4 || prefs[1].Length != choices.Count)
            prefs = new[] { "0", "1110000", "", "" };
        select(int.Parse(prefs[0]));
        custom.Text = prefs[2];
        more.Text = prefs[3];
        for (int i = 0; i < choices.Count; i++)
            choices[i].IsChecked = prefs[1][i] == '1';
        Func<bool[]> selected = () => choices.Select(c => c.IsChecked == true).ToArray();
        Action save = () =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllLines(file, new[] { index.ToString(), String.Concat(selected().Select(b => b ? "1" : "0")), index == 4 ? Endpoint(custom.Text, new string[0]) : "", more.Text.Trim() });
        };
        Func<string> setPath = () => AiPath("ai-set-" + slot.SelectedIndex + ".txt");
        remember.Click += delegate
        {
            try
            {
                Zones(selected(), more.Text);
                string target = setPath();
                if (File.Exists(target) && !Notice(w, "Заменить домены и выбранные сервисы в этом наборе?", "Сохранить набор", "Заменить"))
                    return;
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllLines(target, new[] { String.Concat(selected().Select(b => b ? "1" : "0")), more.Text.Trim() });
                report.Text = "Набор сохранён на этом компьютере.";
            }
            catch (Exception e) { report.Text = e.Message; }
        };
        useSet.Click += delegate
        {
            try
            {
                if (!File.Exists(setPath()))
                {
                    report.Text = "Набор пока пуст.";
                    return;
                }
                var values = File.ReadAllLines(setPath());
                if (values.Length != 2 || values[0].Length != choices.Count || values[1].Length > 512)
                    throw new InvalidDataException("Проверьте файл набора.");
                var flags = values[0].Select(c => c == '1').ToArray();
                Zones(flags, values[1]);
                for (int i = 0; i < choices.Count; i++)
                    choices[i].IsChecked = flags[i];
                more.Text = values[1];
                report.Text = "Набор загружен. Проверьте выбор перед включением.";
            }
            catch (Exception e) { report.Text = e.Message; }
        };
        if (!preview && !resumeAi && relay == null && !aiPaused && !aiDirty && current != null && !String.IsNullOrEmpty(current.Key) && index < 4)
        {
            try
            {
                string match = File.ReadLines(AiPath("ai-networks.txt")).Take(32).FirstOrDefault(line => line.StartsWith(current.Key + " "));
                int provider;
                if (match != null && int.TryParse(match.Substring(current.Key.Length + 1), out provider) && provider >= 0 && provider < 4)
                {
                    select(provider);
                    report.Text = "Для этой сети ранее использовался " + dnsNames[provider] + ".";
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        resumeAi = false;
        paintAi = () =>
        {
            bool active = relay != null || aiPaused || aiDirty;
            restart.Visibility = relay != null && !aiBusy && !aiPaused && !aiDirty ? Visibility.Visible : Visibility.Collapsed;
            bool edit = !checking && !aiBusy && !active;
            sets.IsEnabled = providers.IsEnabled = custom.IsEnabled = more.IsEnabled = best.IsEnabled = edit;
            foreach (var c in choices)
                c.IsEnabled = edit;
            check.IsEnabled = toggleDns.IsEnabled = !checking && !aiBusy;
            toggleDns.Content = aiBusy ? "Подождите…" : aiDirty ? "Восстановить" : active ? "Отключить AI DNS" : "Включить AI DNS";
            state.Foreground = Color(aiDirty || (!active && !aiBusy && aiInfo != "Выключен") ? "#FFCA80" : relay != null ? "#7CE5C6" : "#C6C7DB");
            state.Text = aiInfo + (relay != null && !aiBusy ? "  ·  запросов через панель " + relay.Requests : "");
        };
        paintAi();
        best.Click += async delegate
        {
            try
            {
                string domain = Zones(selected(), more.Text)[0];
                if (!Notice(w, "Дважды запросить адрес " + domain + " у четырёх провайдеров и проверить HTTPS через полученные адреса без входа? Провайдеры увидят домен и ваш IP.", "Сравнить DNS", "Сравнить"))
                    return;
                checking = true;
                paintAi();
                report.Text = "Сравниваем ответы для " + domain + "…";
                var tests = await Task.WhenAll(dnsUrls.Select((u, n) => ProbeProvider(n, domain)));
                if (leaving)
                    return;
                var winner = PickProvider(tests);
                if (winner != null)
                    select(winner.Index);
                report.Text = (tests.Any(t => t.Status == 403) ? "403 · проверьте в браузере. " : "") + (winner == null ? "Нет HTTP 2xx/3xx. Выбор сохранён. " : "Выбран " + dnsNames[winner.Index] + ". ") +
                 String.Join("   ·   ", tests.Select(t => t.Description()));
            }
            catch (Exception e) { report.Text = e.Message; }
            finally { checking = false; if (!leaving) paintAi(); }
        };
        check.Click += async delegate
        {
            try
            {
                Zones(selected(), more.Text);
                checking = true;
                paintAi();
                var tasks = new List<Task>();
                for (int i = 0; i < choices.Count; i++)
                {
                    if (choices[i].IsChecked != true)
                    {
                        labels[i].Text = aiZones[i][0];
                        labels[i].ToolTip = null;
                        labels[i].Foreground = Color("#B5B6CE");
                        continue;
                    }
                    tasks.Add(ShowDiagnosis(labels[i], aiZones[i][0]));
                }
                var extra = more.Text.Split(new[] { ',', ' ', ';', '\t' }, StringSplitOptions.RemoveEmptyEntries).Select(Domain).Distinct().ToArray();
                report.Text = "Проверяем DNS и HTTPS…";
                await Task.WhenAll(tasks);
                var lines = new List<string>();
                for (int i = 0; !leaving && i < extra.Length; i += 4)
                    lines.AddRange(await Task.WhenAll(extra.Skip(i).Take(4).Select(async name => name + "  " + await Diagnose(name))));
                report.Text = lines.Count == 0 ? "Проверено в " + DateTime.Now.ToString("HH:mm") + " через текущие настройки Windows." : String.Join("\n", lines);
            }
            catch (Exception e) { report.Text = e.Message; }
            finally { checking = false; if (!leaving) paintAi(); }
        };
        toggleDns.Click += async delegate
        {
            try
            {
                if (!Admin())
                {
                    if (!aiDirty)
                        Zones(selected(), more.Text);
                    AdminPage("ai", aiDirty ? null : save);
                    return;
                }
                if (relay != null || aiPaused || aiDirty)
                {
                    await ChangeAi(null, null);
                    return;
                }
                var zones = Zones(selected(), more.Text);
                string url = Endpoint(index == 4 ? custom.Text : dnsUrls[index], zones);
                if (!Notice(w, "Провайдер " + new Uri(url).Host + " получит запросы для этих доменов и их поддоменов через HTTPS.\n\n" + String.Join(", ", zones) + "\n\nПанель добавит временные правила Windows и очистит кэш DNS. При выходе правила будут удалены.", "Включить AI DNS?", "Включить"))
                    return;
                save();
                if (await ChangeAi(url, zones) && index < 4 && current != null && !String.IsNullOrEmpty(current.Key))
                {
                    string profilesFile = AiPath("ai-networks.txt");
                    string key = current.Key + " ";
                    var recent = File.Exists(profilesFile) ? File.ReadLines(profilesFile).Where(line => !line.StartsWith(key)).Take(31).ToArray() : new string[0];
                    File.WriteAllLines(profilesFile, new[] { key + index }.Concat(recent));
                }
            }
            catch (Exception e) { Notice(w, e.Message, "AI DNS"); }
        };

        try
        {
            if (preview)
            {
                if (restart.Visibility != Visibility.Collapsed)
                    throw new Exception("Unexpected DNS restart hint");
                restart.Visibility = Visibility.Visible;
                state.Text = "Включён  ·  " + new Uri(dnsUrls[index]).Host;
                toggleDns.Content = "Отключить AI DNS";
                box.Content = null;
                body.Resources = box.Resources;
                body.Background = box.Background;
                PreviewAi(body);
            }
            else
            {
                box.Content = null;
                body.Margin = new Thickness(0);
                workspace.Content = body;
                leaveAi = () => { leaving = true; aiBox = null; paintAi = null; };
            }
        }
        finally { if (leaveAi == null) { aiBox = null; paintAi = null; } }
    }
    static async Task ShowDiagnosis(TextBlock label, string host)
    {
        label.Text = "Проверяем…";
        label.Text = await Diagnose(host);
        label.ToolTip = host + "  ·  " + label.Text;
        label.Foreground = Color(ProbeColor(label.Text));
    }
    void PreviewAi(DockPanel body)
    {
        System.Windows.Documents.TextElement.SetForeground(body, w.Foreground);
        System.Windows.Documents.TextElement.SetFontSize(body, 14);
        System.Windows.Documents.TextElement.SetFontFamily(body, w.FontFamily);
        body.Measure(new Size(740, 680));
        body.Arrange(new Rect(0, 0, 740, 680));
        body.UpdateLayout();
        var image = new System.Windows.Media.Imaging.RenderTargetBitmap(740, 680, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        image.Render(body);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
        using (var f = File.Create("ai.png"))
            encoder.Save(f);
    }
}
