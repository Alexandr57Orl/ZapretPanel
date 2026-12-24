using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

partial class PanelApp
{
    bool compact;
    static bool Admin()
    {
        using (var identity = WindowsIdentity.GetCurrent())
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }
    bool AdminPage(string target, Action beforeRestart = null)
    {
        if (Admin())
            return true;
        if (quitting || closed || aiBusy || switching || recovering || comparing)
            return false;
        if (!Notice(w, "Для этой функции нужны права администратора. Панель перезапустится с повышенными правами до выхода. После запуска повторите действие.", "Разрешить перезапуск?", "Продолжить"))
            return false;
        try
        {
            if (beforeRestart != null)
                beforeRestart();
            if (target == "home" && Selected != saved)
                Save();
            using (var p = Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--resume " + target) { UseShellExecute = true, Verb = "runas", WorkingDirectory = root }))
            {
                if (p != null)
                {
                    quitting = true;
                    w.Close();
                }
            }
        }
        catch (System.ComponentModel.Win32Exception e) { if (e.NativeErrorCode != 1223) Error(e); }
        catch (Exception e) { Error(e); }
        return false;
    }
    void StoreAppearance()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(config));
        File.WriteAllLines(AiPath("appearance.ini"), new[] { theme, compact ? "1" : "0", accent.ToString(), dense ? "1" : "0", reduceMotion ? "1" : "0", narrow ? "1" : "0" });
    }
    void ApplySize()
    {
        var work = SystemParameters.WorkArea;
        w.MinWidth = Math.Min(956, work.Width);
        w.MinHeight = Math.Min(640, work.Height);
        w.Width = Math.Min(compact ? 956 : 1120, work.Width);
        w.Height = Math.Min(compact ? 640 : 746, work.Height);
    }
    bool settingsReady;
    Border updatesCard;
    void PrepareSettings()
    {
        ConfigureGeneralSettings();
        ReadServiceSettings();
        updatesCard = ReleaseControls();
    }
    void SettingsPage()
    {
        if (settingsReady)
            return;
        var list = Ui<StackPanel>("settingsList");
        list.Children.Insert(1, ThemeCard());
        if (Assembly.GetExecutingAssembly().GetName().Name == "CheckPanel")
        {
            object testEntry = null;
            list.Children.Add(StartupCard(() => testEntry, (previous, next) => testEntry = next));
        }
        else
            list.Children.Add(StartupCard(LoginEntry, WriteLogin));
        EnginePanel(list);
        list.Children.Add(BackupCard());
        list.Children.Add(updatesCard);
        ServiceSettings(list);
        list.Children.Add(AboutCard());
        SettingsNavigation(list);
        settingsReady = true;
    }

    void ConfigureGeneralSettings()
    {
        var group = Ui<StackPanel>("generalSettings");
        var size = Option("Компактное окно", compact);
        group.Children.Add(size);
        ApplySize();
        size.Click += delegate
        {
            try
            {
                compact = size.IsChecked == true;
                ApplySize();
                StoreAppearance();
            }
            catch (Exception e) { Error(e); }
        };
        hide.Click += delegate
        {
            try
            {
                Save(true);
                Note("Поведение при закрытии сохранено.");
            }
            catch (Exception e) { hide.IsChecked = savedHide; Error(e); }
        };
        DesktopOptions(group);
        group.Children.Add(StatusLine("Ctrl + 1…8 переключает разделы по порядку, кроме Telegram."));
    }

    Border ThemeCard()
    {
        var appearance = new StackPanel();
        appearance.Children.Add(CardTitle("Тема оформления"));
        var row = new WrapPanel();
        w.RegisterName("themeOptions", row);
        appearance.Children.Add(row);
        var keys = new[] { "dark", "light", "auto" };
        var titles = new[] { "Тёмная", "Светлая", "Как в Windows" };
        var themes = new Button[keys.Length];
        Action show = () =>
        {
            for (int j = 0; j < themes.Length; j++)
            {
                bool selected = theme == keys[j];
                themes[j].Content = (selected ? "✓  " : "") + titles[j];
                themes[j].Background = Color(selected ? "#BCA6FF" : "#282935");
                themes[j].Foreground = Color(selected ? "#201630" : "#F2F1FF");
            }
        };
        for (int i = 0; i < keys.Length; i++)
        {
            int n = i;
            var button = UiButton(titles[i]);
            button.Width = i == 2 ? 176 : 128;
            themes[i] = button;
            row.Children.Add(button);
            button.Click += delegate
            {
                string previous = theme;
                try
                {
                    theme = keys[n];
                    StoreAppearance();
                }
                catch (Exception e) { theme = previous; Error(e); return; }
                ApplyTheme();
                show();
            };
        }
        show();
        appearance.Children.Add(StatusLine("«Как в Windows» автоматически меняет тему вместе с системой."));
        DesignControls(appearance, show);
        return PanelCard(appearance);
    }

    Border BackupCard()
    {
        var data = new StackPanel();
        data.Children.Add(CardTitle("Резервная копия"));
        data.Children.Add(UiText("Сохранённый профиль, режим трея, названия и избранное. Без путей к приложениям и данных VPN."));
        var export = UiButton("Экспорт");
        var import = UiButton("Импорт");
        data.Children.Add(ActionRow(export, import));
        export.Click += delegate
        {
            var pick = new SaveFileDialog { FileName = "ZapretPanel-settings.txt", Filter = "Настройки панели|*.txt" };
            if (pick.ShowDialog(w) == true)
                try
                {
                    File.WriteAllLines(pick.FileName, ExportPrefs(), Encoding.UTF8);
                    Notify("Настройки сохранены.", Feedback.Success);
                }
                catch (Exception e) { Error(e); }
        };
        import.Click += delegate
        {
            var pick = new OpenFileDialog { Filter = "Настройки панели|*.txt" };
            if (pick.ShowDialog(w) != true)
                return;
            try
            {
                if (new FileInfo(pick.FileName).Length > 65536)
                    throw new IOException("Слишком большой файл.");
                var lines = File.ReadAllLines(pick.FileName);
                ValidatePrefs(lines);
                if (!Notice(w, "Заменить сохранённый профиль, избранное и названия? Текущие параметры будут сохранены в before-import.txt.", "Импорт настроек", "Импортировать"))
                    return;
                Directory.CreateDirectory(Path.GetDirectoryName(config));
                var backup = ExportPrefs();
                File.WriteAllLines(AiPath("before-import.txt"), backup, Encoding.UTF8);
                try
                {
                    ApplyPrefs(lines);
                }
                catch { ApplyPrefs(backup); throw; }
                Notify("Настройки импортированы. Активное подключение не изменено.", Feedback.Success);
            }
            catch (Exception e) { Error(e); }
        };
        return PanelCard(data);
    }

    Border AboutCard()
    {
        var about = new StackPanel();
        about.Children.Add(CardTitle("Что нового   ·   " + BuildTag));
        about.Children.Add(UiText("В разделе «Автозапуск» выберите, что делать при входе в Windows. Можно оставить панель в трее, запустить Zapret или восстановить последнее подключение."));
        var access = StatusLine(Admin() ? "Панель запущена с правами администратора." : "Обычный режим. Для управления драйвером и правилами DNS понадобится подтверждение Windows.");
        access.Foreground = Color("#C5AEFF");
        about.Children.Add(access);
        return PanelCard(about);
    }

    string[] ExportPrefs()
    {
        return new[] { "ZapretPanel/2", saved, savedHide ? "1" : "0" }.Concat(names.Where(n => favorites.Contains(n) || aliases.ContainsKey(n)).Select(n => n + "\t" + (favorites.Contains(n) ? "1" : "0") + "\t" + (aliases.ContainsKey(n) ? aliases[n] : ""))).ToArray();
    }
    void ValidatePrefs(string[] lines)
    {
        if (lines.Length < 3 || lines[0] != "ZapretPanel/2" || !names.Contains(lines[1]) || (lines[2] != "0" && lines[2] != "1"))
            throw new InvalidDataException("Проверьте файл настроек и наличие профиля.");
        var keys = new System.Collections.Generic.HashSet<string>();
        foreach (string row in lines.Skip(3))
        {
            var a = row.Split('\t');
            if (a.Length != 3 || !names.Contains(a[0]) || !keys.Add(a[0]) || (a[1] != "0" && a[1] != "1") || a[2].Length > 40 || a[2].Any(char.IsControl))
                throw new InvalidDataException("Некорректная запись профиля.");
        }
    }
    void ApplyPrefs(string[] lines)
    {
        aliases.Clear();
        favorites.Clear();
        foreach (string row in lines.Skip(3))
        {
            var a = row.Split('\t');
            if (a[1] == "1")
                favorites.Add(a[0]);
            if (a[2] != "")
                aliases[a[0]] = a[2];
        }
        WriteLibrary();
        hide.IsChecked = lines[2] == "1";
        Populate(lines[1]);
        Save();
    }
}
