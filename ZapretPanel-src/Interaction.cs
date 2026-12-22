using System;
using System.Linq;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

partial class PanelApp
{
    static string Markup(string name)
    {
        using (var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(name + ".xaml")))
            return reader.ReadToEnd();
    }

    static string Layout()
    {
        string xml = Markup("Panel");
        foreach (var part in new[] { "Styles", "Dashboard", "Library", "Options" })
            xml = xml.Replace("<!--" + part + "-->", Markup(part));
        return xml;
    }

    bool narrow, dense, reduceMotion;
    static int accent;
    bool Motion
    {
        get
        {
            return !reduceMotion && SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;
        }
    }
    static DoubleAnimation Ease(double from, double to, int ms)
    {
        return new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        };
    }

    void LayoutOptions()
    {
        Ui<ColumnDefinition>("rail").Width = new GridLength(narrow ? 72 : 188);
        w.Resources["NavPadding"] = new Thickness(narrow ? 15 : 14, 0, 0, 0);
        var visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
        w.Resources["NavCaptions"] = visibility;
        Ui<StackPanel>("wordmark").Visibility = Label("buildLabel").Visibility = visibility;
        Btn("railToggle").ToolTip = narrow ? "Развернуть меню" : "Свернуть меню";
        w.Resources["CardPadding"] = dense ? new Thickness(14, 10, 14, 10) : new Thickness(19, 16, 19, 16);
        w.Resources["NavHeight"] = dense ? 36.0 : 41.0;
    }

    void Interaction()
    {
        LayoutOptions();
        Btn("railToggle").Click += delegate
        {
            narrow = !narrow;
            LayoutOptions();
            SaveDesign();
        };
        foreach (string id in navigation.Concat(new[] { "telegram" }))
        {
            int i = Array.IndexOf(navigation, id);
            Btn(id).ToolTip = Btn(id).Content + (i < 0 ? "" : "   ·   Ctrl + " + (i + 1));
        }
        foreach (var routed in new[] { Mouse.MouseEnterEvent, Mouse.MouseLeaveEvent })
            EventManager.RegisterClassHandler(typeof(Button), routed, new MouseEventHandler(ButtonFeedback), true);
        EventManager.RegisterClassHandler(typeof(Button), Mouse.PreviewMouseDownEvent, new MouseButtonEventHandler(ButtonFeedback), true);
        EventManager.RegisterClassHandler(typeof(Button), Mouse.PreviewMouseUpEvent, new MouseButtonEventHandler(ButtonFeedback), true);

        Btn("closeToast").Click += delegate
        {
            HideToast();
        };
        toastTimer.Tick += delegate
        {
            HideToast();
        };
        w.Closed += delegate
        {
            toastTimer.Stop();
        };
        w.Loaded += delegate
        {
            LiveIndicators();
        };
    }

    void ButtonFeedback(object sender, MouseEventArgs e)
    {
        var button = (Button)sender;
        if (button.Template == null || Window.GetWindow(button) != w)
            return;
        var box = button.Template.FindName("box", button) as Border;
        if (box == null)
            return;
        bool down = e.RoutedEvent == Mouse.PreviewMouseDownEvent;
        double value = down ? .65 : button.IsMouseOver ? .84 : 1;
        var from = button.Opacity;
        button.Opacity = value;
        button.BeginAnimation(UIElement.OpacityProperty, Motion ? Ease(from, value, down ? 80 : 120) : null);
    }


    void SlideMarker(string old, string next)
    {
        if (!Motion || !w.IsVisible || old == next)
            return;
        var button = Btn(next);
        var marker = button.Template.FindName("activeTab", button) as Border;
        if (marker == null)
            return;
        var move = new TranslateTransform();
        marker.RenderTransform = move;
        move.BeginAnimation(TranslateTransform.YProperty, Ease(Btn(old).TranslatePoint(new Point(), button).Y, 0, 200));
    }
    void LiveIndicators()
    {
        foreach (string id in new[] { "ai", "game" })
        {
            var button = Btn(id);
            if (button.Template == null)
                continue;
            var dot = button.Template.FindName("liveDot", button) as FrameworkElement;
            if (dot != null)
                dot.Visibility = (id == "ai" ? relay != null : trace != null) ? Visibility.Visible : Visibility.Collapsed;
        }
    }
    void AnimateSwitch(Button button, bool before)
    {
        bool active = Equals(button.Tag, "Включён");
        if (!Motion || before == active || !button.IsVisible)
            return;
        var knob = button.Template.FindName("knob", button) as FrameworkElement;
        if (knob == null)
            return;
        var move = new TranslateTransform();
        knob.RenderTransform = move;
        move.BeginAnimation(TranslateTransform.XProperty, Ease(active ? -20 : 20, 0, 180));
    }

    enum Feedback
    {
        Info, Success, Warning, Failure
    }
    readonly DispatcherTimer toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
    void HideToast()
    {
        toastTimer.Stop();
        Ui<Border>("toast").Visibility = Visibility.Collapsed;
    }
    void Notify(string text, Feedback kind = Feedback.Info)
    {
        Note(text);
        // Keep names, paths and diagnostic details out of shared reports.
        string topic = text.StartsWith("Запущен профиль") ? "profile" : text.StartsWith("Автоподбор") ? "auto" :
            text.Contains("Happ") ? "happ" : text.Contains("Zapret") || kind == Feedback.Failure ? "zapret" : "settings";
        Log("notification " + kind + " " + topic);
        if (!w.IsLoaded || closed || !w.IsVisible || w.WindowState == WindowState.Minimized)
            return;
        var box = Ui<Border>("toast");
        box.BorderBrush = Color(kind == Feedback.Success ? "#6DE4BE" : kind == Feedback.Warning ? "#FFCA80" : kind == Feedback.Failure ? "#FF9199" : "#BCA6FF");
        Label("toastText").Text = text;
        box.Visibility = Visibility.Visible;
        box.BeginAnimation(UIElement.OpacityProperty, Motion ? Ease(0, 1, 220) : null);
        toastTimer.Stop();
        toastTimer.Start();
    }
}
