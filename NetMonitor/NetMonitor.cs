// Netzwerk-Monitor: Dauer-Ping gegen 3 Ziele (2 externe IPv4-Dienste, FRITZ!Box) mit Dashboard, Verlauf und CSV-Export.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Forms.DataVisualization.Charting;

namespace NetMonitor
{
    static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(15, 23, 42);
        public static readonly Color Card = Color.FromArgb(30, 41, 59);
        public static readonly Color Input = Color.FromArgb(51, 65, 85);
        public static readonly Color Grid = Color.FromArgb(51, 65, 85);
        public static readonly Color Text = Color.FromArgb(241, 245, 249);
        public static readonly Color Muted = Color.FromArgb(148, 163, 184);
        public static readonly Color Good = Color.FromArgb(34, 197, 94);
        public static readonly Color Warn = Color.FromArgb(234, 179, 8);
        public static readonly Color Bad = Color.FromArgb(239, 68, 68);
        public static readonly Color Blue = Color.FromArgb(59, 130, 246);
        public static readonly Color Violet = Color.FromArgb(168, 85, 247);
        public static readonly Color Orange = Color.FromArgb(249, 115, 22);
        public static readonly Color Teal = Color.FromArgb(20, 184, 166);
        public static readonly Color[] Targets = { Blue, Violet, Orange, Teal };

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        // Grauer Platzhaltertext in leeren Textfeldern.
        public static void SetPlaceholder(TextBox box, string text)
        {
            box.HandleCreated += delegate { SendMessage(box.Handle, 0x1501, (IntPtr)1, text); };
        }

        public static Color Loss(double pct, long sent)
        {
            if (sent == 0) return Text;
            return pct == 0 ? Good : pct < 2 ? Warn : Bad;
        }

        public static Label MakeLabel(string text, float size, FontStyle style, Color color)
        {
            return new Label
            {
                Text = text, AutoSize = true, ForeColor = color, BackColor = Color.Transparent,
                Font = new Font("Segoe UI", size, style)
            };
        }

        public static Button MakeButton(string text, Color color)
        {
            var b = new Button
            {
                Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = color,
                ForeColor = Color.White, Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                Padding = new Padding(10, 4, 10, 4), Margin = new Padding(4), Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            return b;
        }

        public static void StyleGrid(DataGridView g)
        {
            g.BackgroundColor = Card;
            g.BorderStyle = BorderStyle.None;
            g.GridColor = Grid;
            g.EnableHeadersVisualStyles = false;
            g.RowHeadersVisible = false;
            g.AllowUserToAddRows = false;
            g.AllowUserToDeleteRows = false;
            g.AllowUserToResizeRows = false;
            g.ReadOnly = true;
            g.MultiSelect = false;
            g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            g.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            g.RowTemplate.Height = 30;
            g.ColumnHeadersDefaultCellStyle.BackColor = Input;
            g.ColumnHeadersDefaultCellStyle.ForeColor = Muted;
            g.ColumnHeadersDefaultCellStyle.SelectionBackColor = Input;
            g.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            g.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 6, 4, 6);
            g.DefaultCellStyle.BackColor = Card;
            g.DefaultCellStyle.ForeColor = Text;
            g.DefaultCellStyle.SelectionBackColor = Color.FromArgb(37, 58, 99);
            g.DefaultCellStyle.SelectionForeColor = Text;
            g.DefaultCellStyle.Font = new Font("Segoe UI", 9.5f);
            g.DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
        }

        public static string Duration(TimeSpan t)
        {
            if (t < TimeSpan.Zero) t = TimeSpan.Zero;
            return string.Format("{0:00}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds);
        }
    }

    public class Sample
    {
        public DateTime Time;
        public bool Ok;
        public long Rtt;
        public string Status;
        public double Loss60;

        public const int WindowSize = 60;

        // Berechnet den gleitenden Verlust über die letzten 60 Messungen (für geladene Sitzungen).
        public static void ComputeLoss60(List<Sample> list)
        {
            var window = new Queue<bool>();
            int lost = 0;
            foreach (var s in list)
            {
                window.Enqueue(s.Ok);
                if (!s.Ok) lost++;
                if (window.Count > WindowSize && !window.Dequeue()) lost--;
                s.Loss60 = 100.0 * lost / window.Count;
            }
        }
    }

    public class Stats
    {
        public long Sent, Received, Min = long.MaxValue, Max, JitterCount;
        public double Sum, JitterSum;
        long lastRtt;
        bool hasLast;

        public void Add(bool ok, long rtt)
        {
            Sent++;
            if (!ok) return;
            Received++;
            Sum += rtt;
            if (rtt < Min) Min = rtt;
            if (rtt > Max) Max = rtt;
            if (hasLast) { JitterSum += Math.Abs(rtt - lastRtt); JitterCount++; }
            lastRtt = rtt; hasLast = true;
        }

        public long Lost { get { return Sent - Received; } }
        public double LossPct { get { return Sent == 0 ? 0 : 100.0 * Lost / Sent; } }
        public double Avg { get { return Received == 0 ? 0 : Sum / Received; } }
        public double Jitter { get { return JitterCount == 0 ? 0 : JitterSum / JitterCount; } }
        public bool HasPing { get { return Received > 0; } }

        public void Save(StringBuilder sb, int i)
        {
            var inv = CultureInfo.InvariantCulture;
            string p = "t" + i + ".";
            sb.Append(p).Append("sent=").Append(Sent).AppendLine();
            sb.Append(p).Append("received=").Append(Received).AppendLine();
            sb.Append(p).Append("min=").Append(Min).AppendLine();
            sb.Append(p).Append("max=").Append(Max).AppendLine();
            sb.Append(p).Append("sum=").Append(Sum.ToString("R", inv)).AppendLine();
            sb.Append(p).Append("jittersum=").Append(JitterSum.ToString("R", inv)).AppendLine();
            sb.Append(p).Append("jittercount=").Append(JitterCount).AppendLine();
        }

        public static Stats Parse(Dictionary<string, string> d, int i)
        {
            var inv = CultureInfo.InvariantCulture;
            string p = "t" + i + ".";
            var s = new Stats();
            s.Sent = long.Parse(d[p + "sent"], inv);
            s.Received = long.Parse(d[p + "received"], inv);
            s.Min = long.Parse(d[p + "min"], inv);
            s.Max = long.Parse(d[p + "max"], inv);
            s.Sum = double.Parse(d[p + "sum"], inv);
            s.JitterSum = double.Parse(d[p + "jittersum"], inv);
            s.JitterCount = long.Parse(d[p + "jittercount"], inv);
            return s;
        }
    }

    class Target
    {
        public string Name;
        public string Address;
        public Color Color;
        public TargetCard Card;
        public Series PingSeries, LossMarkers, LossSeries;
        public bool Busy;

        public Stats Total = new Stats();
        public readonly Queue<bool> Window = new Queue<bool>();
        public readonly List<Sample> Samples = new List<Sample>();

        public Target(string name, string address, Color color)
        {
            Name = name; Address = address; Color = color;
        }

        public void Reset()
        {
            Total = new Stats();
            Window.Clear(); Samples.Clear();
        }

