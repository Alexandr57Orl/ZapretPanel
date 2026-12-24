using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

partial class PanelApp
{
    RadioButton autoStartProfile, manualStartProfile;
    bool AutoStartProfile
    {
        get
        {
            return autoStartProfile != null && autoStartProfile.IsChecked == true;
        }
    }
    CancellationTokenSource autoSearch;
    string autoProgress, autoCandidate;
    Score autoResult;

    static bool BothServices(Score row)
    {
        return !row.Failed && row.Discord > 0 && row.Youtube > 0;
    }
    sealed class AutoPick
    {
        public readonly string Name, Reason;
        public readonly int? SuccessRate;
        public AutoPick(string name, string reason, int? rate = null)
        {
            Name = name;
            Reason = reason;
            SuccessRate = rate;
        }
    }
    List<AutoPick> launchPlan;
    List<AutoPick> AutoCandidates(string network, string exclude = null)
    {
        var rows = RecentReports().Take(100).SelectMany(r => r.Rows)
         .Where(s => network.StartsWith("Сеть ") && s.Network == network).ToList();
        var proven = new HashSet<string>(rows.Where(BothServices).Select(s => s.Name));
        var ranked = Rank(rows, 0).Where(s => proven.Contains(s.Name))
         .Select((s, i) => new AutoPick(s.Name, i == 0 ? "Лидер сети" : "Рейтинг сети", Rate(s, 0))).ToList();
        var seen = new HashSet<string>();
        return ranked.Take(1).Concat(new[] { new AutoPick(saved, "Ручной выбор") }).Concat(ranked.Skip(1))
         .Concat(names.Where(favorites.Contains).Select(n => new AutoPick(n, "Избранное")))
         .Concat(names.Select(n => new AutoPick(n, "По порядку в списке")))
         .Where(p => p.Name != exclude && names.Contains(p.Name) && seen.Add(p.Name)).Take(5).ToList();
    }

