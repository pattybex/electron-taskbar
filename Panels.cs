using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using Path = System.IO.Path;

// Liquid glass from a still picture: blur the middle, bend the picture at the rim like a lens, light the edge.
public static class Glass
{
    public static void Box(byte[] a, byte[] tmp, int w, int h, int r)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            Line(a, tmp, w, h, r, 4, w * 4);
            Line(tmp, a, h, w, r, w * 4, 4);
        }
    }
    static void Line(byte[] s, byte[] d, int n, int lines, int r, int step, int next)
    {
        r = Math.Min(r, n - 1);
        System.Threading.Tasks.Parallel.For(0, lines, l =>
        {
            for (int c = 0; c < 3; c++)
            {
                int o = l * next + c, sum = 0;
                for (int i = -r; i <= r; i++) sum += s[o + Math.Max(0, Math.Min(n - 1, i)) * step];
                for (int i = 0; i < n; i++)
                {
                    d[o + i * step] = (byte)(sum / (2 * r + 1));
                    sum += s[o + Math.Min(n - 1, i + r + 1) * step] - s[o + Math.Max(0, i - r) * step];
                }
            }
        });
    }
    public static BitmapSource Make(byte[] px, int w, int h, double radius, double blur, bool rim = true) // rim: the bent, lit edge
    {
        var soft = (byte[])px.Clone(); var tmp = new byte[px.Length]; var res = new byte[px.Length];
        if (blur >= 1) Box(soft, tmp, w, h, (int)blur);
        Box(px, tmp, w, h, 1);
        double band = Math.Min(26, h / 3.0), cx = w / 2.0, cy = h / 2.0;
        radius = Math.Max(1, Math.Min(radius, Math.Min(cx, cy)));
        System.Threading.Tasks.Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                int o = (y * w + x) * 4;
                double dx = x + .5 - cx, dy = y + .5 - cy, qx = Math.Abs(dx) - (cx - radius), qy = Math.Abs(dy) - (cy - radius), nx = 0, ny = 0, depth;
                if (qx > 0 && qy > 0) { double len = Math.Sqrt(qx * qx + qy * qy); depth = radius - len; nx = Math.Sign(dx) * qx / len; ny = Math.Sign(dy) * qy / len; }
                else if (qx > qy) { depth = radius - qx; nx = Math.Sign(dx); }
                else { depth = radius - qy; ny = Math.Sign(dy); }
                double t = !rim || depth >= band ? 0 : 1 - Math.Max(0, depth) / band;
                res[o + 3] = 255;
                if (t == 0) { res[o] = soft[o]; res[o + 1] = soft[o + 1]; res[o + 2] = soft[o + 2]; continue; }
                double shift = t * t * band * 1.8;
                int sx = Math.Max(0, Math.Min(w - 1, (int)(x - nx * shift))), sy = Math.Max(0, Math.Min(h - 1, (int)(y - ny * shift))), q = (sy * w + sx) * 4;
                double lit = Math.Pow(t, 5) * Math.Abs(nx * .5 + ny * .86) * 95, mix = t * .8;
                for (int c = 0; c < 3; c++) res[o + c] = (byte)Math.Min(255, soft[q + c] * (1 - mix) + px[q + c] * mix + lit);
            }
        });
        var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, res, w * 4);
        b.Freeze();
        return b;
    }
    public static BitmapSource Soft(System.Drawing.Bitmap full, int blur)
    {
        int w = full.Width, h = full.Height, sw = Math.Max(2, w / 4), sh = Math.Max(2, h / 4);
        using (var b = new System.Drawing.Bitmap(sw, sh, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
        {
            using (var g = System.Drawing.Graphics.FromImage(b)) { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Bilinear; g.DrawImage(full, 0, 0, sw, sh); }
            var d = b.LockBits(new System.Drawing.Rectangle(0, 0, sw, sh), System.Drawing.Imaging.ImageLockMode.ReadOnly, b.PixelFormat);
            var px = new byte[sw * sh * 4]; System.Runtime.InteropServices.Marshal.Copy(d.Scan0, px, 0, px.Length); b.UnlockBits(d);
            Box(px, new byte[px.Length], sw, sh, blur);
            var s = BitmapSource.Create(sw, sh, 96, 96, PixelFormats.Bgr32, null, px, sw * 4); s.Freeze();
            return s;
        }
    }
    public static BitmapSource Blurred(BitmapSource s) // small, and soft
    {
        int w = s.PixelWidth, h = s.PixelHeight, sw = Math.Max(2, w / 4), sh = Math.Max(2, h / 4), n = 0; var px = new byte[w * h * 4]; var o = new byte[sw * sh * 4]; s.CopyPixels(px, w * 4, 0);
        for (int y = 0; y < sh; y++) for (int x = 0; x < sw; x++, n += 4) for (int c = 0; c < 3; c++)
        { int a = Math.Min(h - 3, y * 4) * w * 4 + Math.Min(w - 3, x * 4) * 4 + c, b = a + w * 8; if (w > 8 && h > 8) o[n + c] = (byte)((px[a] + px[a + 8] + px[b] + px[b + 8]) / 4); }
        Box(o, new byte[o.Length], sw, sh, 3);
        var r = BitmapSource.Create(sw, sh, 96, 96, PixelFormats.Bgr32, null, o, sw * 4); r.Freeze(); return r;
    }
    public static BitmapSource Picture(int x, int y, int w, int h) // the screen as it is now, in one copy
    {
        using (var b = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
        {
            using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen(x, y, 0, 0, b.Size);
            var d = b.LockBits(new System.Drawing.Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadOnly, b.PixelFormat);
            var s = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, d.Scan0, d.Stride * h, d.Stride);
            b.UnlockBits(d); s.Freeze();
            return s;
        }
    }
}

// What lies behind the bar: as it is, very blurred, and how bright it is.
public class Backdrop
{
    public readonly BitmapSource Sharp, Soft; public readonly long Sum; readonly double mean, high;
    static byte[] spare; // kept for the next picture: megabytes of rubbish each time would make the animations stop for breath
    public static Backdrop Screen(int x, int y, int w, int h, int blur)
    {
        var b = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen(x, y, 0, 0, b.Size);
        return new Backdrop(b, blur);
    }
    public Backdrop(System.Drawing.Bitmap from, int blur)
    {
        int w = from.Width, h = from.Height;
        using (var b = from)
        {
            Soft = Glass.Soft(b, 3);
            var d = b.LockBits(new System.Drawing.Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadOnly, b.PixelFormat);
            int size = w * h * 4; var px = System.Threading.Interlocked.Exchange(ref spare, null); if (px == null || px.Length < size) px = new byte[size]; System.Runtime.InteropServices.Marshal.Copy(d.Scan0, px, 0, size); b.UnlockBits(d);
            var many = new int[256]; int n = 0;
            for (int i = 0; i < size; i += 4 * 7) { int l = (px[i] * 11 + px[i + 1] * 59 + px[i + 2] * 30) / 100; many[l]++; n++; mean += l; Sum = Sum * 31 + px[i] + px[i + 1] * 256 + px[i + 2] * 65536; }
            mean /= n * 255.0; int top = 255, left = n / 10; while (top > 0 && (left -= many[top]) > 0) top--; high = top / 255.0; // a tenth is brighter than this
            if (blur >= 1) Glass.Box(px, new byte[size], w, h, blur);
            Sharp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, w * 4); Sharp.Freeze(); spare = px;
        }
    }
    public double Dim(bool white) { return white ? Math.Min(1, .3 / Math.Max(.01, 1 - mean)) : Math.Min(1, Math.Min(.4 / Math.Max(.01, mean), .5 / Math.Max(.01, high))); } // white words must stay readable over a white page
}

