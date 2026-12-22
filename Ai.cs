using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

// What Claude Code used, counted from the logs it keeps on this PC. Only numbers are read out of them, nothing is sent anywhere.
public static class AiUsage
{
    public class Use { public DateTime Time; public string Model; public long Fresh, Out, Cached; } // Fresh: read for the first time
    static readonly Dictionary<string, Use> all = new Dictionary<string, Use>(); // by message id: one message fills several log lines
    static readonly Dictionary<string, long> done = new Dictionary<string, long>(); // how far each file has been read
    static bool busy; public static bool Ready; public static event Action Changed;
    public static readonly string Folder = Path.Combine(Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude"), "projects");
    static readonly Regex id = new Regex("\"id\":\"(msg_[^\"]+)\""), model = new Regex("\"model\":\"([^\"]+)\""), when = new Regex("\"timestamp\":\"([^\"]+)\"");

    public static Use Read(string line, out string key)
    {
        key = null;
        int u = line.IndexOf("\"usage\":{\"", StringComparison.Ordinal); // inside a text the quotes would be escaped, so this is the real thing
        if (u < 0 || line.IndexOf("\"type\":\"assistant\"", StringComparison.Ordinal) < 0) return null;
        Match i = id.Match(line), m = model.Match(line), t = when.Match(line, u);
        if (!t.Success) t = when.Match(line);
        DateTime at;
        if (!i.Success || !t.Success || !DateTime.TryParse(t.Groups[1].Value, CultureInfo.InvariantCulture, DateTimeStyles.None, out at)) return null;
        Func<string, long> n = delegate(string name)
        {
            int p = line.IndexOf("\"" + name + "\":", u, StringComparison.Ordinal); if (p < 0) return 0;
            long v = 0; for (p += name.Length + 3; p < line.Length && char.IsDigit(line[p]); p++) v = v * 10 + line[p] - '0';
            return v;
        };
        key = i.Groups[1].Value;
        return new Use { Time = at, Model = m.Groups[1].Value, Fresh = n("input_tokens") + n("cache_creation_input_tokens"), Cached = n("cache_read_input_tokens"), Out = n("output_tokens") };
    }
    public static void Refresh()
    {
        if (busy) return;
        busy = true;
        Task.Run(delegate
        {
            try
            {
                var from = DateTime.Now.Date.AddDays(-6);
                if (Directory.Exists(Folder))
                    foreach (var f in new DirectoryInfo(Folder).GetFiles("*.jsonl", SearchOption.AllDirectories))
                    {
                        long at; done.TryGetValue(f.FullName, out at);
                        if (f.LastWriteTime < from || f.Length <= at) continue;
                        using (var s = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16)) done[f.FullName] = at + Lines(s, at);
                    }
                lock (all) { foreach (var k in all.Where(x => x.Value.Time < from).Select(x => x.Key).ToList()) all.Remove(k); Ready = true; }
            }
            catch (IOException) { } // a log being moved: next time
            catch (UnauthorizedAccessException) { }
            busy = false;
            if (Changed != null) Changed();
        });
    }
    static long Lines(FileStream s, long at) // returns the bytes used up, always whole lines
    {
        s.Position = at; long used = 0;
        var line = new MemoryStream(); var b = new byte[1 << 16]; int n;
        while ((n = s.Read(b, 0, b.Length)) > 0)
        {
            int start = 0;
            for (int i = Array.IndexOf(b, (byte)10, 0, n); i >= 0; i = Array.IndexOf(b, (byte)10, start, n - start))
            {
                line.Write(b, start, i - start + 1); used += line.Length; start = i + 1;
                string key; var u = line.Length > 200 ? Read(Encoding.UTF8.GetString(line.GetBuffer(), 0, (int)line.Length), out key) : Read("", out key);
                if (u != null) lock (all) all[key] = u;
                line.SetLength(0);
            }
            line.Write(b, start, n - start);
        }
        return used;
    }
    // How much of the Claude plan is used. Claude only tells its own add-ons; the Token Optimizer add-on writes it down here.
    // shortcut: needs that add-on, read another source when there is an official one on disk
    public class Limit { public double Used; public DateTime? Reset; }
    public static Limit[] Limits; public static DateTime LimitsAt; // 5 hours, week; null: not known
    public static Limit[] ParseLimits(string json, DateTime now)
    {
        var all = new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>; object o;
        var r = all != null && all.TryGetValue("rate-limits", out o) ? o as Dictionary<string, object> : null;
        if (r == null) return null;
        Func<string, Limit> one = delegate(string name)
        {
            object v; var d = r.TryGetValue(name, out v) ? v as Dictionary<string, object> : null; if (d == null || !d.TryGetValue("percentUsed", out v) || v == null) return null;
            var l = new Limit { Used = Convert.ToDouble(v, CultureInfo.InvariantCulture) }; DateTime t;
            if (d.TryGetValue("resetsAt", out v) && v is string && DateTime.TryParse((string)v, CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) l.Reset = t;
            if (l.Reset < now) { l.Used = 0; l.Reset = null; } // started again since
            return l;
        };
        var both = new[] { one("fiveHour"), one("week") };
        return both[0] == null && both[1] == null ? null : both;
    }
    public static void ReadLimits()
    {
        try
        {
            var dir = new DirectoryInfo(Path.Combine(Path.GetDirectoryName(Folder), "plugins", "store")); if (!dir.Exists) return;
            var f = dir.GetFiles("token-optimizer*.json").OrderByDescending(x => x.LastWriteTime).FirstOrDefault(); if (f == null) return;
            var got = ParseLimits(File.ReadAllText(f.FullName), DateTime.Now); if (got != null) { Limits = got; LimitsAt = f.LastWriteTime; }
        }
        catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is FormatException || e is InvalidCastException || e is InvalidOperationException)) throw; } // being written just now: next time
    }
    public static List<Use> Since(DateTime t) { lock (all) return all.Values.Where(u => u.Time >= t).ToList(); }
    public static long Sum(IEnumerable<Use> l) { return l.Sum(u => u.Fresh + u.Out); }
    public static string Short(long n) { return n >= 1000000 ? (n / 1e6).ToString("0.0") + "M" : n >= 1000 ? Math.Round(n / 1e3) + "K" : n.ToString(); }
    public static string Name(string m) // claude-opus-5-6 -> Opus 5.6
    {
        var p = m.Split('-');
        return p.Length < 3 || p[0] != "claude" ? m : char.ToUpper(p[1][0]) + p[1].Substring(1) + " " + string.Join(".", p.Skip(2).TakeWhile(x => x.Length < 3));
    }
}

