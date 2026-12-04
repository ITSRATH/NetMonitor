// NetMonitor (Android) – Grundgerüst: Seiten mit Navigationsleiste, Unterseiten, Dialoge und Export.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace NetMonitor;

class Shell : Panel
{
    public static Shell Instance;

    readonly Grid layout;
    readonly ContentControl host = new();
    readonly NavBar nav = new();
    readonly Panel overlay = new();
    readonly List<Control> layers = new();     // Unterseiten und Dialoge, oberstes zuletzt
    readonly Dictionary<Control, Action> closers = new();
    TopLevel top;

    public MonitorPage Monitor { get; private set; }
    HistoryPage history;
    SpeedPage speed;
    int page = -1;

    public Shell()
    {
        Instance = this;
        Background = Skin.B(Skin.Bg);
        L.Load();
        layout = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
        layout.Children.Add(host);
        Grid.SetRow(nav, 1);
        layout.Children.Add(nav);
        Children.Add(layout);
        Children.Add(overlay);
        nav.Changed += i => ShowPage(i);
        Monitor = new MonitorPage();
        ShowPage(0);
    }

    public int Page => page;

    public void ShowPage(int i)
    {
        if (i == page) return;
        page = i;
        nav.Selected = i;
        host.Content = i switch
        {
            1 => history ??= new HistoryPage(Monitor.FlushCurrent),
            2 => speed ??= new SpeedPage(),
            _ => Monitor
        };
        if (i == 1) history.Reload();
        if (i == 2) speed.Activate();
    }

    public HistoryPage History => history ??= new HistoryPage(Monitor.FlushCurrent);

    // Nach einem Sprachwechsel alle Seiten neu aufbauen (Messdaten bleiben erhalten).
    public void Rebuild()
    {
        CloseAll();
        history = null;
        speed?.Dispose();
        speed = null;
        nav.InvalidateVisual();
        int p = page;
        page = -1;
        ShowPage(p);
    }

    public bool SpeedtestRunning => speed?.Running == true;

    // ---------- Systemleisten / sichere Bereiche ----------

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        top = TopLevel.GetTopLevel(this);
        // Abstände zu Status- und Navigationsleiste setzt die Shell selbst (Navigationsleiste reicht farblich bis zum Rand).
        if (top != null) { TopLevel.SetAutoSafeAreaPadding(top, false); TopLevel.SetAutoSafeAreaPadding(this, false); }
        if (top?.InsetsManager is { } insets)
        {
            insets.DisplayEdgeToEdgePreference = true;
            insets.SystemBarColor = Skin.Bg;
            ApplySafeArea(insets.SafeAreaPadding);
            insets.SafeAreaChanged += OnSafeArea;
            // Beim Start meldet Avalonia die Abstände einmal in Pixeln (Skalierung noch 1) und korrigiert sie danach
            // ohne erneutes Ereignis – deshalb bei Skalierungs- und Größenänderung neu einlesen.
            top.ScalingChanged += OnTopChanged;
            top.SizeChanged += OnTopChanged;
        }
        if (top != null) top.BackRequested += OnBack;
        if (Application.Current?.TryGetFeature<Avalonia.Controls.ApplicationLifetimes.IActivatableLifetime>() is { } life)
        {
            life.Deactivated += OnDeactivated;
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (top?.InsetsManager is { } insets) insets.SafeAreaChanged -= OnSafeArea;
        if (top != null) { top.ScalingChanged -= OnTopChanged; top.SizeChanged -= OnTopChanged; }
        if (top != null) top.BackRequested -= OnBack;
        if (Application.Current?.TryGetFeature<Avalonia.Controls.ApplicationLifetimes.IActivatableLifetime>() is { } life)
            life.Deactivated -= OnDeactivated;
        Monitor.SaveAll();
        top = null;
        base.OnDetachedFromVisualTree(e);
    }

    void OnSafeArea(object sender, Avalonia.Controls.Platform.SafeAreaChangedArgs e) => ApplySafeArea(e.SafeAreaPadding);

    void OnTopChanged(object sender, EventArgs e)
    {
        if (top?.InsetsManager is { } insets) ApplySafeArea(insets.SafeAreaPadding);
    }

    void ApplySafeArea(Thickness t)
    {
        layout.Margin = new Thickness(t.Left, t.Top, t.Right, 0);
        nav.BottomInset = t.Bottom;
        nav.InvalidateMeasure();
        overlay.Margin = t;
    }

