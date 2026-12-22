using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Reflection;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

partial class PanelApp
{
    const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string StartupValue = "ZapretPanel";
    const int ShortcutId = 0x5A12;
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    IntPtr shellHandle;
    CheckBox shortcut, alerts, autoChoice;
    bool hotkeyRegistered;
    readonly Stopwatch clock = Stopwatch.StartNew();
    long lastSample;
    Snapshot previousSample;
    DateTime lastWarning;
    string StartupCommand
    {
        get
        {
            return "\"" + Assembly.GetExecutingAssembly().Location + "\" --tray";
        }
    }
    void DesktopOptions(StackPanel group)
    {
        string prefs = "";
        try
        {
            if (File.Exists(AiPath("desktop.ini")))
                prefs = File.ReadAllText(AiPath("desktop.ini"));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        shortcut = Option("Показать панель по Ctrl + Alt + Z из любого приложения", prefs.Contains("hotkey"));
        alerts = Option("Уведомлять при потере сетевого шлюза", prefs.Contains("alerts"));
        autoChoice = Option("При смене сети выбирать рекомендованный профиль до запуска Zapret", prefs.Contains("suggest"));
        autoStartProfile = Ui<RadioButton>("autoStartProfile");
        manualStartProfile = Ui<RadioButton>("manualStartProfile");
        var selectedMode = prefs.Contains("autotest") ? autoStartProfile : manualStartProfile;
        selectedMode.IsChecked = true;
        SetupAutoDetails();
        autoChoice.IsEnabled = !AutoStartProfile;
        RoutedEventHandler changeMode = (sender, e) =>
        {
            if (sender == selectedMode)
                return;
            if (!SaveDesktop())
            {
                selectedMode.IsChecked = true;
                return;
            }
            selectedMode = (RadioButton)sender;
            autoChoice.IsEnabled = !AutoStartProfile;
            if (AutoStartProfile && Selected != saved)
            {
                loading = true;
                try
                {
                    profiles.SelectedIndex = ProfileIndex(saved);
                }
                finally { loading = false; }
            }
            Modes();
            Note(AutoStartProfile ? "При запуске проверим Discord и YouTube без системного прокси." : "Ручной запуск  ·  " + Short(Selected));
        };
        manualStartProfile.Click += changeMode;
        autoStartProfile.Click += changeMode;
        var startup = Option("Запускать в трее при входе в Windows", false);
        group.Children.Add(startup);
        group.Children.Add(shortcut);
        group.Children.Add(alerts);
        group.Children.Add(autoChoice);
        try
        {
            string value = Registry.GetValue(@"HKEY_CURRENT_USER\" + RunPath, StartupValue, null) as string;
            startup.IsChecked = value == StartupCommand;
            if (value != null && value != StartupCommand)
            {
                startup.IsEnabled = false;
                startup.ToolTip = "Автозапуск занят другой копией панели.";
            }
        }
        catch { startup.IsEnabled = false; }
        startup.Click += delegate
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunPath))
                {
                    var value = key.GetValue(StartupValue);
                    if (value != null && !String.Equals(value, StartupCommand))
                        throw new IOException("Запись автозапуска уже занята.");
                    if (startup.IsChecked == true)
                        key.SetValue(StartupValue, StartupCommand);
                    else
                        key.DeleteValue(StartupValue, false);
                }
                Note("Настройки автозапуска сохранены.");
            }
            catch (Exception e) { startup.IsChecked = startup.IsChecked != true; Error(e); }
        };
        shortcut.Click += delegate
        {
            SetShortcut();
            SaveDesktop();
        };
        alerts.Click += delegate
        {
            SaveDesktop();
        };
        autoChoice.Click += delegate
        {
            SaveDesktop();
        };
    }
    bool SaveDesktop()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(config));
            File.WriteAllText(AiPath("desktop.ini"), (shortcut.IsChecked == true ? "hotkey " : "") + (alerts.IsChecked == true ? "alerts " : "") + (autoChoice.IsChecked == true ? "suggest " : "") + (AutoStartProfile ? "autotest" : ""));
            return true;
        }
        catch (Exception e) { Error(e); return false; }
    }
    void SetShortcut()
    {
        if (hotkeyRegistered)
            UnregisterHotKey(shellHandle, ShortcutId);
        hotkeyRegistered = false;
        if (shortcut.IsChecked != true)
            return;
        hotkeyRegistered = RegisterHotKey(shellHandle, ShortcutId, 0x4003, 0x5A);
        if (!hotkeyRegistered)
        {
            shortcut.IsChecked = false;
            Note("Ctrl + Alt + Z занято другим приложением.");
        }
    }
    IntPtr ShortcutMessage(IntPtr hwnd, int msg, IntPtr key, IntPtr data, ref bool handled)
    {
        if (msg == 0x0312 && key.ToInt32() == ShortcutId)
        {
            handled = true;
            if (!closed)
                Show();
        }
        return IntPtr.Zero;
    }
    void DesktopEvents()
    {
        w.SourceInitialized += delegate
        {
            shellHandle = new WindowInteropHelper(w).Handle;
            HwndSource.FromHwnd(shellHandle).AddHook(ShortcutMessage);
            SetShortcut();
        };
        w.Closed += delegate
        {
            if (hotkeyRegistered)
                UnregisterHotKey(shellHandle, ShortcutId);
        };
    }
    void TrackNetwork(Snapshot state)
    {
        ConnectionTime(state);
        var before = previousSample;
        previousSample = state;
        long now = clock.ElapsedMilliseconds;
        double seconds = (now - lastSample) / 1000.0;
        lastSample = now;
        if (before == null)
            return;
        if (before.Route && !state.Route && alerts.IsChecked == true && DateTime.UtcNow - lastWarning > TimeSpan.FromMinutes(2))
        {
            lastWarning = DateTime.UtcNow;
            tray.ShowBalloonTip(3500, "ZapretPanel", "Сетевой шлюз недоступен. Проверьте подключение.", System.Windows.Forms.ToolTipIcon.Warning);
        }
        if (before.Key != state.Key)
        {
            Label("traffic").Text = "Сеть изменилась   ·   ожидаем замер";
            Score choice;
            if (!AutoStartProfile && autoChoice.IsChecked == true && owned == null && !state.External && state.Vpn == VPN.Off &&
               Selected == saved && !aiBusy && dialog == null && settings == null && suggestions.TryGetValue("Сеть " + state.Key, out choice))
            {
                // Network suggestions stay temporary until the user confirms or starts Zapret.
                loading = true;
                try
                {
                    profiles.SelectedIndex = ProfileIndex(choice.Name);
                }
                finally { loading = false; }
                ProfileStatus();
                Note("Выбран профиль для этой сети. Подключение не переключалось.");
            }
            return;
        }
        if (!state.Traffic)
            return;
        if (!before.Traffic)
        {
            Label("traffic").Text = "Ожидаем замер скорости…";
            return;
        }
        if (seconds < .5 || seconds > 75 || state.Received < before.Received || state.Sent < before.Sent)
            return;
        ShowRates((state.Received - before.Received) * 8e-6 / seconds, (state.Sent - before.Sent) * 8e-6 / seconds);
    }
    static void TestReleases()
    {
        if (ReleaseVersion(BuildTag) <= ReleaseVersion("v2.1.0-beta.1"))
            throw new Exception("Release order");
        if (PageTags("/" + Repo + "/releases/tag/v0.1.0-beta.1\"").Length != 1)
            throw new Exception("Release page parser");
        var releases = new[] { new Release { tag_name = "v1.0.0" }, new Release { tag_name = "v2.0.0-beta.3", prerelease = true }, new Release { tag_name = "v9.0.0", draft = true }, new Release { tag_name = "invalid" } };
        if (Latest(releases, true) != releases[1] || Latest(releases, false) != releases[0] || ReleaseVersion("v2.1.0") <= ReleaseVersion(BuildTag))
            throw new Exception("Release channel");
        var test = new Release { assets = new[] { new Asset { name = "panel.zip", digest = "sha256:abc" } } };
        if (!MatchesAsset(test, "panel.zip", "ABC") || MatchesAsset(test, "other.zip", "ABC") || MatchesAsset(test, "panel.zip", "AAA"))
            throw new Exception("Release digest");
        Console.WriteLine("Release tags, channels and asset matching OK");
    }
}