public class AiPanel : GlassPanel
{
    readonly StackPanel page = new StackPanel();
    public AiPanel(Dock d, Settings s) : base(d, s, "Electron AI usage", 390, 608)
    {
        Row(Body, page, 0, Star);
        var links = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(-4, 0, -4, 0) };
        foreach (var x in new[] { new[] { "Claude plan limits", "https://claude.ai/settings/usage" }, new[] { "ChatGPT Codex limits", "https://chatgpt.com/codex/settings/usage" } })
        { var y = x; var b = Btn(y[0], y[0], delegate { Close(); Apps.Launch(y[1], "the browser"); }, "Chip"); b.Margin = new Thickness(4, 0, 4, 0); b.HorizontalContentAlignment = HorizontalAlignment.Center; links.Children.Add(b); }
        Row(Body, links, 1, Auto);
        Action changed = delegate { Dispatcher.BeginInvoke((Action)Draw); };
        AiUsage.Changed += changed; Closed += delegate { AiUsage.Changed -= changed; };
        Draw(); Every(15, AiUsage.Refresh);
    }
    void Draw()
    {
        page.Children.Clear();
        AiUsage.ReadLimits(); page.Children.Add(Dock.Text("Claude plan", 16, true, "TextBrush"));
        var lim = AiUsage.Limits; var plan = new StackPanel();
        if (lim == null) { var none = Dock.Text("Not known yet. It comes from the Token Optimizer add-on in Claude Code.", 12, false, "SubBrush"); none.TextWrapping = TextWrapping.Wrap; plan.Children.Add(none); }
        else for (int i = 0; i < 2; i++)
        {
            var l = lim[i]; if (l == null) continue;
            var r = new DockPanel(); var v = Dock.Text(Math.Round(l.Used) + "% used", 13, true, "TextBrush"); DockPanel.SetDock(v, System.Windows.Controls.Dock.Right); r.Children.Add(v);
            r.Children.Add(Dock.Text((i == 0 ? "5 hours" : "Week") + (l.Reset == null ? "" : ", resets " + l.Reset.Value.ToString(l.Reset.Value.Date == DateTime.Today ? "t" : "ddd HH:mm")), 13, false, "TextBrush")); plan.Children.Add(r);
            var p = new ProgressBar { Height = 7, Maximum = 100, Value = l.Used, Margin = new Thickness(0, 5, 0, i == 0 ? 10 : 0), Style = (Style)Application.Current.Resources["Bar"] }; if (l.Used >= 90) p.Resources["AccentBrush"] = Dock.B("#FF453A"); plan.Children.Add(p);
        }
        var pc = Card(plan, 12); pc.Margin = new Thickness(0, 8, 0, 14); if (lim != null) pc.ToolTip = "Last updated " + AiUsage.LimitsAt.ToString("g"); page.Children.Add(pc);
        page.Children.Add(Dock.Text("Claude Code on this PC", 16, true, "TextBrush"));
        var note = Dock.Text(!Directory.Exists(AiUsage.Folder) ? "Claude Code has not been used on this PC yet." : !AiUsage.Ready ? "Counting..." : "Tokens written and newly read. Re-read ones are not counted.", 12, false, "SubBrush"); note.Margin = new Thickness(0, 2, 0, 12); note.TextWrapping = TextWrapping.Wrap; page.Children.Add(note);
        var three = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(-4, 0, -4, 10) };
        var week = AiUsage.Since(DateTime.Today.AddDays(-6));
        foreach (var x in new[] { Tuple.Create("Last 5 hours", AiUsage.Since(DateTime.Now.AddHours(-5))), Tuple.Create("Today", AiUsage.Since(DateTime.Today)), Tuple.Create("7 days", week) })
        {
            var sp = new StackPanel(); sp.Children.Add(Dock.Text(x.Item1, 11.5, false, "SubBrush")); sp.Children.Add(Dock.Text(AiUsage.Short(AiUsage.Sum(x.Item2)), 21, true, "TextBrush")); sp.Children.Add(Dock.Text(x.Item2.Count + " replies", 11.5, false, "SubBrush"));
            var c = Card(sp, 11); c.Margin = new Thickness(4, 0, 4, 0); three.Children.Add(c);
        }
        page.Children.Add(three);
        var days = Enumerable.Range(0, 7).Select(i => DateTime.Today.AddDays(i - 6)).Select(t => Tuple.Create(t, AiUsage.Sum(week.Where(u => u.Time.Date == t)))).ToList(); double top = Math.Max(1, days.Max(x => x.Item2));
        var bars = new System.Windows.Controls.Primitives.UniformGrid { Columns = 7, Height = 122 };
        foreach (var x in days)
        {
            var g = new DockPanel { ToolTip = x.Item1.ToString("D") + ": " + x.Item2.ToString("N0") + " tokens", Background = Brushes.Transparent, LastChildFill = false };
            var day = Dock.Text(x.Item1.ToString("ddd"), 11, x.Item1 == DateTime.Today, "SubBrush"); day.HorizontalAlignment = HorizontalAlignment.Center; day.Margin = new Thickness(0, 5, 0, 0);
            var bar = new Border { Height = x.Item2 == 0 ? 2 : Math.Max(4, 78 * x.Item2 / top), Margin = new Thickness(9, 2, 9, 0), CornerRadius = new CornerRadius(4) }; bar.SetResourceReference(Border.BackgroundProperty, x.Item1 == DateTime.Today ? "AccentBrush" : "AccentSoft");
            var num = Dock.Text(x.Item2 == 0 ? "" : AiUsage.Short(x.Item2), 10.5, false, "TextBrush"); num.HorizontalAlignment = HorizontalAlignment.Center;
            foreach (var e in new FrameworkElement[] { day, bar, num }) { DockPanel.SetDock(e, System.Windows.Controls.Dock.Bottom); g.Children.Add(e); }
            bars.Children.Add(g);
        }
        page.Children.Add(Card(bars, 10));
        var models = new StackPanel();
        foreach (var x in week.GroupBy(u => AiUsage.Name(u.Model)).Select(g => Tuple.Create(g.Key, AiUsage.Sum(g))).Where(g => g.Item2 > 0).OrderByDescending(g => g.Item2).Take(4))
        {
            var r = new DockPanel { Margin = new Thickness(2, 3, 2, 3) }; var v = Dock.Text(AiUsage.Short(x.Item2), 13, true, "TextBrush"); DockPanel.SetDock(v, System.Windows.Controls.Dock.Right); r.Children.Add(v); r.Children.Add(Dock.Text(x.Item1, 13, false, "TextBrush")); models.Children.Add(r);
        }
        if (models.Children.Count > 0) { var c = Card(models, 10); c.Margin = new Thickness(0, 10, 0, 0); page.Children.Add(c); }
    }
}