        public void Add(Sample s)
        {
            Total.Add(s.Ok, s.Rtt);
            Window.Enqueue(s.Ok);
            while (Window.Count > Sample.WindowSize) Window.Dequeue();
            int lost = 0;
            foreach (bool ok in Window) if (!ok) lost++;
            s.Loss60 = 100.0 * lost / Window.Count;
            Samples.Add(s);
        }

        public double Loss60 { get { return Samples.Count == 0 ? 0 : Samples[Samples.Count - 1].Loss60; } }
        public bool Active { get { return !string.IsNullOrEmpty(Address); } }
    }

    // ---------- Speicherung des Verlaufs ----------

    static class Storage
    {
        public static readonly string Dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NetMonitor", "Verlauf");
        public static readonly Encoding Utf8 = new UTF8Encoding(false);
        public const string TimeFormat = "yyyy-MM-ddTHH:mm:ss.fff";

        public static string Escape(string s)
        {
            return (s ?? "").Replace(";", ",").Replace("\r", " ").Replace("\n", " ");
        }

        static string SettingsPath { get { return Path.Combine(Path.GetDirectoryName(Dir), "settings.txt"); } }

        public static Dictionary<string, string> LoadSettings()
        {
            var d = new Dictionary<string, string>();
            try
            {
                if (File.Exists(SettingsPath))
                    foreach (var line in File.ReadAllLines(SettingsPath, Utf8))
                    {
                        int eq = line.IndexOf('=');
                        if (eq > 0) d[line.Substring(0, eq)] = line.Substring(eq + 1);
                    }
            }
            catch { }
            return d;
        }

