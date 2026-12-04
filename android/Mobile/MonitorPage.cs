// NetMonitor (Android) – Monitor: Ping & Paketverlust zu bis zu fünf Zielen (Gegenstück zum Desktop-Hauptfenster).
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace NetMonitor;

class MonitorPage : ContentControl
{
    readonly List<Target> targets = new();
    readonly DispatcherTimer timer = new();
    readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly DispatcherTimer refresh = new() { Interval = TimeSpan.FromMilliseconds(500) };
    readonly DispatcherTimer autosave = new() { Interval = TimeSpan.FromSeconds(30) };
    bool running, dirty, bandsDirty = true;
    int session, liveIncidents, connTick;
    DateTime runStart, firstStart = DateTime.MinValue, lastLoss = DateTime.MinValue, lastIncident;
    TimeSpan accumulated = TimeSpan.Zero;
    SessionRecorder recorder;
    int intervalIdx = 1, timeoutIdx = 1, windowIdx = 1;
    ConnInfo connection;

    MobileHeader header;
    ComboBox selInterval, selTimeout, selWindow;
    PillButton btnToggle;
    TimeChart chart;
    Surface chartSurface;

    // Gleiche Reihenfolge wie am Desktop, damit der Verlauf zwischen den Geräten kompatibel bleibt.
    // Ziel 5 heißt dort „Spiel-Server“ und wird automatisch erkannt – auf Android trägt man die Adresse selbst ein.
    const int RouterIndex = 2, CustomIndex = 3, GameIndex = 4;
    static readonly int[] Intervals = { 500, 1000, 2000, 5000 };
    static readonly int[] Timeouts = { 500, 1000, 2000, 3000 };

    public static string DefaultName(int i) => i switch
    {
        0 => L.P("Extern 1 · Cloudflare", "External 1 · Cloudflare"),
        1 => L.P("Extern 2 · Google", "External 2 · Google"),
        2 => "Router",
        3 => L.P("Eigenes Ziel", "Custom target"),
        _ => L.P("Spiel-Server", "Game server")
    };

    static bool IsDefaultName(int i, string name)
    {
        bool en = L.En;
        L.Set(false); string de = DefaultName(i);
        L.Set(true); string eng = DefaultName(i);
        L.Set(en);
        return name == de || name == eng || name == "FRITZ!Box";
    }

    public MonitorPage()
    {
        var settings = Storage.LoadSettings();
        targets.Add(new Target(DefaultName(0), "1.1.1.1", Skin.Targets[0]));
        targets.Add(new Target(DefaultName(1), "8.8.8.8", Skin.Targets[1]));
        targets.Add(new Target(DefaultName(2), "", Skin.Targets[2]));
        targets.Add(new Target(DefaultName(CustomIndex), "", Skin.Targets[3]));
        targets.Add(new Target(DefaultName(GameIndex), "", Skin.Targets[4]));
        LoadSettings(settings);

        BuildUi();

        timer.Tick += (_, _) => PingAll();
        clock.Tick += (_, _) => { UpdateHeader(); if (++connTick % 10 == 0) RefreshConnection(); };
        refresh.Tick += (_, _) =>
        {
            if (bandsDirty || SpeedState.Active) { bandsDirty = false; UpdateBands(); dirty = true; }
            if (running || dirty) { dirty = false; UpdateChartRange(); chart.InvalidateVisual(); }
        };
        SpeedState.Finished += () => Dispatcher.UIThread.Post(() => bandsDirty = true);
        autosave.Tick += (_, _) => SaveProgress();
        RefreshConnection();
        RefreshRouter();
        clock.Start();
        refresh.Start();
    }

    // ---------- Aufbau ----------

