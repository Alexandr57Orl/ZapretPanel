using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;
using System.Windows.Threading;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

partial class PanelApp
{
    string page = "home";
    readonly string[] navigation = { "home", "library", "ai", "network", "game", "health", "events", "preferences" };
    ContentControl workspace;
    FrameworkElement gamesBody;
    Action leaveAi;
    void TestV2()
    {
        string denied = "DNS 42 мс   /   " + HttpStatus(403);
        if (ShortProbe(denied, 183) != "HTTP 403 · 183 мс" || !Advice(denied).Contains("браузере") || ProbeColor(denied) != "#FFCA80" ||
           Advice("DNS 403 мс   /   HTTP 200").Contains("отклонил") ||
           ShortProbe(HttpStatus(200), 127) != "Доступен · 127 мс" || ShortProbe(HttpStatus(302), 81) != "Переход · 81 мс" ||
           ShortProbe("DNS · адрес не найден", 4500) != "Ошибка DNS" ||
           ShortProbe("DNS 1 мс   /   ошибка TLS", 21) != "Ошибка TLS" ||
           PickProvider(new[] { new ProviderResult { Status = 403 } }) != null)
            throw new Exception("HTTP status semantics");
        var custom = new[] { "discord.com", "www.youtube.com", "example.org", "telegram.org" };
        if (ResolveServices(custom, new[] { "claude.ai", "gemini.google.com" })[2] != "claude.ai" ||
           ResolveServices(custom, null)[2] != "example.org" || ResolveServices(defaultsHosts, null)[2] != "chatgpt.com")
            throw new Exception("Service selection");
        Console.WriteLine("403, DNS timing, HTTPS, TLS, service selection and provider handling OK");
        if (PickProvider(new[] { new ProviderResult { Index = 1, Success = 1, Elapsed = 5 }, new ProviderResult { Index = 2, Success = 2, Elapsed = 35 } }).Index != 2 || PickProvider(new[] { new ProviderResult() }) != null)
            throw new Exception("Provider ranking");
        if (InternetAddress(System.Net.IPAddress.Loopback) || InternetAddress(System.Net.IPAddress.Parse("192.168.10.1")))
            throw new Exception("Local address");
        Remember("secret 192.0.2.1 / token");
        if (SafeReport().Contains("secret"))
            throw new Exception("Report privacy");
        try
        {
            ValidatePrefs(new[] { "ZapretPanel/2", "..", "1" });
            throw new Exception("Invalid backup");
        }
        catch (InvalidDataException) { }
        foreach (string id in new[] { "health", "events", "preferences", "ai", "library", "home" })
        {
            Navigate(id);
            if (page != id)
                throw new Exception("Navigation " + id);
            if (workspace.Visibility == Visibility.Visible && workspace.Content == null)
                throw new Exception("Missing " + id);
            var shell = Ui<Grid>("shell");
            shell.Background = w.Background;
            shell.Measure(new Size(956, 640));
            shell.Arrange(new Rect(0, 0, 956, 640));
            shell.UpdateLayout();
            if (id == "health" || id == "preferences")
            {
                var img = new System.Windows.Media.Imaging.RenderTargetBitmap(956, 640, 96, 96, PixelFormats.Pbgra32);
                img.Render(shell);
                var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(img));
                using (var file = File.Create(id + ".png"))
                    enc.Save(file);
            }
        }
        int windows = Application.Current.Windows.Count;
        for (int i = 0; i < 3; i++)
        {
            Navigate("ai");
            if (aiBox == null || workspace.Content != aiBox)
                throw new Exception("DNS page missing");
            Navigate("home");
            if (aiBox != null || leaveAi != null || paintAi != null || workspace.Content != null ||
                Application.Current.Windows.Count != windows)
                throw new Exception("DNS page cleanup");
        }
        Console.WriteLine("Navigation, integrity, preferences, private report and provider rating OK");
    }
    void Shell()
    {
        workspace = Ui<ContentControl>("workspace");
        WindowChrome.SetWindowChrome(w, new WindowChrome { CaptionHeight = 33, ResizeBorderThickness = new Thickness(5), GlassFrameThickness = new Thickness(0), UseAeroCaptionButtons = false });
        WindowChrome.SetIsHitTestVisibleInChrome(Ui<StackPanel>("systemButtons"), true);
        Btn("close").Click += delegate
        {
            w.Close();
        };
        Btn("minimize").Click += delegate
        {
            w.WindowState = WindowState.Minimized;
        };
        Btn("maximize").Click += delegate
        {
            w.WindowState = w.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        };
        w.StateChanged += delegate
        {
            bool max = w.WindowState == WindowState.Maximized;
            Ui<Grid>("shell").Margin = new Thickness(max ? 8 : 0);
            Btn("maximize").Content = max ? "\uE923" : "\uE922";
            Btn("maximize").ToolTip = max ? "Восстановить" : "Развернуть";
        };
        foreach (var name in navigation)
        {
            string id = name;
            Btn(id).Click += delegate
            {
                Navigate(id);
            };
        }
        Btn("engineLink").Click += delegate
        {
            Navigate("preferences");
            if (page == "preferences")
                Ui<Border>("engineCard").BringIntoView();
        };
        Btn("speedLink").Click += delegate
        {
            Navigate("network");
        };
        Btn("goProfiles").Click += delegate
        {
            Navigate("library");
        };
        Btn("dnsTile").Click += async delegate
        {
            if (relay == null || aiDirty)
            {
                Navigate("ai");
                return;
            }
            if (Notice(w, "Запросы выбранных доменов снова будут обрабатываться обычным DNS Windows.", "Выключить AI DNS?", "Выключить"))
                await ChangeAi(null, null);
        };
        Btn("recommend").Click += delegate
        {
            if (autoSearch != null)
            {
                Toggle();
                return;
            }
            if (switching || comparing || recovering)
                return;
            if (recommended == null)
            {
                Btn("compare").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                return;
            }
            int i = ProfileIndex(recommended);
            if (i < 0)
                return;
            try
            {
                if (profiles.SelectedIndex == i)
                    Save();
                else
                    profiles.SelectedIndex = i;
                if (Selected == recommended)
                    Note("Профиль сохранён для следующего запуска.");
            }
            catch (Exception e) { Error(e); }
        };
        w.PreviewKeyDown += (s, e) =>
        {
            if (Keyboard.Modifiers != ModifierKeys.Control)
                return;
            int index = (int)e.Key - (int)Key.D1;
            if (index >= 0 && index < navigation.Length)
            {
                Navigate(navigation[index]);
                e.Handled = true;
            }
        };
        PrepareSettings();
        Navigate("home");
        AiStatus(aiInfo);
    }
    void Navigate(string id)
    {
        if (changingEngine || closed || dialog != null || settings != null || switching || recovering || comparing)
            return;
        if (aiBusy && id == "ai")
            return;
        if (id == page && id == "ai" && leaveAi != null)
            return;
        if (id == "preferences")
            SettingsPage();
        if (leaveAi != null)
        {
            if (aiBusy)
                return;
            leaveAi();
            leaveAi = null;
        }
        workspace.Content = null;
        SlideMarker(page, id);
        page = id;
        if (id == "home")
            SampleQuality();
        else
            ResetQuality();
        foreach (string key in navigation)
        {
            var b = Btn(key);
            b.Background = key == id ? Color("#35304D") : Brushes.Transparent;
            b.Foreground = Color(key == id ? "#D8CBFF" : "#B4B5CB");
            b.FontWeight = key == id ? FontWeights.SemiBold : FontWeights.Normal;
        }
        Ui<DockPanel>("dashboard").Visibility = id == "home" ? Visibility.Visible : Visibility.Collapsed;
        Ui<Grid>("profilePage").Visibility = id == "library" ? Visibility.Visible : Visibility.Collapsed;
        Ui<Grid>("options").Visibility = id == "preferences" ? Visibility.Visible : Visibility.Collapsed;
        workspace.Visibility = id == "home" || id == "library" || id == "preferences" ? Visibility.Collapsed : Visibility.Visible;
        if (networkView != null && id != "network")
            networkView.Resume();
        try
        {
            if (id == "library")
            {
                Reveal();
                if (tray != null)
                    Modes();
            }
            if (id == "ai")
                AiWindow();
            if (id == "network")
                OpenNetwork();
            if (id == "game")
                Games();
            if (id == "health")
                workspace.Content = HealthPage();
            if (id == "events")
                workspace.Content = EventPage();
            if (id == "home")
                ShowSuggestion();
        }
        catch (Exception e) { Notice(w, e.Message, "Ошибка раздела"); if (id != "home") Navigate("home"); }
        if (w.IsVisible && Motion)
        {
            var target = id == "preferences" ? Ui<Grid>("options") : Ui<Grid>("pages");
            target.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(.68, 1, TimeSpan.FromMilliseconds(200)) { FillBehavior = FillBehavior.Stop });
        }
    }
    static string NetworkId(NetworkInterface[] up)
    {
        try
        {
            return NetworkId(up.Where(n => !IsHapp(n)).SelectMany(n => n.GetIPProperties().GatewayAddresses.Select(g => n.Id + "|" + g.Address)).ToList());
        }
        catch { return ""; }
    }
    static string NetworkId(List<string> identifiers)
    {
        try
        {
            if (identifiers.Count == 0)
                return "";
            try
            {
                // Invoke IDispatch directly so the first tray poll doesn't load
                // the C# dynamic binder. Keep connected names in the network key.
                var manager = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B")));
                try
                {
                    var networks = manager.GetType().InvokeMember("GetNetworks", BindingFlags.InvokeMethod, null, manager, new object[] { 1 });
                    foreach (object network in (System.Collections.IEnumerable)networks)
                        identifiers.Add((string)network.GetType().InvokeMember("GetName", BindingFlags.InvokeMethod, null, network, null));
                }
                finally { System.Runtime.InteropServices.Marshal.ReleaseComObject(manager); }
            }
            catch (System.Runtime.InteropServices.COMException) { }
            catch (ArgumentException) { }
            catch (TargetInvocationException) { }
            catch (MissingMethodException) { }
            catch (InvalidCastException) { }
            using (var hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(String.Join("|", identifiers.OrderBy(n => n, StringComparer.Ordinal)))), 0, 8).Replace("-", "");
        }
        catch { return ""; }
    }
    string recommended;
    readonly Dictionary<string, Score> suggestions = new Dictionary<string, Score>();
    void UpdateSuggestions()
    {
        suggestions.Clear();
        RefreshProfileView();
        var rows = RecentReports().Take(100).SelectMany(r => r.Rows);
        foreach (var group in rows.Where(row => row.Network.StartsWith("Сеть ")).GroupBy(row => row.Network))
        {
            var winner = Rank(group, 0).FirstOrDefault(s => s.Ok > 0);
            if (winner != null)
                suggestions[group.Key] = winner;
        }
        ShowSuggestion();
    }
    void ShowSuggestion()
    {
        string key = current == null ? "" : current.Key;
        Score best = null;
        recommended = null;
        if (!String.IsNullOrEmpty(key))
            suggestions.TryGetValue("Сеть " + key, out best);
        if (best != null)
            recommended = best.Name;
        string selected = Selected;
        bool match = best != null && recommended == selected;
        bool active = owned != null && !comparing && running == selected;
        var chosen = Label("chosen");
        chosen.Text = selected == null ? "—" : Short(selected);
        chosen.ToolTip = chosen.Text;
        Ui<Border>("profileMode").IsEnabled = owned == null && !switching && !comparing && !changingEngine && !recovering && !aiBusy;
        Btn("autoDetails").Visibility = AutoStartProfile ? Visibility.Visible : Visibility.Collapsed;
        if (AutoStartProfile)
        {
            Label("profileState").Text = "Сохранён для ручного запуска";
            ShowAutoProfile();
            return;
        }
        Label("adviceHeading").Text = "Рекомендация для этой сети";
        Label("profileState").Text = active ? "Используется сейчас" : selected != saved ? "Выбор не сохранён" : "Для следующего запуска";
        var suggestion = Label("suggestion");
        suggestion.Text = best == null ? "Нет данных за 48 ч" : match ? "✓  Уже выбран" : Short(recommended);
        suggestion.ToolTip = best == null ? null : Short(recommended);
        var info = Label("suggestionInfo");
        info.Text = best == null ? "Сравните профили, чтобы найти лучший." : Rate(best, 0) + "% успешных запросов  ·  " + best.Median + " мс  ·  за 48 ч";
        info.ToolTip = info.Text;
        var action = Btn("recommend");
        action.Visibility = match && selected == saved ? Visibility.Collapsed : Visibility.Visible;
        action.Content = best == null ? "Сравнить" : match ? "Сохранить" : "Выбрать";
        action.ToolTip = best == null ? "Сравнить профили в этой сети" : "Сохранить профиль для следующего запуска Zapret";
        action.IsEnabled = !readingReports && !changingEngine && !switching && !comparing && !recovering && !aiBusy;
    }
}
