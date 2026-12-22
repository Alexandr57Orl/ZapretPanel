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
        var elapsed = TimeSpan.FromMilliseconds(clock.ElapsedMilliseconds - observedSince);
        Label("uptimeMode").Text = mode ?? "Время";
        Label("uptime").Text = mode == null ? "—" : (int)elapsed.TotalHours + elapsed.ToString(@"\:mm\:ss");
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

    void RenderQuality()
    {
        var replies = qualitySamples.Where(s => s.Internet >= 0).Select(s => s.Internet).OrderBy(v => v).ToArray();
        int count = qualitySamples.Count, n = replies.Length;
        int delay = n == 0 ? -1 : (replies[(n - 1) / 2] + replies[n / 2]) / 2;
        int missed = Percent(count - n, count);
        double jitter = Jitter(qualitySamples);
        Label("qualityDelay").Text = DelayText(delay);
        Label("qualityLoss").Text = count == 0 ? "—" : missed + "%";
        Label("qualityTitle").ToolTip = "Проверок до 1.1.1.1: " + count +
            (jitter < 0 ? "" : "\nСредний разброс задержки: " + jitter.ToString("0.#") + " мс") +
            "\nДоступность сайтов проверяется отдельно.";

        if (count < 3)
            QualityStatus("Качество связи", "Собираем замеры…  " + count + " из 3", "#B5B6CE");
        else if (n == 0 || qualitySamples.Skip(count - 3).All(s => s.Internet < 0))
            QualityStatus("Нет данных", "Проверочный узел не отвечает.", "#B5B6CE");
        else if (missed >= 40 || delay >= 200)
            QualityStatus("Плохое соединение", "Возможны обрывы связи и долгий отклик.", "#FF9199");
        else if (missed > 0 || jitter >= 30)
            QualityStatus("Нестабильное соединение", missed > 0 ? "Часть запросов осталась без ответа." : "Задержка скачет. В звонках возможны паузы.", "#FFCA80");
        else if (delay >= 100 || jitter >= 20)
            QualityStatus("Среднее качество связи", "В играх и звонках возможны задержки.", "#FFCA80");
        else if (delay >= 50 || jitter >= 10)
            QualityStatus("Хорошее соединение", "Отклик подходит для повседневных задач.", "#7CE5C6");
        else
            QualityStatus("Отличное соединение", "Низкая задержка и стабильный отклик.", "#6DE4BE");
    }
}