    // App geht in den Hintergrund: Stand sichern (Android kann den Prozess danach jederzeit beenden).
    void OnDeactivated(object sender, Avalonia.Controls.ApplicationLifetimes.ActivatedEventArgs e) => Monitor.SaveAll();

    // Zurück-Taste/-Geste: erst Dialog bzw. Unterseite schließen, dann zum Monitor, dann App verlassen.
    void OnBack(object sender, RoutedEventArgs e) => e.Handled = GoBack();

    public bool GoBack()
    {
        if (layers.Count > 0) { Close(layers[^1]); return true; }
        if (page != 0) { ShowPage(0); return true; }
        return false;
    }

    // ---------- Ebenen: Unterseiten und Dialoge ----------

    void Push(Control layer, Action onClose)
    {
        layers.Add(layer);
        closers[layer] = onClose;
        overlay.Children.Add(layer);
    }

    public void Close(Control layer)
    {
        if (!layers.Remove(layer)) return;
        overlay.Children.Remove(layer);
        if (closers.Remove(layer, out var c)) c?.Invoke();
    }

    void CloseAll()
    {
        foreach (var l in layers.ToList()) Close(l);
    }

    // Vollbild-Unterseite mit Zurück-Pfeil (z. B. Details einer Sitzung).
    public void PushPage(string title, Control content, Action onClose = null)
    {
        var back = new PillButton(L.P("Zurück", "Back"), Skin.Muted, true) { Height = 40 };
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(12, 10, 12, 6) };
        head.Children.Add(back);
        var t = Mobile.Title(title, 16);
        t.TextTrimming = TextTrimming.CharacterEllipsis;
        t.Margin = new Thickness(12, 0, 0, 0);
        Grid.SetColumn(t, 1);
        head.Children.Add(t);
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), Background = Skin.B(Skin.Bg) };
        grid.Children.Add(head);
        Grid.SetRow(content, 1);
        grid.Children.Add(content);
        back.Click += (_, _) => Close(grid);
        Push(grid, onClose);
    }

    // Dialog-Karte über abgedunkeltem Hintergrund; liefert das Ergebnis der Schaltfläche.
    public Task<bool> ShowCard(Control body, string ok, string cancel, Color okColor, Glyph okGlyph = Glyph.None, Func<bool> canOk = null)
    {
        var tcs = new TaskCompletionSource<bool>();
        var dim = new Border { Background = Skin.B(Color.FromArgb(170, 0, 0, 0)) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        Border card = null;
        void Done(bool result) { if (tcs.Task.IsCompleted) return; tcs.TrySetResult(result); Close(dim); }
        if (cancel != null)
        {
            var c = Mobile.Button(cancel, Skin.Muted, true);
            c.Click += (_, _) => Done(false);
            buttons.Children.Add(c);
        }
        var o = Mobile.Button(ok, okColor, false, okGlyph);
        o.Click += (_, _) => { if (canOk == null || canOk()) Done(true); };
        buttons.Children.Add(o);
        var content = new StackPanel { Children = { body, buttons } };
        card = new Border
        {
            Child = new ScrollViewer { Content = content, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto },
            Background = Skin.B(Skin.Surface), BorderBrush = Skin.B(Skin.Border), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(18), Padding = new Thickness(20), Margin = new Thickness(16),
            MaxWidth = 560, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Stretch
        };
        dim.Child = card;
        // Tippen neben die Karte schließt sie wie „Abbrechen“ (nur wenn es eine Abbrechen-Option gibt)
        dim.PointerPressed += (_, e) => { if (e.Source == dim && cancel != null) Done(false); };
        Push(dim, () => tcs.TrySetResult(false));
        return tcs.Task;
    }

    public static Control MessageBody(string text, MsgKind kind, string title)
    {
        Color tint = kind switch { MsgKind.Error => Skin.Bad, MsgKind.Warning => Skin.Warn, MsgKind.Question => Skin.Accent, _ => Skin.Cyan };
        Glyph glyph = kind switch { MsgKind.Error or MsgKind.Warning => Glyph.Warning, MsgKind.Question => Glyph.Check, _ => Glyph.Globe };
        var badge = new GlyphBadge(glyph, tint) { Width = 36, Height = 36, VerticalAlignment = VerticalAlignment.Top };
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(0, 0, 0, 12) };
        head.Children.Add(badge);
        var t = Mobile.Title(title ?? "NetMonitor", 17);
        t.Margin = new Thickness(12, 0, 0, 0);
        t.TextWrapping = TextWrapping.Wrap;
        Grid.SetColumn(t, 1);
        head.Children.Add(t);
        var body = new SelectableTextBlock
        {
            Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 14.5, FontFamily = Skin.Font, Foreground = Skin.B(Skin.Text), LineHeight = 21
        };
        return new StackPanel { Children = { head, body } };
    }
}

