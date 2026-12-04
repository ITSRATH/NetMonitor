// NetMonitor (macOS/Linux/Android) – Messziel und Ziel-Karte.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace NetMonitor;

class Target
{
    public string Name, Address;
    public Color Color;
    public TargetCard Card;
    public bool Busy;
    public Stats Total = new();
    public readonly Queue<bool> Window = new();
    public readonly List<Sample> Samples = new();
    public readonly ChartSeries Series = new();

    public Target(string name, string address, Color color)
    {
        Name = name; Address = address; Color = color;
        Series.Name = name; Series.Color = color;
    }

    public void Rename(string name) { Name = name; Series.Name = name; }

    public void Reset()
    {
        Total = new Stats();
        Window.Clear(); Samples.Clear(); Series.Points.Clear();
    }

    public void Add(Sample s)
    {
        Total.Add(s.Ok, s.Rtt);
        Window.Enqueue(s.Ok);
        while (Window.Count > Sample.WindowSize) Window.Dequeue();
        s.Loss60 = 100.0 * Window.Count(ok => !ok) / Window.Count;
        Samples.Add(s);
        Series.Points.Add(new ChartPoint { T = s.Time.Ticks, Y = s.Ok ? s.Rtt : float.NaN, Loss = s.Ok ? 0 : 1 });
    }

    public double Loss60 => Samples.Count == 0 ? 0 : Samples[^1].Loss60;
    public bool Active => !string.IsNullOrEmpty(Address);
    // Ein Ziel, das praktisch nie antwortet, zählt nicht als Störung.
    public bool Unreachable => Total.Sent >= 20 && Total.LossPct > 95;
}

// Karte eines Ziels: komplett selbst gezeichnet, nur die Eingabefelder sind echte Steuerelemente.
class TargetCard : Panel
{
    readonly Target target;
    readonly bool editable, game;
    public readonly TextBox NameInput, AddrInput;
    public readonly ComboBox ProcessSelect;
    public readonly PillButton Detect;

    public string StatusText = "", BigText = "–", BigUnit = "ms", Note = "";
    public Color StatusColor = Skin.Muted, BigColor = Skin.Muted, NoteColor = Skin.Faint;
    public double Availability = -1;
    public readonly string[] StatValues = { "–", "–", "–", "–", "–", "–" };
    public readonly Color[] StatColors = { Skin.Text, Skin.Text, Skin.Text, Skin.Text, Skin.Text, Skin.Text };
    double contentTop, noteTop;
    readonly Face face;

    static string[] StatNames => L.En
        ? new[] { "Avg ping", "Min / Max", "Jitter", "Loss total", "Loss (60)", "Sent / lost" }
        : new[] { "Ø Ping", "Min / Max", "Jitter", "Verlust ges.", "Verlust (60)", "Gesendet / Verl." };