    void BuildUi()
    {
        header = new MobileHeader { Incidents = liveIncidents, LastIncident = lastIncident, Conn = connection, Margin = new Thickness(2, 0, 2, 10) };

        btnToggle = Mobile.Button("Start", Skin.Good, false, Glyph.Play);
        btnToggle.HorizontalAlignment = HorizontalAlignment.Stretch;
        var btnReset = Mobile.Button("", Skin.Muted, true, Glyph.Refresh);
        var btnExport = Mobile.Button("", Skin.Accent, true, Glyph.Download);
        ToolTip.SetTip(btnReset, L.P("Zurücksetzen", "Reset"));
        ToolTip.SetTip(btnExport, "Export");
        btnToggle.Click += (_, _) => { if (running) StopScan(); else StartScan(); };
        btnReset.Click += async (_, _) =>
        {
            if (targets.Any(t => t.Total.Sent > 0) &&
                !await Dlg.Ask(L.P("Alle Messwerte auf dem Bildschirm zurücksetzen? Der gespeicherte Verlauf bleibt erhalten.",
                                   "Reset all values on screen? The saved history is kept."), L.P("Zurücksetzen", "Reset"), L.P("Abbrechen", "Cancel")))
                return;
            ResetAll();
        };
        btnExport.Click += (_, _) => Export();
        var actions = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), Margin = new Thickness(0, 0, 0, 10) };
        actions.Children.Add(btnToggle);
        btnReset.Margin = new Thickness(8, 0, 0, 0);
        btnExport.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(btnReset, 1);
        Grid.SetColumn(btnExport, 2);
        actions.Children.Add(btnReset);
        actions.Children.Add(btnExport);

        var lang = new Segmented("DE", "EN") { Height = 40 };
        lang.SelectedIndex = L.En ? 1 : 0;
        lang.Changed += (_, _) => { bool en = lang.SelectedIndex == 1; Dispatcher.UIThread.Post(() => SwitchLanguage(en)); };
        selInterval = Mobile.Select(new[] { L.P("0,5 s", "0.5 s"), "1 s", "2 s", "5 s" }, intervalIdx, 96);
        selTimeout = Mobile.Select(new[] { "500 ms", "1 s", "2 s", "3 s" }, timeoutIdx, 104);
        selInterval.SelectionChanged += (_, _) => intervalIdx = Math.Max(0, selInterval.SelectedIndex);
        selTimeout.SelectionChanged += (_, _) => timeoutIdx = Math.Max(0, selTimeout.SelectedIndex);
        var settings = Mobile.Wrap(10, lang, Mobile.Labeled(L.P("Intervall", "Interval"), selInterval), Mobile.Labeled("Timeout", selTimeout));
        settings.Margin = new Thickness(0, 0, 0, 12);
        // Sprache sitzt in derselben Zeile wie die Auswahlfelder – unten ausrichten
        lang.VerticalAlignment = VerticalAlignment.Bottom;

        var cards = new TileGrid { TileHeight = 384, Gap = 12 };
        for (int i = 0; i < targets.Count; i++)
        {
            string placeholder = i == GameIndex ? L.P("IP-Adresse des Spielservers", "Game server IP address")
                : i == RouterIndex ? L.P("IP-Adresse des Routers", "Router IP address")
                : L.P("IP-Adresse oder Hostname", "IP address or host name");
            var card = new TargetCard(targets[i], i >= CustomIndex, false, placeholder) { Margin = new Thickness(0) };
            TextInputOptions.SetContentType(card.AddrInput, TextInputContentType.Url);
            card.AddrInput.FontSize = 14;
            targets[i].Card = card;
            UpdateCard(targets[i], targets[i].Samples.Count > 0 ? targets[i].Samples[^1] : null);
            cards.Children.Add(card);
        }

        var hint = Skin.Paragraph(L.P(
            "Gemessen wird, solange NetMonitor geöffnet ist – der Bildschirm bleibt währenddessen an. Die Adresse des Spielservers " +
            "findest du z. B. in den Netzwerk-Infos des Spiels; die automatische Erkennung gibt es nur in der PC-Version.",
            "Measuring runs while NetMonitor is open – the screen stays on meanwhile. You can find the game server address e.g. in the " +
            "game's network info; automatic detection is only available in the desktop version."), 12, Skin.Faint);
        hint.Margin = new Thickness(4, 12, 4, 0);

        var root = new StackPanel
        {
            Children = { header, actions, settings, cards, BuildChart(), hint }
        };
        Content = PageFrame.Scroll(root);
        UpdateButtons();
        dirty = true;
    }

    Control BuildChart()
    {
        var inner = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,300"), ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        inner.Children.Add(Mobile.Title(L.P("Ping-Verlauf", "Ping history")));
        selWindow = Mobile.Select(L.En ? new[] { "5 min", "15 min", "1 hour", "6 hours", "All" }
                                       : new[] { "5 Min.", "15 Min.", "1 Stunde", "6 Stunden", "Alles" }, windowIdx, 128);
        selWindow.SelectionChanged += (_, _) => { windowIdx = Math.Max(0, selWindow.SelectedIndex); dirty = true; };
        Grid.SetColumn(selWindow, 1);
        inner.Children.Add(selWindow);
        var sub = Skin.Paragraph(L.P("Rote Markierungen = verlorene Pakete · Legende antippen zum Ein-/Ausblenden",
                                     "Red marks = lost packets · tap the legend to show/hide a line"), 11.5, Skin.Faint);
        sub.Margin = new Thickness(0, 4, 0, 0);
        Grid.SetRow(sub, 1);
        Grid.SetColumnSpan(sub, 2);
        inner.Children.Add(sub);
        chart = new TimeChart
        {
            Margin = new Thickness(0, 8, 0, 0), IntervalTicks = IntervalMs * TimeSpan.TicksPerMillisecond,
            EmptyText = L.P("Noch keine Messdaten – oben auf „Start“ tippen", "No data yet – tap “Start” above")
        };
        foreach (var t in targets) chart.Series.Add(t.Series);
        Grid.SetRow(chart, 2);
        Grid.SetColumnSpan(chart, 2);
        inner.Children.Add(chart);
        chartSurface = new Surface { Child = inner, Margin = new Thickness(0, 12, 0, 0), Padding = new Thickness(14, 12, 12, 10) };
        return chartSurface;
    }

    int IntervalMs => Intervals[intervalIdx];
    int TimeoutMs => Timeouts[timeoutIdx];

    static int Setting(Dictionary<string, string> d, string key, int fallback) =>
        d.TryGetValue(key, out var v) && int.TryParse(v, out int n) ? n : fallback;

    static int IndexOf(int[] values, int value, int fallback)
    {
        int i = Array.IndexOf(values, value);
        return i >= 0 ? i : fallback;
    }

    // ---------- Sprache ----------

    void SwitchLanguage(bool en)
    {
        if (en == L.En) return;
        if (Shell.Instance.SpeedtestRunning)
        {
            _ = Dlg.Show(L.P("Bitte warte, bis der Speedtest fertig ist.", "Please wait until the speed test has finished."));
            BuildUi();
            return;
        }
        var addrs = targets.Select(t => t.Card.AddrInput.Text ?? "").ToArray();
        var names = targets.Select(t => t.Card.NameInput?.Text).ToArray();
        L.Set(en);
        for (int i = 0; i < targets.Count; i++)
            if (i < CustomIndex || IsDefaultName(i, targets[i].Name)) targets[i].Rename(DefaultName(i));
        BuildUi();
        for (int i = 0; i < targets.Count; i++)
        {
            targets[i].Card.AddrInput.Text = addrs[i];
            if (names[i] != null) targets[i].Card.NameInput.Text = IsDefaultName(i, names[i]) ? DefaultName(i) : names[i];
        }
        SaveSettings();
        bandsDirty = true;
        Shell.Instance.Rebuild();
    }

    // ---------- Einstellungen ----------

    void LoadSettings(Dictionary<string, string> d)
    {
        for (int i = 0; i < targets.Count; i++)
        {
            if (d.TryGetValue("t" + i + ".addr", out var v)) targets[i].Address = v.Trim();
            if (i >= CustomIndex && d.TryGetValue("t" + i + ".name", out v) && v.Trim().Length > 0)
                targets[i].Rename(IsDefaultName(i, v.Trim()) ? DefaultName(i) : v.Trim());
        }
        intervalIdx = IndexOf(Intervals, Setting(d, "interval", 1000), 1);
        timeoutIdx = IndexOf(Timeouts, Setting(d, "timeout", 1000), 1);
        windowIdx = Math.Clamp(Setting(d, "window", 1), 0, 4);
    }

    void SaveSettings()
    {
        var d = Storage.LoadSettings();
        d["lang"] = L.Code;
        for (int i = 0; i < targets.Count; i++)
        {
            d["t" + i + ".addr"] = (targets[i].Card.AddrInput.Text ?? "").Trim();
            if (i >= CustomIndex) d["t" + i + ".name"] = (targets[i].Card.NameInput.Text ?? "").Trim();
        }
        d["interval"] = IntervalMs.ToString();
        d["timeout"] = TimeoutMs.ToString();
        d["window"] = windowIdx.ToString();
        Storage.SaveSettings(d);
    }

    // Router-Adresse über Android ermitteln, falls keine gespeichert ist (z. B. erster Start oder Netzwechsel).
    async void RefreshRouter()
    {
        var router = targets[RouterIndex];
        if (!string.IsNullOrEmpty(router.Address)) return;
        string gw = null;
        try { gw = await Task.Run(Mobile.Platform.Gateway); } catch { }
        if (string.IsNullOrEmpty(gw) || running || !string.IsNullOrEmpty(router.Card.AddrInput.Text)) return;
        router.Address = gw;
        router.Card.AddrInput.Text = gw;
        UpdateCard(router, null);
    }

    string[] Names() => targets.Select(t => t.Name).ToArray();
    string[] Addresses() => targets.Select(t => t.Address).ToArray();

    // ---------- Messung ----------

    public bool Running => running;

    // Für Vorschau/Screenshots
    public void Start() => StartScan();
    public void Stop() => StopScan();

    async void StartScan()
    {
        if (running) return;
        if (!targets.Any(t => (t.Card.AddrInput.Text ?? "").Trim().Length > 0))
        {
            await Dlg.Show(L.P("Bitte mindestens eine Adresse eintragen.", "Please enter at least one address."), MsgKind.Warning);
            return;
        }
        for (int i = CustomIndex; i < targets.Count; i++)
        {
            var custom = targets[i];
            string customName = (custom.Card.NameInput.Text ?? "").Trim();
            if (customName.Length == 0) custom.Card.NameInput.Text = customName = DefaultName(i);
            custom.Rename(customName);
        }
        foreach (var t in targets)
        {
            string addr = (t.Card.AddrInput.Text ?? "").Trim();
            if (addr != t.Address) { t.Address = addr; t.Reset(); }
            UpdateCard(t, null);
        }
        SaveSettings();
        string recorderError = null;
        try
        {
            recorder = new SessionRecorder(Names(), Addresses(), IntervalMs, TimeoutMs);
            autosave.Start();
        }
        catch (Exception ex)
        {
            recorder = null;
            recorderError = ex.Message;
        }
        running = true;
        session++;
        runStart = DateTime.Now;
        if (firstStart == DateTime.MinValue) firstStart = runStart;
        timer.Interval = TimeSpan.FromMilliseconds(IntervalMs);
        chart.IntervalTicks = IntervalMs * TimeSpan.TicksPerMillisecond;
        timer.Start();
        Mobile.Platform.KeepScreenOn(true);
        PingAll();
        UpdateButtons();
        if (recorderError != null)
            await Dlg.Show(L.P("Verlauf kann nicht gespeichert werden:\n", "History cannot be saved:\n") + recorderError +
                L.P("\n\nDie Messung läuft trotzdem.", "\n\nMeasuring continues anyway."), MsgKind.Warning);
    }

    void StopScan()
    {
        if (!running) return;
        running = false;
        timer.Stop();
        autosave.Stop();
        Mobile.Platform.KeepScreenOn(false);
        accumulated += DateTime.Now - runStart;
        if (recorder != null)
        {
            try { recorder.Finish(); } catch { }
            recorder = null;
        }
        UpdateButtons();
    }

    void SaveProgress()
    {
        try { recorder?.Flush(true); } catch { }
    }

    // Beim Wechsel in den Hintergrund: alles sichern, Messung läuft weiter, solange Android die App lässt.
    public void SaveAll()
    {
        SaveProgress();
        try { SaveSettings(); } catch { }
    }

    // Speichert den aktuellen Stand und liefert die Id der laufenden Sitzung (oder null).
    public string FlushCurrent()
    {
        SaveProgress();
        return recorder?.Id;
    }

    void ResetAll()
    {
        foreach (var t in targets) { t.Reset(); UpdateCard(t, null); }
        accumulated = TimeSpan.Zero;
        runStart = DateTime.Now;
        firstStart = running ? runStart : DateTime.MinValue;
        liveIncidents = 0;
        lastLoss = DateTime.MinValue;
        dirty = true;
        UpdateButtons();
    }

    void PingAll()
    {
        foreach (var t in targets)
            if (t.Active && !t.Busy) PingOne(t, session);
    }

    async void PingOne(Target t, int mySession)
    {
        t.Busy = true;
        var s = new Sample { Time = DateTime.Now, Rtt = -1 };
        try
        {
            using var p = new Ping();
            var r = await p.SendPingAsync(t.Address, TimeSpan.FromMilliseconds(TimeoutMs), null, new PingOptions(64, true));
            s.Ok = r.Status == IPStatus.Success;
            if (s.Ok) s.Rtt = r.RoundtripTime;
            s.Status = s.Ok ? "OK" : TranslateStatus(r.Status);
        }
        catch (Exception ex)
        {
            Exception inner = ex;
            while (inner.InnerException != null) inner = inner.InnerException;
            s.Status = (inner as SocketException)?.SocketErrorCode switch
            {
                SocketError.HostNotFound or SocketError.NoData or SocketError.TryAgain => L.P("Name nicht auflösbar", "Name not resolvable"),
                SocketError.NetworkUnreachable => L.P("Keine Route", "No route") + " (" + (t.Address.Contains(':') ? "IPv6" : "IPv4") + ")",
                SocketError.HostUnreachable => L.P("Host nicht erreichbar", "Host unreachable"),
                _ => L.P("Fehler: ", "Error: ") + inner.Message
            };
        }
        finally { t.Busy = false; }
        if (!running || mySession != session) return;
        t.Add(s);
        recorder?.Add(targets.IndexOf(t), s);
        if (!s.Ok && !t.Unreachable && !SpeedState.Disturbs(s.Time))
        {
            var gap = TimeSpan.FromMilliseconds(Math.Max(3 * IntervalMs, 5000));
            if (s.Time - lastLoss > gap) { liveIncidents++; lastIncident = s.Time; }
            lastLoss = s.Time;
        }
        UpdateCard(t, s);
        dirty = true;
    }

    static string TranslateStatus(IPStatus status) => status switch
    {
        IPStatus.TimedOut => "Timeout",
        IPStatus.DestinationHostUnreachable => L.P("Host nicht erreichbar", "Host unreachable"),
        IPStatus.DestinationNetworkUnreachable => L.P("Netz nicht erreichbar", "Network unreachable"),
        IPStatus.TtlExpired => L.P("TTL abgelaufen", "TTL expired"),
        _ => status.ToString()
    };

    // ---------- Anzeige ----------

    void UpdateCard(Target t, Sample s)
    {
        var c = t.Card;
        var st = t.Total;
        if (s == null)
        {
            c.BigText = "–"; c.BigUnit = "ms"; c.BigColor = Skin.Muted;
            c.StatusText = t.Active || (c.AddrInput.Text ?? "").Trim().Length > 0 ? L.P("Bereit", "Ready") : L.P("Inaktiv", "Inactive");
            c.StatusColor = Skin.Muted;
        }
        else if (s.Ok)
        {
            c.BigText = s.Rtt < 1 ? "<1" : s.Rtt.ToString(); c.BigUnit = "ms";
            c.BigColor = Skin.Latency(s.Rtt);
            c.StatusText = "Online"; c.StatusColor = Skin.Good;
        }
        else
        {
            c.BigText = L.P("Verlust", "Lost"); c.BigUnit = ""; c.BigColor = Skin.Bad;
            c.StatusText = s.Status.Length > 14 ? L.P("Fehler", "Error") : s.Status; c.StatusColor = Skin.Bad;
        }
        c.Availability = st.Sent > 0 ? 100 - st.LossPct : -1;
        c.StatValues[0] = st.HasPing ? st.Avg.ToString("0.0") + " ms" : "–";
        c.StatValues[1] = st.HasPing ? st.Min + " / " + st.Max : "–";
        c.StatValues[2] = st.JitterCount > 0 ? st.Jitter.ToString("0.0") + " ms" : "–";
        c.StatValues[3] = st.Sent > 0 ? st.LossPct.ToString("0.00") + " %" : "–";
        c.StatColors[3] = Skin.Loss(st.LossPct, st.Sent);
        c.StatValues[4] = st.Sent > 0 ? t.Loss60.ToString("0.0") + " %" : "–";
        c.StatColors[4] = Skin.Loss(t.Loss60, st.Sent);
        c.StatValues[5] = st.Sent + " / " + st.Lost;
        c.StatColors[5] = st.Lost > 0 ? Skin.Bad : Skin.Text;
        ToolTip.SetTip(c.AddrInput, s != null && !s.Ok ? s.Status : null);
        c.InvalidateVisual();
    }

    void UpdateChartRange()
    {
        long now = DateTime.Now.Ticks;
        chart.MaxT = running ? now : LastPointTime(now);
        chart.MinT = windowIdx switch
        {
            0 => chart.MaxT - TimeSpan.FromMinutes(5).Ticks,
            1 => chart.MaxT - TimeSpan.FromMinutes(15).Ticks,
            2 => chart.MaxT - TimeSpan.FromHours(1).Ticks,
            3 => chart.MaxT - TimeSpan.FromHours(6).Ticks,
            _ => Math.Min(targets.Where(t => t.Series.Points.Count > 0).Select(t => t.Series.Points[0].T).DefaultIfEmpty(chart.MaxT).Min(),
                          chart.MaxT - TimeSpan.FromMinutes(1).Ticks)
        };
    }

    long LastPointTime(long fallback)
    {
        long last = targets.Where(t => t.Series.Points.Count > 0).Select(t => t.Series.Points[^1].T).DefaultIfEmpty(0).Max();
        return last > 0 ? last + TimeSpan.TicksPerSecond : fallback;
    }

    void UpdateButtons()
    {
        btnToggle.Text = running ? L.P("Messung stoppen", "Stop measuring") : L.P("Messung starten", "Start measuring");
        btnToggle.Glyph = running ? Glyph.Stop : Glyph.Play;
        btnToggle.Color = running ? Skin.Bad : Skin.Good;
        btnToggle.InvalidateVisual();
        selInterval.IsEnabled = !running;
        selTimeout.IsEnabled = !running;
        foreach (var t in targets)
        {
            t.Card.AddrInput.IsReadOnly = running;
            if (t.Card.NameInput != null) t.Card.NameInput.IsReadOnly = running;
        }
        UpdateHeader();
    }

    TimeSpan TotalRuntime() => accumulated + (running ? DateTime.Now - runStart : TimeSpan.Zero);

    void UpdateHeader()
    {
        header.Running = running;
        header.Runtime = TotalRuntime();
        header.Incidents = liveIncidents;
        header.LastIncident = lastIncident;
        header.InvalidateVisual();
    }

    async void RefreshConnection()
    {
        ConnInfo c;
        try { c = await Task.Run(Mobile.Platform.Connection); } catch { return; }
        connection = c;
        header.Conn = c;
        header.InvalidateVisual();
    }

    void UpdateBands() => chart.Bands = SpeedStore.Windows().Select(w => (w.Start.Ticks, w.End.Ticks)).ToList();

    // ---------- Export ----------

    async void Export()
    {
        if (!targets.Any(t => t.Total.Sent > 0))
        {
            await Dlg.Show(L.P("Noch keine Messdaten vorhanden.", "No measurement data yet."));
            return;
        }
        await MobileExport.Run("netmonitor_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".csv", chartSurface, WriteCsv);
    }

    void WriteCsv(string path)
    {
        var meta = new List<string>
        {
            L.P("Erster Start;", "First start;") + (firstStart == DateTime.MinValue ? "" : firstStart.ToString("yyyy-MM-dd HH:mm:ss")),
            L.P("Laufzeit;", "Runtime;") + Skin.Duration(TotalRuntime()),
            L.P("Intervall ms;", "Interval ms;") + IntervalMs + ";Timeout ms;" + TimeoutMs
        };
        CsvExport.Write(path, meta, Names(), Addresses(), targets.Select(t => t.Total).ToArray(), targets.Select(t => t.Samples).ToArray());
    }
}
