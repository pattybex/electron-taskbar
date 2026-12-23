using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

// A pointer, trail, click effect or sound in the library, drawn by the code that also does the real thing. It moves while you point at it.
public class Card : Surface
{
    readonly Settings S; readonly string set, kind; readonly double W, H; readonly Spray spray; double[] bars; double t, until, hit, sang = 9; bool still;
    static readonly Brush desk = Goo.Ice(new LinearGradientBrush(Color.FromRgb(0x2B, 0x31, 0x48), Color.FromRgb(0x1A, 0x1D, 0x2B), 60)), quiet = Dock.B("#59FFFFFF");
    public bool Held; public Brush Accent = Brushes.White;
    public Card(string which, string name, Settings s, double w = 128, double h = 84)
    {
        S = s; set = which; kind = name; Width = W = w; Height = H = h;
        if (set == "Trail") spray = new Spray(kind, "Off", s.FxColour, .8 * s.TrailSize / 100, 1);
        if (set == "Click") spray = new Spray("Off", kind, s.FxColour, 1, .85 * s.ClickSize / 100);
        if (set == "Home") spray = new Spray(s.Trail, s.Click, s.FxColour, .9 * s.TrailSize / 100, .9 * s.ClickSize / 100);
        if (set == "Sound") { bars = new double[(int)((w - 28) / 5)]; Waves(); }
        still = true; if (spray != null) for (int i = 0; i < (set == "Click" ? 34 : 200); i++) Go(1 / 200.0); Draw(); // the picture it rests on
    }
    async void Waves() { try { bars = await System.Threading.Tasks.Task.Run(() => Shape(Taps.Render(kind, false, 1, 1, 48000), bars.Length)); Draw(); } catch (Exception e) { App.Log(e); } } // two dozen of them: the page does not wait
    static double[] Shape(float[] s, int n) // how loud it is along the way
    {
        var b = new double[n]; int end = 48000 * 13 / 100; double most = .01;
        for (int i = 0; i < n; i++) { for (int j = (int)((long)i * end / n); j < (int)((long)(i + 1) * end / n); j++) b[i] = Math.Max(b[i], Math.Abs(s[j])); most = Math.Max(most, b[i]); }
        for (int i = 0; i < n; i++) b[i] = Math.Pow(b[i] / most, .7); return b;
    }
    public void Play(double seconds) { if (!SystemParameters.ClientAreaAnimation) return; until = t + seconds; if (set == "Sound") sang = 0; still = false; Loop.Run(Step); }
    Point Way { get { double a = t * 4.2 + 1.2; return new Point(W / 2 + W * .33 * Math.Cos(a), H / 2 + H * .26 * Math.Sin(2 * a)); } }
    void Go(double dt)
    {
        t += dt; if (spray == null) return; if (set != "Click") { var p = Way; spray.Move(p.X, p.Y, dt); }
        if (set != "Trail") { hit -= dt; if (hit <= 0) { hit = set == "Home" ? 1.1 : .95; var p = set == "Home" ? Way : new Point(W / 2, H / 2); if (t < until || still) spray.Hit(p.X, p.Y); } }
        spray.Step(dt);
    }
    bool Step(double dt)
    {
        sang += dt; Go(dt); Draw(); if (IsVisible && (Held || t < until)) return true;
        if (set == "Sound") return sang < .7; return false;
    }
    void Pointer1(DrawingContext dc, string role, double x, double y, double k, double at) // its tip at x, y
    {
        string style = set == "Pointer" ? kind : S.CursorStyle; var hot = Pointer.Hot(style, role);
        dc.PushTransform(new MatrixTransform(k, 0, 0, k, x - hot.X * k, y - hot.Y * k)); Pointer.Draw(dc, style, role, S.CursorMoves ? at : .2, S.CursorColour); dc.Pop();
    }
    void Draw()
    {
        Paint(delegate(DrawingContext dc)
        {
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, W, H), 9, 9)); dc.DrawRectangle(desk, null, new Rect(0, 0, W, H)); double at = t / Pointer.Turn % 1; if (still && set == "Pointer") at = .2;
            if (set == "Pointer") { bool round = Pointer.Hot(kind, "arrow").X > 20; Pointer1(dc, "arrow", round ? 38 : 28, round ? 42 : 26, 1.6, at); Pointer1(dc, "hand", round ? 90 : 86, round ? 42 : 26, 1.6, at); }
            else if (set == "Sound")
            {
                double x0 = (W - bars.Length * 5 + 2) / 2, seen = sang / .32; for (int i = 0; i < bars.Length; i++) { double u = (double)i / bars.Length, lit = Math.Max(0, 1 - Math.Abs(seen - u) * 5), h = Math.Max(3, bars[i] * (H - 30)) * (1 + .25 * lit); dc.DrawRoundedRectangle(u < seen && sang < .7 ? Accent : quiet, null, new Rect(x0 + i * 5, H / 2 - h / 2, 3, h), 1.5, 1.5); }
            }
            else
            {
                spray.Draw(dc); if (kind == "Off" && set != "Home") dc.DrawLine(new Pen(quiet, 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, new Point(W / 2 - 12, H / 2), new Point(W / 2 + 12, H / 2));
                else { var p = set == "Click" ? new Point(W / 2, H / 2) : Way; Pointer1(dc, "arrow", p.X, p.Y, set == "Home" ? 1.15 : .85, at); }
            }
            dc.Pop();
        });
    }
}

