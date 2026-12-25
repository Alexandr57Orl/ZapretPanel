using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;

partial class PanelApp
{
    class PolicyLease
    {
        Process worker;
        readonly TaskCompletionSource<string> ready = new TaskCompletionSource<string>();
        readonly TaskCompletionSource<bool> clean = new TaskCompletionSource<bool>();
        bool ended;
        public bool Exited
        {
            get
            {
                return worker == null || worker.HasExited;
            }
        }
        public async Task Start(string[] zones)
        {
            string script;
            using (var s = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("AiPolicy.ps1")))
                script = s.ReadToEnd();
            var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
              "-NoLogo -NoProfile -NonInteractive -Command \"" + script + "\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true
            };
            info.EnvironmentVariables["ZP_AI_ZONES"] = String.Join(",", zones);
            worker = Process.Start(info);
            worker.OutputDataReceived += (s, e) =>
            {
                if (e.Data == "CLEAN")
                    clean.TrySetResult(true);
                if (e.Data == null)
                    clean.TrySetResult(false);
                if (e.Data == null || new[] { "READY", "CONFLICT", "INACTIVE", "BUSY", "ERROR", "INVALID", "CLEAN", "DIRTY" }.Contains(e.Data))
                    ready.TrySetResult(e.Data ?? "ERROR");
            };
            worker.BeginOutputReadLine();
            string result = await Bounded(ready.Task, 25000);
            if (result == (zones.Length == 0 ? "CLEAN" : "READY"))
                return;
            if (result == "BUSY")
                throw new Exception("AI DNS уже используется в другом сеансе Windows.");
            if (result == "CONFLICT")
                throw new Exception("У выбранных доменов уже есть правила DNS. Проверьте VPN и политики Windows.");
            if (result == "INACTIVE")
                throw new Exception("Windows не применила правила DNS. Проверьте групповые политики.");
            throw new Exception("Windows не смогла настроить правила DNS. Проверьте службу DNS-клиента и доступ к PowerShell.");
        }
        public async Task<bool> Finish()
        {
            if (worker == null)
                return true;
            if (!ended)
            {
                ended = true;
                try
                {
                    worker.StandardInput.Close();
                }
                catch (IOException) { }
                catch (InvalidOperationException) { }
            }
            try
            {
                return await Bounded(clean.Task, 18000);
            }
            catch (TimeoutException) { return false; }
            finally { worker.Dispose(); worker = null; }
        }
    }
    string AiPath(string name)
    {
        return Path.Combine(Path.GetDirectoryName(config), name);
    }
    string AiMarker
    {
        get
        {
            return AiPath("ai-dns.active");
        }
    }
    Relay relay;
    PolicyLease policy;
    bool aiBusy, aiDirty, aiPaused;
    string aiUrl;
    string[] activeZones;
    string aiInfo = "Выключен";
    FrameworkElement aiBox;
    Action paintAi;
    void AiStatus(string text)
    {
        aiInfo = text;
        var button = Btn("ai");
        var tile = Btn("dnsTile");
        bool dnsBefore = Equals(tile.Tag, "Включён");
        tile.Tag = aiBusy ? "Проверка…" : aiDirty ? "Ошибка" : aiPaused ? "Пауза" : relay == null ? "Выключен" : "Включён";
        AnimateSwitch(tile, dnsBefore);
        LiveIndicators();
        tile.CommandParameter = aiDirty ? "Исправить" : aiPaused ? "Happ" : relay == null || aiUrl == null ? "Настроить" : new Uri(aiUrl).Host;
        tile.ToolTip = text;
        button.ToolTip = "AI DNS  ·  Ctrl + 3  ·  " + text;
        if (paintAi != null)
            paintAi();
    }
    async Task<bool> ReleaseAi()
    {
        bool ok = true;
        if (policy != null)
            ok = await policy.Finish();
        policy = null;
        if (relay != null)
            relay.Dispose();
        relay = null;
        if (ok)
            try
            {
                File.Delete(AiMarker);
            }
            catch { ok = false; }
        aiDirty = !ok;
        Log(ok ? "dns released" : "dns cleanup incomplete");
        return ok;
    }
    async Task<bool> ChangeAi(string url, string[] zones, bool pause = false)
    {
        if (aiBusy)
            return false;
        aiBusy = true;
        Modes();
        AiStatus(url == null ? "Удаляем правила DNS…" : "Проверяем DNS и подключение…");
        string status = "Выключен";
        bool success = false;
        try
        {
            if (url == null)
            {
                if (aiDirty && policy == null)
                {
                    policy = new PolicyLease();
                    await policy.Start(new string[0]);
                }
                if (!await ReleaseAi())
                    throw new IOException("Очистка DNS не подтверждена.");
                aiPaused = pause;
                if (pause)
                    status = "Пауза до отключения Happ";
                else
                {
                    aiUrl = null;
                    activeZones = null;
                }
            }
            else
            {
                if (await Bounded(Task.Run(() => VpnState()), 4000) != VPN.Off)
                    throw new Exception("Сначала отключите Happ и дождитесь завершения Xray.");
                if (!await Bounded(Task.Run(() => HasAddress(Exchange(url, Question(zones[0])))), 7000))
                    throw new Exception("Провайдер не вернул IPv4 для " + zones[0] + ". Выберите другой DNS.");
                relay = new Relay(url, zones);
                Directory.CreateDirectory(Path.GetDirectoryName(config));
                File.WriteAllText(AiMarker, "ZapretPanel.AI");
                policy = new PolicyLease();
                await policy.Start(zones);
                var local = relay;
                if (!await Bounded(Task.Run(() => System.Net.Dns.GetHostAddresses(zones[0]).Length > 0 && local.Requests > 0), 8000))
                    throw new Exception("Проверка DNS через Windows не прошла. Правила будут удалены.");
                if (await Bounded(Task.Run(() => VpnState()), 4000) != VPN.Off)
                    throw new Exception("Обнаружен Happ. AI DNS отключён.");
                aiUrl = url;
                activeZones = zones;
                aiPaused = false;
                status = "Включён  ·  " + new Uri(url).Host;
                Log("dns enabled " + zones.Length);
            }
            success = true;
        }
        catch (Exception e)
        {
            status = e is System.Net.Sockets.SocketException && relay == null ? "Локальный порт 53 занят. Проверьте другие программы DNS." : e.Message;
            var error = e as System.ComponentModel.Win32Exception;
            if (error != null && !(e is System.Net.Sockets.SocketException))
                status = error.NativeErrorCode == 12002 ? "DNS не ответил вовремя. Выберите другого провайдера." : "Ошибка Windows " + error.NativeErrorCode + ". Проверьте сеть и доступность DNS.";
            if (e is System.Net.Sockets.SocketException && relay != null)
                status = "Windows не получила ответ через AI DNS. Проверьте службу DNS и правила VPN.";
            Log("dns " + e.GetType().Name + (error == null ? "" : " " + error.NativeErrorCode));
        }
        if (!success)
        {
            if (url != null && policy != null)
                await ReleaseAi();
            else if (url != null && relay != null)
            {
                relay.Dispose();
                relay = null;
            }
            else if (policy != null)
            {
                await policy.Finish();
                policy = null;
                aiDirty = true;
            }
            aiPaused = false;
        }
        if (aiDirty)
            status = "Проверьте правила DNS. Нажмите «Восстановить» в AI DNS.";
        aiBusy = false;
        AiStatus(status);
        if (!closed && !switching && !recovering && !quitting)
            RefreshServices();
        if (!closed)
        {
            Modes();
            Schedule();
        }
        if (!success || aiDirty)
            Note(status);
        return success;
    }
    async void TrackAi()
    {
        if (changingEngine || aiBusy || closed || switching || comparing || aiDirty || recovering)
            return;
        if (policy != null && policy.Exited)
        {
            await ChangeAi(null, null);
            Note("Служба правил AI DNS завершилась. Проверьте AI DNS.");
            return;
        }
        if (relay != null && (current == null || current.Vpn != VPN.Off))
            await ChangeAi(null, null, true);
        else if (aiPaused && current != null && current.Vpn == VPN.Off)
            await ChangeAi(aiUrl, activeZones);
    }
    async void ExitAi()
    {
        if (await ChangeAi(null, null))
            await w.Dispatcher.InvokeAsync(() => { quitting = true; w.Close(); });
        else
        {
            quitting = false;
            Show();
            Notice(w, aiInfo, "AI DNS");
        }
    }
}
