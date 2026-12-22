using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;

partial class PanelApp
{
    readonly Queue<Point> rates = new Queue<Point>();
    string observedMode;
    long observedSince;
    void ConnectionTime(Snapshot state)
    {
        string mode = owned != null ? "Zapret" : state.Vpn == VPN.On ? "Happ" : state.External ? "winws" : null;
        if (mode != observedMode || previousSample == null || state.Key != previousSample.Key)
        {
            observedMode = mode;
            observedSince = clock.ElapsedMilliseconds;
            Label("traffic").ToolTip = null;
            rates.Clear();
            DrawRates();
        }
        var elapsed = TimeSpan.FromMilliseconds(clock.ElapsedMilliseconds - observedSince);
        Label("uptime").Text = mode == null ? "" : mode + "  " + (int)elapsed.TotalHours + elapsed.ToString(@"\:mm\:ss");
    }
    void ShowRates(double rx, double tx)
    {
        if (rates.Count >= 30)
            rates.Dequeue();
        rates.Enqueue(new Point(rx, tx));
        Label("traffic").Text = "↓  " + Speed(rx) + "     ↑  " + Speed(tx);
        Label("traffic").ToolTip = "Ethernet и Wi-Fi   ·   " + Label("traffic").Text;
        if (page == "home")
            DrawRates();
    }
    void DrawRates()
    {
        var incoming = new PointCollection();
        var outgoing = new PointCollection();
        double peak = Math.Max(.01, rates.Select(p => Math.Max(p.X, p.Y)).DefaultIfEmpty().Max());
        int i = 30 - rates.Count;
        foreach (var rate in rates)
        {
            double x = i++ * 127.0 / 29;
            incoming.Add(new Point(x, 24 - rate.X * 22 / peak));
            outgoing.Add(new Point(x, 24 - rate.Y * 22 / peak));
        }
        Ui<Polyline>("rxLine").Points = incoming;
        Ui<Polyline>("txLine").Points = outgoing;
    }
}
