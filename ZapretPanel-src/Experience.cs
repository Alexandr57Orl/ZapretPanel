using System;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;
using System.Windows.Threading;

partial class PanelApp
{
    class Snapshot
    {
        public VPN Vpn; public bool External; public string Network, Key; public long Received, Sent; public bool Route, Traffic;
    }
    Snapshot current;
    int revision;
    bool closed;
    Task<Snapshot> poll, slowPoll;

    void Log(string entry)
    {
        Remember(entry);
        try
        {
            string dir = Path.GetDirectoryName(config), file = Path.Combine(dir, "panel.log");
            Directory.CreateDirectory(dir);
            if (File.Exists(file) && new FileInfo(file).Length > 262144)
            {
                File.Copy(file, file + ".1", true);
                File.WriteAllText(file, "");
            }
            File.AppendAllText(file, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + entry + Environment.NewLine);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
    static async Task<T> Bounded<T>(Task<T> work, int ms)
    {
        if (await Task.WhenAny(work, Task.Delay(ms)) != work)
        {
            Observe(work);
            throw new TimeoutException("Windows не ответила вовремя. Повторите проверку.");
        }
        return await work;
    }
    static async void Observe(Task task)
    {
        try
        {
            await task;
        }
        catch { }
    }
    async Task<Snapshot> Inspect()
    {
        // Periodic refreshes share a slow OS query. Recheck before any mode change.
        if (poll == null || poll.IsCompleted || switching)
        {
            bool traffic = w.IsVisible && w.WindowState != WindowState.Minimized;
            poll = Task.Run(() =>
            {
                var up = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback).ToArray();
                var vpn = VpnState(up.Any(IsHapp));
                string names = String.Join("   /   ", up.Select(n => n.Name));
                var state = new Snapshot { Traffic = traffic, Key = NetworkId(up), Vpn = vpn, External = External(), Network = names == "" ? "Сеть недоступна" : names };
                foreach (var nic in up)
                    try
                    {
                        if (nic.GetIPProperties().GatewayAddresses.Count > 0)
                            state.Route = true;
                        if (traffic && (nic.NetworkInterfaceType == NetworkInterfaceType.Ethernet || nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211))
                        {
                            var stats = nic.GetIPv4Statistics();
                            state.Received += stats.BytesReceived;
                            state.Sent += stats.BytesSent;
                        }
                    }
                    catch (NetworkInformationException) { }
                    catch (NotSupportedException) { }
                return state;
            });
        }
        var work = poll;
        try
        {
            return await Bounded(work, 3500);
        }
        catch (TimeoutException)
        {
            // Allow one replacement query if a Windows API call never returns.
            if (poll == work && (slowPoll == null || slowPoll.IsCompleted))
            {
                slowPoll = work;
                poll = null;
            }
            throw;
        }
    }

    static Window Card(string title, int width)
    {
        return new Window
        {
            Title = title,
            Width = width,
            SizeToContent = SizeToContent.Height,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            Foreground = Color("#F6F6FC"),
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 14
        };
    }
    static Border Surface(UIElement child)
    {
        return new Border
        {
            Child = child,
            Background = Color("#191A24"),
            CornerRadius = new CornerRadius(18),
            BorderBrush = Color("#49465F"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(26, 22, 26, 24)
        };
    }
    static TextBlock Brand(string text)
    {
        return new TextBlock { Text = text, Foreground = Color("#C4ADFF"), FontWeight = FontWeights.SemiBold, FontSize = 13 };
    }
    static Window Splash(bool preview = false)
    {
        var box = Card("Запуск ZapretPanel", 360);
        box.ShowInTaskbar = false;
        var body = new StackPanel();
        var header = new StackPanel { Orientation = Orientation.Horizontal };
        header.Children.Add(new Image { Source = brand.Value, Width = 28, Height = 28, Margin = new Thickness(0, 0, 9, 0) });
        header.Children.Add(new TextBlock { Text = "Zapret", FontWeight = FontWeights.SemiBold, FontSize = 18, VerticalAlignment = VerticalAlignment.Center });
        body.Children.Add(header);
        body.Children.Add(new TextBlock { Text = "Подготовка панели", FontSize = 22, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 6) });
        body.Children.Add(new TextBlock { Text = "Загружаем профили и настройки…", Foreground = Color("#B4B5CB") });
        var track = new Grid { Height = 4, Background = Color("#343349"), ClipToBounds = true, Margin = new Thickness(0, 22, 0, 0) };
        var move = new TranslateTransform();
        track.Children.Add(new Border { Width = 94, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(2), Background = Color("#BCA6FF"), RenderTransform = move });
        body.Children.Add(track);
        box.Content = Surface(body);
        move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-94, 310, TimeSpan.FromSeconds(1.15)) { RepeatBehavior = RepeatBehavior.Forever });
        if (preview)
        {
            PreviewCard(box, "splash.png");
            return box;
        }
        box.Show();
        box.Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { }));
        return box;
    }
    static bool Notice(Window owner, string message, string title = "ZapretPanel", string action = null, bool preview = false)
    {
        var box = Card(title, 460);
        if (owner != null)
        {
            box.Resources.MergedDictionaries.Add(owner.Resources);
            if (owner.IsVisible && owner.WindowState != WindowState.Minimized)
            {
                box.Owner = owner;
                box.ShowInTaskbar = false;
                box.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
        }
        if (owner == null)
        {
            var template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("<ControlTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" TargetType=\"Button\"><Border CornerRadius=\"9\" Background=\"{TemplateBinding Background}\" Padding=\"{TemplateBinding Padding}\"><ContentPresenter HorizontalAlignment=\"Center\"/></Border></ControlTemplate>");
            var style = new Style(typeof(Button));
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            box.Resources.Add(typeof(Button), style);
        }
        var body = new StackPanel();
        body.Children.Add(Brand(action == null ? "Z   /   ZAPRET" : "Z   /   ПОДТВЕРЖДЕНИЕ"));
        body.Children.Add(new TextBlock { Text = title, FontSize = 21, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 9) });
        body.Children.Add(new ScrollViewer
        {
            MaxHeight = 260,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Foreground = Color("#C9C9DB"), LineHeight = 21 }
        });
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 24, 0, 0) };
        var ok = new Button { Content = action ?? "Понятно", Background = Color("#BCA6FF"), Foreground = Color("#201630"), IsDefault = action == null, MinWidth = 102, Padding = new Thickness(15, 10, 15, 10) };
        ok.Click += delegate
        {
            box.DialogResult = true;
        };
        Button focus = ok;
        if (action != null)
        {
            focus = new Button { Content = "Отмена", IsCancel = true, IsDefault = true, Margin = new Thickness(0, 0, 10, 0) };
            row.Children.Add(focus);
        }
        else
            box.PreviewKeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Escape) box.Close(); };
        row.Children.Add(ok);
        body.Children.Add(row);
        box.Content = Surface(body);
        box.Loaded += delegate
        {
            box.Activate();
            focus.Focus();
        };
        box.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed) box.DragMove(); };
        if (preview)
        {
            PreviewCard(box, action == null ? "notice.png" : "confirm.png");
            return false;
        }
        return box.ShowDialog() == true;
    }
    static void PreviewCard(Window box, string path)
    {
        var body = (Border)box.Content;
        box.Content = null;
        body.Resources = box.Resources;
        System.Windows.Documents.TextElement.SetForeground(body, box.Foreground);
        System.Windows.Documents.TextElement.SetFontFamily(body, box.FontFamily);
        System.Windows.Documents.TextElement.SetFontSize(body, box.FontSize);
        body.Measure(new Size(box.Width, double.PositiveInfinity));
        int height = (int)Math.Ceiling(body.DesiredSize.Height);
        body.Arrange(new Rect(0, 0, box.Width, height));
        body.UpdateLayout();
        var image = new System.Windows.Media.Imaging.RenderTargetBitmap((int)box.Width, height, 96, 96, PixelFormats.Pbgra32);
        image.Render(body);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
        using (var f = File.Create(path))
            encoder.Save(f);
    }
    static void Frame(Window box)
    {
        var inner = (UIElement)box.Content;
        box.Content = null;
        var layout = new DockPanel();
        var bar = new DockPanel { Height = 40, Background = Color("#1B1C25"), LastChildFill = true };
        var close = new Button { Content = "✕", ToolTip = "Закрыть", Width = 38, Margin = new Thickness(4), Padding = new Thickness(0) };
        close.Click += delegate
        {
            box.Close();
        };
        WindowChrome.SetIsHitTestVisibleInChrome(close, true);
        DockPanel.SetDock(close, Dock.Right);
        bar.Children.Add(close);
        var title = Brand(box.Title);
        title.VerticalAlignment = VerticalAlignment.Center;
        title.Margin = new Thickness(22, 0, 0, 0);
        bar.Children.Add(title);
        DockPanel.SetDock(bar, Dock.Top);
        layout.Children.Add(bar);
        layout.Children.Add(inner);
        box.Content = layout;
        box.Height += 14;
        if (box.MinHeight > 0)
            box.MinHeight += 14;
        WindowChrome.SetWindowChrome(box, new WindowChrome { CaptionHeight = 36, GlassFrameThickness = new Thickness(0), ResizeBorderThickness = new Thickness(box.ResizeMode == ResizeMode.NoResize ? 0 : 5), UseAeroCaptionButtons = false });
    }
}
