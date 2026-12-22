using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

partial class PanelApp
{
    static bool light;
    string theme = "dark";
    static readonly Dictionary<string, SolidColorBrush> brushes = new Dictionary<string, SolidColorBrush>();
    static System.Windows.Media.Color Palette(string hex)
    {
        return (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(Tint(hex));
    }
    static Brush Color(string s)
    {
        SolidColorBrush b;
        if (!brushes.TryGetValue(s, out b))
        {
            b = new SolidColorBrush(Palette(s));
            brushes.Add(s, b);
        }
        return b;
    }
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    static void Dark(Window window)
    {
        window.SourceInitialized += delegate
        {
            TitleTheme(window);
        };
    }
    static void TitleTheme(Window window)
    {
        var handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
            return;
        int on = light ? 0 : 1;
        if (DwmSetWindowAttribute(handle, 20, ref on, 4) != 0)
            DwmSetWindowAttribute(handle, 19, ref on, 4);
    }
    static string Tint(string hex)
    {
        if (accent != 0)
        {
            if (hex == "#BCA6FF" || hex == "#B49AFF" || hex == "#C5AEFF" || hex == "#D8CBFF" || hex == "#C3AAFF")
                return accent == 1 ? (light ? "#245C93" : "#92CBFF") : (light ? "#864324" : "#FFB38A");
            if (hex == "#35304D" || hex == "#44375F" || hex == "#413761")
                return accent == 1 ? (light ? "#C7DFF5" : "#263E5B") : (light ? "#F5D9C9" : "#50362E");
        }
        if (!light)
            return hex;
        switch (hex)
        {
            // Canvas, navigation and raised surfaces.
            case "#101116":
                return "#E4E6EA";
            case "#171820":
                return "#DCDFE5";
            case "#1B1C25":
            case "#1A1B23":
            case "#191A24":
                return "#F1F2F4";
            case "#152E2C":
                return "#DCEBE6";
            case "#B49AFF":
            case "#BCA6FF":
                return "#665398";
            case "#6DE4BE":
                return "#287361";
            case "#12372E":
            case "#201630":
            case "#211838":
            case "#DCDCE8":
                return "#F9FAFC";
            case "#464858":
                return "#9399A5";
            case "#367867":
                return "#659B8E";
            // Keep each service recognizable on the neutral cards.
            case "#37345B":
                return "#DFE0F2";
            case "#BEB3FF":
                return "#565596";
            case "#482532":
                return "#F1DFE1";
            case "#FF8E94":
                return "#A84350";
            case "#183D38":
                return "#DBEAE6";
            case "#253B52":
                return "#DCE7F1";
            case "#90CAFF":
                return "#35658E";
        }
        int r = Convert.ToInt32(hex.Substring(1, 2), 16), g = Convert.ToInt32(hex.Substring(3, 2), 16), b = Convert.ToInt32(hex.Substring(5, 2), 16);
        if (r + g + b < 300)
            return r + g + b < 155 ? "#E1E4E9" : b > r + 22 ? "#DAD5EB" : "#CDD1D9";
        if (g > r + 35)
            return "#246B5A";
        if (r > b + 35)
            return "#904A2B";
        if (b > r + 32)
            return "#574580";
        return r + g + b > 650 ? "#363B46" : "#565E6D";
    }
    void ReadAppearance()
    {
        try
        {
            var file = AiPath("appearance.ini");
            if (File.Exists(file))
            {
                var a = File.ReadAllLines(file);
                if (a.Length >= 2)
                {
                    theme = a[0];
                    compact = a[1] == "1";
                    if (a.Length >= 6)
                    {
                        accent = a[2] == "1" ? 1 : a[2] == "2" ? 2 : 0;
                        dense = a[3] == "1";
                        reduceMotion = a[4] == "1";
                        narrow = a[5] == "1";
                    }
                }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        light = UseLight();
        brushes.Clear();
    }
    bool UseLight()
    {
        if (theme != "auto")
            return theme == "light";
        try
        {
            return Equals(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1), 1);
        }
        catch (Exception) { return light; }
    }
    IntPtr ThemeMessage(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp, ref bool handled)
    {
        if (msg == 0x001A && theme == "auto")
            w.Dispatcher.BeginInvoke(new Action(ApplyTheme));
        return IntPtr.Zero;
    }
    readonly System.Collections.Generic.HashSet<string> paletteKeys = new System.Collections.Generic.HashSet<string>();
    void RefreshResources()
    {
        foreach (string key in paletteKeys)
            w.Resources["Palette" + key.Substring(1)] = new System.Windows.Media.SolidColorBrush(Palette(key));
    }
    void ApplyTheme()
    {
        ApplyPalette(false);
    }
    void ApplyPalette(bool force)
    {
        bool next = UseLight();
        if (next == light && !force)
            return;
        var shell = Ui<Grid>("shell");
        var previous = CaptureTheme(shell);
        light = next;
        RefreshResources();
        foreach (var pair in brushes.ToArray())
            pair.Value.Color = Palette(pair.Key);
        w.Resources["ControlWeight"] = light ? FontWeights.Normal : FontWeights.SemiBold;
        TitleTheme(w);
        FadeTheme(shell, previous);
    }

    const int ThemeFadeMs = 360;
    Border themeOverlay;

    // Capture the current blend as well, so rapid reversals don't jump to an endpoint.
    ImageBrush CaptureTheme(Grid shell)
    {
        if (!w.IsVisible || w.WindowState == WindowState.Minimized || !Motion)
            return null;
        var source = PresentationSource.FromVisual(shell);
        if (source == null || source.CompositionTarget == null || shell.ActualWidth < 1 || shell.ActualHeight < 1)
            return null;
        var dpi = source.CompositionTarget.TransformToDevice;
        double scale = Math.Min(1, Math.Sqrt(4000000 / (shell.ActualWidth * shell.ActualHeight * dpi.M11 * dpi.M22)));
        double sx = dpi.M11 * scale, sy = dpi.M22 * scale;
        try
        {
            var frame = new RenderTargetBitmap((int)Math.Ceiling(shell.ActualWidth * sx), (int)Math.Ceiling(shell.ActualHeight * sy), 96 * sx, 96 * sy, PixelFormats.Pbgra32);
            frame.Render(shell);
            frame.Freeze();
            return new ImageBrush(frame);
        }
        catch (InvalidOperationException) { return null; }
        catch (System.Runtime.InteropServices.COMException) { return null; }
    }
    void FadeTheme(Grid shell, ImageBrush previous)
    {
        if (themeOverlay != null)
        {
            shell.Children.Remove(themeOverlay);
            themeOverlay = null;
        }
        if (previous == null)
            return;
        var overlay = new Border { Background = previous, IsHitTestVisible = false };
        Grid.SetColumnSpan(overlay, shell.ColumnDefinitions.Count);
        Grid.SetRowSpan(overlay, shell.RowDefinitions.Count);
        Panel.SetZIndex(overlay, int.MaxValue);
        themeOverlay = overlay;
        shell.Children.Add(overlay);
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(ThemeFadeMs))
        {
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        fade.Completed += delegate
        {
            if (themeOverlay != overlay)
                return;
            shell.Children.Remove(overlay);
            themeOverlay = null;
        };
        overlay.BeginAnimation(UIElement.OpacityProperty, fade);
    }
}