        public static void SaveSettings(Dictionary<string, string> d)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath));
                var sb = new StringBuilder();
                foreach (var kv in d) sb.AppendLine(kv.Key + "=" + Escape(kv.Value));
                File.WriteAllText(SettingsPath, sb.ToString(), Utf8);
            }
            catch { }
        }
    }

    // Zeichnet eine laufende Sitzung (Start bis Stop) auf: Messwerte werden angehängt, Zusammenfassung überschrieben.
    class SessionRecorder
    {
        public readonly string Id;
        readonly string summaryPath, samplesPath;
        readonly DateTime start;
        readonly int interval, timeout;
        readonly string[] names, addrs;
        public readonly Stats[] Stats;
        readonly List<string> pending = new List<string>();

        public SessionRecorder(string[] names, string[] addrs, int interval, int timeout)
        {
            Directory.CreateDirectory(Storage.Dir);
            start = DateTime.Now;
            string id = start.ToString("yyyy-MM-dd_HH-mm-ss");
            for (int n = 2; File.Exists(Path.Combine(Storage.Dir, id + ".summary")); n++)
                id = start.ToString("yyyy-MM-dd_HH-mm-ss") + "_" + n;
            Id = id;
            summaryPath = Path.Combine(Storage.Dir, Id + ".summary");
            samplesPath = Path.Combine(Storage.Dir, Id + ".samples");
            this.names = names; this.addrs = addrs; this.interval = interval; this.timeout = timeout;
            Stats = new Stats[names.Length];
            for (int i = 0; i < Stats.Length; i++) Stats[i] = new Stats();
            Flush(true);
        }

        public void Add(int index, Sample s)
        {
            Stats[index].Add(s.Ok, s.Rtt);
            pending.Add(s.Time.Ticks.ToString(CultureInfo.InvariantCulture) + ";" + index + ";" +
                        (s.Ok ? s.Rtt : -1) + ";" + (s.Ok ? "" : Storage.Escape(s.Status)));
        }

        public void Flush(bool running)
        {
            if (pending.Count > 0)
            {
                File.AppendAllLines(samplesPath, pending, Storage.Utf8);
                pending.Clear();
            }
            var sb = new StringBuilder();
            sb.AppendLine("start=" + start.ToString(Storage.TimeFormat, CultureInfo.InvariantCulture));
            sb.AppendLine("end=" + DateTime.Now.ToString(Storage.TimeFormat, CultureInfo.InvariantCulture));
            sb.AppendLine("running=" + (running ? "1" : "0"));
            sb.AppendLine("interval=" + interval);
            sb.AppendLine("timeout=" + timeout);
            sb.AppendLine("count=" + names.Length);
            for (int i = 0; i < names.Length; i++)
            {
                sb.AppendLine("t" + i + ".name=" + names[i]);
                sb.AppendLine("t" + i + ".addr=" + addrs[i]);
                Stats[i].Save(sb, i);
            }
            string tmp = summaryPath + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), Storage.Utf8);
            if (File.Exists(summaryPath)) File.Delete(summaryPath);
            File.Move(tmp, summaryPath);
        }

        public void Finish()
        {
            bool any = false;
            foreach (var s in Stats) if (s.Sent > 0) any = true;
            if (any) { Flush(false); return; }
            // Leere Sitzung (sofort gestoppt) nicht im Verlauf behalten.
            if (File.Exists(summaryPath)) File.Delete(summaryPath);
            if (File.Exists(samplesPath)) File.Delete(samplesPath);
        }
    }

    public class HistoryEntry
    {
        public string Id, SummaryPath, SamplesPath;
        public DateTime Start, End;
        public bool Running;
        public int Interval, Timeout;
        public string[] Names, Addrs;
        public Stats[] Stats;

        public TimeSpan Duration { get { return End - Start; } }

        public static List<HistoryEntry> LoadAll()
        {
            var list = new List<HistoryEntry>();
            if (!Directory.Exists(Storage.Dir)) return list;
            foreach (var file in Directory.GetFiles(Storage.Dir, "*.summary"))
            {
                try { list.Add(Load(file)); }
                catch { /* beschädigte Datei überspringen */ }
            }
            list.Sort((a, b) => b.Start.CompareTo(a.Start));
            return list;
        }

        static HistoryEntry Load(string path)
        {
            var d = new Dictionary<string, string>();
            foreach (var line in File.ReadAllLines(path, Storage.Utf8))
            {
                int eq = line.IndexOf('=');
                if (eq > 0) d[line.Substring(0, eq)] = line.Substring(eq + 1);
            }
            var inv = CultureInfo.InvariantCulture;
            var e = new HistoryEntry
            {
                Id = Path.GetFileNameWithoutExtension(path),
                SummaryPath = path,
                SamplesPath = Path.ChangeExtension(path, ".samples"),
                Start = DateTime.ParseExact(d["start"], Storage.TimeFormat, inv),
                End = DateTime.ParseExact(d["end"], Storage.TimeFormat, inv),
                Running = d["running"] == "1",
                Interval = int.Parse(d["interval"], inv),
                Timeout = int.Parse(d["timeout"], inv)
            };
            int n = int.Parse(d["count"], inv);
            e.Names = new string[n]; e.Addrs = new string[n]; e.Stats = new Stats[n];
            for (int i = 0; i < n; i++)
            {
                e.Names[i] = d["t" + i + ".name"];
                e.Addrs[i] = d["t" + i + ".addr"];
                e.Stats[i] = NetMonitor.Stats.Parse(d, i);
            }
            return e;
        }

        public List<Sample>[] LoadSamples()
        {
            var result = new List<Sample>[Names.Length];
            for (int i = 0; i < result.Length; i++) result[i] = new List<Sample>();
            if (File.Exists(SamplesPath))
            {
                foreach (var line in File.ReadLines(SamplesPath, Storage.Utf8))
                {
                    var p = line.Split(';');
                    if (p.Length < 4) continue;
                    int idx;
                    long ticks, rtt;
                    if (!long.TryParse(p[0], out ticks) || !int.TryParse(p[1], out idx) ||
                        !long.TryParse(p[2], out rtt) || idx < 0 || idx >= result.Length) continue;
                    result[idx].Add(new Sample { Time = new DateTime(ticks), Ok = rtt >= 0, Rtt = rtt, Status = rtt >= 0 ? "OK" : p[3] });
                }
            }
            foreach (var list in result)
            {
                list.Sort((a, b) => a.Time.CompareTo(b.Time));
                Sample.ComputeLoss60(list);
            }
            return result;
        }

        public void Delete()
        {
            if (File.Exists(SummaryPath)) File.Delete(SummaryPath);
            if (File.Exists(SamplesPath)) File.Delete(SamplesPath);
        }
    }

    static class CsvExport
    {
        public static void Write(string path, List<string> meta, string[] names, string[] addrs,
                                 Stats[] stats, List<Sample>[] samples)
        {
            var ci = CultureInfo.CurrentCulture;
            var sb = new StringBuilder();
            sb.AppendLine("Netzwerk-Monitor Export");
            sb.AppendLine("Erstellt;" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            foreach (var m in meta) sb.AppendLine(m);
            sb.AppendLine();
            sb.AppendLine("ZUSAMMENFASSUNG");
            sb.AppendLine("Ziel;Adresse;Gesendet;Empfangen;Verloren;Verlust %;Ø Ping ms;Min ms;Max ms;Jitter ms");
            for (int i = 0; i < names.Length; i++)
            {
                var s = stats[i];
                if (s.Sent == 0 && string.IsNullOrEmpty(addrs[i])) continue;
                sb.AppendLine(string.Join(";", new[]
                {
                    names[i], addrs[i], s.Sent.ToString(), s.Received.ToString(), s.Lost.ToString(),
                    s.LossPct.ToString("0.00", ci),
                    s.HasPing ? s.Avg.ToString("0.00", ci) : "",
                    s.HasPing ? s.Min.ToString() : "",
                    s.HasPing ? s.Max.ToString() : "",
                    s.JitterCount > 0 ? s.Jitter.ToString("0.00", ci) : ""
                }));
            }
            sb.AppendLine();
            sb.AppendLine("MESSWERTE");
            sb.AppendLine("Zeitstempel;Ziel;Adresse;Ergebnis;Ping ms;Verlust letzte 60 %;Status");

            var all = new List<KeyValuePair<int, Sample>>();
            for (int i = 0; i < samples.Length; i++)
                foreach (var s in samples[i]) all.Add(new KeyValuePair<int, Sample>(i, s));
            all.Sort((a, b) => a.Value.Time.CompareTo(b.Value.Time));
            foreach (var kv in all)
            {
                var s = kv.Value;
                sb.AppendLine(string.Join(";", new[]
                {
                    s.Time.ToString("yyyy-MM-dd HH:mm:ss.fff"), names[kv.Key], addrs[kv.Key],
                    s.Ok ? "OK" : "VERLUST", s.Ok ? s.Rtt.ToString() : "",
                    s.Loss60.ToString("0.0", ci), Storage.Escape(s.Status)
                }));
            }
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }

        // Fragt nach dem Speicherort, schreibt CSV + PNG des Diagramms und meldet das Ergebnis.
        public static void ExportWithDialog(IWin32Window owner, string defaultName, Chart chart, Action<string> writeCsv)
        {
            using (var dlg = new SaveFileDialog
            {
                Filter = "CSV-Datei (*.csv)|*.csv",
                FileName = defaultName,
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
            })
            {
                if (dlg.ShowDialog(owner) != DialogResult.OK) return;
                try
                {
                    writeCsv(dlg.FileName);
                    string png = Path.ChangeExtension(dlg.FileName, ".png");
                    chart.SaveImage(png, ChartImageFormat.Png);
                    MessageBox.Show(owner, "Export gespeichert:\n\n" + dlg.FileName + "\n" + png, "Netzwerk-Monitor",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(owner, "Export fehlgeschlagen:\n" + ex.Message, "Netzwerk-Monitor",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }
    }

    // ---------- Diagramm ----------

    static class ChartFactory
    {
        // Pro Ziel i: Serien "p{i}" (Ping), "m{i}" (Verlust-Marker), "l{i}" (Verlust %).
        public static Chart Create(string[] names, string pingTitle, string lossTitle)
        {
            var chart = new Chart { Dock = DockStyle.Fill, BackColor = Theme.Card, Margin = new Padding(8) };
            var ping = MakeArea("ping", pingTitle);
            ping.Position = new ElementPosition(0, 8, 100, 58);
            ping.AxisY.Minimum = 0;
            var loss = MakeArea("loss", lossTitle);
            loss.Position = new ElementPosition(0, 66, 100, 34);
            loss.AxisY.Minimum = 0; loss.AxisY.Maximum = 100; loss.AxisY.Interval = 25;
            loss.AlignWithChartArea = "ping";
            loss.AlignmentOrientation = AreaAlignmentOrientations.Vertical;
            chart.ChartAreas.Add(ping);
            chart.ChartAreas.Add(loss);

            var legend = new Legend
            {
                Docking = Docking.Top, Alignment = StringAlignment.Center, BackColor = Color.Transparent,
                ForeColor = Theme.Text, Font = new Font("Segoe UI", 9.5f)
            };
            legend.Position = new ElementPosition(0, 0, 100, 8);
            chart.Legends.Add(legend);

            for (int i = 0; i < names.Length; i++)
            {
                Color c = Theme.Targets[i % Theme.Targets.Length];
                var p = new Series("p" + i)
                {
                    LegendText = names[i], ChartType = SeriesChartType.Line, ChartArea = "ping", Color = c,
                    BorderWidth = 2, XValueType = ChartValueType.DateTime
                };
                p.EmptyPointStyle.Color = Color.Transparent;
                var m = new Series("m" + i)
                {
                    ChartType = SeriesChartType.Point, ChartArea = "ping", Color = c,
                    MarkerStyle = MarkerStyle.Cross, MarkerSize = 10, MarkerBorderColor = Theme.Bad,
                    XValueType = ChartValueType.DateTime, IsVisibleInLegend = false
                };
                var l = new Series("l" + i)
                {
                    ChartType = SeriesChartType.Line, ChartArea = "loss", Color = c, BorderWidth = 2,
                    XValueType = ChartValueType.DateTime, IsVisibleInLegend = false
                };
                l.EmptyPointStyle.Color = Color.Transparent;
                chart.Series.Add(p); chart.Series.Add(m); chart.Series.Add(l);
            }
            return chart;
        }

        static ChartArea MakeArea(string name, string title)
        {
            var a = new ChartArea(name) { BackColor = Theme.Card };
            foreach (var axis in new[] { a.AxisX, a.AxisY })
            {
                axis.LineColor = Theme.Grid;
                axis.MajorGrid.LineColor = Theme.Grid;
                axis.MajorGrid.LineDashStyle = ChartDashStyle.Dot;
                axis.MajorTickMark.LineColor = Theme.Grid;
                axis.LabelStyle.ForeColor = Theme.Muted;
                axis.TitleForeColor = Theme.Muted;
                axis.TitleFont = new Font("Segoe UI", 9f);
            }
            a.AxisY.Title = title;
            a.AxisX.LabelStyle.Format = "HH:mm:ss";
            a.AxisX.IntervalAutoMode = IntervalAutoMode.VariableCount;
            a.AxisX.IsMarginVisible = false;
            return a;
        }
    }

    class TargetCard : Panel
    {
        public TextBox Addr, NameBox;
        public Label Status, Big, Avg, MinMax, Jitter, LossTotal, Loss60, Counts;

        public TargetCard(string name, string address, Color accent, bool editableName)
        {
            BackColor = Theme.Card;
            Dock = DockStyle.Fill;
            Margin = new Padding(8);

            var strip = new Panel { Dock = DockStyle.Top, Height = 4, BackColor = accent };
            var grid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 7,
                Padding = new Padding(14, 8, 14, 8), BackColor = Theme.Card
            };
            for (int i = 0; i < 3; i++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
            for (int i = 0; i < 7; i++) grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            Control title;
            if (editableName)
            {
                NameBox = new TextBox
                {
                    Text = name, BackColor = Theme.Input, ForeColor = Theme.Text, MaxLength = 30,
                    BorderStyle = BorderStyle.FixedSingle, Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
                    Dock = DockStyle.Fill, Margin = new Padding(0, 2, 6, 2)
                };
                Theme.SetPlaceholder(NameBox, "Name, z. B. Game-Server");
                title = NameBox;
            }
            else
            {
                title = Theme.MakeLabel(name, 11f, FontStyle.Bold, Theme.Text);
            }
            Status = Theme.MakeLabel("● Bereit", 9.5f, FontStyle.Bold, Theme.Muted);
            Status.Anchor = AnchorStyles.Right;
            grid.Controls.Add(title, 0, 0);
            grid.SetColumnSpan(title, 2);
            grid.Controls.Add(Status, 2, 0);

            Addr = new TextBox
            {
                Text = address, BackColor = Theme.Input, ForeColor = Theme.Text,
                BorderStyle = BorderStyle.FixedSingle, Font = new Font("Consolas", 10f),
                Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 4)
            };
            Theme.SetPlaceholder(Addr, "IP-Adresse oder Hostname");
            grid.Controls.Add(Addr, 0, 1); grid.SetColumnSpan(Addr, 3);

            Big = Theme.MakeLabel("– ms", 30f, FontStyle.Bold, Theme.Muted);
            Big.Font = new Font("Segoe UI Semibold", 30f);
            grid.Controls.Add(Big, 0, 2); grid.SetColumnSpan(Big, 3);

            Avg = AddStat(grid, "Ø Ping", 0, 3);
            MinMax = AddStat(grid, "Min / Max", 1, 3);
            Jitter = AddStat(grid, "Jitter", 2, 3);
            LossTotal = AddStat(grid, "Verlust gesamt", 0, 5);
            Loss60 = AddStat(grid, "Verlust (60)", 1, 5);
            Counts = AddStat(grid, "Gesendet / Verl.", 2, 5);

            Controls.Add(grid);
            Controls.Add(strip);
            grid.BringToFront();
        }

        static Label AddStat(TableLayoutPanel grid, string caption, int col, int row)
        {
            grid.Controls.Add(Theme.MakeLabel(caption, 8.5f, FontStyle.Regular, Theme.Muted), col, row);
            var value = Theme.MakeLabel("–", 12f, FontStyle.Bold, Theme.Text);
            value.Margin = new Padding(3, 0, 3, 6);
            grid.Controls.Add(value, col, row + 1);
            return value;
        }
    }

    // ---------- Hauptfenster ----------

    public class MainForm : Form
    {
        readonly List<Target> targets = new List<Target>();
        readonly Timer timer = new Timer();
        readonly Timer clock = new Timer { Interval = 1000 };
        readonly Timer autosave = new Timer { Interval = 30000 };
        bool running;
        int session;
        DateTime runStart, firstStart = DateTime.MinValue;
        TimeSpan accumulated = TimeSpan.Zero;
        SessionRecorder recorder;
        HistoryForm history;

        NumericUpDown nudInterval, nudTimeout;
        ComboBox cbWindow;
        Button btnStart, btnStop, btnReset, btnExport, btnHistory;
        Label lblState, lblRuntime;
        Chart chart;
        static readonly byte[] payload = new byte[32];

        public MainForm()
        {
            Text = "Netzwerk-Monitor – Ping & Paketverlust";
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(1500, 880);
            MinimumSize = new Size(1250, 700);
            DoubleBuffered = true;

            targets.Add(new Target("Extern 1 · Cloudflare", "1.1.1.1", Theme.Blue));
            targets.Add(new Target("Extern 2 · Google", "8.8.8.8", Theme.Violet));
            targets.Add(new Target("FRITZ!Box", "192.168.178.1", Theme.Orange));
            targets.Add(new Target("Game-Server", "", Theme.Teal));
            LoadSettings();

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(8) };
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 270));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.Controls.Add(BuildToolbar(), 0, 0);

            var cards = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = targets.Count, RowCount = 1, Margin = new Padding(0) };
            for (int i = 0; i < targets.Count; i++) cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / targets.Count));
            for (int i = 0; i < targets.Count; i++)
            {
                targets[i].Card = new TargetCard(targets[i].Name, targets[i].Address, targets[i].Color, i == CustomIndex);
                UpdateCard(targets[i], null);
                cards.Controls.Add(targets[i].Card, i, 0);
            }
            root.Controls.Add(cards, 0, 1);

            chart = ChartFactory.Create(Names(), "Ping (ms)", "Verlust letzte 60 (%)");
            for (int i = 0; i < targets.Count; i++)
            {
                targets[i].PingSeries = chart.Series["p" + i];
                targets[i].LossMarkers = chart.Series["m" + i];
                targets[i].LossSeries = chart.Series["l" + i];
                targets[i].PingSeries.IsVisibleInLegend = targets[i].Active;
            }
            root.Controls.Add(chart, 0, 2);
            Controls.Add(root);

            timer.Tick += delegate { PingAll(); };
            clock.Tick += delegate { UpdateRuntime(); };
            autosave.Tick += delegate { SaveProgress(); };
            clock.Start();
            UpdateButtons();
        }

        // Das vierte Ziel ist frei benennbar (z. B. Game-Server) und optional.
        const int CustomIndex = 3;

        void LoadSettings()
        {
            var d = Storage.LoadSettings();
            string v;
            for (int i = 0; i < targets.Count; i++)
                if (d.TryGetValue("t" + i + ".addr", out v)) targets[i].Address = v.Trim();
            if (d.TryGetValue("t" + CustomIndex + ".name", out v) && v.Trim().Length > 0)
                targets[CustomIndex].Name = v.Trim();
        }

        void SaveSettings()
        {
            var d = new Dictionary<string, string>();
            for (int i = 0; i < targets.Count; i++)
                d["t" + i + ".addr"] = targets[i].Card.Addr.Text.Trim();
            d["t" + CustomIndex + ".name"] = targets[CustomIndex].Card.NameBox.Text.Trim();
            Storage.SaveSettings(d);
        }

        string[] Names()
        {
            var n = new string[targets.Count];
            for (int i = 0; i < n.Length; i++) n[i] = targets[i].Name;
            return n;
        }

        string[] Addresses()
        {
            var a = new string[targets.Count];
            for (int i = 0; i < a.Length; i++) a[i] = targets[i].Address;
            return a;
        }

        Control BuildToolbar()
        {
            var bar = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, RowCount = 1,
                Padding = new Padding(8, 4, 8, 4), Margin = new Padding(0, 0, 0, 4)
            };
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            var titleBox = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
            var title = Theme.MakeLabel("Netzwerk-Monitor", 16f, FontStyle.Bold, Theme.Text);
            lblState = Theme.MakeLabel("● Gestoppt", 9.5f, FontStyle.Bold, Theme.Muted);
            lblRuntime = Theme.MakeLabel("Laufzeit 00:00:00", 9f, FontStyle.Regular, Theme.Muted);
            var stateRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            stateRow.Controls.Add(lblState); stateRow.Controls.Add(lblRuntime);
            titleBox.Controls.Add(title); titleBox.Controls.Add(stateRow);
            bar.Controls.Add(titleBox, 0, 0);

            var settings = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.None, Padding = new Padding(16, 10, 0, 0) };
            nudInterval = MakeNumber(200, 60000, 1000, 100);
            nudTimeout = MakeNumber(100, 10000, 1000, 100);
            cbWindow = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList, Width = 90, BackColor = Theme.Input,
                ForeColor = Theme.Text, FlatStyle = FlatStyle.Flat, Margin = new Padding(3, 4, 12, 3)
            };
            cbWindow.Items.AddRange(new object[] { "5 Min", "15 Min", "1 Std", "6 Std", "Alles" });
            cbWindow.SelectedIndex = 1;
            cbWindow.SelectedIndexChanged += delegate { RebuildChart(); };
            settings.Controls.Add(Caption("Intervall (ms)")); settings.Controls.Add(nudInterval);
            settings.Controls.Add(Caption("Timeout (ms)")); settings.Controls.Add(nudTimeout);
            settings.Controls.Add(Caption("Diagramm")); settings.Controls.Add(cbWindow);
            bar.Controls.Add(settings, 1, 0);

            var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right, Padding = new Padding(0, 8, 0, 0) };
            btnStart = Theme.MakeButton("▶  Start", Theme.Good);
            btnStop = Theme.MakeButton("■  Stop", Theme.Bad);
            btnReset = Theme.MakeButton("↺  Zurücksetzen", Theme.Input);
            btnHistory = Theme.MakeButton("☰  Verlauf", Theme.Input);
            btnExport = Theme.MakeButton("⤓  Export", Theme.Blue);
            btnStart.Click += delegate { StartScan(); };
            btnStop.Click += delegate { StopScan(); };
            btnReset.Click += delegate { ResetAll(); };
            btnHistory.Click += delegate { ShowHistory(); };
            btnExport.Click += delegate { Export(); };
            buttons.Controls.AddRange(new Control[] { btnStart, btnStop, btnReset, btnHistory, btnExport });
            bar.Controls.Add(buttons, 2, 0);
            return bar;
        }

        static Label Caption(string text)
        {
            var l = Theme.MakeLabel(text, 9f, FontStyle.Regular, Theme.Muted);
            l.Margin = new Padding(3, 7, 3, 3);
            return l;
        }

        static NumericUpDown MakeNumber(int min, int max, int value, int step)
        {
            return new NumericUpDown
            {
                Minimum = min, Maximum = max, Value = value, Increment = step, Width = 75,
                BackColor = Theme.Input, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(3, 4, 12, 3)
            };
        }

        // ---------- Messung ----------

        void StartScan()
        {
            if (running) return;
            bool anyActive = false;
            foreach (var t in targets) if (t.Card.Addr.Text.Trim().Length > 0) anyActive = true;
            if (!anyActive)
            {
                MessageBox.Show(this, "Bitte mindestens eine Adresse eintragen.", Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            var custom = targets[CustomIndex];
            string customName = custom.Card.NameBox.Text.Trim();
            if (customName.Length == 0) custom.Card.NameBox.Text = customName = "Eigenes Ziel";
            custom.Name = customName;
            custom.PingSeries.LegendText = customName;
            foreach (var t in targets)
            {
                string addr = t.Card.Addr.Text.Trim();
                if (addr != t.Address)
                {
                    t.Address = addr;
                    t.Reset();
                    ClearSeries(t);
                }
                t.PingSeries.IsVisibleInLegend = t.Active;
                UpdateCard(t, null);
            }
            SaveSettings();
            try
            {
                recorder = new SessionRecorder(Names(), Addresses(), (int)nudInterval.Value, (int)nudTimeout.Value);
                autosave.Start();
            }
            catch (Exception ex)
            {
                recorder = null;
                MessageBox.Show(this, "Verlauf kann nicht gespeichert werden:\n" + ex.Message +
                    "\n\nDie Messung läuft trotzdem.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            running = true;
            session++;
            runStart = DateTime.Now;
            if (firstStart == DateTime.MinValue) firstStart = runStart;
            timer.Interval = (int)nudInterval.Value;
            timer.Start();
            PingAll();
            UpdateButtons();
        }

        void StopScan()
        {
            if (!running) return;
            running = false;
            timer.Stop();
            autosave.Stop();
            accumulated += DateTime.Now - runStart;
            if (recorder != null)
            {
                try { recorder.Finish(); } catch { }
                recorder = null;
            }
            UpdateButtons();
            UpdateRuntime();
            if (history != null && !history.IsDisposed) history.Reload();
        }

        void SaveProgress()
        {
            if (recorder == null) return;
            try { recorder.Flush(true); } catch { }
        }

        void ResetAll()
        {
            foreach (var t in targets)
            {
                t.Reset();
                ClearSeries(t);
                UpdateCard(t, null);
            }
            accumulated = TimeSpan.Zero;
            runStart = DateTime.Now;
            firstStart = running ? runStart : DateTime.MinValue;
            UpdateRuntime();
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
                using (var p = new Ping())
                {
                    var r = await p.SendPingAsync(t.Address, (int)nudTimeout.Value, payload, new PingOptions(64, true));
                    s.Ok = r.Status == IPStatus.Success;
                    if (s.Ok) s.Rtt = r.RoundtripTime;
                    s.Status = s.Ok ? "OK" : TranslateStatus(r.Status);
                }
            }
            catch (Exception ex)
            {
                Exception inner = ex;
                while (inner.InnerException != null) inner = inner.InnerException;
                var we = inner as System.ComponentModel.Win32Exception;
                int code = we != null ? we.NativeErrorCode : 0;
                if (code == 1231 || code == 10051)
                    s.Status = "Keine Route (kein " + (t.Address.Contains(":") ? "IPv6" : "IPv4") + "?)";
                else if (code == 1232 || code == 10065)
                    s.Status = "Host nicht erreichbar";
                else if (code == 11001)
                    s.Status = "Name nicht auflösbar";
                else
                    s.Status = "Fehler: " + inner.Message;
            }
            finally
            {
                t.Busy = false;
            }
            if (!running || mySession != session) return;
            t.Add(s);
            if (recorder != null) recorder.Add(targets.IndexOf(t), s);
            AddToChart(t, s);
            UpdateCard(t, s);
        }

        static string TranslateStatus(IPStatus status)
        {
            switch (status)
            {
                case IPStatus.TimedOut: return "Timeout";
                case IPStatus.DestinationHostUnreachable: return "Host nicht erreichbar";
                case IPStatus.DestinationNetworkUnreachable: return "Netz nicht erreichbar";
                case IPStatus.TtlExpired: return "TTL abgelaufen";
                default: return status.ToString();
            }
        }

        // ---------- Anzeige ----------

        void UpdateCard(Target t, Sample s)
        {
            var c = t.Card;
            var st = t.Total;
            if (s == null)
            {
                c.Big.Text = "– ms"; c.Big.ForeColor = Theme.Muted;
                c.Status.Text = t.Active ? "● Bereit" : "○ Inaktiv"; c.Status.ForeColor = Theme.Muted;
            }
            else if (s.Ok)
            {
                c.Big.Text = s.Rtt < 1 ? "<1 ms" : s.Rtt + " ms";
                c.Big.ForeColor = s.Rtt < 50 ? Theme.Good : s.Rtt < 100 ? Theme.Warn : Theme.Bad;
                c.Status.Text = "● Online"; c.Status.ForeColor = Theme.Good;
            }
            else
            {
                c.Big.Text = "Verlust"; c.Big.ForeColor = Theme.Bad;
                c.Status.Text = "● " + Shorten(s.Status, 24); c.Status.ForeColor = Theme.Bad;
            }

            c.Avg.Text = st.HasPing ? st.Avg.ToString("0.0") + " ms" : "–";
            c.MinMax.Text = st.HasPing ? st.Min + " / " + st.Max + " ms" : "–";
            c.Jitter.Text = st.JitterCount > 0 ? st.Jitter.ToString("0.0") + " ms" : "–";
            c.LossTotal.Text = st.Sent > 0 ? st.LossPct.ToString("0.00") + " %" : "–";
            c.LossTotal.ForeColor = Theme.Loss(st.LossPct, st.Sent);
            c.Loss60.Text = st.Sent > 0 ? t.Loss60.ToString("0.0") + " %" : "–";
            c.Loss60.ForeColor = Theme.Loss(t.Loss60, st.Sent);
            c.Counts.Text = st.Sent + " / " + st.Lost;
        }

        static string Shorten(string s, int len) { return s.Length <= len ? s : s.Substring(0, len - 1) + "…"; }

        TimeSpan ChartWindow()
        {
            switch (cbWindow.SelectedIndex)
            {
                case 0: return TimeSpan.FromMinutes(5);
                case 1: return TimeSpan.FromMinutes(15);
                case 2: return TimeSpan.FromHours(1);
                case 3: return TimeSpan.FromHours(6);
                default: return TimeSpan.MaxValue;
            }
        }

        static void ClearSeries(Target t)
        {
            t.PingSeries.Points.Clear();
            t.LossMarkers.Points.Clear();
            t.LossSeries.Points.Clear();
        }

        static void AppendPoint(Target t, Sample s)
        {
            double x = s.Time.ToOADate();
            if (s.Ok)
            {
                t.PingSeries.Points.AddXY(x, s.Rtt);
            }
            else
            {
                int i = t.PingSeries.Points.AddXY(x, 0);
                t.PingSeries.Points[i].IsEmpty = true;
                t.LossMarkers.Points.AddXY(x, 0);
            }
            t.LossSeries.Points.AddXY(x, s.Loss60);
        }

        void AddToChart(Target t, Sample s)
        {
            AppendPoint(t, s);
            var window = ChartWindow();
            if (window == TimeSpan.MaxValue) return;
            double cutoff = DateTime.Now.Subtract(window).ToOADate();
            foreach (var series in new[] { t.PingSeries, t.LossMarkers, t.LossSeries })
                while (series.Points.Count > 0 && series.Points[0].XValue < cutoff)
                    series.Points.RemoveAt(0);
        }

        void RebuildChart()
        {
            var window = ChartWindow();
            DateTime cutoff = window == TimeSpan.MaxValue ? DateTime.MinValue : DateTime.Now.Subtract(window);
            foreach (var t in targets)
            {
                ClearSeries(t);
                foreach (var s in t.Samples)
                    if (s.Time >= cutoff) AppendPoint(t, s);
            }
        }

        void UpdateButtons()
        {
            btnStart.Enabled = !running;
            btnStop.Enabled = running;
            btnStart.BackColor = running ? Theme.Input : Theme.Good;
            btnStop.BackColor = running ? Theme.Bad : Theme.Input;
            nudInterval.Enabled = !running;
            nudTimeout.Enabled = !running;
            foreach (var t in targets)
            {
                t.Card.Addr.ReadOnly = running;
                if (t.Card.NameBox != null) t.Card.NameBox.ReadOnly = running;
            }
            lblState.Text = running ? "● Messung läuft" : "● Gestoppt";
            lblState.ForeColor = running ? Theme.Good : Theme.Muted;
        }

        TimeSpan TotalRuntime()
        {
            return accumulated + (running ? DateTime.Now - runStart : TimeSpan.Zero);
        }

        void UpdateRuntime()
        {
            lblRuntime.Text = "   Laufzeit " + Theme.Duration(TotalRuntime());
        }

        // ---------- Verlauf ----------

        // Speichert den aktuellen Stand und liefert die Id der laufenden Sitzung (oder null).
        string FlushCurrent()
        {
            SaveProgress();
            return recorder == null ? null : recorder.Id;
        }

        void ShowHistory()
        {
            if (history == null || history.IsDisposed)
            {
                history = new HistoryForm(FlushCurrent);
                history.Show(this);
            }
            else
            {
                history.Reload();
                if (history.WindowState == FormWindowState.Minimized) history.WindowState = FormWindowState.Normal;
                history.Activate();
            }
        }

        // ---------- Export ----------

        void Export()
        {
            bool hasData = false;
            foreach (var t in targets) if (t.Total.Sent > 0) hasData = true;
            if (!hasData)
            {
                MessageBox.Show(this, "Noch keine Messdaten vorhanden.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            CsvExport.ExportWithDialog(this, "netzwerk-monitor_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".csv",
                chart, WriteCsv);
        }

        void WriteCsv(string path)
        {
            var meta = new List<string>
            {
                "Erster Start;" + (firstStart == DateTime.MinValue ? "" : firstStart.ToString("yyyy-MM-dd HH:mm:ss")),
                "Laufzeit;" + Theme.Duration(TotalRuntime()),
                "Intervall ms;" + nudInterval.Value + ";Timeout ms;" + nudTimeout.Value
            };
            var stats = new Stats[targets.Count];
            var samples = new List<Sample>[targets.Count];
            for (int i = 0; i < targets.Count; i++) { stats[i] = targets[i].Total; samples[i] = targets[i].Samples; }
            CsvExport.Write(path, meta, Names(), Addresses(), stats, samples);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            StopScan();
            SaveSettings();
            timer.Stop();
            clock.Stop();
            base.OnFormClosing(e);
        }
    }

    // ---------- Verlaufsfenster ----------

    public class HistoryForm : Form
    {
        readonly Func<string> flushCurrent;
        string currentId;
        List<HistoryEntry> entries = new List<HistoryEntry>();
        HistoryEntry shown;
        List<Sample>[] shownSamples;

        DataGridView list, detail;
        Chart chart;
        Label header, lblInfo;
        Button btnExport, btnDelete;
        SplitContainer split;

        public HistoryForm(Func<string> flushCurrent)
        {
            this.flushCurrent = flushCurrent;
            Text = "Netzwerk-Monitor – Verlauf";
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(1500, 900);
            MinimumSize = new Size(1000, 650);

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(8) };
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            // Kopfzeile
            var bar = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Padding = new Padding(8, 4, 8, 4) };
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var titleBox = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
            titleBox.Controls.Add(Theme.MakeLabel("Verlauf", 16f, FontStyle.Bold, Theme.Text));
            lblInfo = Theme.MakeLabel("", 9f, FontStyle.Regular, Theme.Muted);
            titleBox.Controls.Add(lblInfo);
            bar.Controls.Add(titleBox, 0, 0);
            var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right, Padding = new Padding(0, 8, 0, 0) };
            var btnRefresh = Theme.MakeButton("↻  Aktualisieren", Theme.Input);
            var btnFolder = Theme.MakeButton("Ordner öffnen", Theme.Input);
            btnDelete = Theme.MakeButton("✕  Löschen", Theme.Input);
            btnExport = Theme.MakeButton("⤓  Export", Theme.Blue);
            btnRefresh.Click += delegate { Reload(); };
            btnFolder.Click += delegate
            {
                Directory.CreateDirectory(Storage.Dir);
                System.Diagnostics.Process.Start("explorer.exe", "\"" + Storage.Dir + "\"");
            };
            btnDelete.Click += delegate { DeleteSelected(); };
            btnExport.Click += delegate { ExportSelected(); };
            buttons.Controls.AddRange(new Control[] { btnRefresh, btnFolder, btnDelete, btnExport });
            bar.Controls.Add(buttons, 1, 0);
            root.Controls.Add(bar, 0, 0);

            // Sitzungsliste oben, Details unten
            split = new SplitContainer
            {
                Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, BackColor = Theme.Bg,
                SplitterWidth = 8, Margin = new Padding(8, 4, 8, 0)
            };
            list = new DataGridView { Dock = DockStyle.Fill };
            Theme.StyleGrid(list);
            list.SelectionChanged += delegate { ShowSelected(); };
            split.Panel1.Controls.Add(list);

            var detailBox = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Theme.Bg };
            detailBox.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            detailBox.RowStyles.Add(new RowStyle(SizeType.Absolute, 155));
            detailBox.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            header = Theme.MakeLabel("Sitzung auswählen", 12f, FontStyle.Bold, Theme.Text);
            header.Margin = new Padding(4, 6, 4, 6);
            detailBox.Controls.Add(header, 0, 0);

            detail = new DataGridView { Dock = DockStyle.Fill, Margin = new Padding(0) };
            Theme.StyleGrid(detail);
            detail.RowTemplate.Height = 28;
            foreach (var c in new[] { "Ziel", "Adresse", "Ø Ping", "Min", "Max", "Jitter", "Gesendet", "Verloren", "Verlust" })
                detail.Columns.Add(c, c);
            detail.Columns[1].FillWeight = 160;
            detailBox.Controls.Add(detail, 0, 1);
            split.Panel2.Controls.Add(detailBox);
            root.Controls.Add(split, 0, 1);
            Controls.Add(root);

            Load += delegate
            {
                split.SplitterDistance = 250;
                Reload();
            };
        }

        static string PingText(Stats s)
        {
            if (!s.HasPing) return "–";
            return s.Avg.ToString("0.0") + " ms   (" + s.Min + " – " + s.Max + ")";
        }

        public void Reload()
        {
            currentId = flushCurrent();
            string selectedId = shown != null ? shown.Id : null;
            entries = HistoryEntry.LoadAll();
            lblInfo.Text = entries.Count + " Sitzung(en) · gespeichert in " + Storage.Dir;

            list.SuspendLayout();
            list.Rows.Clear();
            list.Columns.Clear();
            list.Columns.Add("date", "Datum");
            list.Columns.Add("range", "Zeitraum");
            list.Columns.Add("dur", "Dauer");
            list.Columns.Add("state", "Status");
            string[] names = { "Extern 1 · Cloudflare", "Extern 2 · Google", "FRITZ!Box", "Eigenes Ziel" };
            for (int i = 0; i < names.Length; i++)
            {
                // Feste Ziele: Name aus der neuesten Sitzung; das freie Ziel ändert seinen Namen je Sitzung.
                if (i < 3)
                    foreach (var e in entries)
                        if (e.Names.Length > i) { names[i] = e.Names[i]; break; }
                var pc = list.Columns.Add("p" + i, names[i] + "\nØ Ping (Min – Max)");
                var lc = list.Columns.Add("l" + i, "Verlust");
                list.Columns[pc].FillWeight = i >= 3 ? 210 : 150;
                list.Columns[lc].FillWeight = 70;
                list.Columns[pc].HeaderCell.Style.ForeColor = Theme.Targets[i % Theme.Targets.Length];
                list.Columns[lc].HeaderCell.Style.ForeColor = Theme.Targets[i % Theme.Targets.Length];
            }
            list.Columns[0].FillWeight = 100;
            list.Columns[1].FillWeight = 140;
            list.Columns[2].FillWeight = 70;
            list.Columns[3].FillWeight = 80;
            foreach (DataGridViewColumn c in list.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable;

            int selectRow = 0;
            foreach (var e in entries)
            {
                var row = new DataGridViewRow();
                row.CreateCells(list);
                bool live = e.Running && e.Id == currentId;
                row.Cells[0].Value = e.Start.ToString("ddd dd.MM.yyyy");
                row.Cells[1].Value = e.Start.ToString("HH:mm:ss") + " – " +
                    (e.End.Date != e.Start.Date ? e.End.ToString("dd.MM. HH:mm:ss") : e.End.ToString("HH:mm:ss"));
                row.Cells[2].Value = Theme.Duration(e.Duration);
                row.Cells[3].Value = live ? "● läuft" : e.Running ? "unvollständig" : "✓ beendet";
                row.Cells[3].Style.ForeColor = live ? Theme.Good : e.Running ? Theme.Warn : Theme.Muted;
                for (int i = 0; i < e.Stats.Length && 4 + 2 * i + 1 < row.Cells.Count; i++)
                {
                    var s = e.Stats[i];
                    row.Cells[4 + 2 * i].Value = (i >= 3 && s.Sent > 0 ? e.Names[i] + ":  " : "") + PingText(s);
                    row.Cells[5 + 2 * i].Value = s.Sent > 0 ? s.LossPct.ToString("0.00") + " %" : "–";
                    row.Cells[5 + 2 * i].Style.ForeColor = Theme.Loss(s.LossPct, s.Sent);
                    row.Cells[5 + 2 * i].Style.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
                }
                row.Tag = e;
                if (e.Id == selectedId) selectRow = list.Rows.Count;
                list.Rows.Add(row);
            }
            list.ResumeLayout();

            shown = null;
            if (list.Rows.Count > 0)
            {
                list.ClearSelection();
                list.Rows[selectRow].Selected = true;
                list.CurrentCell = list.Rows[selectRow].Cells[0];
                ShowSelected();
            }
            else
            {
                header.Text = "Noch keine Sitzungen – starte im Hauptfenster einen Scan.";
                detail.Rows.Clear();
                SetChart(null);
            }
            UpdateButtons();
        }

        HistoryEntry Selected()
        {
            return list.SelectedRows.Count == 0 ? null : list.SelectedRows[0].Tag as HistoryEntry;
        }

        void UpdateButtons()
        {
            var e = Selected();
            btnExport.Enabled = e != null;
            btnDelete.Enabled = e != null && !(e.Running && e.Id == currentId);
        }

        async void ShowSelected()
        {
            var e = Selected();
            UpdateButtons();
            if (e == null || e == shown) return;
            shown = e;
            shownSamples = null;

            header.Text = e.Start.ToString("dddd, dd.MM.yyyy") + "   ·   " + e.Start.ToString("HH:mm:ss") + " – " +
                          e.End.ToString(e.End.Date != e.Start.Date ? "dd.MM. HH:mm:ss" : "HH:mm:ss") +
                          "   ·   Dauer " + Theme.Duration(e.Duration) +
                          "   ·   Intervall " + e.Interval + " ms";

            detail.Rows.Clear();
            for (int i = 0; i < e.Stats.Length; i++)
            {
                var s = e.Stats[i];
                if (s.Sent == 0 && string.IsNullOrEmpty(e.Addrs[i])) continue;
                int r = detail.Rows.Add(e.Names[i], e.Addrs[i],
                    s.HasPing ? s.Avg.ToString("0.0") + " ms" : "–",
                    s.HasPing ? s.Min + " ms" : "–",
                    s.HasPing ? s.Max + " ms" : "–",
                    s.JitterCount > 0 ? s.Jitter.ToString("0.0") + " ms" : "–",
                    s.Sent, s.Lost,
                    s.Sent > 0 ? s.LossPct.ToString("0.00") + " %" : "–");
                detail.Rows[r].Cells[0].Style.ForeColor = Theme.Targets[i % Theme.Targets.Length];
                detail.Rows[r].Cells[8].Style.ForeColor = Theme.Loss(s.LossPct, s.Sent);
                detail.Rows[r].Cells[8].Style.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            }
            detail.ClearSelection();

            List<Sample>[] samples;
            try { samples = await Task.Run(() => e.LoadSamples()); }
            catch { samples = null; }
            if (shown != e) return;
            shownSamples = samples;
            SetChart(e);
        }

        void SetChart(HistoryEntry e)
        {
            var detailBox = (TableLayoutPanel)detail.Parent;
            if (chart != null) { detailBox.Controls.Remove(chart); chart.Dispose(); chart = null; }
            if (e == null || shownSamples == null) return;

            chart = ChartFactory.Create(e.Names, "Ø Ping (ms)", "Verlust %");
            chart.Margin = new Padding(0, 8, 0, 0);
            var span = e.End - e.Start;
            string fmt = span.TotalHours > 20 ? "dd.MM. HH:mm" : span.TotalMinutes > 10 ? "HH:mm" : "HH:mm:ss";
            foreach (var area in chart.ChartAreas) area.AxisX.LabelStyle.Format = fmt;

            // Lange Sitzungen in max. ~600 Zeitabschnitte zusammenfassen (Ø Ping + Verlust je Abschnitt).
            long bucket = Math.Max(TimeSpan.FromMilliseconds(Math.Max(e.Interval, 200)).Ticks, span.Ticks / 600 + 1);
            for (int i = 0; i < shownSamples.Length; i++)
            {
                var ping = chart.Series["p" + i];
                var loss = chart.Series["l" + i];
                var marks = chart.Series["m" + i];
                ping.IsVisibleInLegend = e.Stats[i].Sent > 0;
                var buckets = new SortedDictionary<long, double[]>(); // sum, ok, total
                foreach (var s in shownSamples[i])
                {
                    long b = (s.Time.Ticks - e.Start.Ticks) / bucket;
                    double[] acc;
                    if (!buckets.TryGetValue(b, out acc)) buckets[b] = acc = new double[3];
                    acc[2]++;
                    if (s.Ok) { acc[0] += s.Rtt; acc[1]++; }
                }
                foreach (var kv in buckets)
                {
                    double x = new DateTime(e.Start.Ticks + kv.Key * bucket + bucket / 2).ToOADate();
                    var acc = kv.Value;
                    if (acc[1] > 0) ping.Points.AddXY(x, acc[0] / acc[1]);
                    else { int p = ping.Points.AddXY(x, 0); ping.Points[p].IsEmpty = true; }
                    double lossPct = 100.0 * (acc[2] - acc[1]) / acc[2];
                    loss.Points.AddXY(x, lossPct);
                    if (lossPct > 0) marks.Points.AddXY(x, 0);
                }
            }
            detailBox.Controls.Add(chart, 0, 2);
        }

        void ExportSelected()
        {
            var e = shown;
            if (e == null || chart == null) return;
            CsvExport.ExportWithDialog(this, "netzwerk-monitor_" + e.Id + ".csv", chart, path =>
            {
                var samples = shownSamples ?? e.LoadSamples();
                var meta = new List<string>
                {
                    "Sitzung;" + e.Start.ToString("yyyy-MM-dd HH:mm:ss") + ";bis;" + e.End.ToString("yyyy-MM-dd HH:mm:ss"),
                    "Dauer;" + Theme.Duration(e.Duration),
                    "Intervall ms;" + e.Interval + ";Timeout ms;" + e.Timeout
                };
                CsvExport.Write(path, meta, e.Names, e.Addrs, e.Stats, samples);
            });
        }

        void DeleteSelected()
        {
            var e = Selected();
            if (e == null || (e.Running && e.Id == currentId)) return;
            var answer = MessageBox.Show(this, "Sitzung vom " + e.Start.ToString("dd.MM.yyyy HH:mm:ss") +
                " endgültig löschen?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes) return;
            try { e.Delete(); }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Löschen fehlgeschlagen:\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            shown = null;
            Reload();
        }
    }

    public static class Program
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        [STAThread]
        public static void Main()
        {
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            try { Application.SetCompatibleTextRenderingDefault(false); } catch (InvalidOperationException) { }
            Application.Run(new MainForm());
        }
    }
}
