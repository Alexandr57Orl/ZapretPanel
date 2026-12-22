using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

partial class PanelApp
{
    class ProfileRow : System.ComponentModel.INotifyPropertyChanged
    {
        public string Key
        {
            get; set;
        }
        public string Title
        {
            get; set;
        }
        public string Icon
        {
            get; set;
        }
        public bool Favorite
        {
            get; set;
        }
        public string Rating
        {
            get; set;
        }
        Visibility shown;
        public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;
        public Visibility Shown
        {
            get
            {
                return shown;
            }
            set
            {
                if (shown == value)
                    return;
                shown = value;
                var changed = PropertyChanged;
                if (changed != null)
                    changed(this, new System.ComponentModel.PropertyChangedEventArgs("Shown"));
            }
        }
        public string Hint
        {
            get
            {
                return Title + "\n" + Key + ".bat";
            }
        }
        public string Action
        {
            get
            {
                return Favorite ? "Убрать из избранного" : "Добавить в избранное";
            }
        }
    }
    readonly HashSet<string> favorites = new HashSet<string>();
    static readonly Dictionary<string, string> aliases = new Dictionary<string, string>();
    string[] originalOrder;
    string Library
    {
        get
        {
            return Path.Combine(Path.GetDirectoryName(config), modern ? "profiles-v2.tsv" : "profiles.tsv");
        }
    }
    static string Short(string key)
    {
        string value;
        return aliases.TryGetValue(key, out value) ? value : Original(key);
    }
    void ReadLibrary()
    {
        aliases.Clear();
        favorites.Clear();
        string source = modern && !File.Exists(Library) ? AiPath("profiles.tsv") : Library;
        if (!File.Exists(source))
            return;
        foreach (string line in File.ReadAllLines(source))
        {
            string[] p = line.Split('\t');
            if (p.Length != 3 || !names.Contains(p[0]))
                continue;
            if (p[1] == "1")
                favorites.Add(p[0]);
            if (p[2].Length > 0 && p[2].Length <= 40 && !p[2].Any(char.IsControl))
                aliases[p[0]] = p[2];
        }
    }
    void WriteLibrary()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(config));
        string temp = Library + "." + Guid.NewGuid() + ".tmp";
        try
        {
            File.WriteAllLines(temp, names.Where(n => favorites.Contains(n) || aliases.ContainsKey(n))
             .Select(n => n + "\t" + (favorites.Contains(n) ? "1" : "0") + "\t" + (aliases.ContainsKey(n) ? aliases[n] : "")));
            if (File.Exists(Library))
                File.Replace(temp, Library, null);
            else
                File.Move(temp, Library);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    void Populate(string selected)
    {

        names.Clear();
        names.AddRange(originalOrder.OrderByDescending(n => favorites.Contains(n)));
        ReadLaunchOrder();
        RenderProfiles(selected);
        ProfileStatus();
    }
    void RenderProfiles(string selected)
    {
        var scores = Aggregate(1);
        var ratings = scores.ToDictionary(item => item.Name, item => Rate(item, 1) + "%");
        redrawingProfiles = true;
        try
        {
            profiles.Items.Clear();
            highlighted = -1;
            foreach (string n in DisplayOrder(scores))
            {
                var title = Original(n);
                string rating;
                ratings.TryGetValue(n, out rating);
                string icon = n == "general" ? "\uE80F" : title.StartsWith("ALT") ? "\uE8B1" : title.StartsWith("FAKE TLS") ? "\uE72E" : title.StartsWith("SIMPLE") ? "\uE9D9" : "\uE9CA";
                profiles.Items.Add(new ProfileRow { Rating = rating, Key = n, Title = Short(n), Icon = icon, Favorite = favorites.Contains(n) });
            }
            profiles.SelectedIndex = ProfileIndex(selected);
        }
        finally { redrawingProfiles = false; }
        FilterRows();
        ShowHistory();
        ShowSuggestion();
        if (owned != null && tray != null)
            Modes();
    }
    void EditProfile(string key, bool favorite, string title)
    {
        string selected = Selected ?? saved;
        string oldName;
        aliases.TryGetValue(key, out oldName);
        bool oldStar = favorites.Contains(key);
        title = title.Trim();
        if (title.Length > 40 || title.Any(char.IsControl))
            throw new Exception("Введите название до 40 символов в одну строку.");
        if (title.Length > 0 && names.Any(x => x != key && (String.Equals(title, Short(x), StringComparison.OrdinalIgnoreCase) || String.Equals(title, Original(x), StringComparison.OrdinalIgnoreCase))))
            throw new Exception("Такое название уже есть у другого профиля.");
        if (favorite)
            favorites.Add(key);
        else
            favorites.Remove(key);
        if (title.Length == 0 || title == Original(key))
            aliases.Remove(key);
        else
            aliases[key] = title;
        try
        {
            WriteLibrary();
        }
        catch
        {
            if (oldName == null)
                aliases.Remove(key);
            else
                aliases[key] = oldName;
            if (oldStar)
                favorites.Add(key);
            else
                favorites.Remove(key);
            throw;
        }
        Populate(selected);
        if (favorite && !oldStar)
            profiles.ScrollIntoView(profiles.Items[ProfileIndex(key)]);
        else
            Reveal();
        Note("Для запуска  ·  " + Short(selected) + "     /     В избранном  " + favorites.Count);
    }
    void ProfileControls()
    {
        ProfileFilters();
        profiles.AddHandler(Button.ClickEvent, new RoutedEventHandler((s, e) =>
        {
            var b = e.OriginalSource as Button;
            var row = b == null ? null : b.DataContext as ProfileRow;
            if (row == null || switching || comparing)
                return;
            e.Handled = true;
            try
            {
                EditProfile(row.Key, !row.Favorite, row.Title);
            }
            catch (Exception ex) { Error(ex); }
        }));
        Btn("rename").Click += delegate
        {
            Rename();
        };
        profiles.PreviewKeyDown += (s, e) =>
        {
            if (e.Key == Key.F2)
            {
                e.Handled = true;
                Rename();
            }
            if (e.Key == Key.D && Keyboard.Modifiers == ModifierKeys.Control && Selected != null && !switching && !comparing)
            {
                e.Handled = true;
                try
                {
                    EditProfile(Selected, !favorites.Contains(Selected), Short(Selected));
                }
                catch (Exception ex) { Error(ex); }
            }
        };
    }
    void Rename()
    {
        string key = Selected;
        if (key == null || comparing || switching)
            return;
        var box = new Window
        {
            Owner = w,
            Title = "Название профиля",
            Width = 470,
            Height = 265,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = w.Background,
            Foreground = w.Foreground,
            FontFamily = w.FontFamily,
            FontSize = 14
        };
        Dark(box);
        box.Resources.MergedDictionaries.Add(w.Resources);
        var body = new StackPanel { Margin = new Thickness(22) };
        box.Content = body;
        body.Children.Add(new TextBlock { Text = "Переименовать профиль", FontSize = 20, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock { Text = key + ".bat", Foreground = Color("#B4B5CB"), Margin = new Thickness(0, 5, 0, 14) });
        var input = new TextBox
        {
            Text = Short(key),
            MaxLength = 40,
            Background = Color("#272834"),
            Foreground = w.Foreground,
            BorderBrush = Color("#BCA6FF"),
            Padding = new Thickness(10, 8, 10, 8),
            CaretBrush = w.Foreground
        };
        body.Children.Add(input);
        var buttons = new DockPanel { Margin = new Thickness(0, 20, 0, 0) };
        body.Children.Add(buttons);
        var ok = new Button { Content = "Сохранить", IsDefault = true, Background = Color("#BCA6FF"), Foreground = Color("#201630") };
        var cancel = new Button { Content = "Отмена", IsCancel = true, Margin = new Thickness(8, 0, 8, 0) };
        var reset = new Button { Content = "Исходное имя", ToolTip = Original(key) };
        DockPanel.SetDock(ok, Dock.Right);
        buttons.Children.Add(ok);
        DockPanel.SetDock(cancel, Dock.Right);
        buttons.Children.Add(cancel);
        buttons.Children.Add(reset);
        reset.Click += delegate
        {
            input.Text = Original(key);
            input.SelectAll();
            input.Focus();
        };
        ok.Click += delegate
        {
            try
            {
                EditProfile(key, favorites.Contains(key), input.Text);
                box.DialogResult = true;
            }
            catch (Exception ex) { Notice(box, ex.Message, "Название профиля"); }
        };
        box.Loaded += delegate
        {
            input.Focus();
            input.SelectAll();
        };
        Frame(box);
        box.ShowDialog();
    }
    void TestLibrary()
    {
        string selected = Selected, key = names.Last(), args = Arguments(key);
        EditProfile(key, true, "Игры и связь");
        if (names.First() != key || Selected != selected || Arguments(key) != args)
            throw new Exception("Reorder failed");
        ReadLibrary();
        if (Short(key) != "Игры и связь" || !favorites.Contains(key))
            throw new Exception("Library persistence failed");
        EditProfile(key, false, "");
        if (Short(key) != Original(key) || favorites.Contains(key) || Selected != selected)
            throw new Exception("Reset failed");
        EditProfile(selected, true, "Для игр");
        EditProfile(names[2], true, "Видео");
        Console.WriteLine("Favorites, ordering, aliases, reset and stable profile ID OK");
    }
}