    Border AutoDetailsCard()
    {
        bool searching = autoSearch != null;
        bool active = owned != null && !comparing && autoResult != null && running == autoResult.Name;
        bool fixedPlan = searching || active;
        var plan = fixedPlan ? launchPlan : AutoCandidates(CurrentNetwork);
        var body = new StackPanel { Width = 350 };
        var card = new Border
        {
            Child = body,
            Padding = new Thickness(16, 13, 16, 13),
            CornerRadius = new CornerRadius(12),
            Background = Color("#1A1B23"),
            BorderBrush = Color("#464858"),
            BorderThickness = new Thickness(1),
            UseLayoutRounding = true
        };
        var heading = UiText(fixedPlan ? "Порядок при запуске" : "Порядок проверки", 16, "#F6F6FC");
        heading.FontWeight = FontWeights.SemiBold;
        body.Children.Add(heading);
        if (plan == null || (!fixedPlan && readingReports))
        {
            body.Children.Add(UiText(plan == null ? "Проверяем сеть…" : "Загружаем историю проверок…"));
            return card;
        }
        bool ranked = plan.Any(p => p.SuccessRate.HasValue);
        var intro = UiText(ranked ?
         "В рейтинге выше профили с большей долей успешных запросов. Учитываем до 100 отчётов за 48 часов. Оба сервиса должны были ответить в одном тесте этой сети." :
         "Нет подходящих результатов за 48 часов для этой сети. Сначала ручной профиль, затем избранные и остальные по списку.");
        intro.Margin = new Thickness(0, 5, 0, 9);
        body.Children.Add(intro);
        for (int i = 0; i < plan.Count; i++)
        {
            var pick = plan[i];
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
            var number = UiText((i + 1).ToString(), 13, "#C5AEFF");
            number.Width = 23;
            row.Children.Add(number);
            var why = UiText(pick.Reason + (pick.SuccessRate.HasValue ? " · " + pick.SuccessRate + "%" : ""));
            why.Margin = new Thickness(10, 0, 0, 0);
            DockPanel.SetDock(why, Dock.Right);
            row.Children.Add(why);
            bool winner = active && pick.Name == running;
            var label = UiText((winner ? "✓  " : "") + Short(pick.Name), 14, winner ? "#79EBC8" : "#F6F6FC");
            label.FontWeight = FontWeights.SemiBold;
            row.Children.Add(label);
            body.Children.Add(row);
        }
        body.Children.Add(new Border { Height = 1, Background = Color("#343541"), Margin = new Thickness(0, 8, 0, 9) });
        body.Children.Add(UiText(active ? "Подошёл «" + Short(running) + "». На нём проверка завершилась." :
         "Остановимся на первом профиле, с которым ответят и Discord, и YouTube.", 13, "#C5AEFF"));
        if (!fixedPlan && (current == null || String.IsNullOrEmpty(current.Key) || current.Vpn != VPN.Off))
        {
            var note = UiText("При запуске панель уточнит сеть. Порядок может измениться.");
            note.Margin = new Thickness(0, 6, 0, 0);
            body.Children.Add(note);
        }
        return card;
    }
    void SetupAutoDetails()
    {
        var tip = new ToolTip
        {
            Padding = new Thickness(0),
            BorderThickness = new Thickness(0),
            Background = System.Windows.Media.Brushes.Transparent,
            HasDropShadow = false
        };
        autoStartProfile.ToolTip = tip;
        ToolTipService.SetShowDuration(autoStartProfile, 45000);
        autoStartProfile.ToolTipOpening += delegate
        {
            tip.Content = AutoDetailsCard();
        };
        var summary = Label("suggestion");
        ToolTipService.SetShowDuration(summary, 45000);
        summary.ToolTipOpening += delegate
        {
            if (AutoStartProfile)
                tip.Content = AutoDetailsCard();
        };
        var link = Btn("autoDetails");
        var popup = new Popup
        {
            PlacementTarget = link,
            Placement = PlacementMode.Top,
            StaysOpen = false,
            AllowsTransparency = true,
            VerticalOffset = -6
        };
        link.Click += delegate
        {
            popup.Child = AutoDetailsCard();
            popup.IsOpen = true;
        };
        link.IsVisibleChanged += delegate
        {
            if (!link.IsVisible)
                popup.IsOpen = false;
        };
        w.Deactivated += delegate
        {
            popup.IsOpen = false;
        };
        w.PreviewKeyDown += (s, e) =>
        {
            if (popup.IsOpen && e.Key == Key.Escape)
            {
                popup.IsOpen = false;
                e.Handled = true;
            }
        };
    }

    // Leave the winning process running. Switch owns cleanup after errors and cancellation.
    static async Task<Score> FindWorkingProfile(List<string> plan, List<Score> results,
     Func<string, Task<Score>> measure, Func<Task> stop, CancellationToken token)
    {
        foreach (var name in plan)
        {
            token.ThrowIfCancellationRequested();
            var row = await measure(name);
            token.ThrowIfCancellationRequested();
            results.Add(row);
            if (BothServices(row))
                return row;
            await stop();
        }
        return null;
    }