// Meldungen im App-Stil (Gegenstück zu MessageDialog am Desktop).
static class Dlg
{
    public static Task Show(string text, MsgKind kind = MsgKind.Info, string title = null) =>
        Shell.Instance.ShowCard(Shell.MessageBody(text, kind, title), "OK", null, kind == MsgKind.Error ? Skin.Bad : Skin.Accent);

    public static Task<bool> Ask(string text, string yes, string no, MsgKind kind = MsgKind.Question, string title = null) =>
        Shell.Instance.ShowCard(Shell.MessageBody(text, kind, title), yes, no, kind == MsgKind.Warning ? Skin.Warn : Skin.Accent,
                                kind == MsgKind.Question ? Glyph.Check : Glyph.None);
}

// Untere Navigationsleiste: Monitor · Verlauf · Speedtest.
class NavBar : Control
{
    int selected;
    public double BottomInset;
    public event Action<int> Changed;

    static (string Label, Glyph Glyph)[] Items => new[]
    {
        ("Monitor", Glyph.Packet), (L.P("Verlauf", "History"), Glyph.History), ("Speedtest", Glyph.Bolt)
    };

    public int Selected { get => selected; set { selected = value; InvalidateVisual(); } }

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 400 : availableSize.Width, 66 + BottomInset);

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var p = e.GetPosition(this);
        if (p.Y > 66) return;
        int i = Math.Clamp((int)(p.X / (Bounds.Width / Items.Length)), 0, Items.Length - 1);
        if (i != selected) { Selected = i; Changed?.Invoke(i); }
    }

    public override void Render(DrawingContext dc)
    {
        dc.DrawRectangle(Skin.B(Skin.Surface), null, new Rect(Bounds.Size));
        dc.DrawLine(Skin.Pen(Skin.Border), new Point(0, 0.5), new Point(Bounds.Width, 0.5));
        var items = Items;
        double w = Bounds.Width / items.Length;
        for (int i = 0; i < items.Length; i++)
        {
            bool on = i == selected;
            Color c = on ? Skin.Text : Skin.Muted;
            double cx = w * i + w / 2;
            var pill = new Rect(cx - 30, 8, 60, 30);
            if (on) Skin.Round(dc, Skin.A(Skin.Accent, 90), pill, 15);
            Icons.Draw(dc, items[i].Glyph, pill.Deflate(new Thickness(19, 5)), on ? Colors.White : Skin.Muted);
            Skin.Draw(dc, items[i].Label, 12, c, w * i, 42, on ? FontWeight.Bold : FontWeight.Normal, w, TextAlignment.Center);
        }
    }
}

// Kopfzeile des Monitors: Logo, Verbindungsart, Status, Laufzeit und Störungen (zweizeilig für schmale Bildschirme).
class MobileHeader : Control
{
    public bool Running;
    public TimeSpan Runtime;
    public int Incidents;
    public DateTime LastIncident;
    public ConnInfo Conn;

    public MobileHeader() { Height = 92; }

    public override void Render(DrawingContext dc)
    {
        double ls = 42;
        Icons.Logo(dc, new Rect(0, 2, ls, ls));
        double tx = ls + 12;
        Skin.TextIn(dc, "NetMonitor", 22, Skin.Text, new Rect(tx, 2, 200, ls), FontWeight.Bold);
        if (Conn != null)
        {
            string ct = Conn.Short;
            Color cc = Conn.IsLan ? Skin.Good : Conn.Kind == "WLAN" ? Skin.Warn : Skin.Muted;
            Glyph g = Conn.IsLan ? Glyph.Lan : Conn.Kind == "WLAN" ? Glyph.Wifi : Glyph.Globe;
            double cw = Skin.Measure(ct, 12, FontWeight.Bold).Width + 40;
            var cr = new Rect(Math.Max(tx + 150, Bounds.Width - cw), 12, cw, 24);
            Skin.Round(dc, Skin.A(cc, 36), cr, 12);
            Icons.Draw(dc, g, new Rect(cr.X + 9, cr.Y + 4, 16, 16), cc);
            Skin.TextIn(dc, ct, 12, cc, new Rect(cr.X + 30, cr.Y, cr.Width - 32, cr.Height), FontWeight.Bold);
        }
        double y = 56;
        string st = Running ? L.P("Messung läuft", "Measuring") : L.P("Gestoppt", "Stopped");
        Color sc = Running ? Skin.Good : Skin.Muted;
        double pw = Skin.Measure(st, 12, FontWeight.Bold).Width + 30;
        var pill = new Rect(0, y, pw, 24);
        Skin.Round(dc, Skin.A(sc, 40), pill, 12);
        Skin.Dot(dc, sc, new Point(pill.X + 13, pill.Center.Y), 4);
        Skin.TextIn(dc, st, 12, sc, new Rect(pill.X + 22, pill.Y, pw, pill.Height), FontWeight.Bold);
        double x = pill.Right + 10;
        string rt = Skin.Duration(Runtime);
        Skin.TextIn(dc, rt, 12.5, Skin.Muted, new Rect(x, y, 80, pill.Height), FontWeight.Bold);
        x += Skin.Measure(rt, 12.5, FontWeight.Bold).Width + 12;
        string inc = Incidents == 0 ? L.P("keine Störungen", "no incidents")
            : Incidents + (Incidents == 1 ? L.P(" Störung", " incident") : L.P(" Störungen", " incidents")) + " · " + LastIncident.ToString("HH:mm");
        Skin.TextIn(dc, inc, 12.5, Incidents == 0 ? Skin.Good : Skin.Bad, new Rect(x, y, Math.Max(0, Bounds.Width - x), pill.Height), FontWeight.Bold);
    }
}

