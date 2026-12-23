using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

partial class PanelApp
{
    bool redrawingProfiles;
    readonly List<string> launches = new List<string>();
    string LaunchFile
    {
        get
        {
            return AiPath(modern ? "recent-v2.txt" : "recent.txt");
        }
    }

    int ProfileIndex(string key)
    {
        var row = profiles.Items.Cast<ProfileRow>().FirstOrDefault(r => r.Key == key);
        return row == null ? -1 : profiles.Items.IndexOf(row);
    }
    void ReadLaunchOrder()
    {
        launches.Clear();
        try
        {
            if (File.Exists(LaunchFile))
                launches.AddRange(File.ReadLines(LaunchFile).Take(names.Count).Where(names.Contains).Distinct());
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
    void RecordLaunch(string key)
    {
        RememberConnection("Zapret");
        launches.Remove(key);
        launches.Insert(0, key);
        try
        {
            File.WriteAllLines(LaunchFile, launches);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        if (Ui<ComboBox>("sortProfiles").SelectedIndex == 2)
            RefreshProfileView();
    }
    // Display sorting must never change the fallback order used for automatic selection.
    IEnumerable<string> DisplayOrder(List<Score> scores)
    {
        int sort = Ui<ComboBox>("sortProfiles").SelectedIndex;
        if (sort == 1)
            return scores.Select(s => s.Name).Where(names.Contains).Concat(names).Distinct();
        if (sort == 2)
            return launches.Concat(names).Distinct();
        if (sort == 3)
            return names.OrderBy(Short, StringComparer.CurrentCultureIgnoreCase);
        return names;
    }
    void RefreshProfileView()
    {
        if (redrawingProfiles || profiles.Items.Count == 0)
            return;
        RenderProfiles(Selected ?? saved);
    }
    void FilterRows()
    {
        var search = Ui<TextBox>("findProfile");
        string query = search.Text.Trim();
        bool starred = Ui<CheckBox>("onlyStars").IsChecked == true;
        int visible = 0;
        foreach (ProfileRow row in profiles.Items)
        {
            bool match = (!starred || row.Favorite) && (row.Title.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 || row.Key.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
            row.Shown = match ? Visibility.Visible : Visibility.Collapsed;
            if (match)
                visible++;
        }
        Label("count").Text = visible.ToString();
        Label("noProfiles").Visibility = visible == 0 ? Visibility.Visible : Visibility.Collapsed;
        Label("findHint").Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void ProfileFilters()
    {
        var order = Ui<ComboBox>("sortProfiles");
        order.ItemsSource = new[] { "Избранные сверху", "По рейтингу · 48 ч", "Недавние запуски", "По названию" };
        order.SelectedIndex = 0;
        var find = Ui<TextBox>("findProfile");
        var stars = Ui<CheckBox>("onlyStars");
        order.SelectionChanged += delegate
        {
            RefreshProfileView();
        };
        find.TextChanged += delegate
        {
            FilterRows();
        };
        stars.Click += delegate
        {
            FilterRows();
        };
        Btn("clearSearch").Click += delegate
        {
            stars.IsChecked = false;
            find.Clear();
            FilterRows();
            Reveal();
        };
        find.PreviewKeyDown += (s, e) =>
        {
            if (e.Key == Key.Escape)
            {
                find.Clear();
                e.Handled = true;
            }
            if (e.Key == Key.Enter)
            {
                var row = profiles.Items.Cast<ProfileRow>().FirstOrDefault(r => r.Shown == Visibility.Visible);
                if (row != null && !switching && !comparing)
                {
                    profiles.SelectedItem = row;
                    Reveal();
                }
                e.Handled = true;
            }
        };
        Btn("emptyAction").Click += delegate
        {
            var action = Btn(archive ? "source" : "compare");
            if (action.IsEnabled)
                action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
    }
}
