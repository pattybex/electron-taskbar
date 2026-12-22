using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

// An app that is already open comes to the front. The screen as it was stays up for a moment (without our bar, which lies on top of it),
// the window gets the focus behind it at once, and one of these uncovers it. Uses the same stage as the launches.
public partial class Fx
{
    public class Seat { public Rect Picture, Panel; public Brush Glass; } // where the window's picture in the preview is, on the screen, and the glass around it
    static Swap swap; static int turn;
    [StructLayout(LayoutKind.Sequential)] struct PLACE { public int size, flags, show; public System.Drawing.Point min, max; public Native.RECT normal; }
    [DllImport("user32")] static extern bool GetWindowPlacement(IntPtr h, ref PLACE p);

    public static async void Bring(IntPtr h, string style, Preview preview, Image img)
    {
        int me = ++turn; if (swap != null) swap.Close();
        var p = new PLACE { size = 44 }; Dock on = null; var from = img == null ? null : PresentationSource.FromVisual(img);
        if (style != "Off" && from != null && SystemParameters.ClientAreaAnimation && Native.GetForegroundWindow() != h && GetWindowPlacement(h, ref p)) on = Dock.At((p.normal.L + p.normal.R) / 2, (p.normal.T + p.normal.B) / 2);
        if (on == null || on.Covers(p.normal) && (Native.GetWindowLong(h, -16) & 0xC00000) != 0xC00000) { preview.Leave(); Dock.Focus(h); return; } // a game that fills the screen must not wait, or find anything in front of it
        BitmapSource shot = null; Seat seat = null; double k = from.CompositionTarget.TransformToDevice.M11; var area = on.Area;
        var at = from.CompositionTarget.TransformFromDevice.Transform(img.PointToScreen(new Point(img.ActualWidth / 2, img.ActualHeight / 2)));
        int left = (int)Math.Round(area.X * k), top = (int)Math.Round(area.Y * k), across = (int)Math.Round(area.Width * k), tall = (int)Math.Round(area.Height * k);
        var hide = GlassPanel.Shown.Concat(new[] { preview.Handle }).Where(q => q != IntPtr.Zero).ToArray();
        on.Unseen(true); foreach (var q in hide) Native.SetWindowDisplayAffinity(q, 0x11);
        try { shot = await System.Threading.Tasks.Task.Run(() => Glass.Picture(left, top, across, tall)); }
        catch (Exception e) { App.Log(e); } // no picture, no animation; the window comes all the same
        finally { on.Unseen(false); foreach (var q in hide) Native.SetWindowDisplayAffinity(q, 0); }
        if (me != turn) return; // something else was chosen meanwhile
        if (shot == null || current != null || !Native.IsWindowVisible(h)) { preview.Leave(); Front(h); return; }
        try
        {
            seat = preview.Take(h); if (seat != null && !area.IntersectsWith(seat.Panel)) seat = null;
            var s = swap = new Swap(h, style, shot, area, k, seat, at, on.Handle, delegate { preview.Leave(); Front(h); }); s.Show();
            Loop.Run(delegate(double dt) { try { return s.Step(dt); } catch { s.Close(); throw; } });
        }
        catch { if (swap != null) swap.Close(); preview.Leave(); Front(h); throw; }
    }

    static void Front(IntPtr h) { if (Native.IsIconic(h)) Native.Restore(h); Native.TakeFocus(h); } // the mouse may be over another app by now, and Windows would refuse a plain request

    class Swap
    {
        readonly IntPtr win, bar; readonly string kind; readonly Rect area; readonly double dpi; readonly Seat seat; Action order;
        readonly Surface view = new Surface(); readonly ImageBrush behind, lens; readonly ScaleTransform zoom = new ScaleTransform(1.12, 1.12); Viewport3D deep; readonly List<AxisAngleRotation3D> hinges = new List<AxisAngleRotation3D>();
        readonly Spring x, y, w, h, p = new Spring(0) { To = 1 }; readonly Rect start; Rect target; readonly bool small;
        IntPtr me, thumb; readonly Queue<Native.RECT> late = new Queue<Native.RECT>(); int frames, rest = -1; double t, since; bool found, gone;

