using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Windows;

partial class PanelApp
{
    const int QualityWindow = 10;
    readonly List<Sample> qualitySamples = new List<Sample>(QualityWindow);
    string observedMode;
    long observedSince;
    int qualityGeneration;
    bool measuringQuality;

    void ConnectionTime(Snapshot state)
    {
        string mode = owned != null ? "Zapret" : state.Vpn == VPN.On ? "Happ" : state.External ? "winws" : null;
        if (mode != observedMode || previousSample == null || state.Key != previousSample.Key || state.Route != previousSample.Route)
        {
            observedMode = mode;
            observedSince = clock.ElapsedMilliseconds;
            ResetQuality();
        }
        RenderConnectionTime();
    }

    void RenderConnectionTime()
    {
        if (!w.IsVisible || w.WindowState == WindowState.Minimized)
            return;
        var elapsed = TimeSpan.FromMilliseconds(clock.ElapsedMilliseconds - observedSince);
        Label("uptimeMode").Text = observedMode ?? "Время";
        Label("uptime").Text = observedMode == null ? "—" : (int)elapsed.TotalHours + elapsed.ToString(@"\:mm\:ss");
    }

    void ResetQuality()
    {
        qualityGeneration++;
        qualitySamples.Clear();
        RenderQuality();
    }

    bool CanMeasureQuality()
    {
        return page == "home" && w.IsVisible && w.WindowState != WindowState.Minimized &&
            !closed && !switching && !changingEngine && !recovering && !comparing && current != null;
    }

    // Use the regular status poll. Never start a second probe while the first is pending.
    async void SampleQuality()
    {
        if (!CanMeasureQuality() || measuringQuality || typeof(PanelApp).Assembly.GetName().Name == "CheckPanel")
            return;
        double now = clock.Elapsed.TotalSeconds;
        if (qualitySamples.Count > 0)
        {
            double gap = now - qualitySamples.Last().Seconds;
            if (gap < 1.8)
                return;
            if (gap > 8)
                ResetQuality();
        }
        int generation = qualityGeneration;
        measuringQuality = true;
        try
        {
            int delay = await NetworkView.PingTarget(IPAddress.Parse("1.1.1.1"));
            if (generation != qualityGeneration || !CanMeasureQuality())
                return;
            AddQualitySample(delay, now);
            RenderQuality();
        }
        catch (Exception ex)
        {
            if (generation == qualityGeneration && CanMeasureQuality())
            {
                ResetQuality();
                QualityStatus("Нет данных", "Не удалось измерить задержку.", "#B5B6CE");
                Log("probe " + ex.GetType().Name);
            }
        }
        finally { measuringQuality = false; }
    }

    void AddQualitySample(int delay, double seconds)
    {
        if (qualitySamples.Count == QualityWindow)
            qualitySamples.RemoveAt(0);
        qualitySamples.Add(new Sample { Internet = delay, Seconds = seconds });
    }

    void QualityStatus(string title, string hint, string color)
    {
        Label("qualityTitle").Text = title;
        Label("qualityTitle").Foreground = Color(color);
        Label("qualityHint").Text = hint;
        Label("qualityHint").ToolTip = hint;
    }

    // Shared by the dashboard and the network overview.
    class ConnectionQuality
    {
        public readonly int Delay, Missed;
        public readonly double Variation;
        public readonly bool NoReply;
        public string Title, Hint, Tint;

        public ConnectionQuality(List<Sample> samples)
        {
            var replies = samples.Where(s => s.Internet >= 0).Select(s => s.Internet).OrderBy(v => v).ToArray();
            int count = samples.Count, n = replies.Length;
            Delay = n == 0 ? -1 : (replies[(n - 1) / 2] + replies[n / 2]) / 2;
            Missed = Percent(count - n, count);
            Variation = Jitter(samples);
            NoReply = count >= 3 && samples.Skip(count - 3).All(s => s.Internet < 0);
            if (count < 3)
                Set("Качество связи", "Собираем замеры…  " + count + " из 3", "#B5B6CE");
            else if (NoReply)
                Set("Нет данных", "Проверочный узел не отвечает.", "#B5B6CE");
            else if (Missed >= 40 || Delay >= 200)
                Set("Плохое соединение", "Возможны обрывы связи и долгий отклик.", "#FF9199");
            else if (Missed > 0 || Variation >= 30)
                Set("Нестабильное соединение", Missed > 0 ? "Часть запросов осталась без ответа." : "Задержка скачет. В звонках возможны паузы.", "#FFCA80");
            else if (Delay >= 100 || Variation >= 20)
                Set("Среднее качество связи", "В играх и звонках возможны задержки.", "#FFCA80");
            else if (Delay >= 50 || Variation >= 10)
                Set("Хорошее соединение", "Отклик подходит для повседневных задач.", "#7CE5C6");
            else
                Set("Отличное соединение", "Низкая задержка и стабильный отклик.", "#6DE4BE");
        }

        void Set(string title, string hint, string color)
        {
            Title = title;
            Hint = hint;
            Tint = color;
        }
    }

    void RenderQuality()
    {
        var quality = new ConnectionQuality(qualitySamples);
        Label("qualityDelay").Text = DelayText(quality.Delay);
        Label("qualityLoss").Text = qualitySamples.Count == 0 ? "—" : quality.Missed + "%";
        Label("qualityTitle").ToolTip = "Проверок до 1.1.1.1: " + qualitySamples.Count +
            (quality.Variation < 0 ? "" : "\nСредний разброс задержки: " + quality.Variation.ToString("0.#") + " мс") +
            "\nДоступность сайтов проверяется отдельно.";
        QualityStatus(quality.Title, quality.Hint, quality.Tint);
    }
}