public class GlassPanel : Window
{
    protected readonly Settings S;
    protected readonly Dock D;
    protected readonly Grid Body = new Grid { Margin = new Thickness(18) };
    public bool Hold; // keep open while a drag or a file dialog has the focus
    public bool Keep; public Action Gone; // Keep: put away instead of closed, so it is there at once the next time. Gone: out of sight
    public bool Leaving { get { return closing; } }
    bool closing, gone, drawn, blink; int turn; IntPtr hwnd; double dpi = 1, age; int x, y; Vector way; // way: where it comes from
    readonly Spring rest = new Spring(1) { To = 0 }; // 1 at the start, 0 in place
    readonly List<FrameworkElement> cards = new List<FrameworkElement>(); // Cascade: what comes in one after another, from the bar outwards

    public GlassPanel(Dock d, Settings s, string title, double w, double h)
    {
        D = d; S = s; Title = title; Width = w; Height = Math.Min(h, d.Area.Height - d.BarHeight - 40);
        WindowStyle = WindowStyle.None; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false; Topmost = true; UseLayoutRounding = true;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = 13;
        SetResourceReference(ForegroundProperty, "TextBrush");
        Content = Body;
        SourceInitialized += delegate
        {
            hwnd = new WindowInteropHelper(this).Handle;
            var src = HwndSource.FromHwnd(hwnd); src.CompositionTarget.BackgroundColor = Colors.Transparent; src.AddHook(Behind);
            Native.Blur(hwnd, Tone(S));
        };
        Closing += Sink; Closed += delegate { gone = true; if (Gone != null) Gone(); }; ContentRendered += delegate { drawn = true; };
        Deactivated += delegate { if (!Hold && !closing) Close(); };
        KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Escape && !e.Handled) Close(); };
    }

    // Windows puts a window that gets the focus in front of everything; this one goes right behind the bar instead.
    IntPtr Behind(IntPtr h, int m, IntPtr w, IntPtr l, ref bool handled)
    {
        if (m == 0x46 && (System.Runtime.InteropServices.Marshal.ReadInt32(l, 32) & 4) == 0) System.Runtime.InteropServices.Marshal.WriteIntPtr(l, 8, D.Handle); // WM_WINDOWPOSCHANGING, with a new place in the order
        return IntPtr.Zero;
    }
    public static Color Tone(Settings s)
    {
        var c = ((SolidColorBrush)Application.Current.Resources["TintBrush"]).Color;
        c.A = (byte)Math.Max(s.Style == "White" ? 150 : 60, c.A * .8); // see-through, but text stays readable
        return c;
    }
    public void OpenAt(double centre)
    {
        bool top = S.Position == "Top";
        dpi = PresentationSource.FromVisual(D).CompositionTarget.TransformToDevice.M11;
        double left = Math.Max(D.Area.X + 12, Math.Min(D.Area.Right - 12 - Width, centre - Width / 2)), up = top ? D.BarTop + D.BarHeight + 4 : D.BarTop - Height - 4;
        x = (int)(left * dpi); y = (int)(up * dpi);
        bool move = S.PanelFx != "Off" && SystemParameters.ClientAreaAnimation;
        way = S.PanelFx == "Fade" ? new Vector() : S.PanelFx == "Side" ? new Vector(-110, 0) : new Vector(0, (top ? -1 : 1) * (S.PanelFx == "Spring" ? 90 : S.PanelFx == "Cascade" ? 22 : 60));
        if (!move) way = new Vector();
        turn++; bool back = closing && IsVisible; closing = false; IsHitTestVisible = true; // back: it was still on its way out
        if (!back) { rest.X = move ? 1 : 0; rest.V = age = 0; Left = left + way.X; Top = up + way.Y; Body.Opacity = move ? 0 : 1; }
        Together(); if (move) { if (S.PanelFx == "Cascade" && !back) Deal(top); if (cards.Count == 0) Body.CacheMode = Flat(); if (drawn) Loop.Run(Rise); else ContentRendered += delegate { Loop.Run(Rise); }; } // only once the content is there, so the first frames are not lost to building it
        Show();
        D.Front(); // the bar stays in front, the panel comes up from behind it
        Native.TakeFocus(hwnd);
        Activate();
    }
    public void Prepare() // draws it once, far outside the screen
    {
        Keep = true; ShowActivated = false; WindowStartupLocation = WindowStartupLocation.Manual; Left = -20000; Top = 0;
        ContentRendered += delegate { if (Left < -19000) Hide(); };
        Show();
    }
    void Deal(bool top)
    {
        foreach (FrameworkElement c in Body.Children) if (c.IsVisible || !IsVisible) if (c.RenderTransform == Transform.Identity || c.RenderTransform == null) cards.Add(c);
        cards.Sort((a, b) => Grid.GetRow(a).CompareTo(Grid.GetRow(b)) * (top ? 1 : -1));
        foreach (var c in cards) { c.CacheMode = Flat(); c.Opacity = 0; c.RenderTransformOrigin = new Point(.5, top ? 0 : 1); c.RenderTransform = new TransformGroup { Children = { new ScaleTransform(), new TranslateTransform() } }; }
    }
    void Together() { foreach (var c in cards) { c.CacheMode = null; c.Opacity = 1; c.RenderTransform = Transform.Identity; } cards.Clear(); }
    bool Dealt() // each card swings into its place a moment after the one before it
    {
        double last = 0; for (int i = 0; i < cards.Count; i++)
        {
            double t = Math.Max(0, age - .012 - i * .042), k = last = Math.Exp(-15 * t) * (Math.Cos(13 * t) + 1.15 * Math.Sin(13 * t)); var both = ((TransformGroup)cards[i].RenderTransform).Children;
            cards[i].Opacity = Goo.Smooth(t / .13); ((TranslateTransform)both[1]).Y = Math.Sign(way.Y) * 58 * k; var s = (ScaleTransform)both[0]; s.ScaleX = s.ScaleY = 1 - .07 * k;
        }
        return age < .4 + cards.Count * .042;
    }
    protected virtual void Stowed() { }
    // Moves the window itself: Windows does that without anything having to be drawn again.
    void At(double k) { if (way.X != 0 || way.Y != 0) Native.SetWindowPos(hwnd, IntPtr.Zero, x + (int)Math.Round(way.X * k * dpi), y + (int)Math.Round(way.Y * k * dpi), 0, 0, 0x15); }
    BitmapCache Flat() { return Goo.Ice(new BitmapCache(dpi)); } // one picture while it moves and fades, instead of drawing everything again for each frame
    bool Rise(double dt)
    {
        if (closing) return false;
        bool busy = false;
        for (int i = 0, n = Loop.Steps(dt); i < n; i++) busy = S.PanelFx == "Spring" ? rest.Step(dt / n, 260, 20) : rest.Step(dt / n, 700, 51);
        age += dt; blink = !blink; Body.Opacity = Math.Max(Body.Opacity, Goo.Smooth(age / .11)) - (busy && blink ? .0005 : 0); At(rest.X); // blink: WPF naps for 16 ms after a frame in which nothing changed, and does not see that the window moves
        if (cards.Count > 0 && Dealt()) return true;
        if (busy || age < .11) return true;
        Together(); Body.Opacity = 1; Body.CacheMode = null; return false;
    }
    void Sink(object o, System.ComponentModel.CancelEventArgs e) // back behind the bar, then really close
    {
        bool animate = !closing && IsVisible && S.PanelFx != "Off" && SystemParameters.ClientAreaAnimation;
        closing = true;
        if (Keep) e.Cancel = true;
        if (!animate) { if (Keep) Stow(); return; }
        int me = ++turn; e.Cancel = true; IsHitTestVisible = false; Body.CacheMode = Flat(); double from = rest.X, t = 0, seen = Body.Opacity;
        Loop.Run(delegate(double dt)
        {
            if (gone || me != turn) return false;
            t += dt / .12; Body.Opacity = seen * (1 - Goo.Smooth(t)); At(from + .5 * Goo.Clamp(t) * Goo.Clamp(t));
            if (t >= 1) Close();
            return t < 1;
        });
    }
    void Stow()
    {
        Hide(); Together(); Body.CacheMode = null; if (Gone != null) Gone();
        Dispatcher.BeginInvoke((Action)delegate { if (!IsVisible && Keep) Stowed(); }, DispatcherPriority.ApplicationIdle);
    }
    protected DispatcherTimer Every(double seconds, Action a)
    {
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        t.Tick += delegate { a(); };
        Closed += delegate { t.Stop(); };
        t.Start(); a();
        return t;
    }
    // Runs slow system calls off the UI thread; a missing device or service just leaves the control as it was.
    protected async void Bg<T>(Func<T> get, Action<T> use)
    {
        T v;
        try { v = await Task.Run(get); } catch (Exception e) { App.Log(e); return; }
        if (!closing) use(v);
    }

    protected static Button Btn(object content, string name, Action click, string style = "Flat")
    {
        var b = new Button { Content = content, Style = (Style)Application.Current.Resources[style] };
        AutomationProperties.SetName(b, name);
        if (click != null) b.Click += delegate { click(); };
        return b;
    }
    protected static Button IconBtn(string glyph, string name, Action click)
    {
        var g = Dock.Glyph(glyph, 14); g.Margin = new Thickness(0);
        var b = Btn(g, name, click); b.Width = b.Height = 34; b.ToolTip = name;
        return b;
    }
    protected static Border Card(UIElement child, double pad)
    {
        var b = new Border { CornerRadius = new CornerRadius(16), Padding = new Thickness(pad), BorderThickness = new Thickness(1), Child = child };
        b.SetResourceReference(Border.BackgroundProperty, "CardBrush"); b.SetResourceReference(Border.BorderBrushProperty, "CardStroke");
        return b;
    }
    protected static TextBox Input(string hint, double size, out UIElement view)
    {
        var t = new TextBox { Style = (Style)Application.Current.Resources["Plain"], FontSize = size, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(t, hint);
        var h = Dock.Text(hint, size, false, "SubBrush"); h.IsHitTestVisible = false; h.Margin = new Thickness(3, 0, 0, 0);
        t.TextChanged += delegate { h.Visibility = t.Text == "" ? Visibility.Visible : Visibility.Hidden; };
        var g = new Grid(); g.Children.Add(h); g.Children.Add(t);
        view = g;
        return t;
    }
    protected static void Row(Grid g, UIElement e, int row, GridLength h)
    {
        g.RowDefinitions.Add(new RowDefinition { Height = h }); Grid.SetRow(e, row); g.Children.Add(e);
    }
    protected static readonly GridLength Auto = GridLength.Auto, Star = new GridLength(1, GridUnitType.Star);
}

