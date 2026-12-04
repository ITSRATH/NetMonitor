// NetMonitor (Android) – Schnittstelle zum Betriebssystem und kleine Layout-Hilfen der mobilen Oberfläche.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace NetMonitor;

// Alles, was auf Android über System-APIs statt über Dateien/Programme ermittelt wird.
interface IMobilePlatform
{
    string Gateway();               // IPv4-Adresse des Routers oder null
    ConnInfo Connection();          // LAN / WLAN / Mobilfunk / VPN
    void KeepScreenOn(bool on);     // Bildschirm während der Messung anlassen
}

// Ersatz für Vorschau/Tests ohne Android.
class NullPlatform : IMobilePlatform
{
    public string Gateway() => NetTools.DefaultGateway();
    public ConnInfo Connection() => new ConnInfo { Kind = "WLAN", Signal = 82, Band = "5 GHz" };
    public void KeepScreenOn(bool on) { }
}

static class Mobile
{
    public static IMobilePlatform Platform = new NullPlatform();

    // Breite, ab der zwei bzw. drei Spalten nebeneinander passen (Tablets, Querformat).
    public const double TwoColumns = 640, ThreeColumns = 1000;

    public static async void Open(string url)
    {
        try
        {
            var top = TopLevel.GetTopLevel(Shell.Instance);
            if (top != null) await top.Launcher.LaunchUriAsync(new Uri(url));
        }
        catch { }
    }

    public static StackPanel Row(double spacing, params Control[] children)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = spacing };
        foreach (var c in children) p.Children.Add(c);
        return p;
    }

    public static StackPanel Column(double spacing, params Control[] children)
    {
        var p = new StackPanel { Orientation = Orientation.Vertical, Spacing = spacing };
        foreach (var c in children) p.Children.Add(c);
        return p;
    }

    // Umbrechende Zeile (Buttons, Einstellungen) – passt sich der Bildschirmbreite an.
    public static WrapPanel Wrap(double gap, params Control[] children)
    {
        var p = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = gap, LineSpacing = gap };
        foreach (var c in children) p.Children.Add(c);
        return p;
    }

    public static TextBlock Caption(string text)
    {
        var l = Skin.Label(text, 12, Skin.Muted);
        l.Margin = new Thickness(2, 0, 0, 0);
        return l;
    }

    public static Control Labeled(string caption, Control box)
    {
        var l = Skin.Label(caption, 11.5, Skin.Faint);
        l.Margin = new Thickness(2, 0, 0, 0);
        return Column(4, l, box);
    }

    public static ComboBox Select(string[] items, int selected, double width)
    {
        var s = Skin.Combo(width);
        s.Height = 40;
        foreach (var i in items) s.Items.Add(i);
        s.SelectedIndex = Math.Clamp(selected, 0, items.Length - 1);
        return s;
    }

    // Größere Eingabefelder für Finger.
    public static TextBox Input(string text, string placeholder, bool mono = false)
    {
        var t = Skin.TextInput(text, placeholder, mono);
        t.Height = 42;
        t.FontSize = 15;
        return t;
    }

    public static PillButton Button(string text, Avalonia.Media.Color color, bool ghost = false, Glyph glyph = Glyph.None)
        => new(text, color, ghost, glyph) { Height = 44 };

    // Überschrift eines Bereichs.
    public static TextBlock Title(string text, double size = 17)
        => Skin.Label(text, size, Skin.Text, Avalonia.Media.FontWeight.Bold);
}

// Verteilt gleich hohe Kacheln auf 1–3 Spalten, je nach verfügbarer Breite.
class TileGrid : Panel
{
    public double TileHeight = 380, Gap = 12, MinTileWidth = 300;
    public int MaxColumns = 3;

    int Columns(double width) => Math.Clamp((int)((width + Gap) / (MinTileWidth + Gap)), 1, MaxColumns);

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = double.IsInfinity(availableSize.Width) ? 400 : availableSize.Width;
        int cols = Columns(width);
        double tw = (width - Gap * (cols - 1)) / cols;
        int visible = Children.Count(c => c.IsVisible);
        foreach (var c in Children) c.Measure(new Size(tw, TileHeight));
        int rows = (visible + cols - 1) / cols;
        return new Size(width, rows == 0 ? 0 : rows * TileHeight + (rows - 1) * Gap);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        int cols = Columns(finalSize.Width);
        double tw = (finalSize.Width - Gap * (cols - 1)) / cols;
        int i = 0;
        foreach (var c in Children)
        {
            if (!c.IsVisible) continue;
            int col = i % cols, row = i / cols;
            c.Arrange(new Rect(col * (tw + Gap), row * (TileHeight + Gap), tw, TileHeight));
            i++;
        }
        return finalSize;
    }
}