// Export über den Android-Dateidialog (Speicherort frei wählbar: Downloads, Google Drive …).
static class MobileExport
{
    static FilePickerFileType Csv => new(L.P("CSV-Datei", "CSV file")) { Patterns = new[] { "*.csv" }, MimeTypes = new[] { "text/csv" } };
    static FilePickerFileType PngType => new(L.P("PNG-Bild", "PNG image")) { Patterns = new[] { "*.png" }, MimeTypes = new[] { "image/png" } };

    public static async Task Run(string defaultName, Control image, Action<string> writeCsv)
    {
        var top = TopLevel.GetTopLevel(Shell.Instance);
        if (top == null) return;
        try
        {
            var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export", SuggestedFileName = defaultName, DefaultExtension = "csv", FileTypeChoices = new[] { Csv }
            });
            if (file == null) return;
            // CSV zuerst in eine temporäre Datei schreiben (gemeinsamer Code arbeitet mit Pfaden), dann in die gewählte Datei kopieren
            string tmp = Path.Combine(Path.GetTempPath(), "netmonitor-export.csv");
            writeCsv(tmp);
            await using (var dst = await file.OpenWriteAsync())
            await using (var src = File.OpenRead(tmp))
                await src.CopyToAsync(dst);
            try { File.Delete(tmp); } catch { }
            string msg = L.P("CSV gespeichert: ", "CSV saved: ") + file.Name;

            if (image != null && image.Bounds.Width > 0 && image.Bounds.Height > 0 &&
                await Dlg.Ask(msg + L.P("\n\nDas Diagramm zusätzlich als Bild (PNG) speichern?", "\n\nAlso save the chart as an image (PNG)?"),
                              L.P("Bild speichern", "Save image"), L.P("Fertig", "Done"), MsgKind.Info, "Export"))
            {
                var pngFile = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Export", SuggestedFileName = Path.ChangeExtension(defaultName, ".png"), DefaultExtension = "png", FileTypeChoices = new[] { PngType }
                });
                if (pngFile == null) return;
                double scale = top.RenderScaling;
                var size = new PixelSize((int)(image.Bounds.Width * scale), (int)(image.Bounds.Height * scale));
                using var bmp = new RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale));
                using (var ctx = bmp.CreateDrawingContext())
                    ctx.FillRectangle(Skin.B(Skin.Bg), new Rect(image.Bounds.Size));
                bmp.Render(image);
                await using var s = await pngFile.OpenWriteAsync();
                Png.Save(bmp, s);
                await Dlg.Show(L.P("Bild gespeichert: ", "Image saved: ") + pngFile.Name, MsgKind.Info, "Export");
            }
            else if (image == null) await Dlg.Show(msg, MsgKind.Info, "Export");
        }
        catch (Exception ex)
        {
            await Dlg.Show(L.P("Export fehlgeschlagen:\n", "Export failed:\n") + ex.Message, MsgKind.Error, "Export");
        }
    }
}

// Seitenrahmen: scrollbarer Inhalt mit Rand.
static class PageFrame
{
    public static ScrollViewer Scroll(Control content) => new()
    {
        Content = new Border { Child = content, Padding = new Thickness(14, 12, 14, 24) },
        HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
    };
}