        public Swap(IntPtr h0, string style, BitmapSource shot, Rect on, double scale, Seat s, Point icon, IntPtr dock, Action bring)
        {
            win = h0; kind = style; area = on; dpi = scale; seat = s; bar = dock; order = bring; small = Native.IsIconic(h0);
            var all = new Rect(0, 0, on.Width, on.Height); behind = Goo.Ice(new ImageBrush(shot) { ViewportUnits = BrushMappingMode.Absolute, Viewport = all }); lens = new ImageBrush(shot) { ViewportUnits = BrushMappingMode.Absolute, Viewport = all, Transform = zoom };
            start = s != null ? s.Picture : new Rect(Math.Max(on.X, Math.Min(on.Right, icon.X)) - 16, Math.Max(on.Y, Math.Min(on.Bottom, icon.Y)) - 9, 32, 18); start.Offset(-on.X, -on.Y);
            x = new Spring(start.X + start.Width / 2); y = new Spring(start.Y + start.Height / 2); w = new Spring(start.Width); h = new Spring(start.Height);
        }
        public void Show()
        {
            Ready(); me = new WindowInteropHelper(stage).Handle; stage.Left = area.X; stage.Top = area.Y; stage.Width = area.Width; stage.Height = area.Height;
            stage.Content = new Grid { Children = { view } }; Draw(0); stage.Show();
            Native.SetWindowPos(me, bar == IntPtr.Zero ? (IntPtr)(-1) : bar, 0, 0, 0, 0, 0x13); // the bar stays in front, and alive
        }
        public void Close()
        {
            if (gone) return; gone = true; if (swap == this) swap = null;
            if (thumb != IntPtr.Zero) Preview.DwmUnregisterThumbnail(thumb); view.Paint(dc => { }); lens.ImageSource = null; if (deep != null) deep.Children.Clear();
            if (me != IntPtr.Zero) Clear();
            if (order != null && me != IntPtr.Zero) { var o = order; order = null; o(); } // broken off before the window was asked for
        }
        public void Rehearse(Rect to) { order = null; frames = 9; found = true; target = to; if (kind == "Doors" || kind == "Blinds") Cut(); for (int i = 0; i < 4; i++) { Move(.1); Draw(.1); } Close(); } // compiles it all, unseen
        public bool Step(double dt)
        {
            if (gone) return false;
            if (rest >= 0) { if (rest-- > 0) return true; Close(); return false; }
            if (order != null) { if (++frames < 3) return true; var o = order; order = null; o(); } // only once our picture is really up, or the window would flash by
            t += dt; Native.RECT r;
            if (!Native.IsIconic(win) && Native.Frame(win, out r) && r.R - r.L > 60) { target = new Rect(r.L / dpi - area.X, r.T / dpi - area.Y, (r.R - r.L) / dpi, (r.B - r.T) / dpi); found = true; } // follows a window that is still settling
            if (!found) { if (t > .8) { Close(); return false; } return true; }
            bool cut = kind == "Doors" || kind == "Blinds";
            if (cut && t < (small ? .22 : .05)) { Draw(since += dt); return true; } // Windows' own movement is over by then
            if (cut && hinges.Count == 0) { Cut(); since = 0; return true; }
            since += dt; bool done = Move(dt) || since > 1.3; Draw(since);
            if (done) { rest = 4; view.Paint(dc => { }); if (deep != null) deep.Visibility = Visibility.Hidden; } // our own drawing takes two frames to go, Windows' live picture goes at once: that one last
            return true;
        }
        bool Move(double dt) // true once it is there
        {
            if (kind == "Doors") { double u = since / .46; hinges[0].Angle = 96 * Goo.Smooth(u); hinges[1].Angle = -hinges[0].Angle; deep.Opacity = 1 - Goo.Smooth((u - .6) / .4); return u >= 1; }
            if (kind == "Blinds") { for (int i = 0; i < hinges.Count; i++) hinges[i].Angle = 90 * Goo.Smooth((since - i * .018) / .28); return since > .28 + hinges.Count * .018; }
            x.To = target.X + target.Width / 2; y.To = target.Y + target.Height / 2; w.To = target.Width; h.To = target.Height; bool drop = kind == "Bubble", busy = false;
            for (int i = 0, n = Loop.Steps(dt); i < n; i++)
            {
                double d = dt / n; if (!drop) { busy = p.Step(d, 400, 40) && (1 - p.X) * area.Width > 1; continue; }
                p.Step(d, 260, 32); x.Step(d, 280, 33.5); y.Step(d, 280, 33.5); w.Step(d, 340, 27.5); h.Step(d, 245, 23.5); // wide first, as poured water is
                busy = Math.Abs(w.To - w.X) + Math.Abs(h.To - h.X) + Math.Abs(x.To - x.X) + Math.Abs(y.To - y.X) > 1.5 || Math.Abs(w.V) + Math.Abs(h.V) > 60;
            }
            return !busy;
        }
        static double Mix(double a, double b, double k) { return a + (b - a) * k; }
        static Rect Mix(Rect a, Rect b, double k) { return new Rect(Mix(a.X, b.X, k), Mix(a.Y, b.Y, k), Mix(a.Width, b.Width, k), Mix(a.Height, b.Height, k)); }
        void Draw(double age)
        {
            double k = p.X; Rect at = start;
            if (found) at = kind == "Bubble" ? new Rect(x.X - w.X / 2, y.X - h.X / 2, Math.Max(1, w.X), Math.Max(1, h.X)) : kind == "Slide" ? new Rect(target.X, target.Y + (1 - k) * (start.Y > area.Height / 2 ? area.Height - target.Y : -target.Bottom), target.Width, target.Height) : Mix(start, target, k);
            bool cut = hinges.Count > 0, live = kind == "Enlarge" || kind == "Bubble" || kind == "Slide" && found;
            view.Paint(delegate(DrawingContext dc)
            {
                if (!cut) dc.DrawRectangle(behind, null, new Rect(0, 0, area.Width, area.Height));
                if (seat != null) // the glass of the preview: grows along with its picture, or clears
                {
                    double see = kind == "Enlarge" ? 1 - Goo.Smooth(k * 1.5) : 1 - Goo.Smooth(age / .13); var glass = seat.Panel; glass.Offset(-area.X, -area.Y);
                    if (kind == "Enlarge") glass = Mix(glass, target.Width > 0 ? target : glass, k);
                    if (see > .01)
                    {
                        dc.PushOpacity(see); double c = Mix(20, 8, Goo.Clamp(k)); dc.DrawRoundedRectangle(seat.Glass, edge, glass, c, c); dc.Pop();
                    }
                }
                if (kind == "Bubble" && found) Water(dc, at, k);
            });
            if (live) Picture(at, seat != null || kind == "Slide" ? 1 : Goo.Smooth(k * 6));
        }
        static readonly Pen edge = Goo.Ice(new Pen(Dock.B("#50FFFFFF"), 1.2)), rim = Goo.Ice(new Pen(Goo.Ice(new LinearGradientBrush(Color.FromArgb(0xF0, 255, 255, 255), Color.FromArgb(0x50, 255, 255, 255), 60)), 2.2)), soft = Goo.Ice(new Pen(Dock.B("#2CFFFFFF"), 11));
        void Water(DrawingContext dc, Rect at, double k) // a drop with the picture inside it
        {
            double see = Goo.Smooth(since / .06) * (1 - Goo.Smooth((k - .62) / .34)); if (see < .01) return;
            double n = 4.4 + 5 * k, fit = Math.Pow(2, 1 / n), pad = 7 * (1 - k), wob = .03 * (1 - k) + Math.Min(.03, Math.Abs(w.V) * .000006); var c = new Point(at.X + at.Width / 2, at.Y + at.Height / 2);
            var shape = Goo.Blob(c, at.Width / 2 * fit + pad, at.Height / 2 * fit + pad, n, a => wob * (Math.Cos(3 * a + t * 9) + .6 * Math.Cos(4 * a - t * 12)) + wob, 96);
            zoom.CenterX = c.X; zoom.CenterY = c.Y; dc.PushOpacity(see); dc.DrawGeometry(lens, null, shape); dc.DrawGeometry(film, soft, shape); dc.DrawGeometry(null, rim, shape); dc.Pop();
        }
        static readonly Brush film = Dock.B("#24FFFFFF");
        void Picture(Rect at, double see) // the window itself, drawn by Windows, two frames behind like our own drawing
        {
            Preview.SIZE full; if (thumb == IntPtr.Zero && (me == IntPtr.Zero || Preview.DwmRegisterThumbnail(me, win, out thumb) != 0 || Preview.DwmQueryThumbnailSourceSize(thumb, out full) != 0)) return;
            late.Enqueue(new Native.RECT { L = (int)Math.Round(at.Left * dpi), T = (int)Math.Round(at.Top * dpi), R = (int)Math.Round(at.Right * dpi), B = (int)Math.Round(at.Bottom * dpi) });
            var q = new Preview.THUMB { flags = 1 | 4 | 8, visible = 1, opacity = (byte)(255 * see), dest = late.Count > 2 ? late.Dequeue() : late.Peek() }; Preview.DwmUpdateThumbnailProperties(thumb, ref q);
        }
        void Cut() // the old picture of the place where the window is, as panes that can turn
        {
            var f = target; f.Inflate(14, 14); f.Intersect(new Rect(0, 0, area.Width, area.Height)); if (f.IsEmpty) f = target; int n = kind == "Doors" ? 2 : 12; const double eye = 2600;
            var paper = Goo.Ice(new DiffuseMaterial(new ImageBrush(behind.ImageSource) { ViewportUnits = BrushMappingMode.Absolute })); var all = new Model3DGroup { Children = { new AmbientLight(Color.FromRgb(138, 138, 138)), new DirectionalLight(Color.FromRgb(117, 117, 117), new Vector3D(0, 0, -1)) } }; // together they leave a pane that has not turned yet just as it was
            for (int i = 0; i < n; i++)
            {
                double l = f.X + f.Width * i / n, r = f.X + f.Width * (i + 1) / n, hang = n == 2 ? i == 0 ? l : r : (l + r) / 2; var turned = new AxisAngleRotation3D(new Vector3D(0, 1, 0), 0); hinges.Add(turned);
                Func<double, double, Point3D> to = (px, py) => new Point3D(px - area.Width / 2, area.Height / 2 - py, 0); Func<double, double, Point> uv = (px, py) => new Point(px / area.Width, py / area.Height);
                var m = Goo.Ice(new MeshGeometry3D { Positions = { to(l, f.Top), to(l, f.Bottom), to(r, f.Bottom), to(r, f.Top) }, TextureCoordinates = { uv(l, f.Top), uv(l, f.Bottom), uv(r, f.Bottom), uv(r, f.Top) }, TriangleIndices = { 0, 1, 2, 0, 2, 3 } });
                all.Children.Add(new GeometryModel3D(m, paper) { Transform = new RotateTransform3D(turned, new Point3D(hang - area.Width / 2, 0, 0)) });
            }
            deep = new Viewport3D { IsHitTestVisible = false, Width = area.Width, Height = area.Height, Camera = new PerspectiveCamera(new Point3D(0, 0, eye), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), 2 * Math.Atan(area.Width / 2 / eye) * 180 / Math.PI) { NearPlaneDistance = 100, FarPlaneDistance = 9000 }, Children = { new ModelVisual3D { Content = all } } };
            if (me != IntPtr.Zero) ((Grid)stage.Content).Children.Add(deep);
        }
    }
    static void Clear() // hides the stage once empty frames have really been shown, so the next time does not begin with this picture
    {
        int n = 0; Loop.Run(delegate(double dt) { if (current != null || swap != null || stage == null) return false; if (++n < 4) return true; stage.Content = null; stage.Hide(); Dock.Tidy(); return false; });
    }
}