public class StartMenu : GlassPanel
{
    readonly bool compact; // the search window: same thing without tabs and footer
    readonly TextBox search;
    readonly StackPanel tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 10) };
    readonly StackPanel page = new StackPanel();
    readonly ScrollViewer scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
    string tab = "My groups";
    readonly List<Button> results = new List<Button>();
    int selected, generation;
    Point press; bool pressed;

    static readonly string[,] settings = {
        { "Display settings", "display" }, { "Sound settings", "sound" }, { "Bluetooth and devices", "bluetooth" }, { "Network and internet", "network" },
        { "Wi-Fi settings", "network-wifi" }, { "Personalisation", "personalization" }, { "Wallpaper and background", "personalization-background" }, { "Installed apps", "appsfeatures" },
        { "Default apps", "defaultapps" }, { "Startup apps", "startupapps" }, { "Windows Update", "windowsupdate" }, { "Storage", "storagesense" },
        { "Power settings", "powersleep" }, { "Mouse settings", "mousetouchpad" }, { "Keyboard settings", "typing" }, { "Privacy settings", "privacy" }, { "Date and time", "dateandtime" }, { "Notifications", "notifications" } };

    public StartMenu(Dock d, Settings s, bool compactMode) : base(d, s, compactMode ? "Electron search" : "Electron menu", compactMode ? 640 : 780, compactMode ? 470 : 720)
    {
        compact = compactMode;
        UIElement view;
        search = Input("Search apps, games, files and the web", 15, out view);
        var row = new DockPanel();
        var gl = Dock.Glyph("\uE721", 17); gl.Margin = new Thickness(2, 0, 12, 0);
        row.Children.Add(gl); row.Children.Add(view);
        var box = Card(row, 0); box.Padding = new Thickness(16, 0, 16, 0); box.Height = 50; box.CornerRadius = new CornerRadius(25);
        Row(Body, box, 0, Auto);
        Row(Body, tabs, 1, Auto);
        scroll.Content = page; page.Margin = new Thickness(0, 0, 6, 0);
        Row(Body, scroll, 2, Star);
        if (compact) scroll.Margin = new Thickness(0, 12, 0, 0); else Row(Body, Footer(), 3, Auto);
        search.TextChanged += delegate { Draw(); };
        PreviewKeyDown += Keys;
        Activated += delegate { if (!renaming) search.Focus(); };
        IsVisibleChanged += delegate { if (IsVisible && Left > -19000) Apps.RefreshIfOld(); };
        Action refresh = delegate { Dispatcher.BeginInvoke((Action)delegate { D.EnsureGroups(); if (!renaming) Draw(); }); };
        Apps.Loaded += refresh;
        Closed += delegate { Apps.Loaded -= refresh; };
        Draw();
    }
    bool renaming;
    protected override void Stowed() // the next time it starts from the beginning
    {
        bool other = tab != "My groups"; tab = "My groups"; scroll.ScrollToTop();
        if (search.Text != "") search.Text = ""; else if (other) Draw();
    }

    void Keys(object o, KeyEventArgs e)
    {
        if (search.Text == "" || renaming || results.Count == 0) return;
        if (e.Key == Key.Enter) { results[selected].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); e.Handled = true; }
        if (e.Key == Key.Down || e.Key == Key.Up) { Select((selected + (e.Key == Key.Down ? 1 : results.Count - 1)) % results.Count); e.Handled = true; }
    }
    void Select(int i)
    {
        if (results.Count == 0) return;
        if (selected < results.Count) results[selected].ClearValue(BackgroundProperty);
        selected = Math.Min(i, results.Count - 1);
        results[selected].SetResourceReference(BackgroundProperty, "HoverBrush");
        results[selected].BringIntoView();
    }

    void Draw()
    {
        generation++;
        page.Children.Clear(); results.Clear(); selected = 0;
        bool searching = search.Text.Trim() != "";
        tabs.Children.Clear();
        tabs.Visibility = compact || searching ? Visibility.Collapsed : Visibility.Visible;
        scroll.Margin = new Thickness(0, tabs.Visibility == Visibility.Visible ? 0 : 12, 0, 0);
        if (searching) { Results(search.Text.Trim()); return; }
        foreach (var n in new[] { "My groups", "All apps", "Games" })
        {
            var name = n;
            var b = Btn(n, n, delegate { tab = name; scroll.ScrollToTop(); Draw(); }, "Chip");
            if (n == tab) { b.SetResourceReference(BackgroundProperty, "AccentBrush"); b.Foreground = Brushes.Black; }
            tabs.Children.Add(b);
        }
        if (tab == "My groups") tabs.Children.Add(Btn("+  New group", "New group", delegate { NewGroup(null); }, "Chip"));
        if (Apps.All.Count == 0) { page.Children.Add(Dock.Text("Loading your apps...", 14, false, "SubBrush")); return; }
        if (compact) { if (S.Groups != null && S.Groups.Count > 0) page.Children.Add(Tiles(S.Groups[0])); }
        else if (tab == "My groups") foreach (var g in S.Groups ?? new List<AppGroup>()) page.Children.Add(GroupCard(g));
        else page.Children.Add(Tiles(Apps.All.Where(a => tab == "All apps" || a.Game)));
    }

    // ----- groups -----
    WrapPanel Tiles(IEnumerable<AppEntry> list) { var w = new WrapPanel(); foreach (var a in list) w.Children.Add(AppTile(a, null, null)); return w; }
    WrapPanel Tiles(AppGroup g)
    {
        var w = new WrapPanel();
        foreach (var it in g.Apps) { var a = Apps.Find(it.Id, it.Name); if (a != null) w.Children.Add(AppTile(a, g, it)); }
        return w;
    }
    Border GroupCard(AppGroup g)
    {
        var sp = new StackPanel();
        var card = Card(sp, 12); card.Margin = new Thickness(0, 0, 0, 12); card.AllowDrop = true; card.Background = card.Background ?? Brushes.Transparent;
        AutomationProperties.SetName(card, g.Name);
        var head = new DockPanel { Margin = new Thickness(6, 0, 0, 6), LastChildFill = true };
        var more = IconBtn("\uE712", "Options for " + g.Name, null);
        DockPanel.SetDock(more, System.Windows.Controls.Dock.Right);
        var title = Dock.Text(g.Name, 15, true, "TextBrush"); title.Cursor = Cursors.IBeam; title.ToolTip = "Click to rename"; title.HorizontalAlignment = HorizontalAlignment.Left;
        Action rename = delegate { Rename(g, head, title); };
        title.MouseLeftButtonUp += delegate { rename(); };
        more.Click += delegate
        {
            int i = S.Groups.IndexOf(g);
            var m = new List<MenuItem> { Dock.Entry("Rename", rename), Dock.Entry("Add an app or game file...", delegate { AddFile(g); }) };
            if (i > 0) m.Add(Dock.Entry("Move up", delegate { S.Groups.RemoveAt(i); S.Groups.Insert(i - 1, g); Changed(); }));
            if (i < S.Groups.Count - 1) m.Add(Dock.Entry("Move down", delegate { S.Groups.RemoveAt(i); S.Groups.Insert(i + 1, g); Changed(); }));
            m.Add(Dock.Entry("Delete group (keeps the apps)", delegate { S.Groups.Remove(g); Changed(); }));
            Menu(more, m);
        };
        head.Children.Add(more); head.Children.Add(title);
        sp.Children.Add(head);
        var w = Tiles(g);
        sp.Children.Add(w);
        if (w.Children.Count == 0) { var e = Dock.Text("Empty. Drag apps here, or right-click any app and choose this group.", 12, false, "SubBrush"); e.Margin = new Thickness(6, 4, 0, 10); sp.Children.Add(e); }
        card.DragEnter += delegate { card.SetResourceReference(Border.BorderBrushProperty, "AccentBrush"); };
        card.DragLeave += delegate { card.SetResourceReference(Border.BorderBrushProperty, "CardStroke"); };
        card.Drop += delegate(object o, DragEventArgs e)
        {
            var drag = e.Data.GetData(typeof(Dragged)) as Dragged;
            if (drag == null) return;
            GroupApp before = null; // the tile it was dropped on
            for (var v = e.OriginalSource as DependencyObject; v != null && v != card; v = VisualTreeHelper.GetParent(v))
                if (v is Button && ((Button)v).Tag is GroupApp) before = (GroupApp)((Button)v).Tag;
            Move(drag, g, before);
            Changed();
        };
        if (g == justMade) { justMade = null; card.Loaded += delegate { card.BringIntoView(); rename(); }; }
        return card;
    }
    class Dragged { public AppEntry App; public AppGroup From; public GroupApp Item; }
    static void Move(Dragged d, AppGroup to, GroupApp before)
    {
        if (before != null && before == d.Item) return;
        if (d.From != null) d.From.Apps.Remove(d.Item);
        to.Apps.RemoveAll(x => x.Id == d.App.Id);
        int i = before == null ? -1 : to.Apps.IndexOf(before);
        to.Apps.Insert(i < 0 ? to.Apps.Count : i, new GroupApp { Id = d.App.Id, Name = d.App.Name });
    }
    AppGroup justMade;
    void NewGroup(AppEntry first)
    {
        var g = justMade = new AppGroup { Name = "New group" };
        if (first != null) g.Apps.Add(new GroupApp { Id = first.Id, Name = first.Name });
        S.Groups.Insert(0, g);
        tab = "My groups"; search.Text = ""; scroll.ScrollToTop();
        Changed();
    }
    void Rename(AppGroup g, DockPanel head, TextBlock title)
    {
        if (renaming) return;
        renaming = true;
        var t = new TextBox { Text = g.Name, Style = (Style)Application.Current.Resources["Plain"], FontSize = 15, FontWeight = FontWeights.SemiBold, MaxLength = 40 };
        AutomationProperties.SetName(t, "Group name");
        head.Children.Remove(title); head.Children.Add(t);
        Action<bool> done = delegate(bool keep)
        {
            if (!renaming) return;
            renaming = false;
            if (keep && t.Text.Trim() != "") g.Name = t.Text.Trim();
            Changed();
        };
        t.KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Enter || e.Key == Key.Escape) { e.Handled = true; done(e.Key == Key.Enter); search.Focus(); } };
        t.LostKeyboardFocus += delegate { done(true); };
        t.Focus(); t.SelectAll();
    }
    void AddFile(AppGroup g)
    {
        Hold = true;
        var f = new OpenFileDialog { Title = "Choose an app, game or shortcut", Filter = "Apps and shortcuts|*.exe;*.lnk;*.url;*.bat|All files|*.*", DereferenceLinks = false };
        if (f.ShowDialog(this) == true) g.Apps.Add(new GroupApp { Id = f.FileName, Name = Path.GetFileNameWithoutExtension(f.FileName) });
        Hold = false; Activate();
        Changed();
    }
    void Changed() { D.Save(); Draw(); }

    // ----- one app -----
    Button AppTile(AppEntry a, AppGroup g, GroupApp it)
    {
        var sp = new StackPanel { Width = 80 };
        var im = new Image { Width = 40, Height = 40, Margin = new Thickness(0, 4, 0, 6) };
        RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.Linear);
        Apps.IconInto(a, im);
        var t = Dock.Text(it != null ? it.Name : a.Name, 11.5, false, "TextBrush"); t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextAlignment = TextAlignment.Center;
        var host = new Grid(); host.Children.Add(im);
        var pop = new Pop(im, host, 40, false);
        sp.Children.Add(host); sp.Children.Add(t);
        var b = Btn(sp, a.Name, delegate { Open(a.Id, a.Name, im); });
        if (S.Magnify) Pop.Hover(b, pop, S.Grow() * .55);
        b.MouseEnter += delegate { System.Windows.Controls.Panel.SetZIndex(b, 1); }; b.MouseLeave += delegate { System.Windows.Controls.Panel.SetZIndex(b, 0); };
        b.Tag = it; b.ToolTip = a.Name; b.Margin = new Thickness(1);
        b.MouseRightButtonUp += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; AppMenu(b, a, g, it, im); };
        b.PreviewMouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { press = e.GetPosition(this); pressed = true; };
        b.PreviewMouseMove += delegate(object o, MouseEventArgs e)
        {
            if (!pressed || e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(this) - press).Length < 8) return;
            pressed = false; Hold = true;
            b.ReleaseMouseCapture();
            DragDrop.DoDragDrop(b, new DataObject(new Dragged { App = a, From = g, Item = it }), DragDropEffects.Move);
            Hold = false;
        };
        return b;
    }
    void AppMenu(UIElement at, AppEntry a, AppGroup g, GroupApp it, Image icon)
    {
        var m = new List<MenuItem> { Dock.Entry("Open", delegate { Open(a.Id, a.Name, icon); }) };
        bool pinned = S.Pins.Contains(a.Id);
        m.Add(Dock.Entry(pinned ? "Unpin from dock" : "Pin to dock", delegate { if (pinned) S.Pins.Remove(a.Id); else S.Pins.Add(a.Id); D.Repin(); }));
        foreach (var x in S.Groups) { var to = x; if (to != g) m.Add(Dock.Entry("Add to " + to.Name, delegate { Move(new Dragged { App = a }, to, null); Changed(); })); }
        m.Add(Dock.Entry("New group with this app", delegate { NewGroup(a); }));
        if (g != null) m.Add(Dock.Entry("Remove from " + g.Name, delegate { g.Apps.Remove(it); Changed(); }));
        Menu(at, m);
    }
    static void Menu(UIElement at, List<MenuItem> items)
    {
        var c = new ContextMenu { PlacementTarget = at, Placement = PlacementMode.MousePoint };
        foreach (var i in items) c.Items.Add(i);
        c.IsOpen = true;
    }
    void Open(string id, string name, Image icon = null)
    {
        if (S.LaunchFx) Fx.Launch(icon, S.LaunchStyle, this); // before closing: it starts from where the icon is
        Close(); Apps.Launch(id, name);
    }

    // ----- search -----
    Button Result(string name, string kind, AppEntry app, string glyph, Action go)
    {
        var d = new DockPanel { LastChildFill = true };
        FrameworkElement ic;
        if (app != null) { var im = new Image { Width = 28, Height = 28 }; RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality); Apps.IconInto(app, im); ic = im; }
        else { ic = Dock.Glyph(glyph, 18); ic.Width = 28; }
        ic.Margin = new Thickness(4, 0, 14, 0);
        var k = Dock.Text(kind, 12, false, "SubBrush"); k.Margin = new Thickness(12, 0, 6, 0); k.MaxWidth = 280; k.TextTrimming = TextTrimming.CharacterEllipsis;
        DockPanel.SetDock(k, System.Windows.Controls.Dock.Right);
        var n = Dock.Text(name, 14, true, "TextBrush"); n.TextTrimming = TextTrimming.CharacterEllipsis;
        d.Children.Add(ic); d.Children.Add(k); d.Children.Add(n);
        var b = Btn(d, name, null); b.Click += delegate { shown = ic as Image; go(); }; b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Height = 46;
        if (app != null) b.MouseRightButtonUp += delegate { AppMenu(b, app, null, null, ic as Image); };
        return b;
    }
    Image shown; // icon of the result being opened
    void Add(int at, Button b) { page.Children.Insert(at, b); results.Insert(at, b); }
    void Results(string q)
    {
        foreach (var x in Apps.All.Select(a => new { a, s = Apps.Score(a.Name, q) }).Where(x => x.s > 0).OrderByDescending(x => x.s).Take(7))
        { var a = x.a; Add(results.Count, Result(a.Name, a.Game ? "Game" : "App", a, null, delegate { Open(a.Id, a.Name, shown); })); }
        for (int i = 0, n = 0; i < settings.GetLength(0) && n < 3; i++)
            if (Apps.Score(settings[i, 0], q) >= 2) { string uri = "ms-settings:" + settings[i, 1], name = settings[i, 0]; n++; Add(results.Count, Result(name, "Setting", null, "\uE713", delegate { Open(uri, name); })); }
        int files = results.Count;
        Add(files, Result("Search the web for \"" + q + "\"", "Google", null, "\uE774", delegate { Open("https://www.google.com/search?q=" + Uri.EscapeDataString(q), "the browser"); }));
        Select(0);
        int g = generation;
        var wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) }; // not on every keystroke
        wait.Tick += delegate
        {
            wait.Stop();
            if (g != generation) return;
            Bg(() => Apps.Files(q), delegate(List<string> l)
            {
                if (g != generation) return;
                foreach (var x in l) { var f = x; Add(files++, Result(Path.GetFileName(f), Path.GetDirectoryName(f), new AppEntry { Id = f, Shell = f }, null, delegate { Open(f, Path.GetFileName(f)); })); }
                Select(0);
            });
        };
        wait.Start();
    }

    // ----- footer -----
    UIElement Footer()
    {
        var d = new DockPanel { Margin = new Thickness(4, 14, 0, 0), LastChildFill = false };
        var who = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Margin = new Thickness(0, 0, 10, 0) };
        who.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
        who.Child = new TextBlock { Text = Environment.UserName.Substring(0, 1).ToUpper(), Foreground = Brushes.Black, FontWeight = FontWeights.Bold, FontSize = 15, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        d.Children.Add(who); d.Children.Add(Dock.Text(Environment.UserName, 14, true, "TextBrush"));
        var power = IconBtn("\uE7E8", "Power", null);
        power.Click += delegate
        {
            Menu(power, new List<MenuItem> {
                Dock.Entry("Lock", delegate { Close(); Native.LockWorkStation(); }),
                Dock.Entry("Sleep", delegate { Close(); System.Windows.Forms.Application.SetSuspendState(System.Windows.Forms.PowerState.Suspend, false, false); }),
                Dock.Entry("Sign out", delegate { Process.Start(new ProcessStartInfo("shutdown", "/l") { CreateNoWindow = true, UseShellExecute = false }); }),
                Dock.Entry("Restart", delegate { Process.Start(new ProcessStartInfo("shutdown", "/r /t 0") { CreateNoWindow = true, UseShellExecute = false }); }),
                Dock.Entry("Shut down", delegate { Process.Start(new ProcessStartInfo("shutdown", "/s /t 0") { CreateNoWindow = true, UseShellExecute = false }); }) });
        };
        foreach (var b in new[] { power, IconBtn("\uE771", "Electron settings", delegate { Close(); D.OpenSettings(); }), IconBtn("\uE713", "Windows settings", delegate { Open("ms-settings:", "Settings"); }),
            IconBtn("\uE8B7", "Your files", delegate { Open(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "your files"); }) })
        { DockPanel.SetDock(b, System.Windows.Controls.Dock.Right); d.Children.Add(b); }
        return d;
    }
}