    async Task StartAutomatic(string previous = null, string expectedNetwork = null)
    {
        using (var search = new CancellationTokenSource())
        {
            autoSearch = search;
            var token = search.Token;
            try
            {
                autoProgress = "Проверяем сеть…";
                Modes();
                if (previous != null)
                {
                    await VerifyLaunch(EnginePrefix);
                    token.ThrowIfCancellationRequested();
                    Arguments(previous);
                    var confirmation = await CheckSmartServices();
                    token.ThrowIfCancellationRequested();
                    if (!linkWatch.StillMissing(confirmation) || await SmartProbe("www.microsoft.com") != Reach.Reply)
                    {
                        SmartMessage("Сбой не подтвердился. Оставили текущий профиль.", Feedback.Info);
                        return;
                    }
                }
                var stateBefore = await Inspect();
                var network = NetworkLabel(stateBefore);
                var picks = AutoCandidates(network, previous);
                if (previous != null)
                {
                    if (!SmartNetwork(stateBefore, expectedNetwork) || owned == null || owned.HasExited)
                        throw new InvalidOperationException("Подключение изменилось.");
                    if (picks.Count == 0)
                        throw new InvalidOperationException("Нет других профилей.");
                    token.ThrowIfCancellationRequested();
                    await StopOwnedAsync();
                }
                launchPlan = picks;
                autoResult = null;
                var plan = launchPlan.Select(p => p.Name).ToList();
                var results = new List<Score>();
                autoResult = await FindWorkingProfile(plan, results, async name =>
                {
                    if (results.Count > 0)
                        await Task.Delay(300, token);
                    await Bounded(Task.Run(() => { RequireFree(); return true; }, token), 5000);
                    token.ThrowIfCancellationRequested();
                    autoCandidate = running = name;
                    autoProgress = "Проверяем " + (results.Count + 1) + " из " + plan.Count;
                    Modes();
                    var row = await MeasureProfile(name, token);
                    if (previous != null && BothServices(row))
                    {
                        var confirmation = await CheckSmartServices();
                        token.ThrowIfCancellationRequested();
                        if (!confirmation.All(r => r == Reach.Reply))
                            row.Failed = true;
                    }
                    var state = await Inspect();
                    if (state.Vpn != VPN.Off)
                        throw new Exception("Обнаружен Happ. Автоподбор остановлен.");
                    if (NetworkLabel(state) != network || (previous != null && !state.Route))
                        throw new Exception("Сеть изменилась. Запустите подбор ещё раз.");
                    if (owned == null || owned.HasExited)
                        row.Failed = true;
                    return row;
                }, StopOwnedAsync, token);
                token.ThrowIfCancellationRequested();
                string warning = "";
                try
                {
                    StoreReport(network, results);
                    UpdateSuggestions();
                    if (!archive)
                        ShowRecords();
                }
                catch (IOException) { warning = " Не удалось сохранить отчёт."; }
                catch (UnauthorizedAccessException) { warning = " Нет доступа к папке отчётов."; }
                if (autoResult == null)
                    throw new Exception("Не удалось подобрать профиль для Discord и YouTube одновременно. Попробуйте полный тест или ручной запуск." + warning);
                RecordLaunch(autoResult.Name);
                if (previous == null)
                    Notify("Автоподбор  ·  " + Short(autoResult.Name) + "  ·  " + autoResult.Ok + "/8" + warning);
                else
                    SmartMessage("Оба сервиса ответили. " + Short(previous) + " → " + Short(autoResult.Name) + warning, Feedback.Success);
            }
            finally { autoSearch = null; autoProgress = autoCandidate = null; }
        }
    }

    void ShowAutoProfile()
    {
        var action = Btn("recommend");
        var title = Label("adviceHeading");
        var name = Label("suggestion");
        var info = Label("suggestionInfo");
        bool searching = autoSearch != null;
        bool active = owned != null && !comparing && autoResult != null && running == autoResult.Name;
        title.Text = searching ? autoProgress : active ? "Подобран при запуске" : "Автоподбор при запуске";
        name.Text = searching ? (autoSearch.IsCancellationRequested ? "Отменяем…" : autoCandidate == null ? "Подготовка…" : Short(autoCandidate)) :
         active ? Short(running) : "До пяти профилей";
        info.Text = active ? "Discord  " + autoResult.Ds + "   ·   YouTube  " + autoResult.Yt + "   ·   " + autoResult.Latency :
         "Discord и YouTube  ·  без системного прокси";
        if (!searching && owned != null && smartMode != SmartMode.Off && !comparing)
        {
            title.Text = "Умная связь";
            name.Text = Short(running);
            info.Text = SmartHint();
        }
        name.ToolTip = autoStartProfile.ToolTip;
        info.ToolTip = info.Text;
        action.Visibility = searching ? Visibility.Visible : Visibility.Collapsed;
        action.Content = "Отменить";
        action.ToolTip = "Прервать подбор и остановить тестовый профиль";
        action.IsEnabled = searching && !autoSearch.IsCancellationRequested;
    }

