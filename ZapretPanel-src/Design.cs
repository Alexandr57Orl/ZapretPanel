using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Diagnostics;

partial class PanelApp
{
    void SaveDesign()
    {
        try
        {
            StoreAppearance();
        }
        catch (Exception ex) { Error(ex); }
    }

    void DesignControls(StackPanel panel, Action show)
    {
        var tones = new ComboBox { ItemsSource = new[] { "Лаванда", "Небо", "Персик" }, SelectedIndex = accent, Width = 148, Padding = new Thickness(10, 7, 10, 7), ToolTip = "Цвет выделения" };
        w.RegisterName("accentChoice", tones);
        var tight = Option("Плотный интерфейс", dense);
        var still = Option("Без анимаций", reduceMotion);
        var reset = UiButton("Сбросить оформление");
        var choices = ActionRow(UiText("Акцент"), tones, tight, still, reset);
        tight.Margin = still.Margin = new Thickness(4, 8, 14, 0);
        panel.Children.Add(choices);
        tones.SelectionChanged += delegate
        {
            if (tones.SelectedIndex == accent)
                return;
            accent = tones.SelectedIndex;
            ApplyPalette(true);
            SaveDesign();
        };
        tight.Click += delegate
        {
            dense = tight.IsChecked == true;
            LayoutOptions();
            SaveDesign();
        };
        still.Click += delegate
        {
            reduceMotion = still.IsChecked == true;
            SaveDesign();
        };
        reset.Click += delegate
        {
            narrow = dense = reduceMotion = false;
            accent = 0;
            theme = "dark";
            tones.SelectedIndex = 0;
            tight.IsChecked = still.IsChecked = false;
            LayoutOptions();
            ApplyPalette(true);
            show();
            SaveDesign();
        };
    }

    // Stop scrolling on manual input, navigation and window close.
    readonly DispatcherTimer scrollStep = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
    void SettingsNavigation(StackPanel list)
    {
        var viewer = Ui<ScrollViewer>("settingsScroll");
        var tabs = Ui<WrapPanel>("settingsTabs");
        var names = new[] { "Оформление", "Панель", "Автозапуск", "Ядро", "Копия", "Обновления", "Сервисы", "О программе" };
        var clock = new Stopwatch();
        double from = 0, to = 0;
        scrollStep.Tick += delegate
        {
            double t = Math.Min(1, clock.Elapsed.TotalMilliseconds / 220);
            viewer.ScrollToVerticalOffset(to + (from - to) * (1 - t) * (1 - t));
            if (t >= 1)
                scrollStep.Stop();
        };
        viewer.PreviewMouseWheel += delegate
        {
            scrollStep.Stop();
        };
        viewer.IsVisibleChanged += delegate
        {
            scrollStep.Stop();
        };
        w.Closed += delegate
        {
            scrollStep.Stop();
        };
        for (int i = 0; i < names.Length; i++)
        {
            var target = (FrameworkElement)list.Children[i + 1];
            var tab = UiButton(names[i]);
            tab.FontSize = 12;
            tab.MinHeight = 30;
            tab.Padding = new Thickness(8, 5, 8, 5);
            tab.Margin = new Thickness(0, 0, 5, 3);
            tabs.Children.Add(tab);
            tab.Click += delegate
            {
                scrollStep.Stop();
                from = viewer.VerticalOffset;
                to = Math.Min(viewer.ScrollableHeight, target == list.Children[1] ? 0 : target.TranslatePoint(new Point(), list).Y);
                if (!Motion)
                {
                    viewer.ScrollToVerticalOffset(to);
                    return;
                }
                clock.Restart();
                scrollStep.Start();
            };
        }
    }
}
