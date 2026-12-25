using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Net;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Reflection;
using Forms = System.Windows.Forms;

partial class PanelApp
{
    readonly string root, config;
    readonly Window w;
    readonly ListBox profiles, history;
    readonly CheckBox hide;
    readonly Button power, undo;
    readonly List<string> names;
    bool archive;
    readonly List<Record> records = new List<Record>();
    Process owned;
    string running, saved, previousProfile;
    bool savedHide, loading, quitting;
    Action startBackground;
    Forms.NotifyIcon tray;
    Forms.ToolStripItem toggle;
    readonly DispatcherTimer timer = new DispatcherTimer();
    class Record
    {
        public string Name, Date; public int Ok, Err, Skip, Ping, Fail;
    }
    T Ui<T>(string id) where T : class
    {
        return (T)w.FindName(id);
    }
    TextBlock Label(string id)
    {
        return Ui<TextBlock>(id);
    }
    Button Btn(string id)
    {
        return Ui<Button>(id);
    }
    string Selected
    {
        get
        {
            return profiles.SelectedItem == null ? null : ((ProfileRow)profiles.SelectedItem).Key;
        }
    }
    string PathOf(string path)
    {
        return Path.Combine(root, path);
    }
    void Note(string s)
    {
        Label("note").Text = s;
        Label("note").ToolTip = s;
    }
    void Error(Exception e)
    {
        Notice(w, e.Message, "Ошибка");
    }
    static string Original(string s)
    {
        return s == "general" ? "Основной" : Regex.Replace(s, @"^general \((.+)\)$", "$1");
    }
    static ImageSource LoadBrand()
    {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Brand.xaml"))
        {
            var mark = (DrawingImage)XamlReader.Load(stream);
            mark.Freeze();
            return mark;
        }
    }
    static readonly Lazy<ImageSource> brand = new Lazy<ImageSource>(LoadBrand);
    PanelApp(string dir, string file)
    {
        root = dir;
        config = file;
        ReadAppearance();
        Discover();
        w = (Window)XamlReader.Parse(Regex.Replace(Layout(), "#[a-fA-F0-9]{6}", m =>
            {
                paletteKeys.Add(m.Value);
                return "{DynamicResource Palette" + m.Value.Substring(1) + "}";
            }));
        RefreshResources();
        w.Resources["ControlWeight"] = light ? FontWeights.Normal : FontWeights.SemiBold;
        Ui<Image>("brandMark").Source = brand.Value;
        Label("buildLabel").Text = "ZapretPanel   " + BuildTag;
        w.SourceInitialized += delegate
        {
            var source = System.Windows.Interop.HwndSource.FromHwnd(new System.Windows.Interop.WindowInteropHelper(w).Handle);
            source.AddHook(ThemeMessage);
        };
        Dark(w);
        profiles = Ui<ListBox>("profiles");
        history = Ui<ListBox>("history");
        hide = Ui<CheckBox>("hide");
        power = Btn("power");
        undo = Btn("undo");
        ReadEngine();
        names = EngineNames(modern).ToList();
        if (names.Count == 0)
            throw new Exception("Поместите программу рядом с general.bat.");

        Label("count").Text = names.Count.ToString();
        profiles.SelectionChanged += delegate
        {
            if (redrawingProfiles)
                return;
            if (!loading && Selected != null && Selected != saved)
            {
                try
                {
                    Save();
                }
                catch (Exception e) { profiles.SelectedIndex = ProfileIndex(saved); Error(e); return; }
            }
            ShowSuggestion();
            ShowHistory();
            if (owned == null)
                power.CommandParameter = AutoStartProfile ? "Автоподбор" : Short(Selected ?? "general");
        };
        monitor.Tick += async delegate { await MeasureGame(); };
        Interaction();
        Shell();
        Btn("settings").Click += delegate
        {
            SettingsWindow();
        };

        Btn("compare").Click += delegate
        {
            if (!Btn("compare").IsEnabled)
                return;
            if (trace != null)
            {
                Notice(w, "Остановите игровые замеры перед сравнением профилей.");
                return;
            }
            CompareWindow();
        };
        Btn("happ").Click += delegate
        {
            Switch(true);
        };
        power.Click += delegate
        {
            Toggle();
        };
        undo.Click += delegate
        {
            if (previousProfile == null)
                return;
            profiles.SelectedIndex = ProfileIndex(previousProfile);
            Reveal();
        };
        Btn("source").Click += delegate
        {
            archive = !archive;
            ShowRecords();
        };
        Btn("refresh").Click += async delegate { await RefreshReports(); };
        Btn("telegram").Click += async delegate
        {
            Btn("telegram").IsEnabled = false;
            try
            {
                await VerifyLaunch("utils");
                DesktopShell().ShellExecute(Path.Combine(root, "utils", "TelegramPanel.exe"), "", Path.Combine(root, "utils"), "open", 1);
            }
            catch (Exception e) { Notice(w, e.Message, "Telegram"); }
            finally { Btn("telegram").IsEnabled = true; }
        };
        Btn("probe").Click += async delegate { await Probe(); };
        ProfileControls();
        Load();
        w.Loaded += delegate
        {
            Reveal();
        };
        startBackground = async delegate { Update(); await RefreshReports(); };
    }
    void Reveal()
    {
        profiles.UpdateLayout();
        var item = profiles.ItemContainerGenerator.ContainerFromIndex(profiles.SelectedIndex) as ListBoxItem;
        if (item != null)
            item.BringIntoView();
    }
    void ProfileStatus()
    {
        bool canUndo = previousProfile != null && previousProfile != Selected && names.Contains(previousProfile);
        undo.Visibility = canUndo ? Visibility.Visible : Visibility.Collapsed;
        if (canUndo)
        {
            Label("undoLabel").Text = "Вернуть «" + Short(previousProfile) + "»";
            undo.ToolTip = Label("undoLabel").Text + " для следующего запуска Zapret";
        }
        Note((AutoStartProfile ? "Ручной профиль  ·  " : "Профиль для запуска  ·  ") + Short(Selected ?? saved));
    }
    string[] Settings(string file)
    {
        var lines = File.ReadAllLines(file);
        if (lines.Length != 2 || !names.Contains(lines[0]) || (lines[1] != "1" && lines[1] != "0"))
            throw new Exception("Настройки повреждены или профиль отсутствует.");
        return lines;
    }
    void Load()
    {
        var original = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\zapret", "zapret-discord-youtube", "") as string;
        saved = names.Contains(original) ? original : names[0];
        savedHide = true;
        string warning = null;
        string loadFrom = modern && !File.Exists(ProfileSettings) ? config : ProfileSettings;
        if (File.Exists(loadFrom))
        {
            try
            {
                var lines = Settings(loadFrom);
                saved = lines[0];
                savedHide = lines[1] == "1";
            }
            catch (Exception e) { warning = e.Message; }
        }
        names.Remove(saved);
        names.Insert(0, saved);
        originalOrder = names.ToArray();
        try
        {
            ReadLibrary();
        }
        catch (Exception e) { warning = e.Message; }
        previousProfile = null;
        hide.IsChecked = savedHide;
        Populate(saved);
        if (warning != null)
            Note(warning);
    }
    void Save(bool trayOnly = false)
    {
        string choice = trayOnly ? saved : Selected;
        if (choice == null)
            return;
        Directory.CreateDirectory(Path.GetDirectoryName(ProfileSettings));
        if (!File.Exists(ProfileSettings))
            File.WriteAllLines(ProfileSettings, new[] { saved, savedHide ? "1" : "0" });
        if (choice != saved || hide.IsChecked != savedHide)
        {
            string temp = ProfileSettings + "." + Guid.NewGuid() + ".tmp";
            try
            {
                File.WriteAllLines(temp, new[] { choice, hide.IsChecked == true ? "1" : "0" });
                File.Replace(temp, ProfileSettings, ProfileSettings + ".bak");
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        if (choice != saved)
            previousProfile = saved;
        saved = choice;
        savedHide = hide.IsChecked == true;
        ProfileStatus();
        ShowSuggestion();
    }
    int historyVersion;
    bool readingReports;
    async Task RefreshReports()
    {
        int version = ++historyVersion;
        var dir = ReportDir;
        var allowed = new HashSet<string>(names);
        readingReports = true;
        Btn("refresh").IsEnabled = false;
        if (tray != null)
            Modes();
        try
        {
            var reports = await Task.Run(() => LoadReports(dir, allowed));
            if (!closed && version == historyVersion)
                ApplyReports(reports);
        }
        catch (Exception e) { if (!closed && version == historyVersion) Note(e.Message); }
        finally
        {
            if (!closed && version == historyVersion)
            {
                readingReports = false;
                Btn("refresh").IsEnabled = true;
                if (tray != null)
                    Modes();
            }
        }
    }
    void ReadHistory()
    {
        ApplyReports(LoadReports(ReportDir, new HashSet<string>(names)));
    }
    void ApplyReports(List<SavedComparison> reports)
    {
        reportCache = reports;
        UpdateSuggestions();
        ShowRecords();
    }
    void ShowRecords()
    {
        records.Clear();
        try
        {
            if (!archive)
            {
                foreach (var report in RecentReports().Take(100))
                {
                    string when = report.Utc.ToLocalTime().ToString("dd.MM.yy HH:mm");
                    foreach (var score in report.Rows)
                    {
                        records.Add(new Record { Name = score.Name, Date = when, Ok = score.Ok, Err = 8 - score.Ok, Skip = score.Discord, Ping = score.Youtube, Fail = score.Failed ? 1 : 0 });
                    }
                }
                ShowHistory();
                return;
            }
            var pattern = new Regex(@"^(general.*?)\.bat\s*:\s*HTTP OK:\s*(\d+), ERR:\s*(\d+), UNSUP:\s*(\d+), Ping OK:\s*(\d+), Fail:\s*(\d+)");
            foreach (string f in Directory.GetFiles(EnginePath("utils"), "test_results_*.txt", SearchOption.AllDirectories).OrderByDescending(x => x).Take(100))
            {
                DateTime date;
                if (!DateTime.TryParseExact(Path.GetFileNameWithoutExtension(f).Substring(13), "yyyy-MM-dd_HH-mm-ss", null, System.Globalization.DateTimeStyles.None, out date))
                    continue;
                foreach (var line in File.ReadLines(f))
                {
                    var m = pattern.Match(line);
                    if (!m.Success)
                        continue;
                    var g = m.Groups;
                    records.Add(new Record { Name = g[1].Value, Date = date.ToString("dd.MM.yy HH:mm"), Ok = int.Parse(g[2].Value), Err = int.Parse(g[3].Value), Skip = int.Parse(g[4].Value), Ping = int.Parse(g[5].Value), Fail = int.Parse(g[6].Value) });
                }
            }
        }
        catch (Exception e) { Note(e.Message); }
        ShowHistory();
    }
    void ShowHistory()
    {
        history.Items.Clear();
        var rows = records.Where(x => x.Name == Selected).ToList();
        bool empty = rows.Count == 0;
        history.Visibility = Ui<StackPanel>("historySummary").Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
        Ui<StackPanel>("emptyHistory").Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        Btn("emptyAction").Content = archive ? "Открыть тесты панели" : "Сравнить профили";
        Label("emptyProfile").Text = Short(Selected ?? "") + "  ·  Нет тестов";
        Label("emptyHint").Text = archive ? "В архиве service.bat нет результатов для этого профиля. Перейдите в «Тесты панели»." : "За последние 48 часов результатов нет. Нажмите «Сравнить профили», чтобы запустить тест.";
        Label("origin").Text = archive ? "Архив service.bat  ·  до 100 тестов" : "Панель  ·  последние 48 ч  ·  до 100 тестов";
        Btn("source").Content = archive ? "Тесты панели" : "Архив service.bat";
        Label("col3").Text = archive ? "Пропуск" : "Discord";
        Label("col4").Text = archive ? "Ping OK" : "YouTube";
        foreach (var r in rows)
            history.Items.Add(new
            {
                r.Date,
                r.Ok,
                r.Err,
                Skip = archive ? r.Skip.ToString() : r.Fail > 0 ? "Сбой" : r.Skip + "/4",
                Ping = archive ? r.Ping + "/" + (r.Ping + r.Fail) : r.Fail > 0 ? "Сбой" : r.Ping + "/4"
            });
        int ok = rows.Sum(x => x.Ok), all = ok + rows.Sum(x => x.Err);
        double ratio = all == 0 ? 0 : (double)ok / all;
        Label("stats").Text = Short(Selected ?? "") + "   ·   " + (all == 0 ? "Пока нет тестов" : String.Format("Успешных запросов  {0} из {1}", ok, all));
        Label("ratio").Text = all == 0 ? "—" : ratio.ToString("P0");
        Ui<Border>("meter").RenderTransform = new ScaleTransform(ratio, 1);
    }
    string Arguments(string name)
    {
        if (!names.Contains(name))
            throw new Exception("Выберите профиль.");
        string tcp = "12", udp = "12", flag = EnginePath(@"utils\game_filter.enabled");
        if (File.Exists(flag))
        {
            var lines = File.ReadAllLines(flag);
            string mode = lines.Select(x => x.Trim().ToLowerInvariant()).FirstOrDefault(x => x.StartsWith("mode=") || x == "all" || x == "tcp" || x == "udp") ?? "disabled";
            mode = mode.Replace("mode=", "");
            if (mode == "all" || mode == "tcp")
                tcp = Ports(lines, "tcp");
            if (mode == "all" || mode == "udp")
                udp = Ports(lines, "udp");
        }
        var script = modern ? VerifiedLines(name + ".bat") : File.ReadAllLines(EnginePath(name + ".bat"));
        string marker = "\"%BIN%" + EngineExe + "\"";
        int i = Array.FindIndex(script, x => x.StartsWith("start ") && x.Contains(marker));
        if (i < 0)
            throw new Exception("Не найден запуск " + EngineExe + " в " + name);
        var parts = new List<string>();
        bool complete = false;
        for (; i < script.Length; i++)
        {
            string line = script[i].Trim();
            if (line == "")
                continue;
            if (parts.Count == 0)
                line = line.Substring(line.IndexOf(marker, StringComparison.Ordinal) + marker.Length).Trim();
            if (!line.StartsWith("--") && !(modern && line.StartsWith("%YoutubeWSProfile%")))
                throw new Exception("Неизвестный формат профиля " + name);
            parts.Add(line.TrimEnd('^', ' '));
            if (!line.EndsWith("^"))
            {
                complete = true;
                break;
            }
        }
        string args = String.Join(" ", parts).Replace("^!", "!").Replace("%GameFilterTCP%", tcp).Replace("%GameFilterUDP%", udp);
        if (modern)
            args = ExpandWS(args);
        args = args.Replace("%BIN%", @".\").Replace("%LISTS%", @"..\lists\").Replace("%LUA%", @"..\lua\");
        if (!complete || args.Contains("%") || !args.StartsWith(modern ? "--wf-tcp-out=" : "--wf-tcp=") || args.EndsWith("--new"))
            throw new Exception("Неполный профиль " + name);
        foreach (Match m in Regex.Matches(args, @"(?:=@?|:)""([^""]+)"""))
        {
            string path = m.Groups[1].Value;
            if (!path.Contains(@"\") && !path.Contains("/"))
                continue;
            if (!File.Exists(Path.Combine(EngineBin, path)))
                throw new Exception("Нет файла " + path);
        }
        return args;
    }
    static string Ports(string[] lines, string key)
    {
        var line = lines.FirstOrDefault(x => x.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase));
        if (line == null)
            return "1024-65535";
        string value = line.Substring(4).Trim();
        if (!Regex.IsMatch(value, @"^\d{1,5}(-\d{1,5})?(,\d{1,5}(-\d{1,5})?)*$"))
            throw new Exception("Проверьте порты " + key);
        foreach (var token in value.Split(','))
        {
            int[] p = token.Split('-').Select(int.Parse).ToArray();
            if (p[0] < 1 || p.Last() > 65535 || p[0] > p.Last())
                throw new Exception("Недопустимый диапазон " + token);
        }
        return value;
    }
    void StartProcess(string exe, string args, string folder)
    {
        owned = Process.Start(new ProcessStartInfo(exe, args) { WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true });
    }
    void Stop()
    {
        if (owned == null)
            return;
        if (!owned.HasExited)
        {
            owned.Kill();
            if (!owned.WaitForExit(2000))
                throw new Exception("Процесс ещё завершается.");
        }
        owned.Dispose();
        owned = null;
    }
    static bool External()
    {
        foreach (string exe in new[] { "winws", "winws2" })
        {
            var ps = Process.GetProcessesByName(exe);
            foreach (var p in ps)
                p.Dispose();
            if (ps.Length > 0)
                return true;
        }
        return false;
    }
    async void Update()
    {
        Schedule();
        if (changingEngine || switching || comparing || recovering || closed)
            return;
        int ticket = ++revision;
        try
        {
            var state = await Inspect(periodic: true);
            if (ticket != revision || closed || switching || comparing)
                return;
            if (current == null || current.Vpn != state.Vpn || current.External != state.External)
                Log("state vpn=" + state.Vpn + " winws=" + state.External + " owned=" + (owned != null));
            string before = CurrentNetwork;
            TrackNetwork(state);
            current = state;
            SampleQuality();
            if (before != CurrentNetwork)
                UpdatePlan();
            var net = Label("net");
            if (!Equals(net.ToolTip, state.Network))
            {
                net.Text = state.Network;
                net.ToolTip = state.Network;
            }
        }
        catch (Exception e)
        {
            if (ticket != revision || closed)
                return;
            current = null;
            UpdatePlan();
            Note(e.Message);
            ResetQuality();
            Log("poll " + e.GetType().Name);
        }
        if (!switching && owned != null && owned.HasExited)
        {
            string reason = EngineExe + " завершился. Код " + owned.ExitCode + ". Проверьте драйвер и профиль.";
            owned.Dispose();
            owned = null;
            Notify(reason, Feedback.Failure);
            if (!w.IsVisible)
                tray.ShowBalloonTip(4000, "Zapret", reason, Forms.ToolTipIcon.Warning);
        }
        Modes();
        TrackAi();
        WatchSmartLink();
    }
    void Schedule()
    {
        var next = TimeSpan.FromSeconds(owned != null || switching || relay != null || aiPaused ? 2 : w.IsVisible && w.WindowState != WindowState.Minimized ? 4 : 60);
        if (timer.Interval != next)
            timer.Interval = next;
    }
    void Show()
    {
        bool cancelled = loginPending && !cancelLogin;
        cancelLogin = true;
        w.Show();
        w.WindowState = WindowState.Normal;
        w.Activate();
        if (cancelled)
            Notify("Вы открыли панель. Автоподключение отменено.");
        if (!comparing)
            Update();
    }
    void Run(bool resumeLogin = false, bool testTray = false)
    {
        var app = Application.Current;
        tray = new Forms.NotifyIcon { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location), Visible = true };
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Открыть Zapret", null, delegate
        {
            Show();
        });
        toggle = menu.Items.Add("Запустить", null, delegate
        {
            if (aiBox != null)
                Navigate("home");
            Toggle();
        });
        menu.Items.Add("Выход", null, delegate
        {
            quitting = true;
            w.Close();
        });
        happMenu = new Forms.ToolStripMenuItem("Happ", null, delegate
        {
            if (aiBox != null)
                Navigate("home");
            Switch(true);
        });
        menu.Items.Insert(2, happMenu);
        var quick = new Forms.ToolStripMenuItem("Избранные профили");
        menu.Items.Insert(3, quick);
        menu.Items.Insert(4, new Forms.ToolStripMenuItem("Состояние сети", null, delegate
        {
            Show();
            Navigate("network");
        }));
        menu.Items.Insert(5, new Forms.ToolStripMenuItem("Настройки Happ", null, delegate
        {
            Show();
            Navigate("preferences");
            SettingsWindow();
        }));
        menu.Items.Insert(5, new Forms.ToolStripMenuItem("AI DNS и диагностика", null, delegate
        {
            Show();
            Navigate("ai");
        }));
        menu.Opening += delegate
        {
            if (!comparing)
                Update();
            while (quick.DropDownItems.Count > 0)
            {
                var old = quick.DropDownItems[0];
                quick.DropDownItems.RemoveAt(0);
                old.Dispose();
            }
            foreach (string key in names.Where(n => favorites.Contains(n)))
            {
                var profile = key;
                var pick = new Forms.ToolStripMenuItem(Short(profile).Replace("&", "&&"));
                pick.Checked = Selected == profile;
                pick.Click += delegate
                {
                    if (comparing || switching || recovering || aiBusy || dialog != null)
                        return;
                    profiles.SelectedIndex = ProfileIndex(profile);
                    Reveal();
                    Show();
                    if (Selected != profile)
                        return;
                    Note(AutoStartProfile ? "Ручной профиль  ·  " + Short(profile) + ". Автоподбор включён." : "Выбран профиль " + Short(profile) + ". Применится при следующем запуске.");
                };
                quick.DropDownItems.Add(pick);
            }
            quick.Enabled = quick.DropDownItems.Count > 0 && !switching && !comparing && dialog == null;
        };
        tray.ContextMenuStrip = menu;
        tray.DoubleClick += delegate
        {
            Show();
        };
        w.Closing += (s, e) =>
        {
            if (changingEngine || switching || aiBusy || recovering)
            {
                if (autoSearch != null)
                    autoSearch.Cancel();
                e.Cancel = true;
                quitting = false;
                return;
            }
            if (comparing)
            {
                e.Cancel = true;
                quitting = false;
                cancellation.Cancel();
                return;
            }
            if (!quitting && hide.IsChecked == true)
            {
                e.Cancel = true;
                w.Hide();
                tray.ShowBalloonTip(2000, "Zapret", "Панель доступна в трее. Двойной щелчок открывает окно.", Forms.ToolTipIcon.Info);
                return;
            }
            if (policy != null)
            {
                e.Cancel = true;
                ExitAi();
                return;
            }
            try
            {
                Stop();
            }
            catch (Exception ex) { Error(ex); e.Cancel = true; quitting = false; return; }
            if (leaveAi != null)
                leaveAi();
            closed = true;
            if (networkView != null)
                networkView.Close();
            if (games != null)
                games.Close();
            timer.Stop();
            tray.Dispose();
            menu.Dispose();
        };
        w.IsVisibleChanged += delegate
        {
            Schedule();
            if (!w.IsVisible || w.WindowState == WindowState.Minimized)
                ResetQuality();
            else
                RenderConnectionTime();
            if (networkView != null)
                networkView.Resume();
        };
        w.StateChanged += delegate
        {
            Schedule();
            if (!w.IsVisible || w.WindowState == WindowState.Minimized)
                ResetQuality();
            else
                RenderConnectionTime();
            if (networkView != null)
                networkView.Resume();
            if (w.WindowState != WindowState.Minimized && !comparing)
                Update();
        };
        timer.Tick += delegate
        {
            Cleanup();
            if (paintAi != null && relay != null && !aiBusy && w.IsVisible && w.WindowState != WindowState.Minimized)
                paintAi();
            if (poll == null || poll.IsCompleted)
                Update();
        };
        AiStatus(aiInfo);
        if (File.Exists(AiMarker))
        {
            aiDirty = true;
            if (Admin())
                startBackground += async delegate { await ChangeAi(null, null); };
            else
                AiStatus("Откройте AI DNS для восстановления правил.");
        }
        DesktopEvents();
        WatchUi();
        Log("startup");
        Modes();
        Schedule();
        timer.Start();
        if (Assembly.GetExecutingAssembly().GetName().Name == "ZapretPanel")
            StartUpdates();
        if (testTray || resumeLogin || Environment.GetCommandLineArgs().Skip(1).Any(a => a == "--tray"))
        {
            // Register the hotkey and window hooks without laying out or rendering the window.
            new System.Windows.Interop.WindowInteropHelper(w).EnsureHandle();
            w.Dispatcher.BeginInvoke(new Action(async () =>
            {
                if (closed)
                    return;
                startBackground();
                if (testTray)
                    await TestTrayStartup();
                else
                    await ConnectAtLogin(resumeLogin);
            }));
            app.Run();
            return;
        }
        w.Loaded += delegate
        {
            startBackground();
        };
        app.Run(w);
    }
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--test-doh" && Assembly.GetExecutingAssembly().GetName().Name == "CheckPanel")
            return TestDoh();
        bool checkBuild = Assembly.GetExecutingAssembly().GetName().Name == "CheckPanel";
        if (checkBuild && args.Length == 1 && args[0] == "--verify-engines")
        {
            try
            {
                new Application();
                string dir = Directory.GetParent(AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar)).FullName;
                var checker = new PanelApp(dir, Path.Combine(Path.GetTempPath(), "ZapretPanelCheck-" + Guid.NewGuid(), "test.ini"));
                if (!Admin() || checker.VerifyFiles("") != "")
                    return 2;
                checker.TestEngines(true);
                return 0;
            }
            catch (Exception e) { Console.WriteLine(e); return 1; }
        }
        bool offline = checkBuild && args.Length == 2 && args[0] == "--offline";
        bool smoke = checkBuild && args.Length == 2 && args[0] == "--smoke";
        bool testTray = checkBuild && args.Length == 2 && args[0] == "--smoke-tray";
        bool test = offline || smoke || testTray || args.Length == 2 && args[0] == "--test" && checkBuild;
        try
        {
            using (var mutex = new Mutex(true, @"Local\ZapretPanelDS20" + (test ? "Test" : ""), out created))
            {
                bool resume = args.Length == 2 && args[0] == "--resume" && Admin();
                if (!created && resume)
                {
                    try
                    {
                        created = mutex.WaitOne(8000);
                    }
                    catch (AbandonedMutexException) { created = true; }
                }
                if (!created)
                {
                    Notice(null, "Панель уже открыта. Проверьте системный трей.");
                    return 0;
                }
                new Application();
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                if (checkBuild && args.Length == 1 && args[0] == "--test-providers")
                {
                    var ratings = Task.Run(async () => await Task.WhenAll(dnsUrls.Select((u, n) => ProbeProvider(n, "example.org")))).GetAwaiter().GetResult();
                    foreach (var row in ratings)
                        Console.WriteLine(row.Description());
                    return PickProvider(ratings) == null ? 1 : 0;
                }
                if (checkBuild && args.Length == 1 && args[0] == "--test-releases")
                {
                    var release = Latest(Releases(), true);
                    Console.WriteLine(release == null ? "No tags" : release.tag_name);
                    return release == null ? 1 : 0;
                }
                string dir = test ? args[1] : AppDomain.CurrentDomain.BaseDirectory;
                string file = test ? Path.Combine(Path.GetTempPath(), "ZapretPanelCheck-" + Guid.NewGuid(), "demo.ini") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"ZapretPanel\settings.ini");
                Window splash = null;
                bool resumeLogin = resume && args[1] == "login";
                if (!test && !resumeLogin && !args.Contains("--tray"))
                    splash = Splash();
                if (test && Environment.GetEnvironmentVariable("ZP_TEST_LIGHT") == "1")
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    File.WriteAllLines(Path.Combine(Path.GetDirectoryName(file), "appearance.ini"), new[] { "light", "1" });
                }
                var panel = new PanelApp(dir, file);
                Application.Current.MainWindow = panel.w;
                Application.Current.ShutdownMode = ShutdownMode.OnMainWindowClose;
                if (resume && panel.navigation.Contains(args[1]))
                    panel.w.Loaded += delegate
                    {
                        panel.resumeAi = args[1] == "ai";
                        panel.Navigate(args[1]);
                    };
                if (splash != null)
                    panel.w.ContentRendered += delegate
                    {
                        if (splash.IsVisible)
                            splash.Close();
                    };
                if (testTray)
                {
                    panel.w.ShowInTaskbar = false;
                    panel.w.Opacity = 0;
                    panel.Run(testTray: true);
                    return Environment.ExitCode;
                }
                if (offline)
                {
                    panel.TestUpdates();
                    return 0;
                }
                if (smoke)
                {
                    panel.w.ShowInTaskbar = false;
                    panel.w.Opacity = 0;
                    panel.w.ContentRendered += async delegate
                    {
                        try
                        {
                            await Task.Delay(750);
                            if (panel.current == null)
                                throw new Exception("Startup poll failed");
                            await panel.TestTrayPoll();
                            await panel.TestSwitchEngines();
                            foreach (string id in panel.navigation)
                            {
                                if (id == "network")
                                    continue;
                                panel.Navigate(id);
                                panel.w.UpdateLayout();
                                if (panel.page != id)
                                    throw new Exception("Failed to open " + id);
                            }
                            panel.Navigate("preferences");
                            panel.w.UpdateLayout();
                            await panel.TestSettingsLayout();
                            panel.Navigate("home");
                            Console.WriteLine("Window startup, pages and poll OK");
                        }
                        catch (Exception e) { Console.WriteLine(e); Environment.ExitCode = 1; }
                        panel.quitting = true;
                        panel.w.Close();
                    };
                    panel.Run();
                    return Environment.ExitCode;
                }
                if (test)
                    panel.Test();
                else
                    panel.Run(resumeLogin);
            }
            return 0;
        }
        catch (Exception e) { if (checkBuild) Console.WriteLine(e); else Notice(null, e.Message, "Ошибка запуска"); return 1; }
    }
    static bool created;
    void Test()
    {
        TestReleases();
        if (VerifyFiles("") != "")
            throw new Exception("Component mismatch");
        TestEngines(false);
        ValidatePrefs(ExportPrefs());
        TestV2();
        Relay.Test();
        AiWindow(true);
        Console.WriteLine("AI DNS relay and layout OK");
        TestControls();
        Splash(true);
        Notice(null, "Панель уже открыта. Проверьте системный трей.", preview: true);
        Notice(w, "Отключить Happ и запустить Zapret? Трафик пойдёт без VPN.", "Переключение подключения", "Перейти на Zapret", true);
        var modal = new Window { Title = "Тест", Height = 300, Content = new Grid() };
        Frame(modal);
        StartProcess(Path.Combine(Environment.SystemDirectory, "ping.exe"), "-n 10 127.0.0.1", Environment.SystemDirectory);
        if (owned.HasExited)
            throw new Exception("Test process failed");
        StopOwnedAsync().GetAwaiter().GetResult();
        if (owned != null)
            throw new Exception("Async stop");
        foreach (string name in names)
            Arguments(name);
        archive = true;
        ReadHistory();
        Console.WriteLine("Profiles " + names.Count + " records " + records.Count);
        TestDiscovery();
        var good = Evaluate(names[0], new List<int> { 10, 20, 30, 40, 50, 60, 70, 80 });
        var faster = Evaluate(names[1], new List<int> { 1, 2, 3, 4, 5, 6, 7, 8 });
        var partialResult = Evaluate(names[2], new List<int> { 1, 1, -1, 1, 1, 1, 1, -1 });
        scores = SortResults(new[] { good, faster, partialResult });
        if (scores[0] != faster || scores[1] != good || good.Median != 45 || partialResult.Youtube != 2 || partialResult.Discord != 4)
            throw new Exception("Invalid ranking");
        current.Key = "TEST";
        StoreReport("Сеть TEST", scores);
        archive = false;
        TestComparisonPlans();
        TestAutoProfile();
        ReadHistory();
        if (recommended != faster.Name)
            throw new Exception("Recommendation");
        var action = Btn("recommend");
        profiles.SelectedIndex = 1;
        if (saved != faster.Name || Settings(ProfileSettings)[0] != saved)
            throw new Exception("Profile autosave");
        if (action.Visibility != Visibility.Collapsed)
            throw new Exception("Duplicate recommendation");
        profiles.SelectedIndex = 0;
        if ((string)action.Content != "Выбрать" || action.Visibility != Visibility.Visible)
            throw new Exception("Alternative recommendation");
        Save();
        current.Key = "another";
        ShowSuggestion();
        if (recommended != null || (string)action.Content != "Сравнить")
            throw new Exception("Network mismatch");
        if (records.Count != 3)
            throw new Exception("Panel history");
        archive = true;
        ReadHistory();
        progress = new TextBlock();
        LastReport();
        if (scores.Count != 3 || scores[0].Name != faster.Name)
            throw new Exception("Report mismatch");
        new NetworkView(this, true).Test();
        TestRating();
        TestModes();
        Games(true);
        CompareWindow(true);
        Console.WriteLine("Ranking and CSV OK");
        string tests = ReportDir;
        var oldReport = Path.Combine(tests, "20000101-000000.csv");
        var keep = Path.Combine(tests, "unrelated.csv");
        File.WriteAllText(oldReport, "Profile;Discord;YouTube;MedianMs;Failed;Network");
        File.WriteAllText(keep, "do not delete");
        File.SetLastWriteTimeUtc(oldReport, DateTime.UtcNow.AddHours(-49));
        File.SetLastWriteTimeUtc(keep, DateTime.UtcNow.AddHours(-49));
        nextCleanup = DateTime.MinValue;
        Cleanup();
        if (File.Exists(oldReport) || !File.Exists(keep))
            throw new Exception("Retention failed");
        if (!Numbers(new List<int> { -1, 4, 8, 12 }).ToString().Contains("1/4"))
            throw new Exception("Statistics failed");
        Console.WriteLine("Retention and ICMP statistics OK");
        File.WriteAllText(oldReport, "Different CSV header");
        var reports = Reports();
        if (reports.Count != 1 || DeleteReports(reports) != 1 || Reports().Count != 0 ||
           !File.Exists(keep) || !File.Exists(oldReport))
            throw new Exception("Manual cleanup failed");
        ReadHistory();
        LastReport();
        Report();
        if (scores.Count != 0 || choose.IsEnabled || suggestions.Count != 0 || reportCache.Count != 0)
            throw new Exception("Stale rating");
        Console.WriteLine("Manual cleanup and empty ranking OK");
        var old = Selected;
        profiles.SelectedIndex = (profiles.SelectedIndex + 1) % names.Count;
        hide.IsChecked = !savedHide;
        Save(true);
        bool traySetting = savedHide;
        undo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (Selected != old || saved != old || savedHide != traySetting || Settings(ProfileSettings)[0] != old)
            throw new Exception("Profile undo failed");
        TestLibrary();
        var exported = ExportPrefs();
        ValidatePrefs(exported);
        ApplyPrefs(exported);
        if (!exported.SequenceEqual(ExportPrefs()))
            throw new Exception("Preferences round trip");
        Navigate("home");
        var grid = (Grid)w.Content;
        w.Content = null;
        grid.Resources = w.Resources;
        grid.Background = w.Background;
        System.Windows.Documents.TextElement.SetForeground(grid, w.Foreground);
        System.Windows.Documents.TextElement.SetFontSize(grid, 14);
        System.Windows.Documents.TextElement.SetFontFamily(grid, w.FontFamily);
        power.Tag = "Выключен";
        power.CommandParameter = Short(Selected);
        Btn("happ").Tag = "Включён";
        Btn("happ").CommandParameter = "VPN-туннель";
        Label("net").Text = "Ethernet  /  VPN";
        PreviewDashboard();
        grid.Measure(new Size(956, 640));
        grid.Arrange(new Rect(0, 0, 956, 640));
        grid.UpdateLayout();
        if (Ui<DockPanel>("dashboard").ActualHeight < 480)
            throw new Exception("Home does not fit");
        foreach (string id in new[] { "qualityTitle", "qualityHint", "qualityDelay", "qualityLoss", "uptime" })
        {
            var field = Label(id);
            var origin = field.TranslatePoint(new Point(), grid);
            if (origin.Y + field.ActualHeight > 640 - 38 || field.ActualHeight < 14 || origin.X + field.ActualWidth > 956)
                throw new Exception("Quality field clipped: " + id);
        }
        foreach (string id in serviceIds)
        {
            var label = Label(id);
            foreach (int code in new[] { 200, 302, 403, 503 })
            {
                var sample = new TextBlock { Text = ShortProbe(HttpStatus(code), 10500), FontFamily = label.FontFamily, FontSize = label.FontSize };
                sample.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                if (sample.DesiredSize.Width > label.ActualWidth - 32)
                    throw new Exception("Service timing clipped " + id + " " + label.ActualWidth);
            }
        }
        grid.Measure(new Size(1020, 690));
        grid.Arrange(new Rect(0, 0, 1020, 690));
        grid.UpdateLayout();
        Reveal();
        grid.UpdateLayout();

        var image = new System.Windows.Media.Imaging.RenderTargetBitmap(1020, 690, 96, 96, PixelFormats.Pbgra32);
        image.Render(grid);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
        using (var f = File.Create("preview.png"))
            encoder.Save(f);
        Navigate("library");
        grid.UpdateLayout();
        if ((history.Items.Count == 0 ? Ui<StackPanel>("emptyHistory").ActualHeight : history.ActualHeight) < 40)
            throw new Exception("History does not fit");
        profiles.IsEnabled = false;
        power.IsEnabled = false;
        Btn("happ").IsEnabled = false;
        power.Tag = "Запуск…";
        Btn("happ").Tag = "Выключен";
        grid.UpdateLayout();
        var busyImage = new System.Windows.Media.Imaging.RenderTargetBitmap(1020, 690, 96, 96, PixelFormats.Pbgra32);
        busyImage.Render(grid);
        var busyEncoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        busyEncoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(busyImage));
        using (var f = File.Create("busy.png"))
            busyEncoder.Save(f);
        var pixels = new byte[1020 * 690 * 4];
        busyImage.CopyPixels(pixels, 1020 * 4, 0);
        int bright = 0;
        for (int y = 140; y < 525; y++)
            for (int x = 40; x < 270; x++)
            {
                int k = (y * 1020 + x) * 4;
                if (pixels[k] > 225 && pixels[k + 1] > 225 && pixels[k + 2] > 225)
                    bright++;
            }
        if (!light && bright > 5000)
            throw new Exception("Light background during switch");
        power.Tag = "Выключен";
        Btn("happ").Tag = "Запуск…";
        grid.UpdateLayout();
        var backImage = new System.Windows.Media.Imaging.RenderTargetBitmap(1020, 690, 96, 96, PixelFormats.Pbgra32);
        backImage.Render(grid);
        var backEncoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        backEncoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(backImage));
        using (var f = File.Create("back.png"))
            backEncoder.Save(f);
        Console.WriteLine("Dark profile list during switch OK");
        profiles.IsEnabled = true;
        power.IsEnabled = true;
        Btn("happ").IsEnabled = true;
        var item = profiles.ItemContainerGenerator.ContainerFromIndex(0) as ListBoxItem;
        item.Tag = "running";
        profiles.SelectedIndex = 1;
        power.Tag = "Включён";
        power.CommandParameter = Short(names[0]);
        Btn("happ").Tag = "Выключен";
        grid.Measure(new Size(904, 580));
        grid.Arrange(new Rect(0, 0, 904, 580));
        grid.UpdateLayout();
        var alternate = new System.Windows.Media.Imaging.RenderTargetBitmap(904, 580, 96, 96, PixelFormats.Pbgra32);
        alternate.Render(grid);
        var altEncoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        altEncoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(alternate));
        using (var f = File.Create("alt.png"))
            altEncoder.Save(f);
        Console.WriteLine(Label("stats").Text);
    }
}
