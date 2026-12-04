// NetMonitor (Android) – Verlauf: Sitzungen (mit Detailseite) und Paketverlust-Analyse.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace NetMonitor;

class HistoryPage : ContentControl
{
    readonly Func<string> flushCurrent;
    string currentId;
    List<HistoryEntry> entries = new();
    List<LossIncident> rawIncidents = new(), listedIncidents = new();
    int lossVersion, shownSessions = 30;

    TextBlock lblInfo, lblLossStatus;
    Segmented tabs, period;
    Toggle summarize;
    Control sessionsPage, lossPage;
    Table list, lossGrid;
    PillButton btnMore;
    Surface timelineSurface;
    DayTimeline timeline;
    KpiTile kpiCount, kpiLost, kpiLongest, kpiAvail;
    Donut donut;

    public HistoryPage(Func<string> flushCurrent)
    {
        this.flushCurrent = flushCurrent;
        lblInfo = Skin.Label("", 12, Skin.Faint);
        tabs = new Segmented(L.P("Sitzungen", "Sessions"), L.P("Paketverluste", "Packet loss")) { Height = 42, HorizontalAlignment = HorizontalAlignment.Left };
        tabs.Changed += (_, _) => ShowTab(tabs.SelectedIndex);

        var btnDelete = Mobile.Button(L.P("Löschen …", "Delete …"), Skin.Bad, true, Glyph.Delete);
        var btnExport = Mobile.Button("Export", Skin.Accent, false, Glyph.Download);
        btnDelete.Click += (_, _) => DeleteHistory();
        btnExport.Click += (_, _) => { if (tabs.SelectedIndex == 0) ExportAllSessions(); else ExportIncidents(); };

        sessionsPage = BuildSessionsPage();
        lossPage = BuildLossPage();
        var root = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Mobile.Column(2, Mobile.Title(L.P("Verlauf", "History"), 22), lblInfo),
                tabs,
                Mobile.Wrap(8, btnDelete, btnExport),
                sessionsPage, lossPage
            }
        };
        Content = PageFrame.Scroll(root);
        ShowTab(0);
    }

    void ShowTab(int i)
    {
        sessionsPage.IsVisible = i == 0;
        lossPage.IsVisible = i == 1;
        if (i == 1) ReloadLosses();
    }

    // ---------- Sitzungen ----------

    Control BuildSessionsPage()
    {
        list = new Table
        {
            Columns = L.En ? new[] { "Start", "Duration", "Internet\navg ping", "Internet\nloss" }
                           : new[] { "Start", "Dauer", "Internet\nØ Ping", "Internet\nVerlust" },
            Weights = new double[] { 120, 80, 80, 70 },
            HeaderColors = new[] { Skin.Muted, Skin.Muted, Skin.Cyan, Skin.Cyan },
            RowHeight = 46, HeaderHeight = 44,
            EmptyText = L.P("Noch keine Sitzungen – starte im Monitor eine Messung.", "No sessions yet – start measuring in the monitor.")
        };
        list.SelectionChanged += (_, _) => { if (list.SelectedTag is HistoryEntry e) OpenSession(e); };
        btnMore = Mobile.Button(L.P("Ältere Sitzungen anzeigen", "Show older sessions"), Skin.Muted, true);
        btnMore.Click += (_, _) => { shownSessions += 50; FillSessions(); };
        var hint = Skin.Paragraph(L.P("Sitzung antippen für Details und Diagramm.", "Tap a session for details and chart."), 12, Skin.Faint);
        return Mobile.Column(10, new Surface { Child = list, Padding = new Thickness(8) }, btnMore, hint);
    }

    // Kombinierte Werte der beiden externen Ziele (Cloudflare + Google) – das ist „das Internet“.
    static (string Ping, string Loss, Color LossColor) Internet(HistoryEntry e)
    {
        long sent = 0, lost = 0; double sum = 0; long n = 0;
        for (int i = 0; i < 2 && i < e.Stats.Length; i++)
        {
            var s = e.Stats[i];
            if (s.Sent == 0) continue;
            sent += s.Sent; lost += s.Lost;
            if (s.HasPing) { sum += s.Avg * (s.Sent - s.Lost); n += s.Sent - s.Lost; }
        }
        if (sent == 0) return ("–", "–", Skin.Faint);
        double pct = 100.0 * lost / sent;
        return (n > 0 ? (sum / n).ToString("0") + " ms" : "–", pct.ToString("0.00") + " %", Skin.Loss(pct, sent));
    }

    public void Reload()
    {
        currentId = flushCurrent();
        entries = HistoryEntry.LoadAll();
        double hours = entries.Sum(e => e.Duration.TotalHours);
        lblInfo.Text = entries.Count + L.P(" Sitzung(en) · ", " session(s) · ") + hours.ToString("0.0") + L.P(" h gemessen", " h measured");
        FillSessions();
        if (lossPage.IsVisible) ReloadLosses();
    }

    void FillSessions()
    {
        list.Rows.Clear();
        foreach (var e in entries.Take(shownSessions))
        {
            bool live = e.Running && e.Id == currentId;
            var (ping, loss, lossColor) = Internet(e);
            list.Rows.Add(new TableRow
            {
                Cells = new[] { (live ? "● " : "") + e.Start.ToString(L.DateTimeShort), Skin.ShortDuration(e.Duration), ping, loss },
                Colors = new Color?[] { live ? Skin.Good : e.Running ? Skin.Warn : null, Skin.Muted, null, lossColor },
                Bold = new[] { false, false, false, true },
                Tag = e
            });
        }
        list.Selected.Clear();
        list.Height = list.HeaderHeight + Math.Max(2, list.Rows.Count) * list.RowHeight + 2;
        list.Refresh();
        btnMore.IsVisible = entries.Count > shownSessions;
    }

    // Detailseite einer Sitzung: Kennzahlen je Ziel und Diagramm.
    async void OpenSession(HistoryEntry e)
    {
        bool live = e.Running && e.Id == currentId;
        var detail = new Table
        {
            Columns = L.En ? new[] { "Target", "Avg ping", "Min–Max", "Loss" } : new[] { "Ziel", "Ø Ping", "Min–Max", "Verlust" },
            Weights = new double[] { 140, 70, 72, 84 },
            HeaderHeight = 36, RowHeight = 40
        };
        for (int i = 0; i < e.Stats.Length; i++)
        {
            var s = e.Stats[i];
            if (s.Sent == 0 && string.IsNullOrEmpty(e.Addrs[i])) continue;
            detail.Rows.Add(new TableRow
            {
                Cells = new[]
                {
                    "●  " + e.Names[i], s.HasPing ? s.Avg.ToString("0.0") + " ms" : "–", s.HasPing ? s.Min + "–" + s.Max : "–",
                    s.Sent > 0 ? s.LossPct.ToString("0.00") + " %" : "–"
                },
                Colors = new Color?[] { Skin.Targets[i % Skin.Targets.Length], null, Skin.Muted, Skin.Loss(s.LossPct, s.Sent) },
                Bold = new[] { true, false, false, true },
                Tooltip = e.Addrs[i] + " · " + s.Sent + L.P(" gesendet, ", " sent, ") + s.Lost + L.P(" verloren", " lost")
            });
        }
        detail.Height = detail.HeaderHeight + detail.Rows.Count * detail.RowHeight + 2;

        var chart = new TimeChart { Height = 320, Margin = new Thickness(0, 8, 0, 0), EmptyText = L.P("Lade Messwerte …", "Loading samples …") };
        var chartBox = new Surface { Child = chart, Padding = new Thickness(12, 10, 10, 8) };
        var info = Skin.Paragraph(e.Start.ToString(L.DayLong) + "\n" + e.Start.ToString("HH:mm:ss") + " – " +
            e.End.ToString(e.End.Date != e.Start.Date ? L.DateTimeShort + ":ss" : "HH:mm:ss") +
            L.P(" · Dauer ", " · duration ") + Skin.ShortDuration(e.Duration) + L.P(" · Intervall ", " · interval ") + e.Interval + " ms" +
            (live ? L.P("\n● Messung läuft noch", "\n● still measuring") : ""), 13, Skin.Muted);
        List<Sample>[] samples = null;
        var btnExport = Mobile.Button(L.P("Sitzung exportieren", "Export session"), Skin.Accent, false, Glyph.Download);
        btnExport.Click += async (_, _) =>
        {
            await MobileExport.Run("netmonitor_" + e.Id + ".csv", chartBox, path =>
            {
                var meta = new List<string>
                {
                    L.P("Sitzung;", "Session;") + e.Start.ToString("yyyy-MM-dd HH:mm:ss") + L.P(";bis;", ";to;") + e.End.ToString("yyyy-MM-dd HH:mm:ss"),
                    L.P("Dauer;", "Duration;") + Skin.Duration(e.Duration),
                    L.P("Intervall ms;", "Interval ms;") + e.Interval + ";Timeout ms;" + e.Timeout
                };
                CsvExport.Write(path, meta, e.Names, e.Addrs, e.Stats, samples ?? e.LoadSamples());
            });
        };
        var body = Mobile.Column(12, info, new Surface { Child = detail, Padding = new Thickness(8) }, chartBox, btnExport);
        bool closed = false;
        Shell.Instance.PushPage(e.Start.ToString(L.DateTimeShort), PageFrame.Scroll(body), () => { closed = true; list.Selected.Clear(); list.Refresh(); });

        try { samples = await Task.Run(e.LoadSamples); } catch { samples = null; }
        if (closed) return;
        FillChart(chart, e, samples);
    }

    // Lange Sitzungen werden in max. ~400 Zeitabschnitte zusammengefasst (Ø Ping + Verlustanteil).
    static void FillChart(TimeChart chart, HistoryEntry e, List<Sample>[] samples)
    {
        chart.Series.Clear();
        if (samples == null)
        {
            chart.EmptyText = L.P("Messwerte konnten nicht geladen werden", "Samples could not be loaded");
            chart.InvalidateVisual();
            return;
        }
        var span = e.End - e.Start;
        long bucket = Math.Max(TimeSpan.FromMilliseconds(Math.Max(e.Interval, 200)).Ticks, span.Ticks / 400 + 1);
        for (int i = 0; i < samples.Length; i++)
        {
            var series = new ChartSeries { Name = e.Names[i], Color = Skin.Targets[i % Skin.Targets.Length] };
            var buckets = new SortedDictionary<long, double[]>();
            foreach (var s in samples[i])
            {
                long b = (s.Time.Ticks - e.Start.Ticks) / bucket;
                if (!buckets.TryGetValue(b, out var acc)) buckets[b] = acc = new double[3];
                acc[2]++;
                if (s.Ok) { acc[0] += s.Rtt; acc[1]++; }
            }
            foreach (var kv in buckets)
            {
                var acc = kv.Value;
                series.Points.Add(new ChartPoint
                {
                    T = e.Start.Ticks + kv.Key * bucket + bucket / 2,
                    Y = acc[1] > 0 ? (float)(acc[0] / acc[1]) : float.NaN,
                    Loss = (float)((acc[2] - acc[1]) / acc[2])
                });
            }
            chart.Series.Add(series);
        }
        chart.MinT = e.Start.Ticks;
        chart.MaxT = Math.Max(e.End.Ticks, e.Start.Ticks + TimeSpan.TicksPerSecond * 10);
        chart.Bands = SpeedStore.Windows().Select(w => (w.Start.Ticks, w.End.Ticks)).ToList();
        chart.IntervalTicks = bucket;
        chart.EmptyText = L.P("Keine Messwerte in dieser Sitzung", "No samples in this session");
        chart.InvalidateVisual();
    }

    // Alle Sitzungen als Übersicht (eine Zeile je Sitzung und Ziel).
    async void ExportAllSessions()
    {
        if (entries.Count == 0) { await Dlg.Show(L.P("Noch keine Sitzungen vorhanden.", "No sessions yet.")); return; }
        await MobileExport.Run("netmonitor_sessions_" + DateTime.Now.ToString("yyyy-MM-dd") + ".csv", null, path =>
        {
            var ci = System.Globalization.CultureInfo.CurrentCulture;
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(L.P("Start;Ende;Dauer;Ziel;Adresse;Ø Ping ms;Min ms;Max ms;Jitter ms;Gesendet;Verloren;Verlust %",
                              "Start;End;Duration;Target;Address;Avg ping ms;Min ms;Max ms;Jitter ms;Sent;Lost;Loss %"));
            foreach (var e in entries)
                for (int i = 0; i < e.Stats.Length; i++)
                {
                    var s = e.Stats[i];
                    if (s.Sent == 0) continue;
                    sb.AppendLine(string.Join(";", e.Start.ToString("yyyy-MM-dd HH:mm:ss"), e.End.ToString("yyyy-MM-dd HH:mm:ss"), Skin.Duration(e.Duration),
                        Storage.Escape(e.Names[i]), Storage.Escape(e.Addrs[i]), s.HasPing ? s.Avg.ToString("0.0", ci) : "", s.HasPing ? s.Min.ToString() : "",
                        s.HasPing ? s.Max.ToString() : "", s.JitterCount > 0 ? s.Jitter.ToString("0.0", ci) : "", s.Sent, s.Lost, s.LossPct.ToString("0.00", ci)));
                }
            File.WriteAllText(path, sb.ToString(), new System.Text.UTF8Encoding(true));
        });
    }

    // ---------- Paketverluste ----------

    Control BuildLossPage()
    {
        period = L.En ? new Segmented("Today", "7 days", "30 days", "All") : new Segmented("Heute", "7 Tage", "30 Tage", "Alles");
        period.Height = 40;
        period.SelectedIndex = 1;
        period.Changed += (_, _) => ReloadLosses();
        summarize = new Toggle(L.P("Serien zusammenfassen (< 10 min)", "Group series (< 10 min)"), true) { Height = 40 };
        summarize.Changed += (_, _) => FillLossList();
        lblLossStatus = Skin.Paragraph("", 12, Skin.Faint);
        lblLossStatus.PropertyChanged += (_, e) => { if (e.Property == TextBlock.TextProperty) lblLossStatus.IsVisible = !string.IsNullOrEmpty(lblLossStatus.Text); };

        kpiCount = NewTile(L.P("Störungen", "Incidents"), Glyph.Warning, Skin.Bad);
        kpiLost = NewTile(L.P("Verlorene Pakete", "Lost packets"), Glyph.Packet, Skin.Orange);
        kpiLongest = NewTile(L.P("Längste Störung", "Longest incident"), Glyph.Clock, Skin.Yellow);
        kpiAvail = NewTile(L.P("Verfügbarkeit", "Availability"), Glyph.Globe, Skin.Good);
        var kpis = new TileGrid { TileHeight = 124, Gap = 10, MinTileWidth = 150, MaxColumns = 4 };
        foreach (var k in new[] { kpiCount, kpiLost, kpiLongest, kpiAvail }) kpis.Children.Add(k);
        donut = new Donut { Height = 170 };

        timeline = new DayTimeline { HourStep = 6 };
        timeline.IncidentClicked += SelectIncident;
        var tl = Mobile.Column(8, Mobile.Title(L.P("Tagesübersicht", "Daily overview")),
            Skin.Paragraph(L.P("Blau = gemessen · farbige Striche = Störungen (antippen für Details)",
                               "Blue = measured · coloured marks = incidents (tap for details)"), 11.5, Skin.Faint),
            timeline);
        timelineSurface = new Surface { Child = tl, Padding = new Thickness(12, 12, 10, 10) };

        lossGrid = new Table
        {
            Columns = L.En ? new[] { "Time", "Duration", "Lost", "Likely cause" } : new[] { "Zeit", "Dauer", "Verloren", "Vermutete Ursache" },
            Weights = new double[] { 110, 70, 60, 130 },
            RowHeight = 44, HeaderHeight = 38
        };
        lossGrid.SelectionChanged += (_, _) =>
        {
            var inc = lossGrid.SelectedTag as LossIncident;
            timeline.SelStart = inc?.Start ?? DateTime.MinValue;
            timeline.SelEnd = inc?.End ?? DateTime.MinValue;
            timeline.InvalidateVisual();
            if (inc != null) _ = Dlg.Show(IncidentText(inc), MsgKind.Info, inc.Start.ToString(L.DayLong));
        };
        var legend = Skin.Paragraph(L.P(
            "Ursachen: Internet / Provider = beide externen Ziele betroffen · Heimnetz / WLAN = auch der Router betroffen · " +
            "Einzelner Dienst = nur Cloudflare oder Google · Nur Ziel-Server = nur dein eigenes Ziel bzw. der Spielserver.",
            "Causes: Internet / ISP = both external targets affected · Home network / Wi-Fi = the router is affected too · " +
            "Single service = only Cloudflare or Google · Target server only = only your custom target or game server."), 11.5, Skin.Faint);

        return Mobile.Column(12,
            Mobile.Wrap(10, period, summarize), lblLossStatus, kpis, donut, timelineSurface,
            Mobile.Title(L.P("Störungen", "Incidents")), new Surface { Child = lossGrid, Padding = new Thickness(8) }, legend);
    }

    static string IncidentText(LossIncident inc) =>
        inc.Start.ToString("HH:mm:ss") + " – " + inc.End.ToString("HH:mm:ss") + "  (" + Skin.ShortDuration(inc.Duration) + ")\n" +
        (inc.Count > 1 ? L.P("Serie aus ", "Series of ") + inc.Count + L.P(" Störungen\n", " incidents\n") : "") +
        inc.TotalLost + L.P(" Pakete verloren\n\n", " packets lost\n\n") +
        L.P("Betroffen: ", "Affected: ") + inc.Affected + "\n" + L.P("Vermutete Ursache: ", "Likely cause: ") + inc.CauseText;

    static KpiTile NewTile(string title, Glyph glyph, Color tint) => new() { Title = title, Glyph = glyph, Tint = tint };

    DateTime PeriodStart() => period.SelectedIndex switch
    {
        0 => DateTime.Today,
        1 => DateTime.Today.AddDays(-6),
        2 => DateTime.Today.AddDays(-29),
        _ => DateTime.MinValue
    };

    async void ReloadLosses()
    {
        int version = ++lossVersion;
        var from = PeriodStart();
        var sessions = entries.Where(e => e.End >= from).ToList();
        lblLossStatus.Text = L.P("Analysiere " + sessions.Count + " Sitzung(en) …", "Analysing " + sessions.Count + " session(s) …");
        List<LossIncident> all;
        try
        {
            all = await Task.Run(() =>
            {
                var r = sessions.SelectMany(LossAnalysis.ForSession).Where(inc => inc.Start >= from).ToList();
                r.Sort((a, b) => a.Start.CompareTo(b.Start));
                return r;
            });
        }
        catch (Exception ex)
        {
            if (version == lossVersion) lblLossStatus.Text = L.P("Analyse fehlgeschlagen: ", "Analysis failed: ") + ex.Message;
            return;
        }
        if (version != lossVersion) return;
        rawIncidents = all;
        lblLossStatus.Text = "";

        double hours = 0; long sent = 0, lostExt = 0;
        foreach (var e in sessions)
        {
            var a = e.Start < from ? from : e.Start;
            hours += Math.Max(0, (e.End - a).TotalHours);
            for (int i = 0; i < 2 && i < e.Stats.Length; i++)
            {
                if (e.Stats[i].Sent == 0 || e.Stats[i].LossPct > 95) continue;
                sent += e.Stats[i].Sent; lostExt += e.Stats[i].Lost;
            }
        }
        int totalLost = all.Sum(i => i.TotalLost);
        var longest = all.OrderByDescending(i => i.Duration).FirstOrDefault();
        var causes = new int[4];
        foreach (var inc in all) causes[(int)inc.Cause]++;
        kpiCount.Value = all.Count.ToString();
        kpiCount.ValueColor = all.Count == 0 ? Skin.Good : Skin.Text;
        kpiCount.Sub = hours.ToString("0.0") + L.P(" h Messzeit", " h measured");
        kpiLost.Value = totalLost.ToString();
        kpiLost.Sub = all.Count > 0 ? L.P("Ø ", "avg ") + ((double)totalLost / all.Count).ToString("0.0") + L.P(" je Störung", " per incident")
                                    : L.P("keine Verluste", "no loss");
        kpiLongest.Value = longest != null ? Skin.ShortDuration(longest.Duration) : "–";
        kpiLongest.Sub = longest != null ? longest.Start.ToString(L.DateTimeShort) : "";
        double avail = sent > 0 ? 100.0 * (sent - lostExt) / sent : -1;
        kpiAvail.Value = avail < 0 ? "–" : avail.ToString("0.00") + " %";
        kpiAvail.ValueColor = avail < 0 ? Skin.Text : Skin.Availability(avail);
        kpiAvail.Sub = "Cloudflare + Google";
        donut.Segments.Clear();
        donut.Segments.Add((L.P("Internet / Provider", "Internet / ISP"), causes[(int)LossCause.Internet], Skin.CauseColor(LossCause.Internet)));
        donut.Segments.Add((L.P("Heimnetz / WLAN", "Home network / Wi-Fi"), causes[(int)LossCause.HomeNetwork], Skin.CauseColor(LossCause.HomeNetwork)));
        donut.Segments.Add((L.P("Einzelner Dienst", "Single service"), causes[(int)LossCause.SingleService], Skin.CauseColor(LossCause.SingleService)));
        donut.Segments.Add((L.P("Nur Ziel-Server", "Target server only"), causes[(int)LossCause.TargetServer], Skin.CauseColor(LossCause.TargetServer)));
        foreach (var c in new Control[] { kpiCount, kpiLost, kpiLongest, kpiAvail, donut }) c.InvalidateVisual();

        var rows = new Dictionary<DateTime, DayRow>();
        DayRow RowFor(DateTime d) => rows.TryGetValue(d, out var r) ? r : rows[d] = new DayRow { Day = d };
        foreach (var e in sessions)
            for (var d = e.Start.Date; d <= e.End.Date; d = d.AddDays(1))
            {
                if (d < from.Date) continue;
                var a = e.Start > d ? e.Start : d;
                var b = e.End < d.AddDays(1) ? e.End : d.AddDays(1);
                if (b > a) RowFor(d).Coverage.Add((a, b));
            }
        foreach (var inc in all) RowFor(inc.Start.Date).Incidents.Add(inc);
        timeline.Rows = rows.Values.OrderByDescending(r => r.Day).Take(60).ToList();
        timeline.InvalidateMeasure();
        timeline.InvalidateVisual();

        FillLossList();
    }

    void FillLossList()
    {
        listedIncidents = summarize.Checked ? LossAnalysis.Group(rawIncidents, TimeSpan.FromMinutes(10)) : new List<LossIncident>(rawIncidents);
        listedIncidents.Reverse();
        lossGrid.Rows.Clear();
        foreach (var inc in listedIncidents.Take(200))
        {
            lossGrid.Rows.Add(new TableRow
            {
                Cells = new[]
                {
                    inc.Start.ToString(L.DateTimeShort), Skin.ShortDuration(inc.Duration),
                    inc.TotalLost + (inc.Count > 1 ? " (" + inc.Count + "×)" : ""), "●  " + inc.CauseText
                },
                Colors = new Color?[] { null, null, inc.TotalLost >= 10 ? Skin.Bad : null, Skin.CauseColor(inc.Cause) },
                Bold = new[] { false, false, false, true },
                Tag = inc
            });
        }
        lossGrid.Selected.Clear();
        lossGrid.EmptyText = L.P("Keine Paketverluste im gewählten Zeitraum – alles sauber", "No packet loss in the selected period – all clean");
        lossGrid.Height = lossGrid.HeaderHeight + Math.Max(2, lossGrid.Rows.Count) * lossGrid.RowHeight + 2;
        lossGrid.Refresh();
    }

    void SelectIncident(LossIncident inc)
    {
        int i = listedIncidents.FindIndex(li => inc.Start >= li.Start && inc.Start <= li.End);
        if (i >= 0 && i < lossGrid.Rows.Count) lossGrid.SelectedIndex = i;
        else _ = Dlg.Show(IncidentText(inc), MsgKind.Info, inc.Start.ToString(L.DayLong));
    }

    async void ExportIncidents()
    {
        if (listedIncidents.Count == 0)
        {
            await Dlg.Show(L.P("Im gewählten Zeitraum gibt es keine Störungen zum Exportieren.", "There are no incidents to export in the selected period."));
            return;
        }
        await MobileExport.Run(L.P("paketverluste_", "packet-loss_") + DateTime.Now.ToString("yyyy-MM-dd") + ".csv", timelineSurface,
            path => CsvExport.WriteIncidents(path, listedIncidents));
    }

    // ---------- Löschen ----------

    async void DeleteHistory()
    {
        currentId = flushCurrent();
        string[] labels =
        {
            L.P("Alles älter als 7 Tage", "Everything older than 7 days"),
            L.P("Alles älter als 30 Tage", "Everything older than 30 days"),
            L.P("Gesamten Verlauf", "Entire history")
        };
        var options = labels.Select(l => new RadioButton { Content = l, GroupName = "del", FontSize = 15, Foreground = Skin.B(Skin.Text), MinHeight = 40 }).ToArray();
        var count = Skin.Label("", 13, Skin.Warn, FontWeight.Bold);
        var toDelete = new List<HistoryEntry>();
        void Update()
        {
            toDelete.Clear();
            int choice = Array.FindIndex(options, o => o.IsChecked == true);
            DateTime cutoff = choice == 0 ? DateTime.Today.AddDays(-7) : choice == 1 ? DateTime.Today.AddDays(-30) : DateTime.MaxValue;
            foreach (var e in entries)
            {
                if (e.Running && e.Id == currentId) continue; // laufende Sitzung nie löschen
                if (choice < 2 && e.End >= cutoff) continue;
                toDelete.Add(e);
            }
            count.Text = toDelete.Count == 0 ? L.P("Keine passenden Sitzungen.", "No matching sessions.")
                                             : toDelete.Count + L.P(" Sitzung(en) werden gelöscht.", " session(s) will be deleted.");
        }
        foreach (var o in options) o.IsCheckedChanged += (_, _) => Update();
        options[0].IsChecked = true;
        Update();
        var body = Mobile.Column(8,
            Mobile.Title(L.P("Verlauf löschen", "Delete history"), 19),
            Skin.Paragraph(L.P("Gelöschte Sitzungen inkl. aller Messwerte lassen sich nicht wiederherstellen.",
                               "Deleted sessions and all their samples cannot be restored."), 12.5, Skin.Faint),
            Mobile.Column(2, options), count);
        if (!await Shell.Instance.ShowCard(body, L.P("Endgültig löschen", "Delete permanently"), L.P("Abbrechen", "Cancel"), Skin.Bad, Glyph.Delete,
                                           () => toDelete.Count > 0)) return;
        int failed = 0;
        foreach (var e in toDelete)
            try { e.Delete(); } catch { failed++; }
        if (failed > 0)
            await Dlg.Show(failed + L.P(" Sitzung(en) konnten nicht gelöscht werden.", " session(s) could not be deleted."), MsgKind.Warning);
        Reload();
    }
}