    public TargetCard(Target target, bool editable, bool game, string placeholder)
    {
        this.target = target; this.editable = editable; this.game = game;
        Margin = new Thickness(7);
        ClipToBounds = true;
        face = new Face(this);
        Children.Add(face);
        if (editable)
        {
            NameInput = Skin.TextInput(target.Name, game ? L.P("Name des Spiels", "Game name") : L.P("Name, z. B. Game-Server", "Name, e.g. game server"));
            NameInput.FontWeight = FontWeight.Bold;
            NameInput.FontSize = 14;
            NameInput.MaxLength = 30;
            Children.Add(NameInput);
        }
        AddrInput = Skin.TextInput(target.Address, placeholder, true);
        Children.Add(AddrInput);
        if (game)
        {
            ProcessSelect = Skin.Combo(double.NaN);
            ProcessSelect.PlaceholderText = L.P("Spiel auswählen …", "Select game …");
            Detect = new PillButton(L.P("Erkennen", "Detect"), target.Color, false, Glyph.Search) { Height = 34 };
            Children.Add(ProcessSelect);
            Children.Add(Detect);
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var c in Children) c.Measure(new Size(Math.Max(0, availableSize.Width - 32), 40));
        return new Size(double.IsInfinity(availableSize.Width) ? 300 : availableSize.Width, double.IsInfinity(availableSize.Height) ? 470 : availableSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        face.Arrange(new Rect(finalSize));
        double p = 16, w = finalSize.Width - 2 * p, y = 16;
        if (editable) NameInput.Arrange(new Rect(p, y, Math.Max(0, w - 112), 32));
        y += 42;
        if (game)
        {
            double dw = Detect.DesiredSize.Width;
            ProcessSelect.Arrange(new Rect(p, y, Math.Max(0, w - dw - 8), 34));
            Detect.Arrange(new Rect(p + w - dw, y, dw, 34));
            y += 42;
        }
        AddrInput.Arrange(new Rect(p, y, Math.Max(0, w), 34));
        y += 40;
        if (game) { noteTop = y; y += 20; }
        contentTop = y;
        return finalSize;
    }

    public new void InvalidateVisual() => face.InvalidateVisual();

    // Panel.Render ist versiegelt – gezeichnet wird über ein Hintergrund-Element unter den Eingabefeldern.
    sealed class Face : Control
    {
        readonly TargetCard card;
        public Face(TargetCard card) { this.card = card; }
        public override void Render(DrawingContext dc) => card.Paint(dc);
    }

    void Paint(DrawingContext dc)
    {
        Surface.Paint(dc, Bounds.Size, Skin.Surface, target.Color, 16);
        double W = Bounds.Width, H = Bounds.Height, p = 16, w = W - 2 * p;

        // Kopfzeile: Name + Status-Pille
        double pillW = Math.Min(104, Skin.Measure(StatusText, 11.5, FontWeight.Bold).Width + 30);
        if (!editable)
        {
            Skin.Dot(dc, target.Color, new Point(p + 5, 32), 5);
            Skin.TextIn(dc, target.Name, 17, Skin.Text, new Rect(p + 18, 16, w - pillW - 26, 32), FontWeight.Bold);
        }
        var pill = new Rect(W - p - pillW, 20, pillW, 24);
        Skin.Round(dc, Skin.A(StatusColor, 36), pill, 12);
        Skin.Dot(dc, StatusColor, new Point(pill.X + 13.5, pill.Center.Y), 3.5);
        Skin.TextIn(dc, StatusText, 11.5, StatusColor, new Rect(pill.X + 21, pill.Y, pill.Width - 25, pill.Height), FontWeight.Bold);

        if (game) Skin.Draw(dc, Note, 11.5, NoteColor, p, noteTop, FontWeight.Normal, w);

        // Großer Ping-Wert + Verfügbarkeitsring
        double y = contentTop + 2;
        double bigSize = game ? 34 : 40;
        var big = Skin.Measure(BigText, bigSize, FontWeight.Bold);
        Skin.Draw(dc, BigText, bigSize, BigColor, p - 1, y, FontWeight.Bold);
        if (!string.IsNullOrEmpty(BigUnit))
            Skin.Draw(dc, BigUnit, 14, Skin.Muted, p + big.Width + 6, y + big.Height - 24, FontWeight.Bold);
        Skin.Draw(dc, L.P("aktueller Ping", "current ping"), 11, Skin.Faint, p, y + big.Height + 1);

        double rs = game ? 54 : 62;
        var ring = new Rect(W - p - rs + 4, y + 4, rs - 8, rs - 8);
        double rad = ring.Width / 2;
        dc.DrawEllipse(null, Skin.Pen(Skin.Surface2, 6), ring.Center, rad, rad);
        if (Availability >= 0)
            Donut.DrawArc(dc, ring.Center, rad, -90, Math.Min(359.9, Math.Max(1, 360 * Availability / 100)), Skin.Pen(Skin.Availability(Availability), 6, true));
        string av = Availability < 0 ? "–" : Availability >= 99.995 ? "100" : Availability.ToString(Availability >= 99 ? "0.0" : "0");
        Skin.TextIn(dc, av, 13, Skin.Text, ring, FontWeight.Bold, TextAlignment.Center);
        Skin.Draw(dc, "% online", 10, Skin.Faint, ring.X - 10, ring.Bottom + 6, FontWeight.Normal, ring.Width + 20, TextAlignment.Center);

        // Bereiche von unten nach oben: Kennzahlen, Paketleiste, Sparkline (füllt den Rest)
        double statsH = 84, stripH = 34;
        double statsTop = H - p - statsH;
        double stripTop = statsTop - stripH - 4;
        double sparkTop = y + Math.Max(big.Height + 22, rs + 24);
        DrawSparkline(dc, new Rect(p, sparkTop, w, Math.Max(24, stripTop - sparkTop - 10)));
        DrawPacketStrip(dc, new Rect(p, stripTop, w, stripH));

        var names = StatNames;
        double cw = w / 3;
        for (int i = 0; i < 6; i++)
        {
            double cx = p + (i % 3) * cw, cy = statsTop + (i / 3) * 42;
            Skin.Draw(dc, names[i], 11, Skin.Faint, cx, cy, FontWeight.Normal, cw - 4);
            Skin.Draw(dc, StatValues[i], 14, StatColors[i], cx, cy + 16, FontWeight.Bold, cw - 4);
        }
    }

    void DrawSparkline(DrawingContext dc, Rect r)
    {
        Skin.Round(dc, Skin.A(Skin.Bg, 110), r, 10);
        var samples = target.Samples;
        if (!target.Active || samples.Count == 0)
        {
            string hint = target.Active ? L.P("Wartet auf Messwerte …", "Waiting for data …")
                : game ? L.P("Spiel wählen und Server erkennen lassen", "Select a game and detect its server")
                       : L.P("Adresse eintragen, um zu messen", "Enter an address to start measuring");
            Skin.TextIn(dc, hint, 11.5, Skin.Faint, r.Deflate(8), FontWeight.Normal, TextAlignment.Center);
            return;
        }
        const int n = 90;
        int start = Math.Max(0, samples.Count - n);
        long max = 10;
        for (int i = start; i < samples.Count; i++) if (samples[i].Ok) max = Math.Max(max, samples[i].Rtt);
        double ymax = max * 1.25;
        var inner = new Rect(r.X + 6, r.Y + 16, r.Width - 12, r.Height - 22);
        double step = inner.Width / (n - 1);
        var pts = new List<Point>();
        void Flush()
        {
            if (pts.Count >= 2)
            {
                var area = new StreamGeometry();
                using (var ctx = area.Open())
                {
                    ctx.BeginFigure(new Point(pts[0].X, inner.Bottom), true);
                    foreach (var pt in pts) ctx.LineTo(pt);
                    ctx.LineTo(new Point(pts[^1].X, inner.Bottom));
                    ctx.EndFigure(true);
                }
                dc.DrawGeometry(new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, inner.Top, RelativeUnit.Absolute), EndPoint = new RelativePoint(0, inner.Bottom, RelativeUnit.Absolute),
                    GradientStops = { new GradientStop(Skin.A(target.Color, 90), 0), new GradientStop(Skin.A(target.Color, 0), 1) }
                }, null, area);
                var line = new StreamGeometry();
                using (var ctx = line.Open())
                {
                    ctx.BeginFigure(pts[0], false);
                    for (int i = 1; i < pts.Count; i++) ctx.LineTo(pts[i]);
                    ctx.EndFigure(false);
                }
                dc.DrawGeometry(null, Skin.Pen(target.Color, 1.8, true), line);
            }
            else if (pts.Count == 1) Skin.Dot(dc, target.Color, pts[0], 2);
            pts.Clear();
        }
        int offset = n - (samples.Count - start);
        for (int i = start; i < samples.Count; i++)
        {
            double x = inner.X + (offset + i - start) * step;
            var s = samples[i];
            if (!s.Ok) { Flush(); Skin.Dot(dc, Skin.Bad, new Point(x, inner.Bottom), 2.5); continue; }
            pts.Add(new Point(x, inner.Bottom - s.Rtt / ymax * inner.Height));
        }
        Flush();
        Skin.Draw(dc, "max " + max + " ms", 10, Skin.Faint, r.X, r.Y + 3, FontWeight.Normal, r.Width - 8, TextAlignment.Right);
        Skin.Draw(dc, L.P("letzte " + n + " Messungen", "last " + n + " samples"), 10, Skin.Faint, r.X + 8, r.Y + 3);
    }

    void DrawPacketStrip(DrawingContext dc, Rect r)
    {
        var samples = target.Samples;
        const int n = 60;
        int start = Math.Max(0, samples.Count - n);
        int lost = 0;
        for (int i = start; i < samples.Count; i++) if (!samples[i].Ok) lost++;
        Skin.Draw(dc, L.P("Letzte 60 Pakete", "Last 60 packets"), 11, Skin.Faint, r.X, r.Y);
        string right = samples.Count == 0 ? "" : lost == 0 ? L.P("alle angekommen", "all received") : lost + L.P(" verloren", " lost");
        Skin.Draw(dc, right, 11, lost == 0 ? Skin.Good : Skin.Bad, r.X, r.Y, FontWeight.Bold, r.Width, TextAlignment.Right);
        double gap = 2, sw = (r.Width - gap * (n - 1)) / n, y = r.Y + 19, h = 12;
        int offset = n - (samples.Count - start);
        for (int i = 0; i < n; i++)
        {
            int si = start + i - offset;
            Color c = si < start || si >= samples.Count ? Skin.Surface2 : !samples[si].Ok ? Skin.Bad : Skin.A(Skin.Latency(samples[si].Rtt), 200);
            Skin.Round(dc, c, new Rect(r.X + i * (sw + gap), y, sw, h), Math.Min(sw / 2, 2));
        }
    }
}