public class CalendarPanel : GlassPanel
{
    DateTime month, day = DateTime.Today;
    readonly TextBlock title = Dock.Text("", 17, true, "TextBrush"), dayTitle = Dock.Text("", 14, true, "TextBrush");
    readonly UniformGrid grid = new UniformGrid { Columns = 7, Margin = new Thickness(0, 8, 0, 12) };
    readonly StackPanel list = new StackPanel();

    public CalendarPanel(Dock d, Settings s) : base(d, s, "Electron calendar", 390, 680)
    {
        month = new DateTime(day.Year, day.Month, 1);
        var clock = Dock.Text("", 44, true, "TextBrush"); var date = Dock.Text("", 14, false, "SubBrush"); date.Margin = new Thickness(2, 0, 0, 14);
        Every(1, delegate { clock.Text = DateTime.Now.ToString("T"); date.Text = DateTime.Now.ToString("D"); });
        Row(Body, clock, 0, Auto); Row(Body, date, 1, Auto);
        var head = new DockPanel { LastChildFill = false }; head.Children.Add(title);
        foreach (var b in new[] { IconBtn("\uE76C", "Next month", delegate { month = month.AddMonths(1); Draw(); }), IconBtn("\uE76B", "Previous month", delegate { month = month.AddMonths(-1); Draw(); }),
            Btn("Today", "Today", delegate { day = DateTime.Today; month = new DateTime(day.Year, day.Month, 1); Draw(); }) })
        { DockPanel.SetDock(b, System.Windows.Controls.Dock.Right); head.Children.Add(b); }
        Row(Body, head, 2, Auto); Row(Body, grid, 3, Auto);

        UIElement view;
        var add = Input("Add an event, press Enter", 13, out view);
        add.MaxLength = 120;
        add.KeyDown += delegate(object o, KeyEventArgs e)
        {
            if (e.Key != Key.Enter || add.Text.Trim() == "") return;
            List<string> l;
            if (!S.Events.TryGetValue(Id(day), out l)) S.Events[Id(day)] = l = new List<string>();
            l.Add(add.Text.Trim()); add.Text = ""; D.Save(); Draw();
        };
        var box = new DockPanel(); DockPanel.SetDock(dayTitle, System.Windows.Controls.Dock.Top); box.Children.Add(dayTitle);
        var field = Card(view, 9); field.CornerRadius = new CornerRadius(12); DockPanel.SetDock(field, System.Windows.Controls.Dock.Bottom); box.Children.Add(field);
        box.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 6, 0, 6), Focusable = false });
        Row(Body, Card(box, 12), 4, Star);
        var n = Btn("Windows notifications", "Windows notifications", delegate { Close(); Native.Keys(0x5B, 0x4E); }); n.Margin = new Thickness(0, 10, 0, 0);
        Row(Body, n, 5, Auto);
        Draw();
    }
    static string Id(DateTime d) { return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }
    void Draw()
    {
        title.Text = month.ToString("Y");
        grid.Children.Clear();
        var f = CultureInfo.CurrentCulture.DateTimeFormat;
        int first = (int)f.FirstDayOfWeek;
        for (int i = 0; i < 7; i++) { var t = Dock.Text(f.AbbreviatedDayNames[(first + i) % 7], 11, false, "SubBrush"); t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 0, 0, 4); grid.Children.Add(t); }
        var start = month.AddDays(-(((int)month.DayOfWeek - first + 7) % 7));
        for (int i = 0; i < 42; i++)
        {
            var d = start.AddDays(i);
            bool today = d == DateTime.Today, has = S.Events.ContainsKey(Id(d));
            var g = new Grid { Width = 40, Height = 34 };
            var t = Dock.Text(d.Day.ToString(), 13, today, d.Month == month.Month ? "TextBrush" : "SubBrush"); t.HorizontalAlignment = HorizontalAlignment.Center;
            if (today) t.Foreground = Brushes.Black;
            g.Children.Add(t);
            if (has) { var dot = new Ellipse { Width = 5, Height = 5, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center }; if (today) dot.Fill = Brushes.Black; else dot.SetResourceReference(Shape.FillProperty, "AccentBrush"); g.Children.Add(dot); }
            var b = Btn(g, d.ToString("D") + (has ? ", has events" : ""), delegate { day = d; month = new DateTime(d.Year, d.Month, 1); Draw(); });
            b.Padding = new Thickness(0); b.Margin = new Thickness(1);
            if (today) b.SetResourceReference(BackgroundProperty, "AccentBrush"); else if (d == day) b.SetResourceReference(BackgroundProperty, "HoverBrush");
            grid.Children.Add(b);
        }
        dayTitle.Text = day == DateTime.Today ? "Today" : day.ToString("D");
        list.Children.Clear();
        List<string> l;
        if (!S.Events.TryGetValue(Id(day), out l)) { list.Children.Add(Dock.Text("Nothing planned", 13, false, "SubBrush")); return; }
        foreach (var x in l.ToList())
        {
            var text = x;
            var row = new DockPanel();
            var del = IconBtn("\uE711", "Delete " + text, delegate { l.Remove(text); if (l.Count == 0) S.Events.Remove(Id(day)); D.Save(); Draw(); });
            DockPanel.SetDock(del, System.Windows.Controls.Dock.Right); row.Children.Add(del);
            var t = Dock.Text(text, 13, false, "TextBrush"); t.TextWrapping = TextWrapping.Wrap; row.Children.Add(t);
            list.Children.Add(row);
        }
    }
}

