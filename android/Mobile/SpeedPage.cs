// NetMonitor (Android) – Speedtest: Cloudflare (eingebaut) und offizielle Messstellen.
// Speedtest.net läuft am PC über die Ookla CLI; Android erlaubt keine heruntergeladenen Programme – daher hier nur ein Verweis auf die App.
using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace NetMonitor;

class SpeedPage : ContentControl
{
    const string OoklaApp = "https://play.google.com/store/apps/details?id=org.zwanoo.android.speedtest";

    readonly DispatcherTimer connTimer = new() { Interval = TimeSpan.FromSeconds(10) };
    ConnInfo conn;
    string countryCode;
    int provider;
    double tariffDown, tariffUp;
    CancellationTokenSource cts;
    readonly List<SpeedResult> results;
    bool disposed, mobileAccepted;

    Banner connBanner;
    Segmented providerSelect;
    Control testPanel, officialPanel;
    Gauge gDown, gUp;
    KpiTile kPing, kLoaded, kJitter, kServer;
    PillButton btnStart;
    ProgressLine progress;
    TextBlock status, providerInfo, tariffDownText, tariffUpText, tariffHint;
    TextBlock officialTitle, officialBadge, officialText;
    Border officialBadgeBox;
    WrapPanel officialButtons;
    Control officialEntry;
    TextBox inTariffDown, inTariffUp, inManDown, inManUp, inManPing;
    SpeedHistory history;
    Table grid;
    PillButton btnDelete;

