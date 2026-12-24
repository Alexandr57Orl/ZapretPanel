using System;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

partial class PanelApp
{
    enum SmartMode
    {
        Off, Ask, Auto
    }
    enum Reach
    {
        Unknown, Reply, Missing
    }
    sealed class LinkWatch
    {
        public int Discord, Youtube;
        public bool Alert;
        public bool StillMissing(Reach[] pair)
        {
            return (Discord == 3 && pair[0] == Reach.Missing) || (Youtube == 3 && pair[1] == Reach.Missing);
        }
        public void Sample(Reach discord, Reach youtube, bool online)
        {
            Discord = online && discord == Reach.Missing ? Math.Min(3, Discord + 1) : 0;
            Youtube = online && youtube == Reach.Missing ? Math.Min(3, Youtube + 1) : 0;
            Alert = Discord == 3 || Youtube == 3;
        }
        public string Problem
        {
            get
            {
                return Discord == 3 && Youtube == 3 ? "Оба сервиса недоступны" : Discord == 3 ? "Discord не отвечает" : "YouTube не отвечает";
            }
        }
    }

    SmartMode smartMode;
    LinkWatch linkWatch = new LinkWatch();
    Process watched;
    string watchedNetwork, smartStatus, repairedNetwork;
    bool sampling, repairing;
    TimeSpan nextSample, nextRepair;
    Popup smartPopup;
    static string SmartPreference(SmartMode mode)
    {
        return mode == SmartMode.Auto ? "repair " : mode == SmartMode.Ask ? "askRepair " : "";
    }
    static SmartMode ReadSmartMode(string prefs)
    {
        var words = prefs.Split(' ');
        return words.Contains("repair") ? SmartMode.Auto : words.Contains("askRepair") ? SmartMode.Ask : SmartMode.Off;
    }
    void SetupSmartLink(string prefs)
    {
        smartMode = ReadSmartMode(prefs);
        var button = Btn("smartLink");
        smartPopup = new Popup
        {
            PlacementTarget = button,
            Placement = PlacementMode.Bottom,
            StaysOpen = false,
            AllowsTransparency = true,
            VerticalOffset = 6
        };
        button.Click += delegate
        {
            smartPopup.Child = SmartCard();
            smartPopup.IsOpen = true;
        };
        w.Deactivated += delegate
        {
            smartPopup.IsOpen = false;
        };
        button.IsVisibleChanged += delegate
        {
            if (!button.IsVisible)
                smartPopup.IsOpen = false;
        };
        w.PreviewKeyDown += (s, e) =>
        {
            if (smartPopup.IsOpen && e.Key == Key.Escape)
            {
                smartPopup.IsOpen = false;
                e.Handled = true;
            }
        };
    }
    Border SmartCard()
    {
        var body = new StackPanel { Width = 342 };
        var title = UiText("Умная связь", 20, "#79EBC8");
        title.FontWeight = FontWeights.SemiBold;
        body.Children.Add(title);
        var hint = UiText("Связь прервалась? Подберём новый профиль для Discord и YouTube.", 15, "#F6F6FC");
        hint.Margin = new Thickness(0, 5, 0, 10);
        body.Children.Add(hint);
        if (linkWatch.Alert)
        {
            var retry = UiButton("Проверить и подобрать снова");
            retry.IsEnabled = !sampling;
            retry.Click += delegate
            {
                smartPopup.IsOpen = false;
                WatchSmartLink(true);
            };
            body.Children.Add(retry);
        }
        foreach (SmartMode mode in Enum.GetValues(typeof(SmartMode)))
        {
            var choice = mode;
            bool selected = mode == smartMode;
            var option = UiButton((selected ? "✓   " : "     ") + new[] { "Выключено", "Предложить замену", "Восстанавливать автоматически" }[(int)mode]);
            option.HorizontalContentAlignment = HorizontalAlignment.Left;
            option.Margin = new Thickness(0, 3, 0, 3);
            option.Foreground = Color(selected ? "#79EBC8" : "#F6F6FC");
            option.Background = Color(selected ? "#152E2C" : "#2C2E3A");
            option.Click += delegate
            {
                smartPopup.IsOpen = false;
                if (switching || smartMode == choice)
                    return;
                var before = smartMode;
                smartMode = choice;
                if (!SaveDesktop())
                    smartMode = before;
                ResetWatch();
                Modes();
                if (smartMode != SmartMode.Off && !AutoStartProfile)
                    Note("Выберите «Автоподбор» перед запуском Zapret.");
            };
            body.Children.Add(option);
        }
        var detail = UiText("Предложим или сменим профиль только после трёх сбоев подряд при доступном интернете. На время смены Zapret отключится.");
        detail.Margin = new Thickness(0, 9, 0, 6);
        body.Children.Add(detail);
        body.Children.Add(UiText(SmartHint(), 13, "#C5AEFF"));
        var route = UiText("HTTPS без прокси каждые 30 с · при сбое дополнительный запрос к www.microsoft.com", 12);
        route.Margin = new Thickness(0, 10, 0, 0);
        body.Children.Add(route);
        return new Border
        {
            Child = body,
            Background = Color("#1A1B23"),
            BorderBrush = Color("#464858"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(17)
        };
    }
    string SmartHint()
    {
        if (smartMode == SmartMode.Off)
            return "Фоновые проверки выключены";
        if (!AutoStartProfile)
            return "Для запуска выберите «Автоподбор»";
        if (repairing)
            return "Ищем замену профилю…";
        if (owned == null)
            return "Начнём после запуска Zapret";
        if (linkWatch.Alert && (smartMode == SmartMode.Ask || repairedNetwork == CurrentNetwork || clock.Elapsed < nextRepair))
            return linkWatch.Problem + " · замена по запросу";
        return smartStatus ?? "Ожидаем проверку сети";
    }
    void PaintSmartLink(bool locked)
    {
        var button = Btn("smartLink");
        button.IsEnabled = !locked;
        if (locked && smartPopup != null)
            smartPopup.IsOpen = false;
        bool alert = linkWatch.Alert && watched != null && watched == owned && !locked;
        button.Content = alert ? "Сбой связи  ▾" : repairing ? "Восстановление…" :
            smartMode == SmartMode.Off ? "Умная связь  ▾" : smartMode == SmartMode.Auto ? "Умная связь · авто  ▾" : "Умная связь · совет  ▾";
        button.Foreground = Color(alert ? "#FFCA80" : smartMode == SmartMode.Off ? "#C5AEFF" : "#79EBC8");
        button.ToolTip = SmartHint();
    }

    static bool SmartNetwork(Snapshot state, string network)
    {
        return state != null && state.Route && state.Vpn == VPN.Off && !String.IsNullOrEmpty(state.Key) && NetworkLabel(state) == network;
    }
    bool CanWatch()
    {
        return smartMode != SmartMode.Off && AutoStartProfile && !closed && !quitting && !switching && !comparing &&
            !changingEngine && !recovering && !aiBusy && aiBox == null && settings == null && dialog == null &&
            trace == null && !readingReports && owned != null && !owned.HasExited && SmartNetwork(current, CurrentNetwork);
    }
    void ResetWatch()
    {
        if (watched == null)
            return;
        linkWatch = new LinkWatch();
        watched = null;
        smartStatus = null;
    }
    // A server error, rate limit or certificate problem is not evidence that a different profile will help.
    static Task<Reach[]> CheckSmartServices()
    {
        return Task.WhenAll(SmartProbe(defaultsHosts[0]), SmartProbe(defaultsHosts[1]));
    }
    static async Task<Reach> SmartProbe(string host)
    {
        var request = ComparisonRequest("https://" + host + "/");
        request.Method = "HEAD";
        try
        {
            using (var response = (HttpWebResponse)await Bounded(request.GetResponseAsync(), 6500))
                return (int)response.StatusCode < 400 ? Reach.Reply : Reach.Unknown;
        }
        catch (TimeoutException) { request.Abort(); return Reach.Missing; }
        catch (WebException e)
        {
            if (e.Response != null)
                e.Response.Close();
            switch (e.Status)
            {
                case WebExceptionStatus.Timeout:
                case WebExceptionStatus.ConnectFailure:
                case WebExceptionStatus.ConnectionClosed:
                case WebExceptionStatus.ReceiveFailure:
                    return Reach.Missing;
                default:
                    return Reach.Unknown;
            }
        }
    }
    void SmartMessage(string message, Feedback kind)
    {
        Notify(message, kind);
        if (!w.IsVisible || w.WindowState == WindowState.Minimized)
            tray.ShowBalloonTip(4500, "Умная связь", message, System.Windows.Forms.ToolTipIcon.Info);
    }
    static bool ShouldRepair(SmartMode mode, bool requested, bool alert, bool attempted, TimeSpan now, TimeSpan earliest)
    {
        return alert && mode != SmartMode.Off && (requested || (mode == SmartMode.Auto && !attempted && now >= earliest));
    }
    async void WatchSmartLink(bool requested = false)
    {
        if (!CanWatch())
        {
            ResetWatch();
            return;
        }
        var now = clock.Elapsed;
        if (watched != owned || watchedNetwork != CurrentNetwork || now > nextSample + TimeSpan.FromSeconds(45))
        {
            ResetWatch();
            watched = owned;
            watchedNetwork = CurrentNetwork;
            nextSample = now + TimeSpan.FromSeconds(30);
        }
        if (sampling || checkingServices || (requested ? !linkWatch.Alert : now < nextSample))
            return;
        sampling = true;
        var session = linkWatch;
        nextSample = now + TimeSpan.FromSeconds(30);
        try
        {
            var pair = await CheckSmartServices();
            bool lost = pair.Contains(Reach.Missing);
            bool online = !lost || await SmartProbe("www.microsoft.com") == Reach.Reply;
            if (session != linkWatch || !CanWatch() || watched != owned || watchedNetwork != CurrentNetwork || clock.Elapsed > nextSample)
                return;
            bool alerted = linkWatch.Alert;
            linkWatch.Sample(pair[0], pair[1], online);
            if (pair.All(r => r == Reach.Reply) && repairedNetwork == watchedNetwork)
                repairedNetwork = null;
            int misses = Math.Max(linkWatch.Discord, linkWatch.Youtube);
            smartStatus = !online ? "Интернет не подтверждён. Профиль сохранён." :
                linkWatch.Alert ? linkWatch.Problem : misses > 0 ? "Повторяем проверку · " + misses + "/3" :
                pair.Contains(Reach.Unknown) ? "Результат неясен. Профиль сохранён." : "Discord и YouTube отвечают";
            if (!linkWatch.Alert)
            {
                if (requested)
                    SmartMessage(smartStatus, Feedback.Info);
                return;
            }
            if (!ShouldRepair(smartMode, requested, linkWatch.Alert, repairedNetwork == watchedNetwork, clock.Elapsed, nextRepair))
            {
                if (!alerted)
                    SmartMessage(linkWatch.Problem + ". Откройте «Умную связь» для подбора.", Feedback.Warning);
                return;
            }
            await RepairLink();
        }
        catch (Exception e)
        {
            ResetWatch();
            Log("smart link " + e.GetType().Name);
        }
        finally
        {
            sampling = false;
            if (!closed)
                Modes();
        }
    }
    // Never start another process if the original was not stopped, or if the user cancelled.
    static async Task<bool> RollbackLink(bool replaced, bool cancelled, Func<Task> stop,
        Func<Task<bool>> safe, Func<Task<bool>> restart)
    {
        if (!replaced)
            return false;
        await stop();
        if (cancelled || !await safe())
            return false;
        bool restored = false;
        Exception failure = null;
        try
        {
            restored = await restart();
        }
        catch (Exception e) { failure = e; }
        if (!restored)
            await stop();
        if (failure != null)
            throw new InvalidOperationException("Ошибка возврата профиля.", failure);
        return restored;
    }
    async Task RepairLink()
    {
        var original = owned;
        string previous = running, network = CurrentNetwork;
        repairedNetwork = network;
        nextRepair = clock.Elapsed + TimeSpan.FromMinutes(10);
        repairing = switching = true;
        ++revision;
        poll = null;
        try
        {
            Exception failure;
            try
            {
                transition = "zapret-on";
                await StartAutomatic(previous, network);
                return;
            }
            catch (Exception e) { failure = e; }
            bool cancelled = failure is OperationCanceledException;
            string message = cancelled ? "Подбор отменён." : "Не удалось сменить профиль.";
            try
            {
                bool restored = await RollbackLink(owned != original, cancelled, async () =>
                {
                    await StopOwnedAsync();
                    autoResult = null;
                }, async () => !closed && !quitting && SmartNetwork(await Inspect(), network), async () =>
                {
                    await Bounded(Task.Run(() => { RequireFree(); return true; }), 5000);
                    StartEngine(Arguments(previous));
                    running = previous;
                    await Task.Delay(1500);
                    return SmartNetwork(await Inspect(), network) && !owned.HasExited;
                });
                if (restored)
                    message = "Вернули «" + Short(previous) + "». Проверьте доступность сервисов.";
            }
            catch (Exception e)
            {
                Log("smart rollback " + e.GetType().Name);
                message = "Проверьте состояние Zapret перед повторным запуском.";
            }
            if (owned == null)
                message += " Zapret выключен.";
            Log("smart search " + failure.GetType().Name);
            SmartMessage(message, cancelled ? Feedback.Info : Feedback.Warning);
        }
        finally
        {
            transition = null;
            repairing = switching = false;
            current = null;
            poll = null;
            ResetWatch();
            Modes();
            Update();
            RefreshServices();
        }
    }

    void TestSmartLink()
    {
        int stopped = 0, restarted = 0;
        Func<Task> stop = () => { stopped++; return Task.FromResult(true); };
        Func<Task<bool>> safe = () => Task.FromResult(true);
        Func<Task<bool>> restart = () => { restarted++; return Task.FromResult(true); };
        if (RollbackLink(false, false, stop, safe, restart).GetAwaiter().GetResult() ||
            RollbackLink(true, true, stop, safe, restart).GetAwaiter().GetResult() ||
            RollbackLink(true, false, stop, () => Task.FromResult(false), restart).GetAwaiter().GetResult() ||
            !RollbackLink(true, false, stop, safe, restart).GetAwaiter().GetResult() ||
            RollbackLink(true, false, stop, safe, () => Task.FromResult(false)).GetAwaiter().GetResult() ||
            stopped != 5 || restarted != 1)
            throw new Exception("Smart link rollback");
        foreach (SmartMode mode in Enum.GetValues(typeof(SmartMode)))
            if (ReadSmartMode("hotkey " + SmartPreference(mode) + "autotest") != mode)
                throw new Exception("Smart link settings");
        if (ReadSmartMode("suggest autotest") != SmartMode.Off || SmartCard().Child == null)
            throw new Exception("Smart link default");
        var due = TimeSpan.FromMinutes(10);
        if (ShouldRepair(SmartMode.Ask, false, true, false, due, due) ||
            ShouldRepair(SmartMode.Auto, false, true, true, due, due) ||
            ShouldRepair(SmartMode.Auto, false, true, false, TimeSpan.Zero, due) ||
            ShouldRepair(SmartMode.Auto, true, false, false, due, due) ||
            ShouldRepair(SmartMode.Off, true, true, false, due, due) ||
            !ShouldRepair(SmartMode.Ask, true, true, false, due, due) ||
            !ShouldRepair(SmartMode.Auto, false, true, false, due, due))
            throw new Exception("Smart link consent or cooldown");
        var state = new Snapshot { Key = "TEST", Route = true };
        if (!SmartNetwork(state, "Сеть TEST") || SmartNetwork(state, "Сеть OTHER"))
            throw new Exception("Smart network");
        state.Vpn = VPN.Pending;
        if (SmartNetwork(state, "Сеть TEST"))
            throw new Exception("Smart VPN");
        state.Vpn = VPN.Off;
        state.Route = false;
        if (SmartNetwork(state, "Сеть TEST"))
            throw new Exception("Smart gateway");
        var test = new LinkWatch();
        for (int i = 0; i < 6; i++)
            test.Sample(i % 2 == 0 ? Reach.Missing : Reach.Reply, i % 2 == 0 ? Reach.Reply : Reach.Missing, true);
        if (test.Alert)
            throw new Exception("Alternating failures");
        foreach (var reset in new[] { Reach.Reply, Reach.Unknown, Reach.Missing })
        {
            test.Sample(reset, reset, reset != Reach.Missing);
            test.Sample(Reach.Missing, Reach.Reply, true);
            test.Sample(Reach.Missing, Reach.Reply, true);
            if (test.Alert)
                throw new Exception("Premature recovery");
            test.Sample(Reach.Missing, Reach.Reply, true);
            if (!test.Alert || test.Discord != 3 || test.Youtube != 0 ||
                !test.StillMissing(new[] { Reach.Missing, Reach.Reply }) ||
                test.StillMissing(new[] { Reach.Reply, Reach.Missing }))
                throw new Exception("Missing recovery");
        }
        Console.WriteLine("Smart link modes, network guards and consecutive failures OK");
    }
}