public class QuickPanel : GlassPanel
{
    readonly UniformGrid tiles = new UniformGrid { Columns = 2, Margin = new Thickness(-4, 12, -4, 0) };
    public QuickPanel(Dock d, Settings s) : base(d, s, "Electron quick settings", 390, 506)
    {
        var music = new MusicView(d);
        Row(Body, Card(music, 12), 0, Auto);
        Every(1, delegate { d.PollMedia(true); }); Every(.25, music.Update);

        // volume
        var mute = IconBtn("\uE767", "Mute", null);
        var num = Dock.Text("", 13, true, "TextBrush"); num.Width = 34; num.TextAlignment = TextAlignment.Right;
        var vol = new Slider { Minimum = 0, Maximum = 100, Margin = new Thickness(8, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(vol, "Volume");
        bool syncing = false;
        Action sync = delegate { syncing = true; vol.Value = Audio.Volume; num.Text = vol.Value + ""; ((TextBlock)mute.Content).Text = Audio.Muted(false) == true ? "\uE74F" : "\uE767"; syncing = false; };
        vol.ValueChanged += delegate { if (syncing) return; Audio.Volume = vol.Value; num.Text = Math.Round(vol.Value) + ""; if (Audio.Muted(false) == true) Audio.Mute(false, false); };
        mute.Click += delegate { Audio.Mute(false, Audio.Muted(false) == false); sync(); };
        Every(1, delegate { if (!vol.IsMouseCaptureWithin) sync(); });
        var v = new DockPanel(); v.Children.Add(mute); DockPanel.SetDock(num, System.Windows.Controls.Dock.Right); v.Children.Add(num); v.Children.Add(vol);
        // the music player's own volume, separate from the rest of the PC
        var note = IconBtn("\uE8D6", "Mute the music", null); note.ToolTip = "Music volume";
        var mnum = Dock.Text("", 13, true, "TextBrush"); mnum.Width = 34; mnum.TextAlignment = TextAlignment.Right;
        var mvol = new Slider { Minimum = 0, Maximum = 100, Margin = new Thickness(8, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(mvol, "Music volume"); vol.ToolTip = "PC volume"; mvol.ToolTip = "Music volume";
        bool quiet = false, asking = false; double before = 100; var hands = DateTime.MinValue;
        Action<double?> show = delegate(double? now)
        {
            if (mvol.IsMouseCaptureWithin || DateTime.Now < hands) return;
            quiet = true; mvol.IsEnabled = note.IsEnabled = now != null; mvol.Opacity = now == null ? .4 : 1; mvol.Value = now ?? 0; mnum.Text = now == null ? "-" : Math.Round(now.Value) + ""; quiet = false;
        };
        bool sending = false; Action send = null;
        send = delegate // one at a time, always ending on the latest value: finding the player among all sounds is slow
        {
            if (sending) return;
            sending = true; double to = mvol.Value; string app = d.Now == null ? "" : d.Now.App;
            Bg(delegate { try { AppVolume.Set(app, to); return 0; } finally { sending = false; } }, delegate { if (mvol.Value != to && !quiet && DateTime.Now < hands) send(); });
        };
        mvol.ValueChanged += delegate { if (quiet) return; hands = DateTime.Now.AddSeconds(1); mnum.Text = Math.Round(mvol.Value) + ""; send(); };
        note.Click += delegate { if (mvol.Value > 0) { before = mvol.Value; mvol.Value = 0; } else mvol.Value = before; };
        Every(1, delegate { if (asking) return; asking = true; string app = d.Now == null ? "" : d.Now.App; Bg(delegate { try { return AppVolume.Get(app); } finally { asking = false; } }, show); });
        var mv = new DockPanel { Margin = new Thickness(0, 6, 0, 0) }; mv.Children.Add(note); DockPanel.SetDock(mnum, System.Windows.Controls.Dock.Right); mv.Children.Add(mnum); mv.Children.Add(mvol);
        var both = new StackPanel(); both.Children.Add(v); both.Children.Add(mv);
        var vc = Card(both, 10); vc.Margin = new Thickness(0, 12, 0, 0);
        Row(Body, vc, 1, Auto);

        Row(Body, tiles, 2, Auto);
        Toggle("\uE701", "Wi-Fi", () => WinRt.Radio(false), on => WinRt.SetRadio(false, on));
        Toggle("\uE702", "Bluetooth", () => WinRt.Radio(true), on => WinRt.SetRadio(true, on));
        Toggle("\uE720", "Microphone", delegate { var m = Audio.Muted(true); return m == null ? m : !m; }, on => Audio.Mute(true, !on));
        Toggle("\uE708", "Dark mode", () => (bool?)((int)(Registry.GetValue(Theme, "AppsUseLightTheme", 1) ?? 1) == 0), delegate(bool on)
        {
            Registry.SetValue(Theme, "AppsUseLightTheme", on ? 0 : 1); Registry.SetValue(Theme, "SystemUsesLightTheme", on ? 0 : 1);
            Native.ThemeChanged();
        });
        Link("\uE7F4", "Display", "ms-settings:display"); Link("\uE7F5", "Sound output", "ms-settings:sound");
    }
    const string Theme = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    Button Big(string glyph, string name, out TextBlock state)
    {
        var sp = new StackPanel(); sp.Children.Add(Dock.Text(name, 13, true, "TextBrush"));
        state = Dock.Text("", 11.5, false, "SubBrush"); sp.Children.Add(state);
        var g = Dock.Glyph(glyph, 18); g.Margin = new Thickness(4, 0, 12, 0);
        var d = new DockPanel { Width = 142, Height = 40 }; d.Children.Add(g); d.Children.Add(sp); sp.VerticalAlignment = VerticalAlignment.Center;
        var b = Btn(d, name, null); b.Margin = new Thickness(4); b.SetResourceReference(BackgroundProperty, "CardBrush"); b.Height = 60;
        tiles.Children.Add(b);
        return b;
    }
    void Toggle(string glyph, string name, Func<bool?> get, Action<bool> set)
    {
        TextBlock st; bool? now = null;
        var b = Big(glyph, name, out st);
        st.Text = "...";
        Action<bool?> show = delegate(bool? on)
        {
            now = on; b.IsEnabled = on != null; st.Text = on == null ? "Not available" : on.Value ? "On" : "Off";
            b.SetResourceReference(BackgroundProperty, on == true ? "AccentSoft" : "CardBrush");
            AutomationProperties.SetName(b, name + ", " + st.Text);
        };
        b.Click += delegate { if (now == null) return; bool to = !now.Value; st.Text = "..."; Bg(delegate { set(to); return get(); }, show); };
        Bg(get, show);
    }
    void Link(string glyph, string name, string uri) { TextBlock st; Big(glyph, name, out st).Click += delegate { Close(); Apps.Launch(uri, name); }; st.Text = "Open settings"; }
}

public class SystemPanel : GlassPanel
{
    public SystemPanel(Dock d, Settings s) : base(d, s, "Electron system", 370, 484)
    {
        var top = new StackPanel();
        var bars = new Dictionary<string, Tuple<ProgressBar, TextBlock>>();
        foreach (var n in new[] { "CPU", "Memory", "Graphics card", "Drive C" })
        {
            var t = new DockPanel { Margin = new Thickness(0, 4, 0, 5) }; var val = Dock.Text("", 13, true, "TextBrush");
            DockPanel.SetDock(val, System.Windows.Controls.Dock.Right); t.Children.Add(val); t.Children.Add(Dock.Text(n, 13, true, "TextBrush"));
            var p = new ProgressBar { Style = (Style)Application.Current.Resources["Bar"], Maximum = 100, Height = 8, Margin = new Thickness(0, 0, 0, 8) };
            AutomationProperties.SetName(p, n);
            if (n == "Graphics card") t.Visibility = p.Visibility = Visibility.Collapsed; // until it answers
            top.Children.Add(t); top.Children.Add(p); bars[n] = Tuple.Create(p, val);
        }
        Row(Body, Card(top, 14), 0, Auto);
        var h = Dock.Text("Using the most memory", 13, false, "SubBrush"); h.Margin = new Thickness(4, 14, 0, 6);
        Row(Body, h, 1, Auto);
        var list = new StackPanel { Margin = new Thickness(4, 0, 4, 0) };
        Row(Body, list, 2, Star);
        Row(Body, Btn("Open Task Manager", "Open Task Manager", delegate { Close(); Native.Keys(0x11, 0x10, 0x1B); }), 3, Auto);
        const double GB = 1073741824.0;
        Every(2, delegate
        {
            var m = new Native.MEMSTATUS(); m.len = System.Runtime.InteropServices.Marshal.SizeOf(m); Native.GlobalMemoryStatusEx(ref m);
            var c = new DriveInfo("C"); double used = c.TotalSize - c.TotalFreeSpace;
            Action<string, double, string> set = delegate(string n, double p, string t) { bars[n].Item1.Value = p; bars[n].Item2.Text = t; };
            set("CPU", D.Cpu * 100, Math.Round(D.Cpu * 100) + "%");
            set("Memory", m.load, string.Format("{0:0.0} of {1:0.0} GB", (m.a - m.b) / GB, m.a / GB));
            set("Drive C", used / c.TotalSize * 100, string.Format("{0:0} GB free", c.TotalFreeSpace / GB));
            Bg(Gpu.Read, delegate(Gpu.Reading r) { if (r == null) return; set("Graphics card", r.Load, Math.Round(r.Load) + "%" + (r.Temp < 0 ? "" : ", " + r.Temp + "\u00B0C") + (r.Total == 0 ? "" : string.Format(", {0:0.0} of {1:0} GB", r.Used / GB, r.Total / GB))); bars["Graphics card"].Item1.Visibility = ((UIElement)bars["Graphics card"].Item2.Parent).Visibility = Visibility.Visible; });
            Bg(delegate
            {
                var all = Process.GetProcesses();
                try { return all.GroupBy(p => p.ProcessName).Select(g => new { g.Key, B = g.Sum(p => p.WorkingSet64) }).OrderByDescending(x => x.B).Take(5).Select(x => Tuple.Create(x.Key, x.B)).ToList(); }
                finally { foreach (var p in all) p.Dispose(); }
            }, delegate(List<Tuple<string, long>> l)
            {
                list.Children.Clear();
                foreach (var x in l)
                {
                    var r = new DockPanel { Margin = new Thickness(0, 4, 0, 4) }; var v = Dock.Text(x.Item2 > GB ? string.Format("{0:0.0} GB", x.Item2 / GB) : x.Item2 / 1048576 + " MB", 13, true, "TextBrush");
                    DockPanel.SetDock(v, System.Windows.Controls.Dock.Right); r.Children.Add(v); r.Children.Add(Dock.Text(x.Item1, 13, false, "TextBrush")); list.Children.Add(r);
                }
            });
        });
    }
}