    public SpeedPage()
    {
        var d = Storage.LoadSettings();
        if (d.TryGetValue("speed.provider", out var v)) int.TryParse(v, out provider);
        provider = provider == 2 ? 1 : 0; // Desktop: 0 Cloudflare, 1 Speedtest.net, 2 offiziell – hier: 0 Cloudflare, 1 offiziell
        if (d.TryGetValue("tariff.down", out v)) double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out tariffDown);
        if (d.TryGetValue("tariff.up", out v)) double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out tariffUp);
        countryCode = d.TryGetValue("speed.country", out v) ? OfficialTest.ForCode(v).Code : OfficialTest.DefaultCode();
        results = SpeedStore.Load();

        Build();
        ShowProvider();
        UpdateTariff();
        FillResults();
        UpdateConnBanner();
        connTimer.Tick += (_, _) => RefreshConnection();
    }

    public bool Running => cts != null;

    // Seite wird angezeigt: Verbindungsart aktuell halten.
    public void Activate()
    {
        RefreshConnection();
        connTimer.Start();
    }

    public void Dispose()
    {
        disposed = true;
        connTimer.Stop();
        cts?.Cancel();
    }

    async void RefreshConnection()
    {
        if (disposed) return;
        if (Shell.Instance?.Page != 2) { connTimer.Stop(); return; }
        ConnInfo c;
        try { c = await Task.Run(Mobile.Platform.Connection); } catch { return; }
        if (disposed) return;
        conn = c;
        UpdateConnBanner();
    }

    string ConnKind() => conn?.Kind ?? "?";

    void UpdateConnBanner()
    {
        if (connBanner == null) return;
        if (conn == null) { connBanner.Set(Glyph.Globe, Skin.Muted, L.P("Ermittle Verbindungsart …", "Detecting connection type …")); return; }
        switch (conn.Kind)
        {
            case "WLAN":
                string details = ((conn.Signal >= 0 ? "Signal " + conn.Signal + " %" : "") + (conn.Band.Length > 0 ? ", " + conn.Band : "")).TrimStart(',', ' ');
                connBanner.Set(Glyph.Wifi, Skin.Warn, L.P(
                    "WLAN" + (details.Length > 0 ? " (" + details + ")" : "") + ": gemessen wird inklusive Funkstrecke. Für Werte nahe am Tarif nah am Router messen – " +
                    "rechtsverbindlich ist nur eine Messung per LAN-Kabel am Computer.",
                    "Wi-Fi" + (details.Length > 0 ? " (" + details + ")" : "") + ": the wireless link is part of the measurement. Measure close to the router for results " +
                    "near your plan – only a measurement via LAN cable on a computer is legally binding."));
                break;
            case "LAN":
                connBanner.Set(Glyph.Lan, Skin.Good, L.P("Per LAN-Adapter verbunden – gut geeignet für aussagekräftige Messungen.",
                                                         "Connected via LAN adapter – well suited for meaningful measurements."));
                break;
            case "MOBILE":
                connBanner.Set(Glyph.Globe, Skin.Warn, L.P(
                    "Mobilfunk: gemessen wird dein Mobilfunknetz, nicht dein Festnetzanschluss. Ein Test verbraucht je nach Geschwindigkeit viel Datenvolumen.",
                    "Mobile data: this measures your mobile network, not your fixed-line connection. A test can use a lot of data depending on the speed."));
                break;
            case "VPN":
                connBanner.Set(Glyph.Globe, Skin.Warn, L.P("Verbindung über VPN – gemessen wird die VPN-Strecke. Für Messungen deines Anschlusses das VPN trennen.",
                                                           "Connected through a VPN – the VPN route is measured. Disconnect the VPN to measure your own connection."));
                break;
            default:
                connBanner.Set(Glyph.Globe, Skin.Muted, L.P("Keine Netzwerkverbindung erkannt.", "No network connection detected."));
                break;
        }
        connBanner.Height = conn.Kind is "LAN" or "?" ? 58 : 86;
    }

    // ---------- Aufbau ----------

    void Build()
    {
        providerInfo = Skin.Paragraph("", 12, Skin.Faint);
        providerSelect = new Segmented("Cloudflare", L.P("Offizielle Messung", "Official test")) { Height = 42, HorizontalAlignment = HorizontalAlignment.Left };
        providerSelect.SelectedIndex = provider;
        providerSelect.Changed += (_, _) =>
        {
            provider = providerSelect.SelectedIndex;
            Storage.SaveSetting("speed.provider", provider == 1 ? "2" : "0");
            ShowProvider();
        };
        connBanner = new Banner { Height = 86 };

        testPanel = BuildTestPanel();
        officialPanel = BuildOfficialPanel();

        var root = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                Mobile.Column(2, Mobile.Title("Speedtest", 22), providerInfo),
                providerSelect,
                connBanner,
                new Surface { Child = new Panel { Children = { testPanel, officialPanel } }, Padding = new Thickness(14) },
                BuildTariffPanel(),
                BuildResultsPanel()
            }
        };
        Content = PageFrame.Scroll(root);
    }

    Control BuildTestPanel()
    {
        // Handy: untereinander, Tablet/Querformat: nebeneinander
        gDown = new Gauge { Title = "Download", Color = Skin.Cyan };
        gUp = new Gauge { Title = "Upload", Color = Skin.Violet };
        var gauges = new TileGrid { TileHeight = 210, Gap = 4, MinTileWidth = 280, MaxColumns = 2 };
        gauges.Children.Add(gDown);
        gauges.Children.Add(gUp);

        kPing = MiniTile("Ping", Skin.Good);
        kLoaded = MiniTile(L.P("Ping unter Last", "Loaded ping"), Skin.Warn);
        kJitter = MiniTile("Jitter", Skin.Cyan);
        kServer = MiniTile("Server", Skin.Accent);
        var kpis = new TileGrid { TileHeight = 80, Gap = 8, MinTileWidth = 140, MaxColumns = 4 };
        foreach (var k in new[] { kPing, kLoaded, kJitter, kServer }) kpis.Children.Add(k);

        progress = new ProgressLine { Margin = new Thickness(0, 4, 0, 0) };
        status = Skin.Paragraph("", 12.5, Skin.Faint);
        btnStart = Mobile.Button(L.P("Test starten", "Start test"), Skin.Good, false, Glyph.Play);
        btnStart.HorizontalAlignment = HorizontalAlignment.Stretch;
        btnStart.Click += (_, _) => { if (cts != null) cts.Cancel(); else StartTest(); };
        var btnOokla = Mobile.Button(L.P("Speedtest.net-App öffnen", "Open Speedtest.net app"), Skin.Cyan, true, Glyph.Bolt);
        btnOokla.Click += (_, _) => Mobile.Open(OoklaApp);
        var ooklaHint = Skin.Paragraph(L.P(
            "Speedtest.net ist in der Android-Version nicht eingebaut (Android erlaubt keine nachgeladenen Programme). Ergebnisse aus der App " +
            "kannst du unter „Offizielle Messung“ → „Ergebnis eintragen“ zum Vergleich speichern.",
            "Speedtest.net is not built into the Android version (Android does not allow downloaded programs). You can save results from the app " +
            "for comparison under “Official test” → “Enter result”."), 11.5, Skin.Faint);
        return Mobile.Column(10, gauges, kpis, progress, status, btnStart, btnOokla, ooklaHint);
    }

    static KpiTile MiniTile(string title, Color tint) => new() { Title = title, Tint = tint, Fill = Skin.Surface2, Compact = true, Radius = 12 };

    OfficialTest Official => OfficialTest.ForCode(countryCode);

    Control BuildOfficialPanel()
    {
        officialTitle = Mobile.Title("", 18);
        officialTitle.TextWrapping = TextWrapping.Wrap;
        var country = Skin.Combo(220);
        country.Height = 40;
        foreach (var t in OfficialTest.All) country.Items.Add(t);
        country.SelectedIndex = OfficialTest.All.IndexOf(Official);
        country.SelectionChanged += (_, _) =>
        {
            if (country.SelectedItem is not OfficialTest t) return;
            countryCode = t.Code;
            Storage.SaveSetting("speed.country", countryCode);
            FillOfficial();
            ShowProvider();
        };
        officialBadge = Skin.Label("", 11.5, Skin.Good, FontWeight.Bold);
        officialBadgeBox = new Border { Child = officialBadge, CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 3), HorizontalAlignment = HorizontalAlignment.Left };
        officialText = Skin.Paragraph("", 13.5, Skin.Muted);
        officialButtons = Mobile.Wrap(8);

        inManDown = SmallInput();
        inManUp = SmallInput();
        inManPing = SmallInput();
        var btnSave = Mobile.Button(L.P("Speichern", "Save"), Skin.Good, false, Glyph.Check);
        btnSave.VerticalAlignment = VerticalAlignment.Bottom;
        btnSave.Click += (_, _) => SaveManual();
        officialEntry = Mobile.Column(8,
            Skin.Paragraph(L.P("Ergebnis eintragen (zum Vergleich mit den anderen Messungen)", "Enter result (to compare with the other measurements)"), 12.5, Skin.Muted),
            Mobile.Wrap(8, Mobile.Labeled("Download (Mbit/s)", inManDown), Mobile.Labeled("Upload (Mbit/s)", inManUp), Mobile.Labeled("Ping (ms)", inManPing), btnSave));
        var p = Mobile.Column(12, Mobile.Labeled(L.P("Land", "Country"), country), officialTitle, officialBadgeBox, officialText, officialButtons, officialEntry);
        FillOfficial();
        return p;
    }

    void FillOfficial()
    {
        var t = Official;
        officialTitle.Text = t.Web.Length == 0 ? L.P("Keine offizielle Messung", "No official measurement") : t.Title + "  ·  " + t.Regulator;
        officialBadge.Text = t.Level == 0 ? L.P("RECHTSVERBINDLICH (AM COMPUTER)", "LEGALLY BINDING (ON A COMPUTER)")
                           : t.Level == 1 ? L.P("OFFIZIELLER TEST DER BEHÖRDE", "OFFICIAL REGULATOR TEST")
                           : L.P("CLOUDFLARE VERWENDEN", "USE CLOUDFLARE");
        officialEntry.IsVisible = true;
        var c = t.Level == 0 ? Skin.Good : t.Level == 1 ? Skin.Cyan : Skin.Warn;
        officialBadge.Foreground = Skin.B(c);
        officialBadgeBox.Background = Skin.B(Skin.Mix(Skin.Surface, c, 0.18));
        officialText.Text = t.Text + (t.Level < 2
            ? L.P("\n\nDie Messung läuft im Browser bzw. in der App der Behörde – NetMonitor öffnet sie für dich. Am Handy misst du immer inklusive WLAN " +
                  "oder Mobilfunk; für Ansprüche gegenüber deinem Anbieter zählt nur die Messung per LAN-Kabel am Computer.",
                  "\n\nThe measurement runs in the regulator's website or app – NetMonitor opens it for you. On a phone the Wi-Fi or mobile link is always " +
                  "part of the result; for claims against your provider only a measurement via LAN cable on a computer counts.")
            : "");

        officialButtons.Children.Clear();
        if (t.Web.Length == 0)
        {
            var btnCf = Mobile.Button(L.P("Cloudflare-Test", "Cloudflare test"), Skin.Accent, false, Glyph.Bolt);
            btnCf.Click += (_, _) => providerSelect.SelectedIndex = 0;
            officialButtons.Children.Add(btnCf);
            return;
        }
        var btnWeb = Mobile.Button(L.P("Messung öffnen", "Open test"), Skin.Accent, false, Glyph.Globe);
        btnWeb.Click += (_, _) => Mobile.Open(t.Web);
        officialButtons.Children.Add(btnWeb);
        if (t.Code == "DE")
        {
            var btnDesktop = Mobile.Button(L.P("Infos zur Desktop-App", "About the desktop app"), Skin.Muted, true, Glyph.Download);
            btnDesktop.Click += (_, _) => Mobile.Open("https://breitbandmessung.de/desktop-app");
            officialButtons.Children.Add(btnDesktop);
        }
    }

    static TextBox SmallInput()
    {
        var b = Mobile.Input("", "");
        b.Width = 130;
        TextInputOptions.SetContentType(b, TextInputContentType.Number);
        return b;
    }

    Control BuildTariffPanel()
    {
        inTariffDown = SmallInput();
        inTariffUp = SmallInput();
        if (tariffDown > 0) inTariffDown.Text = tariffDown.ToString("0.##");
        if (tariffUp > 0) inTariffUp.Text = tariffUp.ToString("0.##");
        inTariffDown.TextChanged += (_, _) => ReadTariff();
        inTariffUp.TextChanged += (_, _) => ReadTariff();
        tariffDownText = Skin.Label("", 14, Skin.Text, FontWeight.Bold);
        tariffUpText = Skin.Label("", 14, Skin.Text, FontWeight.Bold);
        tariffHint = Skin.Paragraph("", 12.5, Skin.Muted);
        var p = Mobile.Column(8,
            Mobile.Title(L.P("Gebuchter Tarif", "Your internet plan")),
            Skin.Paragraph(L.P("Maximalgeschwindigkeit laut Vertrag", "Maximum speed according to your contract"), 12, Skin.Faint),
            Mobile.Wrap(8, Mobile.Labeled("Download (Mbit/s)", inTariffDown), Mobile.Labeled("Upload (Mbit/s)", inTariffUp)),
            tariffDownText, tariffUpText, tariffHint);
        return new Surface { Child = p, Padding = new Thickness(16, 14, 16, 14) };
    }

    Control BuildResultsPanel()
    {
        history = new SpeedHistory { Height = 210 };
        grid = new Table
        {
            Columns = L.En ? new[] { "Date", "Down", "Up", "Ping", "% plan" } : new[] { "Datum", "Down", "Up", "Ping", "% Tarif" },
            Weights = new double[] { 110, 60, 60, 55, 60 },
            HeaderColors = new[] { Skin.Muted, Skin.Cyan, Skin.Violet, Skin.Muted, Skin.Muted },
            MultiSelect = true, RowHeight = 44, HeaderHeight = 38,
            EmptyText = L.P("Noch keine Messungen", "No measurements yet")
        };
        grid.SelectionChanged += (_, _) => btnDelete.IsEnabled = grid.Selected.Count > 0;
        var btnExport = Mobile.Button("Export", Skin.Accent, false, Glyph.Download);
        btnDelete = Mobile.Button(L.P("Auswahl löschen", "Delete selected"), Skin.Bad, true, Glyph.Delete);
        btnDelete.IsEnabled = false;
        btnExport.Click += (_, _) => ExportResults();
        btnDelete.Click += (_, _) => DeleteSelected();
        var p = Mobile.Column(10,
            Mobile.Title(L.P("Bisherige Speedtests", "Previous speed tests")),
            history,
            Skin.Paragraph(L.P("Zeilen antippen zum Auswählen. ⚠ = Leitung nicht ausgelastet, zählt nicht für die Tarifbewertung.",
                               "Tap rows to select them. ⚠ = connection not saturated, excluded from the plan evaluation."), 11.5, Skin.Faint),
            grid,
            Mobile.Wrap(8, btnDelete, btnExport));
        return new Surface { Child = p, Padding = new Thickness(14, 14, 14, 14) };
    }

    // ---------- Tarif ----------

    static double ParseNumber(string s)
    {
        s = (s ?? "").Trim().Replace(',', '.');
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v > 0 ? v : 0;
    }

    void ReadTariff()
    {
        if (tariffHint == null) return;
        tariffDown = ParseNumber(inTariffDown.Text);
        tariffUp = ParseNumber(inTariffUp.Text);
        var d = Storage.LoadSettings();
        d["tariff.down"] = tariffDown.ToString(CultureInfo.InvariantCulture);
        d["tariff.up"] = tariffUp.ToString(CultureInfo.InvariantCulture);
        Storage.SaveSettings(d);
        UpdateTariff();
        FillResults();
    }

    static Color PctColor(double pct) => pct >= 90 ? Skin.Good : pct >= 70 ? Skin.Warn : Skin.Bad;

    void UpdateTariff()
    {
        gDown.Tariff = tariffDown; gUp.Tariff = tariffUp;
        var last = results.LastOrDefault(r => !double.IsNaN(r.Down) && !r.Suspicious);
        void Show(TextBlock label, Gauge gauge, string name, double measured, double tariff)
        {
            if (tariff <= 0 || double.IsNaN(measured))
            {
                label.Text = name + ": " + (tariff > 0 ? L.P("noch keine Messung", "no measurement yet") : L.P("Tarif eintragen", "enter your plan"));
                label.Foreground = Skin.B(Skin.Muted);
                gauge.Sub = ""; gauge.InvalidateVisual();
                return;
            }
            double pct = 100 * measured / tariff;
            label.Text = name + ": " + SpeedResult.Fmt(measured) + L.P(" von ", " of ") + tariff.ToString("0.##") + " Mbit/s (" + pct.ToString("0") + " %)";
            label.Foreground = Skin.B(PctColor(pct));
            gauge.Sub = pct.ToString("0") + L.P(" % des Tarifs", " % of plan");
            gauge.SubColor = PctColor(pct);
            gauge.InvalidateVisual();
        }
        Show(tariffDownText, gDown, "Download", last?.Down ?? double.NaN, tariffDown);
        Show(tariffUpText, gUp, "Upload", last?.Up ?? double.NaN, tariffUp);

        var recent = tariffDown <= 0 ? new List<SpeedResult>()
            : results.Where(r => !double.IsNaN(r.Down) && !r.Suspicious).Reverse().Take(10).ToList();
        int n = recent.Count, below = recent.Count(r => r.Down < 0.9 * tariffDown);
        tariffHint.Text = tariffDown <= 0
            ? L.P("Trage die Werte aus deinem Vertrag ein, dann zeigt NetMonitor, wie viel davon tatsächlich ankommt.",
                  "Enter the values from your contract and NetMonitor shows how much of it you actually get.")
            : n == 0 ? ""
            : L.P(below + " von " + n + " der letzten Messungen lagen unter 90 % des Tarifs.",
                  below + " of the last " + n + " measurements were below 90 % of your plan.") +
              (below * 2 > n ? L.P("\n\nDas spricht für eine dauerhafte Abweichung – oder für das WLAN. Für Ansprüche gegenüber dem Anbieter zählt nur die offizielle Messung.",
                                   "\n\nThis suggests a persistent shortfall – or Wi-Fi limits. For claims against your ISP only the official measurement counts.") : "");
        tariffHint.Foreground = Skin.B(n > 0 && below * 2 > n ? Skin.Warn : Skin.Muted);
        history.TariffDown = tariffDown; history.TariffUp = tariffUp;
        history.InvalidateVisual();
    }

    void ShowProvider()
    {
        testPanel.IsVisible = provider == 0;
        officialPanel.IsVisible = provider == 1;
        providerInfo.Text = provider == 0
            ? L.P("speed.cloudflare.com · 6 parallele Verbindungen · je 8 s Download und Upload · misst auch die Latenz unter Last",
                  "speed.cloudflare.com · 6 parallel connections · 8 s download and upload each · also measures latency under load")
            : Official.Web.Length == 0 ? L.P("Offizielle Messstellen: Deutschland, Österreich, Schweiz, Luxemburg", "Official tests: Germany, Austria, Switzerland, Luxembourg")
            : L.P("Offizielle Messstelle für ", "Official measurement for ") + Official.Name + " · " + Official.Regulator;
        if (cts == null)
            SetStatus(Skin.Faint, L.P("Die Messung lastet die Leitung kurz voll aus – währenddessen erkannte Paketverluste werden nicht als Störung gewertet.",
                                      "The test saturates your connection briefly – packet loss during the test is not counted as an incident."));
    }

    void SetStatus(Color c, string text)
    {
        status.Foreground = Skin.B(c);
        status.Text = text;
    }

    // ---------- Messung ----------

    async void StartTest()
    {
        if (ConnKind() == "MOBILE" && !mobileAccepted)
        {
            if (!await Dlg.Ask(L.P(
                    "Du bist über Mobilfunk verbunden. Ein Speedtest überträgt je nach Geschwindigkeit 100 MB bis über 1 GB und geht von deinem Datenvolumen ab.\n\nTrotzdem messen?",
                    "You are on mobile data. Depending on the speed, a test transfers 100 MB to more than 1 GB and counts against your data allowance.\n\nMeasure anyway?"),
                    L.P("Messen", "Measure"), L.P("Abbrechen", "Cancel"), MsgKind.Warning, "Speedtest"))
                return;
            mobileAccepted = true;
        }

        cts = new CancellationTokenSource();
        providerSelect.IsEnabled = false;
        btnStart.Text = L.P("Abbrechen", "Cancel"); btnStart.Glyph = Glyph.Stop; btnStart.Color = Skin.Bad;
        gDown.Value = double.NaN; gUp.Value = double.NaN;
        gDown.Sub = gUp.Sub = "";
        foreach (var k in new[] { kPing, kLoaded, kJitter, kServer }) { k.Value = "–"; k.Sub = ""; k.InvalidateVisual(); }
        progress.Value = 0; progress.InvalidateVisual();
        SetStatus(Skin.Muted, "");
        Mobile.Platform.KeepScreenOn(true);
        SpeedState.Begin();
        SpeedProgress report = (phase, value, fraction, server) => Dispatcher.UIThread.Post(() =>
        {
            if (disposed) return;
            progress.Value = 100 * fraction; progress.InvalidateVisual();
            if (!string.IsNullOrEmpty(server)) { kServer.Value = server; kServer.InvalidateVisual(); }
            if (phase == 0) { status.Text = L.P("Messe Latenz …", "Measuring latency …"); if (!double.IsNaN(value)) { kPing.Value = SpeedResult.FmtMs(value); kPing.InvalidateVisual(); } }
            if (phase == 1) { status.Text = L.P("Messe Download …", "Measuring download …"); gDown.Value = value; }
            if (phase == 2) { status.Text = L.P("Messe Upload …", "Measuring upload …"); gUp.Value = value; }
        });
        bool askRetry = false;
        var token = cts.Token;
        try
        {
            SpeedResult r = await Task.Run(() => CloudflareTest.Run(token, report));
            r.Suspicious = IsSuspicious(r);
            r.Conn = ConnKind();
            askRetry = r.Suspicious;
            SpeedStore.Append(r);
            results.Add(r);
            ShowResult(r);
            SetStatus(Skin.Good, L.P("✓ Fertig", "✓ Done") + " · " + r.Server +
                (r.Bytes > 0 ? L.P(" · Datenverbrauch ", " · data used ") + (r.Bytes / 1e6).ToString("0") + " MB" : ""));
            if (r.Suspicious)
                SetStatus(Skin.Warn, L.P("⚠ Leitung wurde nicht ausgelastet – Ergebnis vermutlich zu niedrig", "⚠ Connection was not saturated – result is probably too low"));
            FillResults();
        }
        catch (Exception ex)
        {
            if (!disposed)
            {
                SetStatus(token.IsCancellationRequested ? Skin.Muted : Skin.Bad,
                    token.IsCancellationRequested ? L.P("Abgebrochen", "Cancelled") : L.P("Fehler: ", "Error: ") + (ex.InnerException ?? ex).Message);
                gDown.Value = double.NaN; gUp.Value = double.NaN;
            }
        }
        finally
        {
            SpeedState.End();
            if (!Shell.Instance.Monitor.Running) Mobile.Platform.KeepScreenOn(false);
            cts.Dispose();
            cts = null;
            providerSelect.IsEnabled = true;
            btnStart.Text = L.P("Test starten", "Start test"); btnStart.Glyph = Glyph.Play; btnStart.Color = Skin.Good;
            progress.Value = 100; progress.InvalidateVisual();
        }
        if (askRetry && !disposed)
        {
            bool again = await Dlg.Ask(L.P(
                "Die Latenz ist während der Messung kaum gestiegen – die Leitung wurde also nicht ausgelastet. Das Ergebnis liegt deutlich unter " +
                "deinem Tarif bzw. deinen bisherigen Messungen und ist vermutlich zu niedrig (z. B. schwaches WLAN, ausgelasteter Server oder parallele Downloads).\n\n" +
                "Das Ergebnis ist markiert und fließt nicht in die Tarifbewertung ein. Test jetzt wiederholen?",
                "Latency barely increased during the test – the connection was not saturated. The result is far below your plan or previous " +
                "measurements and is probably too low (e.g. weak Wi-Fi, a busy server or parallel downloads).\n\n" +
                "The result is flagged and excluded from the plan evaluation. Repeat the test now?"),
                L.P("Wiederholen", "Repeat"), L.P("Nein", "No"), MsgKind.Warning, "Speedtest");
            if (again) StartTest();
        }
    }

    bool IsSuspicious(SpeedResult r)
    {
        if (double.IsNaN(r.Down) || double.IsNaN(r.Ping) || double.IsNaN(r.LoadedPing)) return false;
        if (r.LoadedPing - r.Ping >= 5) return false;
        double reference = tariffDown;
        foreach (var old in results)
            if (!old.Suspicious && !double.IsNaN(old.Down) && (DateTime.Now - old.Time).TotalDays < 30) reference = Math.Max(reference, old.Down);
        return reference > 0 && r.Down < 0.5 * reference;
    }

    void ShowResult(SpeedResult r)
    {
        gDown.Value = r.Down; gUp.Value = r.Up;
        kPing.Value = SpeedResult.FmtMs(r.Ping);
        kLoaded.Value = SpeedResult.FmtMs(r.LoadedPing);
        kLoaded.Sub = !double.IsNaN(r.LoadedPing) && !double.IsNaN(r.Ping)
            ? "+" + Math.Max(0, r.LoadedPing - r.Ping).ToString("0") + L.P(" ms unter Last", " ms under load") : "";
        kLoaded.ValueColor = !double.IsNaN(r.LoadedPing) && r.LoadedPing - r.Ping > 60 ? Skin.Warn : Skin.Text;
        kJitter.Value = SpeedResult.FmtMs(r.Jitter);
        kServer.Value = r.Server;
        foreach (var k in new[] { kPing, kLoaded, kJitter, kServer }) k.InvalidateVisual();
        UpdateTariff();
    }

    async void SaveManual()
    {
        double down = ParseNumber(inManDown.Text), up = ParseNumber(inManUp.Text), ping = ParseNumber(inManPing.Text);
        if (down <= 0 && up <= 0)
        {
            await Dlg.Show(L.P("Bitte mindestens Download oder Upload eintragen.", "Please enter at least download or upload."));
            return;
        }
        var t = Official;
        var r = new SpeedResult
        {
            Time = DateTime.Now, Conn = ConnKind(),
            Provider = t.Web.Length > 0 ? t.Title : L.P("Manuell", "Manual"),
            Server = L.P("manuell eingetragen", "entered manually") + (t.Regulator.Length > 0 ? " · " + t.Regulator : ""),
            Down = down > 0 ? down : double.NaN, Up = up > 0 ? up : double.NaN, Ping = ping > 0 ? ping : double.NaN
        };
        SpeedStore.Append(r);
        results.Add(r);
        inManDown.Text = inManUp.Text = inManPing.Text = "";
        UpdateTariff();
        FillResults();
        await Dlg.Show(L.P("Ergebnis gespeichert.", "Result saved."));
    }

    void FillResults()
    {
        history.Items = results;
        history.InvalidateVisual();
        grid.Rows.Clear();
        for (int i = results.Count - 1; i >= 0 && grid.Rows.Count < 100; i--)
        {
            var r = results[i];
            double pct = tariffDown > 0 && !double.IsNaN(r.Down) ? 100 * r.Down / tariffDown : double.NaN;
            grid.Rows.Add(new TableRow
            {
                Cells = new[]
                {
                    (r.Suspicious ? "⚠ " : "") + r.Time.ToString(L.DateTimeShort), SpeedResult.Fmt(r.Down), SpeedResult.Fmt(r.Up),
                    SpeedResult.FmtMs(r.Ping), double.IsNaN(pct) ? "–" : pct.ToString("0") + " %"
                },
                Colors = new Color?[] { r.Suspicious ? Skin.Warn : null, r.Suspicious ? Skin.Faint : Skin.Cyan, Skin.Violet, null, double.IsNaN(pct) ? null : PctColor(pct) },
                Bold = new[] { false, true, false, false, !double.IsNaN(pct) },
                Tag = r
            });
        }
        grid.Selected.Clear();
        grid.Height = grid.HeaderHeight + Math.Max(2, grid.Rows.Count) * grid.RowHeight + 2;
        grid.Refresh();
        if (btnDelete != null) btnDelete.IsEnabled = false;
    }

    async void DeleteSelected()
    {
        if (grid.Selected.Count == 0) return;
        var chosen = grid.Selected.Select(i => grid.Rows[i].Tag as SpeedResult).ToList();
        if (!await Dlg.Ask(chosen.Count + L.P(" Speedtest(s) löschen?", " speed test(s) – delete?"),
                L.P("Löschen", "Delete"), L.P("Abbrechen", "Cancel"), MsgKind.Warning)) return;
        foreach (var r in chosen) results.Remove(r);
        try { SpeedStore.Save(results); } catch (Exception ex) { await Dlg.Show(ex.Message, MsgKind.Error); }
        UpdateTariff();
        FillResults();
    }

    async void ExportResults()
    {
        if (results.Count == 0) { await Dlg.Show(L.P("Noch keine Messungen vorhanden.", "No measurements yet.")); return; }
        await MobileExport.Run("speedtests_" + DateTime.Now.ToString("yyyy-MM-dd") + ".csv", history, path =>
        {
            var ci = CultureInfo.CurrentCulture;
            var sb = new StringBuilder();
            sb.AppendLine(L.P("Zeit;Anbieter;Server;Download Mbit/s;Upload Mbit/s;Ping ms;Jitter ms;Ping unter Last ms;Paketverlust %;% Tarif Download;Ergebnis-Link;Verbindung;Unplausibel",
                              "Time;Provider;Server;Download Mbit/s;Upload Mbit/s;Ping ms;Jitter ms;Loaded ping ms;Packet loss %;% of plan download;Result link;Connection;Implausible"));
            string F(double v) => double.IsNaN(v) ? "" : v.ToString("0.0", ci);
            foreach (var r in results)
                sb.AppendLine(string.Join(";", r.Time.ToString("yyyy-MM-dd HH:mm:ss"), r.Provider, Storage.Escape(r.Server), F(r.Down), F(r.Up), F(r.Ping), F(r.Jitter),
                    F(r.LoadedPing), F(r.Loss), tariffDown > 0 && !double.IsNaN(r.Down) ? F(100 * r.Down / tariffDown) : "", r.Url,
                    r.ConnText, r.Suspicious ? L.P("ja", "yes") : ""));
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        });
    }
}
