using System;
using System.IO;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Forms = System.Windows.Forms;

partial class PanelApp
{
    bool switching; string transition; int highlighted = -1;
    Forms.ToolStripItem happMenu;
    enum VPN
    {
        Off, Pending, On
    }
    static async Task WaitState(Func<Task<VPN>> read, VPN target, Func<Task> delay)
    {
        int stable = 0;
        var elapsed = Stopwatch.StartNew();
        for (int i = 0; i < 48 && elapsed.ElapsedMilliseconds < 20000; i++)
        {
            await delay();
            stable = (await read()) == target ? stable + 1 : 0;
            if (stable >= 3)
                return;
        }
        throw new TimeoutException(target == VPN.On ? "Happ не подтвердил подключение. Проверьте выбранный сервер в Happ." : "Happ не подтвердил отключение. Проверьте туннель в Happ. Zapret не запущен.");
    }
    static bool CanRecover(bool disconnected, bool hasOwned, bool external, VPN state)
    {
        return disconnected && !hasOwned && !external && state == VPN.Off;
    }
    async Task StopForSwitch()
    {
        if (owned == null)
            return;
        Log("zapret-off");
        transition = "zapret-off";
        Note("Останавливаем Zapret…");
        Modes();
        await StopOwnedAsync();
    }
    async Task StopOwnedAsync()
    {
        var process = owned;
        if (process == null)
            return;
        if (!process.HasExited)
        {
            process.Kill();
            if (!await Task.Run(() => process.WaitForExit(2000)))
                throw new Exception("Процесс ещё завершается.");
        }
        process.Dispose();
        owned = null;
    }
    async Task Happ(bool connect)
    {
        Note(connect ? "Подключаем Happ…" : "Ждём отключения Happ…");
        transition = connect ? "happ-on" : "happ-off";
        Modes();
        Log(transition);
        using (var deadline = new System.Threading.CancellationTokenSource(8000))
        {
            var token = deadline.Token;
            try
            {
                await Bounded(Task.Run(() => { SendHapp(connect, token); return true; }), 8000);
            }
            catch (TimeoutException) { throw new TimeoutException("Проводник не подтвердил передачу команды. Проверьте подключение в Happ перед повторной попыткой."); }
            finally { deadline.Cancel(); }
        }
        await WaitState(async () => (await Inspect()).Vpn, connect ? VPN.On : VPN.Off, () => Task.Delay(350));
    }
    static void RequireFree()
    {
        if (External())
            throw new Exception("Сначала остановите внешний winws.");
        if (VpnState() != VPN.Off)
            throw new Exception("Happ ещё активен. Zapret не запущен.");
    }
    void Toggle()
    {
        if (autoSearch != null)
        {
            autoSearch.Cancel();
            ShowAutoProfile();
            return;
        }
        Switch(false);
    }
    async void Switch(bool happButton, bool login = false)
    {
        if (!login)
            cancelLogin = true;
        if (login && (owned != null || relay != null || (!happButton && !Admin())))
            return;
        if (changingEngine || recovering || aiBusy || aiBox != null || switching || comparing || dialog != null || settings != null)
            return;
        if (!happButton && owned == null && AutoStartProfile)
        {
            if (readingReports)
            {
                Note("Загружаем результаты прошлых тестов. Повторите запуск через несколько секунд.");
                return;
            }
            if (trace != null)
            {
                Notice(w, "Остановите игровые замеры перед автоподбором.");
                return;
            }
        }
        if (!happButton && owned == null && !AdminPage("home"))
            return;
        if (happButton && !client.Found)
        {
            if (login)
                LoginMessage("Укажите путь к Happ в настройках панели.");
            else
                SettingsWindow();
            return;
        }
        bool restoreHapp = false, cancelled = false;
        string message = null;
        switching = true;
        try
        {
            try
            {
                ++revision;
                poll = null;
                Modes();
                Log(happButton ? "switch Happ" : "switch Zapret");
                if (owned != null && owned.HasExited)
                    Stop();
                if (!happButton && owned != null)
                {
                    await StopForSwitch();
                    RememberConnection("");
                    Notify("Zapret остановлен.");
                    return;
                }
                current = await Inspect();
                var vpn = current.Vpn;
                if (login && !LoginAvailable(current))
                    return;
                if (owned == null && current.External)
                    throw new Exception("Внешний winws управляется вне панели.");
                if (vpn == VPN.Pending)
                    throw new Exception("Xray активен без туннеля Happ. Проверьте режим в Happ.");
                if (happButton && vpn == VPN.Off)
                {
                    await Bounded(Task.Run(() => { ValidateHapp(); if (!Same(client.File, Handler())) DesktopShell(); return true; }), 5000);
                    if (relay != null && !await ChangeAi(null, null, true))
                        throw new Exception(aiInfo);
                    if (owned != null)
                        await StopForSwitch();
                    await Bounded(Task.Run(() => { RequireFree(); return true; }), 5000);
                    await Happ(true);
                    RememberConnection("Happ");
                    Notify("Туннель Happ активен.", Feedback.Success);
                    return;
                }
                if (!happButton)
                {
                    await VerifyLaunch(EnginePrefix);
                    if (!AutoStartProfile)
                        Arguments(Selected);
                    if (!File.Exists(EngineProgram))
                        throw new Exception("Нет " + EngineExe);

                }
                if (vpn == VPN.On)
                {
                    string msg = happButton ? "Отключить Happ? Трафик может пойти напрямую." : "Отключить Happ и запустить Zapret? Трафик пойдёт без VPN.";
                    Log("confirm disconnect");
                    if (!Notice(w, msg, "Переключение подключения", happButton ? "Отключить" : "Перейти на Zapret"))
                        return;
                    await Happ(false);
                    if (happButton)
                    {
                        RememberConnection("");
                        Notify("Happ отключён.");
                        return;
                    }
                    restoreHapp = true;
                }
                await Bounded(Task.Run(() => { RequireFree(); return true; }), 5000);
                Log("zapret-on");
                transition = "zapret-on";
                if (AutoStartProfile)
                {
                    await StartAutomatic();
                    return;
                }
                Save();
                Note("Запускаем Zapret  ·  " + Short(saved));
                Modes();
                StartEngine(Arguments(saved));
                running = saved;
                await Task.Delay(1500);
                if (owned == null || owned.HasExited)
                {
                    Stop();
                    throw new Exception("Zapret завершился сразу после запуска.");
                }
                if ((await Inspect()).Vpn != VPN.Off)
                {
                    Stop();
                    throw new Exception("Happ снова активен. Zapret остановлен.");
                }
                RecordLaunch(running);
                Notify("Запущен профиль " + Short(running), Feedback.Success);
            }
            catch (Exception e)
            {
                cancelled = e is OperationCanceledException && transition == "zapret-on" && AutoStartProfile;
                if (!cancelled)
                    Log("failed " + transition + " " + e.GetType().Name);
                message = cancelled ? "Автоподбор отменён." : e.Message;
            }
            if (message != null)
            {
                try
                {
                    if (transition == "zapret-on" && owned != null)
                        await StopForSwitch();
                    if (restoreHapp)
                    {
                        current = await Inspect();
                        if (CanRecover(true, owned != null, current.External, current.Vpn))
                        {
                            await Happ(true);
                            message += " Подключение Happ восстановлено.";
                        }
                    }
                }
                catch (Exception ex) { cancelled = false; message += " " + ex.Message; Log("recovery " + ex.GetType().Name); }
                transition = null;
                Note(message);
                if (login)
                    LoginMessage(message);
                else if (!cancelled)
                    Notice(w, message, "Переключение подключения");
            }
        }
        finally { transition = null; switching = false; current = null; poll = null; Modes(); Log("switch finished"); Update(); RefreshServices(); }
    }
    void Modes()
    {
        VPN vpn = current == null ? VPN.Off : current.Vpn;
        bool connected = vpn == VPN.On, waiting = vpn == VPN.Pending;
        if (!switching && !recovering && !comparing && vpn != VPN.Off && owned != null)
        {
            try
            {
                Stop();
                string msg = "Обнаружен Happ/Xray. Панель остановила свой Zapret.";
                Notify(msg, Feedback.Warning);
                tray.ShowBalloonTip(3500, "Zapret", msg, Forms.ToolTipIcon.Info);
            }
            catch (Exception ex) { Note(ex.Message); }
        }
        bool on = owned != null, other = !on && current != null && current.External, locked = changingEngine || switching || comparing || aiBusy || recovering;
        Btn("ai").IsEnabled = Btn("dnsTile").IsEnabled = !locked;
        ShowSuggestion();
        string status = switching ? "Переключение…" : other && connected ? "Два режима" : other ? "Внешний winws" : on ? "Zapret активен" : connected ? "Happ активен" : waiting ? "Проверка Xray" : "Отключено";
        Btn("engineLink").Content = EngineName + "   ▾";
        Btn("engineLink").ToolTip = EngineExe + (modern ? "   ·   YouTube WS   " + wsMode : "");
        var h = Btn("happ");
        bool wasOn = Equals(power.Tag, "Включён"), wasHapp = Equals(h.Tag, "Включён");
        power.Tag = transition == "zapret-off" ? "Остановка…" : transition == "zapret-on" ? "Запуск…" : on || other ? "Включён" : "Выключен";
        power.CommandParameter = other ? "Внешний процесс" : autoSearch != null ? autoProgress :
         !on && AutoStartProfile ? "Автоподбор" : Short((on ? running : Selected) ?? "general");
        h.Tag = transition == "happ-off" ? "Отключение…" : transition == "happ-on" ? "Запуск…" : connected ? "Включён" : waiting ? "Проверка…" : client.Found ? "Выключен" : "Не установлен";
        AnimateSwitch(power, wasOn);
        AnimateSwitch(h, wasHapp);
        h.CommandParameter = !client.Found ? "Настроить" : waiting ? "Xray" : "VPN-туннель";
        string reason = changingEngine ? "Проверяем файлы выбранного ядра…" : recovering ? "Восстанавливаем подключение…" : aiBusy ? aiInfo : switching ? (transition == null ? "Проверяем подключение…" : null) : comparing ? "Идёт сравнение профилей" :
         current == null ? "Состояние сети уточняется. Проверка повторится автоматически." : other ? "Остановите внешний winws для управления из панели" : waiting ? "Xray активен без туннеля. Проверьте адаптер в настройках Happ." : null;
        var hint = Label("modeHint");
        if (hint.Text != (reason ?? ""))
        {
            hint.Text = reason ?? "";
            Log("controls " + (reason ?? "ready"));
        }
        hint.Visibility = reason == null ? Visibility.Collapsed : Visibility.Visible;
        Label("note").Visibility = reason == null ? Visibility.Visible : Visibility.Collapsed;
        power.IsEnabled = autoSearch != null || (!locked && !other && (on || (!waiting && current != null && (!AutoStartProfile || !readingReports))));
        h.IsEnabled = !locked && !other && !waiting && current != null;
        if (!switching && waiting)
            h.CommandParameter = "Нет туннеля";
        if (!switching && current == null)
        {
            h.Tag = "Проверка…";
            if (!on)
                power.Tag = "Проверка…";
        }
        toggle.Text = autoSearch != null ? "Отменить автоподбор" : on ? "Остановить Zapret" : connected ? "Перейти на Zapret" : "Включить Zapret";
        happMenu.Text = !client.Found ? "Настроить Happ" : connected ? "Отключить Happ" : on ? "Перейти на Happ" : "Включить Happ";
        power.ToolTip = power.IsEnabled ? toggle.Text : reason;
        h.ToolTip = h.IsEnabled ? happMenu.Text : reason;
        toggle.Enabled = power.IsEnabled && dialog == null;
        happMenu.Enabled = h.IsEnabled && dialog == null;
        int index = on ? ProfileIndex(running) : -1;
        if (highlighted != index)
        {
            var prev = highlighted < 0 ? null : profiles.ItemContainerGenerator.ContainerFromIndex(highlighted) as ListBoxItem;
            if (prev != null)
                prev.Tag = null;
            var next = index < 0 ? null : profiles.ItemContainerGenerator.ContainerFromIndex(index) as ListBoxItem;
            if (next != null)
                next.Tag = "running";
            if (index < 0 || next != null)
                highlighted = index;
        }
        if (!switching && current == null)
            status = "Проверка сети";
        if (tray.Text != "Zapret  ·  " + status)
            tray.Text = "Zapret  ·  " + status;
        profiles.IsEnabled = !switching;
        Btn("rename").IsEnabled = !switching;
        Btn("settings").IsEnabled = !locked;
        Btn("probe").IsEnabled = !locked && !checkingServices;
        PaintSmartLink(locked);
        Btn("compare").IsEnabled = !locked && !readingReports;
        undo.IsEnabled = hide.IsEnabled = !switching;
    }
    void TestControls()
    {
        var stalled = new TaskCompletionSource<bool>();
        try
        {
            Task.Run(() => Bounded(stalled.Task, 30)).GetAwaiter().GetResult();
            throw new Exception("Missing timeout");
        }
        catch (TimeoutException) { stalled.SetResult(true); }
        using (tray = new Forms.NotifyIcon())
        using (toggle = new Forms.ToolStripMenuItem())
        using (happMenu = new Forms.ToolStripMenuItem())
        {
            poll = new TaskCompletionSource<Snapshot>().Task;
            var frame = new System.Windows.Threading.DispatcherFrame();
            var context = System.Threading.SynchronizationContext.Current;
            try
            {
                System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(w.Dispatcher));
                bool responsive = false;
                w.Dispatcher.BeginInvoke(new Action(() => responsive = true));
                var read = Inspect();
                read.ContinueWith(t => w.Dispatcher.BeginInvoke(new Action(() => frame.Continue = false)));
                System.Windows.Threading.Dispatcher.PushFrame(frame);
                if (!responsive || !read.IsFaulted || !(read.Exception.InnerException is TimeoutException) || poll != null)
                    throw new Exception("Stalled network poll");
                slowPoll = null;
            }
            finally { System.Threading.SynchronizationContext.SetSynchronizationContext(context); }
            current = new Snapshot { Vpn = VPN.Pending };
            Modes();
            if (power.IsEnabled || Btn("happ").IsEnabled || !Label("modeHint").Text.Contains("Xray"))
                throw new Exception("Pending state");
            current = new Snapshot { External = true };
            Modes();
            if (toggle.Enabled || happMenu.Enabled)
                throw new Exception("External lock");
            current = new Snapshot();
            foreach (var choice in new[] { SmartMode.Ask, SmartMode.Auto, SmartMode.Off })
            {
                var options = (StackPanel)SmartCard().Child;
                var item = (Button)options.Children[2 + (int)choice];
                item.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (smartMode != choice || ReadSmartMode(File.ReadAllText(AiPath("desktop.ini"))) != choice || CanWatch())
                    throw new Exception("Smart link choice, persistence or idle guard");
            }
            checkingServices = true;
            Modes();
            if (!power.IsEnabled || !Btn("happ").IsEnabled || Btn("probe").IsEnabled)
                throw new Exception("Probe lock");
            checkingServices = false;
            switching = true;
            Modes();
            if (profiles.IsEnabled || hide.IsEnabled || Btn("smartLink").IsEnabled)
                throw new Exception("Switch lock");
            switching = false;
            current = null;
            Modes();
            if (power.IsEnabled || Btn("happ").IsEnabled)
                throw new Exception("Unknown state");
            current = new Snapshot();
            Modes();
            if (!power.IsEnabled || !Btn("happ").IsEnabled || !toggle.Enabled || !happMenu.Enabled || !profiles.IsEnabled || !hide.IsEnabled)
                throw new Exception("Controls stuck");
        }
        Console.WriteLine("Timeout, pending Xray, external process, probe and switch recovery OK");
    }
    static void TestModes()
    {
        int step = 0;
        WaitState(() => Task.FromResult(++step == 2 ? VPN.Pending : VPN.Off), VPN.Off, () => Task.FromResult(0)).GetAwaiter().GetResult();
        if (step != 5)
            throw new Exception("unstable tunnel");
        WaitState(() => Task.FromResult(VPN.On), VPN.On, () => Task.FromResult(0)).GetAwaiter().GetResult();
        try
        {
            WaitState(() => Task.FromResult(VPN.On), VPN.Off, () => Task.FromResult(0)).GetAwaiter().GetResult();
            throw new Exception("unsafe transition");
        }
        catch (TimeoutException) { }
        if (!CanRecover(true, false, false, VPN.Off) || CanRecover(true, true, false, VPN.Off) || CanRecover(true, false, true, VPN.Off) || CanRecover(false, false, false, VPN.Off) || CanRecover(true, false, false, VPN.Pending))
            throw new Exception("Recovery logic failed");
        Console.WriteLine("Happ registration, stable state and timeout OK. Live state " + VpnState());
    }
}