    void TestAutoProfile()
    {
        var manual = saved;
        var picks = AutoCandidates("Сеть TEST");
        var plan = picks.Select(p => p.Name).ToList();
        var alternatives = AutoCandidates("Сеть TEST", plan[0]);
        if (alternatives.Count != 5 || alternatives.Any(p => p.Name == plan[0]))
            throw new Exception("Recovery repeated current profile");
        if (plan.Count != 5 || plan[0] != names[1] || plan[1] != manual || plan.Distinct().Count() != 5 ||
           AutoCandidates("Сеть OTHER")[0].Name != manual || AutoCandidates("Без привязки")[0].Name != manual)
            throw new Exception("Auto candidate order");
        if (picks[0].SuccessRate != 100 || picks[1].Reason != "Ручной выбор" || picks[2].SuccessRate != 75)
            throw new Exception("Auto candidate reasons");
        bool added = favorites.Add(names.Last());
        try
        {
            var fallback = AutoCandidates("Сеть OTHER");
            if (fallback[1].Name != names.Last() || fallback[1].Reason != "Избранное" || fallback[2].Reason != "По порядку в списке")
                throw new Exception("Auto fallback explanation");
        }
        finally { if (added) favorites.Remove(names.Last()); }
        var results = new List<Score>();
        int stops = 0;
        Func<Task> stop = () => { stops++; return Task.FromResult(true); };
        var winner = FindWorkingProfile(plan, results, name => Task.FromResult(new Score
        {
            Name = name,
            Discord = 4,
            Youtube = name == plan[2] ? 1 : 0
        }), stop, CancellationToken.None).GetAwaiter().GetResult();
        if (winner == null || winner.Name != plan[2] || stops != 2 || results.Count != 3 || saved != manual || Selected != manual)
            throw new Exception("Auto selection overwrote manual profile or failed to stop");
        results.Clear();
        stops = 0;
        winner = FindWorkingProfile(plan, results, name => Task.FromResult(new Score { Name = name, Failed = true }), stop, CancellationToken.None).GetAwaiter().GetResult();
        if (winner != null || results.Count != 5 || stops != 5)
            throw new Exception("Auto exhaustion");
        using (var cancel = new CancellationTokenSource())
        {
            results.Clear();
            autoStartProfile.IsChecked = true;
            autoSearch = cancel;
            autoProgress = "Проверяем 1 из 5";
            autoCandidate = plan[0];
            launchPlan = picks;
            try
            {
                ShowSuggestion();
                var before = current.Key;
                current.Key = "OTHER";
                try
                {
                    var body = (StackPanel)AutoDetailsCard().Child;
                    var shown = body.Children.OfType<DockPanel>().Select(r => ((TextBlock)r.Children[2]).Text);
                    if (!shown.SequenceEqual(plan.Select(Short)) || Btn("autoDetails").Visibility != Visibility.Visible)
                        throw new Exception("Auto preview differs from running plan");
                }
                finally { current.Key = before; }
                if (!Btn("recommend").IsEnabled || Label("suggestion").Text != Short(plan[0]))
                    throw new Exception("Auto UI");
                FindWorkingProfile(plan, results, name =>
                {
                    Btn("recommend").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    return Task.FromResult(new Score { Name = name, Discord = 4, Youtube = 4 });
                }, stop, cancel.Token).GetAwaiter().GetResult();
                throw new Exception("Auto cancellation missed");
            }
            catch (OperationCanceledException)
            {
                if (results.Count != 0 || !cancel.IsCancellationRequested)
                    throw new Exception("Cancelled result accepted");
            }
            finally
            {
                autoSearch = null;
                launchPlan = null;
                autoProgress = autoCandidate = null;
                manualStartProfile.IsChecked = true;
                ShowSuggestion();
            }
        }
        Console.WriteLine("Auto profile order, tooltip, launch snapshot, fallback, manual choice, exhaustion and cancellation OK");
    }
}