public partial class Dock
{
    static readonly string[] shades = { "|Own colours", "#FFFFFF|White", "#0A84FF|Blue", "#64D2FF|Cyan", "#34C759|Green", "#FFC93C|Yellow", "#FF9F0A|Orange", "#FF375F|Pink", "#BF5AF2|Purple" };
    void Cards(ListBox list, string set, IEnumerable<string> kinds, string property)
    {
        System.Windows.Data.BindingOperations.ClearBinding(list, Selector.SelectedValueProperty); list.Items.Clear(); // an empty list must not empty the setting
        foreach (var kind in kinds)
        {
            var name = kind; var c = new Card(set, kind, S) { Accent = B(S.Accent) }; var note = Text("Equip", 11.5, false, "SubBrush"); note.Foreground = B("#A3A3AD"); note.HorizontalAlignment = HorizontalAlignment.Center; note.Visibility = Visibility.Hidden;
            var sp = new StackPanel(); sp.Children.Add(c); sp.Children.Add(new TextBlock { Text = kind == "Windows" ? "Windows' own" : kind, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0), FontSize = 13 }); sp.Children.Add(note);
            var it = new ListBoxItem { Tag = kind, Content = sp }; AutomationProperties.SetName(it, kind);
            Action say = delegate { note.Text = it.IsSelected ? "Equipped" : "Equip"; note.Visibility = it.IsSelected || it.IsMouseOver ? Visibility.Visible : Visibility.Hidden; };
            it.MouseEnter += delegate { say(); if (set != "Sound") { c.Held = true; c.Play(.1); } }; it.MouseLeave += delegate { say(); c.Held = false; }; it.Selected += delegate { say(); c.Play(1.6); }; it.Unselected += delegate { say(); };
            if (set == "Sound") it.PreviewMouseLeftButtonDown += delegate { if (it.IsSelected) { c.Play(.3); Taps.Try(S); } }; // again, please
            list.Items.Add(it);
        }
        list.SetBinding(Selector.SelectedValueProperty, new System.Windows.Data.Binding(property));
    }
    static void Colours(ListBox list, string property)
    {
        foreach (var c in shades)
        {
            var p = c.Split('|'); var it = new ListBoxItem { Tag = p[0], ToolTip = p[1], Content = new Ellipse { Width = 20, Height = 20, Fill = p[0] == "" ? (Brush)Goo.Ice(new LinearGradientBrush(new GradientStopCollection(new[] { "#FF5C8A", "#FFC93C", "#38F0A8", "#5AC8FF", "#8A5CFF" }.Select((q, i) => new GradientStop(B(q).Color, i / 4.0))), 45)) : B(p[0]) } };
            AutomationProperties.SetName(it, p[1]); list.Items.Add(it);
        }
        list.SetBinding(Selector.SelectedValueProperty, new System.Windows.Data.Binding(property));
    }
    // Cursor and sounds only: the bar does not have to be made again for them.
    readonly DispatcherTimer tune = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
    void Tune() { double dpi = PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11; Pointer.Wear(S, dpi); Feel.Wear(S); Wall.Wear(S); }
    void Lend() { if (!S.Cursor) { S.Cursor = true; S.Notify(); } }

    // The home page and the libraries. Each page is filled the first time it is looked at. Returns what to do when a page comes up.
    Action<string> Libraries(Window w, Brush desk, Action<string> open)
    {
        Func<string, FrameworkElement> at = n => (FrameworkElement)w.FindName(n); bool busy = false; var ready = new HashSet<string>(); Border homeBar = (Border)at("HomeBar"), homeCursor = (Border)at("HomeCursor"), homeSounds = (Border)at("HomeSounds"), homeWall = (Border)at("HomeWall"), off = (Border)at("BarOff"); string shown = "Home";
        ListBox pointers = (ListBox)at("PointerList"), trails = (ListBox)at("TrailList"), clicks = (ListBox)at("ClickList"), sounds = (ListBox)at("SoundList"), tab = (ListBox)at("CursorTab");
        var walls = Wallpapers(w); var small = new WallView(196, 116, PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11); homeWall.Child = small; homeWall.MouseEnter += delegate { small.Live = SystemParameters.ClientAreaAnimation; }; homeWall.MouseLeave += delegate { small.Live = false; };
        Action home = delegate
        {
            small.Show(new Wall.Look(Wall.Of(S.WallStyle), S.Paper)); homeWall.Opacity = S.Live ? 1 : .4;
            homeBar.Child = Mini(S.Style, desk, 196, 116); homeBar.Opacity = S.Bar ? 1 : .4; homeCursor.Opacity = S.Cursor ? 1 : .4; homeSounds.Opacity = S.Sounds ? 1 : .4;
            var c = new Card("Home", "", S, 196, 116); homeCursor.Child = c; var s = new Card("Sound", S.Sound, S, 196, 116) { Accent = B(S.Accent) }; homeSounds.Child = s;
        };
        homeCursor.Background = homeSounds.Background = Brushes.Transparent; homeCursor.MouseEnter += delegate { var c = (Card)homeCursor.Child; c.Held = true; c.Play(.1); }; homeCursor.MouseLeave += delegate { ((Card)homeCursor.Child).Held = false; };
        homeSounds.MouseLeftButtonDown += delegate { ((Card)homeSounds.Child).Play(.3); Taps.Try(S); };
        ((Button)at("GoBar")).Click += delegate { open("Look"); }; ((Button)at("GoCursor")).Click += delegate { open("Cursor"); }; ((Button)at("GoSounds")).Click += delegate { open("Sounds"); }; ((Button)at("GoWall")).Click += delegate { open("Wallpapers"); };
        Action show = delegate { off.Visibility = !S.Bar && (shown == "Look" || shown == "Layout" || shown == "Animations") ? Visibility.Visible : Visibility.Collapsed; if (shown == "Home") home(); };
        ((Button)at("BarOn")).Click += delegate { S.Bar = true; S.Notify(); save.Stop(); save.Start(); };

        Action<ListBox, Action> fill = (list, how) => { busy = true; how(); busy = false; };
        Action tabbed = delegate
        {
            int i = tab.SelectedIndex; at("CursorPointers").Visibility = i == 0 ? Visibility.Visible : Visibility.Collapsed; at("CursorTrails").Visibility = i == 1 ? Visibility.Visible : Visibility.Collapsed; at("CursorClicks").Visibility = i == 2 ? Visibility.Visible : Visibility.Collapsed;
            if (!ready.Add("tab" + i)) return;
            if (i == 0) fill(pointers, () => { Cards(pointers, "Pointer", Pointer.Styles.Concat(new[] { "Windows" }), "CursorStyle"); Colours((ListBox)at("PointerColours"), "CursorColour"); });
            else if (i == 1) fill(trails, () => { Cards(trails, "Trail", Sparks.Trails, "Trail"); Colours((ListBox)at("TrailColours"), "FxColour"); });
            else fill(clicks, () => { Cards(clicks, "Click", Sparks.Clicks, "Click"); Colours((ListBox)at("ClickColours"), "FxColour"); });
        };
        tab.SelectionChanged += delegate(object o, SelectionChangedEventArgs e) { e.Handled = true; if (shown == "Cursor") tabbed(); };
        // Choosing something also switches it on.
        foreach (var l in new[] { pointers, trails, clicks }) { var list = l; list.SelectionChanged += delegate { if (!busy && list.SelectedValue != null && !(list != pointers && (string)list.SelectedValue == "Off")) Lend(); }; }
        sounds.SelectionChanged += delegate { if (busy || sounds.SelectedValue == null) return; if (!S.Sounds) { S.Sounds = true; S.Notify(); } Taps.Try(S); };
        // New colours or another size: the cards follow.
        Action<string, string, string> dye = (box, set, property) => ((ListBox)at(box)).SelectionChanged += delegate { if (busy) return; busy = true; if (set == "Pointer") Cards(pointers, set, Pointer.Styles.Concat(new[] { "Windows" }), property); else { ready.Remove("tab" + (set == "Trail" ? 2 : 1)); if (set == "Trail") Cards(trails, set, Sparks.Trails, property); else Cards(clicks, set, Sparks.Clicks, property); } busy = false; };
        dye("PointerColours", "Pointer", "CursorStyle"); dye("TrailColours", "Trail", "Trail"); dye("ClickColours", "Click", "Click");

        var hear = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(170) }; hear.Tick += delegate { hear.Stop(); Taps.Try(S); }; var knobs = at("SoundKnobs");
        w.Loaded += delegate { knobs.AddHandler(RangeBase.ValueChangedEvent, (RoutedPropertyChangedEventHandler<double>)delegate { if (shown == "Sounds" && knobs.IsMouseOver || knobs.IsKeyboardFocusWithin) { hear.Stop(); hear.Start(); } }); };
        foreach (var q in new[] { sounds, knobs, homeSounds }) { q.MouseEnter += delegate { Taps.Hush = true; }; q.MouseLeave += delegate { Taps.Hush = false; }; } // these play the sound themselves
        System.ComponentModel.PropertyChangedEventHandler told = delegate { show(); }; S.PropertyChanged += told; w.Closed += delegate { S.PropertyChanged -= told; hear.Stop(); Taps.Hush = false; };

        return delegate(string page)
        {
            shown = page; show(); if (page == "Wallpapers") walls(); if (page == "Cursor") tabbed(); if (page == "Sounds" && ready.Add(page)) fill(sounds, () => Cards(sounds, "Sound", Taps.Kinds, "Sound"));
            if (page == "Home") ((Card)homeCursor.Child).Play(2.4);
        };
    }
    static UIElement Mini(string name, Brush desk, double w, double h) // a small desktop with the bar in this style
    {
        var icons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        for (int i = 0; i < 4; i++) icons.Children.Add(new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(3), Margin = new Thickness(3, 0, 3, 0), Background = name == "White" ? B("#99000000") : Brushes.White, Opacity = i == 0 ? 1 : .55 });
        var bar = new Border { Child = icons, Background = Sample(name), BorderBrush = B("#40FFFFFF"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7), Padding = new Thickness(7, 6, 7, 6), VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 8) };
        return new Border { Child = bar, Background = desk, CornerRadius = new CornerRadius(8), Width = w, Height = h };
    }
}
