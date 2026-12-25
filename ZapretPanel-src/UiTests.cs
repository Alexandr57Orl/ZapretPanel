using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class PanelApp
{
    void PreviewDashboard()
    {
        // Synthetic data stays inside the offline screenshot test.
        TestQuality();
        Label("uptimeMode").Text = "Happ";
        Label("uptime").Text = "0:24:11";
        for (int i = 0; i < serviceIds.Length; i++)
        {
            var result = HttpStatus(i == 2 ? 403 : 200);
            Label(serviceIds[i]).Text = ShortProbe(result, new[] { 42, 68, 115, 57 }[i]);
            Label(serviceIds[i]).Foreground = Color(ProbeColor(result));
        }
        Label("probeInfo").Text = "Проверено в 14:32:08   ·   403 · Сайт отклонил запрос панели. Проверьте в браузере.";
    }

    void TestQuality()
    {
        Action<string, int[]> check = (expected, samples) =>
        {
            ResetQuality();
            for (int i = 0; i < samples.Length; i++)
                AddQualitySample(samples[i], 2 * i);
            RenderQuality();
            if (Label("qualityTitle").Text != expected)
                throw new Exception("Quality rating: " + expected);
        };
        check("Качество связи", new[] { 18, 23 });
        check("Нет данных", new[] { -1, -1, -1 });
        check("Нет данных", new[] { 31, 32, 33, -1, -1, -1 });
        check("Плохое соединение", new[] { 202, 231, 210 });
        check("Плохое соединение", new[] { -1, 34, -1 });
        check("Нестабильное соединение", new[] { 20, 95, 22 });
        check("Нестабильное соединение", new[] { 20, -1, 22, 20 });
        if (Label("qualityLoss").Text != "25%")
            throw new Exception("Missing pings");
        check("Среднее качество связи", new[] { 110, 120, 114 });
        check("Хорошее соединение", new[] { 60, 61, 63 });
        check("Отличное соединение", new[] { -1, 29, 30, 34, 31, 32, 33, 30, 32, 34, 33 });
        if (qualitySamples.Count != QualityWindow || Label("qualityDelay").Text != "32 мс" || Label("qualityLoss").Text != "0%")
            throw new Exception("Quality window");
        Console.WriteLine("Quality ratings, jitter, missing responses and sample window OK");
    }

    void TestProfileFilters()
    {
        var find = Ui<TextBox>("findProfile");
        var sort = Ui<ComboBox>("sortProfiles");
        var stars = Ui<CheckBox>("onlyStars");
        string selected = Selected, manual = saved;
        var order = names.ToArray();
        find.Text = "no such profile";
        if (Label("count").Text != "0" || Selected != selected)
            throw new Exception("Empty search changed selection");
        find.Text = "ALT";
        if (!profiles.Items.Cast<ProfileRow>().Any(row => row.Shown == Visibility.Visible))
            throw new Exception("Search failed");
        stars.IsChecked = true;
        FilterRows();
        if (profiles.Items.Cast<ProfileRow>().Any(row => row.Shown == Visibility.Visible && !row.Favorite))
            throw new Exception("Favorites filter");
        Btn("clearSearch").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        RecordLaunch(names.Last());
        foreach (int index in new[] { 1, 2, 3, 0 })
        {
            sort.SelectedIndex = index;
            if (index == 2 && ProfileIndex(names.Last()) != 0)
                throw new Exception("Recent sort");
            if (Selected != selected || manual != saved || !names.SequenceEqual(order))
                throw new Exception("View changed selection or fallback order");
        }
        Console.WriteLine("Profile search, favorites and independent sort OK");
    }

    void TestDesign()
    {
        bool before = light;
        Btn("railToggle").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        w.UpdateLayout();
        if (Label("railCaption").Visibility != Visibility.Collapsed || !Btn("railToggle").IsVisible)
            throw new Exception("Collapsed menu caption");
        SaveSettingsPreview("collapsed");
        var options = Ui<ComboBox>("accentChoice");
        options.SelectedIndex = 2;
        w.UpdateLayout();
        if (!narrow || accent != 2 || Ui<ColumnDefinition>("rail").ActualWidth != 72 || light != before)
            throw new Exception("Rail or accent");
        Notify("Оформление сохранено", Feedback.Success);
        w.UpdateLayout();
        if (!Ui<Border>("toast").IsVisible)
            throw new Exception("Notification failed");
        Btn("closeToast").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (toastTimer.IsEnabled)
            throw new Exception("Notification timer leaked");
        options.SelectedIndex = 0;
        Btn("railToggle").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        w.UpdateLayout();
        var caption = Label("railCaption");
        double right = caption.TranslatePoint(new Point(caption.ActualWidth, 0), Ui<Grid>("shell")).X;
        if (!caption.IsVisible || right > Ui<ColumnDefinition>("rail").ActualWidth)
            throw new Exception("Expanded menu caption");
        Console.WriteLine("Navigation caption, accent and dismissible notifications OK");
    }

    static bool SameConnection(Snapshot first, Snapshot second)
    {
        return first.Vpn == second.Vpn && first.External == second.External && first.Route == second.Route &&
            first.Network == second.Network && first.Key == second.Key;
    }

    static partial class ProcessNames
    {
        internal static void TestNames()
        {
            var entry = new char[entrySize / sizeof(char)];
            foreach (string name in new[] { "WinWS2.exe", "winws.EXE", "Xray.exe" })
            {
                (name + "\0").CopyTo(0, entry, nameStart, name.Length + 1);
                if (!MatchesName(entry, name.ToUpperInvariant()))
                    throw new Exception("Process name mismatch");
                entry[nameStart + name.Length] = '.';
                if (MatchesName(entry, name.ToUpperInvariant()))
                    throw new Exception("Process name prefix matched");
            }
        }
    }

    async Task TestTrayPoll()
    {
        ProcessNames.TestNames();
        var before = await Inspect();
        var fast = await Inspect(periodic: true);
        bool external, tunnel;
        ReadMeasurementMode(false, out external, out tunnel);
        // A full check must never consume a pending lightweight status poll.
        poll = new TaskCompletionSource<Snapshot>().Task;
        periodicPoll = true;
        var after = await Inspect();
        if (SameConnection(before, after))
        {
            if (!SameConnection(fast, after))
                throw new Exception("Periodic poll differs from full inspection");
            if (external != after.External || tunnel != (after.Vpn == VPN.On))
                throw new Exception("Measurement mode differs from full inspection");
        }
        Console.WriteLine("Periodic poll, measurement mode and full inspection OK");
    }

    async Task TestSettingsLayout()
    {
        TestThemes();
        if (SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast && themeOverlay == null)
            throw new Exception("Missing fade");
        await Task.Delay(ThemeFadeMs + 300);
        if (themeOverlay != null)
            throw new Exception("Theme overlay was not released");
        SaveSettingsPreview("appearance");
        TestProfileFilters();
        var actions = Ui<WrapPanel>("releaseActions");
        var parent = (StackPanel)actions.Parent;
        int index = parent.Children.IndexOf(actions);
        var description = (TextBlock)parent.Children[index - 1];
        var first = (Button)actions.Children[0];
        var result = (TextBlock)parent.Children[index + 1];
        var viewer = Ui<ScrollViewer>("settingsScroll");
        viewer.ScrollToVerticalOffset(actions.TranslatePoint(new Point(), Ui<StackPanel>("settingsList")).Y - 220);
        w.UpdateLayout();
        double gap = first.TranslatePoint(new Point(), description).Y - description.ActualHeight;
        double after = result.TranslatePoint(new Point(), first).Y - first.ActualHeight;
        if (gap < 12 || after < 10)
            throw new Exception("Update controls too close");
        Console.WriteLine("Update row spacing: " + gap + " / " + after);
        SaveSettingsPreview("updates");
        Btn("engineLink").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        w.UpdateLayout();
        var card = Ui<Border>("engineCard");
        double top = card.TranslatePoint(new Point(), viewer).Y;
        if (top < -1 || top + card.ActualHeight > viewer.ActualHeight + 1)
            throw new Exception("Engine card is outside the viewport");
        TestDesign();
        await Task.Delay(ThemeFadeMs + 100);
        reduceMotion = true;
        var tabs = Ui<WrapPanel>("settingsTabs");
        TestLogin(tabs);
        ((Button)tabs.Children[5]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        w.UpdateLayout();
        double offset = actions.TranslatePoint(new Point(), viewer).Y;
        if (offset < 0 || offset + actions.ActualHeight > viewer.ActualHeight)
            throw new Exception("Updates jump");
        reduceMotion = false;
    }

    void TestLogin(WrapPanel tabs)
    {
        int mode, delay;
        foreach (int action in new[] { 0, 1, 2 })
            foreach (int seconds in LoginDelays)
                if (!ReadLogin(LoginCommand(action, seconds), out mode, out delay) ||
                    mode != action || delay != (action == 0 ? 0 : seconds))
                    throw new Exception("Login command");
        if (ReadLogin(TrayCommand + " --zapret -1", out mode, out delay) ||
            ReadLogin("another.exe --tray", out mode, out delay) ||
            LoginAvailable(new Snapshot { External = true }) || LoginAvailable(new Snapshot { Vpn = VPN.Pending }) ||
            LoginAvailable(new Snapshot { Vpn = VPN.On }) || !LoginAvailable(new Snapshot { Vpn = VPN.Off }))
            throw new Exception("Login guard");
        if (LoginTarget(0, "Zapret", false) != "" || LoginTarget(1, "Happ", false) != "Zapret" ||
            LoginTarget(2, "Happ", false) != "Happ" || LoginTarget(2, "", false) != "" ||
            LoginTarget(2, "Zapret", true) != "Zapret" || LoginTarget(2, "Happ", true) != "")
            throw new Exception("Login target");
        var enabled = Ui<CheckBox>("loginEnabled");
        var actionBox = Ui<ComboBox>("loginAction");
        var wait = Ui<ComboBox>("loginWait");
        if (enabled.IsChecked != false || actionBox.IsVisible)
            throw new Exception("Login defaults");
        enabled.IsChecked = true;
        enabled.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (wait.IsVisible || !actionBox.IsVisible)
            throw new Exception("Tray only");
        RememberConnection("Happ");
        if (LastConnection() != "Happ")
            throw new Exception("Happ restore");
        RememberConnection("");
        if (LastConnection() != "")
            throw new Exception("Manual stop");
        RememberConnection("Zapret");
        actionBox.SelectedIndex = 2;
        wait.SelectedIndex = 2;
        w.UpdateLayout();
        ((Button)tabs.Children[2]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        w.UpdateLayout();
        if (!wait.IsVisible || LastConnection() != "Zapret")
            throw new Exception("Login restore");
        SaveSettingsPreview("startup");
        Console.WriteLine("Login modes, delays, restore and guards OK");
    }

    void SaveSettingsPreview(string section)
    {
        string folder = Environment.GetEnvironmentVariable("ZP_UI_PREVIEW");
        if (String.IsNullOrEmpty(folder))
            return;
        var shell = Ui<Grid>("shell");
        var image = new RenderTargetBitmap((int)shell.ActualWidth, (int)shell.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        image.Render(shell);
        foreach (double scale in new[] { 1.25, 1.5, 1.75 })
        {
            var scaled = new RenderTargetBitmap((int)Math.Ceiling(shell.ActualWidth * scale), (int)Math.Ceiling(shell.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            scaled.Render(shell);
            // Compare the rendered centre of the selected navigation marker against the palette.
            var nav = Btn("preferences");
            var marker = (Border)nav.Template.FindName("activeTab", nav);
            var at = marker.TranslatePoint(new Point(marker.ActualWidth / 2, marker.ActualHeight / 2), shell);
            var sample = new byte[4];
            scaled.CopyPixels(new Int32Rect((int)(at.X * scale), (int)(at.Y * scale), 1, 1), sample, 4, 0);
            var expected = Palette("#BCA6FF");
            if (Math.Abs(sample[0] - expected.B) > 8 || Math.Abs(sample[1] - expected.G) > 8 || Math.Abs(sample[2] - expected.R) > 8)
                throw new Exception("Navigation marker at scale " + scale);
        }
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        using (var output = File.Create(Path.Combine(folder, section + (light ? "-light.png" : "-dark.png"))))
            png.Save(output);
    }
    void TestThemes()
    {
        var first = w.Background;
        string original = theme;
        bool wasLight = light;
        for (int i = 0; i < 4; i++)
        {
            var buttons = Ui<WrapPanel>("themeOptions");
            var target = (Button)buttons.Children[light ? 0 : 1];
            bool before = light;
            target.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (before == light || File.ReadAllLines(AiPath("appearance.ini"))[0] != theme)
                throw new Exception("Theme selection was not applied or saved");
            w.UpdateLayout();
            if (w.Background.ToString() != Palette("#101116").ToString() || w.Foreground.ToString() != Palette("#F6F6FC").ToString())
                throw new Exception("Theme mismatch");
        }
        theme = original;
        ApplyTheme();
        if (light != wasLight || first.ToString() != w.Background.ToString())
            throw new Exception("Theme reset");
        Console.WriteLine("Live theme OK");
    }
    async Task TestTrayStartup()
    {
        try
        {
            for (int i = 0; i < 50 && (current == null || readingReports); i++)
                await Task.Delay(100);
            if (current == null || readingReports || w.IsVisible || settingsReady || shellHandle == IntPtr.Zero)
                throw new Exception("Hidden startup failed");
            using (var process = System.Diagnostics.Process.GetCurrentProcess())
                Console.WriteLine("Hidden startup: {0:F1} MiB working set", process.WorkingSet64 / 1048576d);
            Show();
            await Task.Delay(450);
            if (!w.IsVisible || !w.IsLoaded || settingsReady)
                throw new Exception("First open failed");
            Navigate("preferences");
            Navigate("home");
            Navigate("preferences");
            if (!settingsReady || Ui<StackPanel>("settingsList").Children.Count != 9)
                throw new Exception("Deferred settings");
            Console.WriteLine("Tray startup, first open and settings reuse OK");
        }
        catch (Exception e) { Console.WriteLine(e); Environment.ExitCode = 1; }
        quitting = true;
        w.Close();
    }
    void TestProfileAccents()
    {
        var tones = Ui<ComboBox>("accentChoice");
        int original = tones.SelectedIndex;
        var selected = AutoStartProfile ? autoStartProfile : manualStartProfile;
        try
        {
            foreach (var option in new[] { manualStartProfile, autoStartProfile })
            {
                option.IsChecked = true;
                option.ApplyTemplate();
                var segment = (Border)option.Template.FindName("segment", option);
                foreach (int index in new[] { 1, 2, 0 })
                {
                    tones.SelectedIndex = index;
                    if (segment.Background.ToString() != Palette("#413761").ToString() ||
                        option.Foreground.ToString() != Palette("#D8CBFF").ToString())
                        throw new Exception("Profile accent mismatch: " + option.Name + " / " + tones.SelectedItem);
                }
            }
        }
        finally
        {
            selected.IsChecked = true;
            tones.SelectedIndex = original;
        }
        Console.WriteLine("Live profile accents OK");
    }
    void TestUpdates()
    {
        SettingsPage();
        TestSmartLink();
        PreviewSmartLink();
        TestReleases();
        TestThemes();
        TestProfileAccents();
        string archive = Environment.GetEnvironmentVariable("ZP_TEST_ZIP");
        if (String.IsNullOrEmpty(archive))
            return;
        string tag = Path.GetFileName(archive).Replace("ZapretPanel-", "").Replace("-Windows-x64.zip", "");
        var asset = new Asset { name = Path.GetFileName(archive), digest = "sha256:" + Digest(archive) };
        var release = new Release { tag_name = tag, assets = new[] { asset } };
        if (Package(release) != asset)
            throw new Exception("Package selection");
        using (var input = File.OpenRead(archive))
        {
            byte[] bytes = ExtractPanel(input, asset, tag);
            try
            {
                ExtractPanel(input, asset, "v0.0.0");
                throw new Exception("Wrong version accepted");
            }
            catch (InvalidDataException) { }
            asset.digest = "sha256:" + new string('0', 64);
            try
            {
                ExtractPanel(input, asset, tag);
                throw new Exception("Wrong hash accepted");
            }
            catch (InvalidDataException) { }
            string target = Path.Combine(Path.GetDirectoryName(config), PanelFile);
            Directory.CreateDirectory(Path.GetDirectoryName(config));
            File.WriteAllText(target, "old");
            ReplacePanel(target, bytes);
            if (File.ReadAllText(target + ".previous.bak") != "old" || !File.ReadAllBytes(target).SequenceEqual(bytes))
                throw new Exception("Replace failed");
            Console.WriteLine("Archive, version, components, hash rejection and backup OK");
        }
    }
    void PreviewSmartLink()
    {
        string folder = Environment.GetEnvironmentVariable("ZP_UI_PREVIEW");
        if (String.IsNullOrEmpty(folder))
            return;
        var old = smartMode;
        try
        {
            smartMode = SmartMode.Auto;
            var card = SmartCard();
            card.Resources = w.Resources;
            System.Windows.Documents.TextElement.SetFontFamily(card, w.FontFamily);
            System.Windows.Documents.TextElement.SetFontSize(card, 14);
            card.Measure(new Size(400, double.PositiveInfinity));
            card.Arrange(new Rect(card.DesiredSize));
            card.UpdateLayout();
            var image = new RenderTargetBitmap((int)Math.Ceiling(card.ActualWidth * 2),
                (int)Math.Ceiling(card.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
            image.Render(card);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(image));
            using (var file = File.Create(Path.Combine(folder, light ? "smart-light.png" : "smart-dark.png")))
                png.Save(file);
        }
        finally { smartMode = old; }
    }
}
