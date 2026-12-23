using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// The user's own photo on the bar. It fills the bar without being stretched: the bar shows one strip of it.
public static class Photo
{
    public static string File(Settings s) { string f = s.Photo == "" ? null : Path.Combine(Settings.Dir, s.Photo); return f != null && System.IO.File.Exists(f) ? f : null; }

    // Keeps a copy, so the original may be moved or deleted: the right way up, and no larger than any screen needs.
    public static string Keep(string from, string kind = "photo-")
    {
        int w, h, turn = 1;
        using (var s = System.IO.File.OpenRead(from))
        {
            var f = BitmapDecoder.Create(s, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0]; w = f.PixelWidth; h = f.PixelHeight;
            try { var m = f.Metadata as BitmapMetadata; object o = m == null ? null : m.GetQuery("System.Photo.Orientation"); if (o != null) turn = Convert.ToInt32(o); } catch (Exception) { } // not every kind of picture can say which way up it is
        }
        const int most = 3840; BitmapSource b = Read(from, w >= h ? Math.Min(w, most) : (int)Math.Max(1, Math.Round(w * Math.Min(1, (double)most / h))));
        var t = new TransformGroup(); if (turn == 2 || turn == 4 || turn == 5 || turn == 7) t.Children.Add(new ScaleTransform(-1, 1)); // as cameras count: mirrored, then turned
        int angle = turn == 3 || turn == 4 ? 180 : turn == 6 || turn == 7 ? 90 : turn == 8 || turn == 5 ? 270 : 0; if (angle != 0) t.Children.Add(new RotateTransform(angle));
        if (t.Children.Count > 0) b = new TransformedBitmap(b, t);
        string name = kind + DateTime.Now.Ticks + ".jpg", to = Path.Combine(Settings.Dir, name);
        var e = new JpegBitmapEncoder { QualityLevel = 94 }; e.Frames.Add(BitmapFrame.Create(Flat(b)));
        using (var s = System.IO.File.Create(to)) e.Save(s);
        return name;
    }
    public static void Forget(string except) { foreach (var f in Directory.GetFiles(Settings.Dir, "photo-*.jpg")) if (Path.GetFileName(f) != except) try { System.IO.File.Delete(f); } catch (IOException) { } }

    static BitmapSource Read(string file, int width)
    {
        var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreImageCache | BitmapCreateOptions.IgnoreColorProfile;
        b.DecodePixelWidth = width; b.UriSource = new Uri(file); b.EndInit(); b.Freeze(); return b;
    }
    static BitmapSource Flat(BitmapSource s) // see-through parts turn black
    {
        int w = s.PixelWidth, h = s.PixelHeight; var px = Pixels(s); var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, w * 4); b.Freeze(); return b;
    }
    static byte[] Pixels(BitmapSource s) { var px = new byte[s.PixelWidth * s.PixelHeight * 4]; new FormatConvertedBitmap(s, PixelFormats.Pbgra32, null, 0).CopyPixels(px, s.PixelWidth * 4, 0); return px; }

    // Size of the whole photo when it just covers w x h.
    public static Size Cover(double photoW, double photoH, double w, double h) { double k = Math.Max(w / photoW, h / photoH); return new Size(Math.Max(w, Math.Round(photoW * k)), Math.Max(h, Math.Round(photoH * k))); }
    // The strip the bar shows, pixel for pixel; at: 0 is the top (or left) of the photo, 1 the other end; pad: how much of it lies around the bar, for when the water rises; white: for the white style.
    public static System.Drawing.Bitmap Strip(string file, int w, int h, double at, int pad = 0, bool white = false)
    {
        int pw, ph; using (var s = System.IO.File.OpenRead(file)) { var f = BitmapDecoder.Create(s, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0]; pw = f.PixelWidth; ph = f.PixelHeight; }
        var all = Cover(pw, ph, w, h); var b = Read(file, (int)all.Width); if (b.PixelHeight < h) b = Read(file, (int)Math.Ceiling(all.Width * h / b.PixelHeight)); // rounded down a line too far
        Func<int, int, int> from = (all1, part) => (int)Math.Max(0, Math.Min(all1 - part, (all1 - (part - 2 * pad)) * at - pad)); int x = from(b.PixelWidth, w), y = from(b.PixelHeight, h); var px = new byte[w * h * 4];
        new FormatConvertedBitmap(b, PixelFormats.Bgr32, null, 0).CopyPixels(new Int32Rect(x, y, w, h), px, w * 4, 0);
        for (int i = 0; i < px.Length; i += 4) // white words on it must stay readable: bright parts are held back at half, dark ones stay as they are. The other way round for the white style
        {
            double l = (px[i] * .11 + px[i + 1] * .59 + px[i + 2] * .3) / 255, much = white ? 1 / (2 - l) : 1 / (1 + l);
            for (int c = i; c < i + 3; c++) px[c] = (byte)(white ? 255 - (255 - px[c]) * much : px[c] * much);
        }
        var r = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppRgb); var d = r.LockBits(new System.Drawing.Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.WriteOnly, r.PixelFormat);
        Marshal.Copy(px, 0, d.Scan0, px.Length); r.UnlockBits(d); return r;
    }
    // Where the best strip is: with something in it, colourful, and rather near the middle than at an edge. w and h: shape of the bar.
    public static double Best(string file, double w, double h)
    {
        var b = Read(file, 96); int across = b.PixelWidth, down = b.PixelHeight; var px = Pixels(b);
        var all = Cover(across, down, across, across * h / w); if (all.Width > across + .5) return .5; // wider than the bar: its middle
        int band = Math.Max(1, (int)Math.Round(across * h / w)), n = down - band; if (n < 1) return .5;
        var row = new double[down];
        for (int y = 0; y < down; y++)
        {
            double colour = 0, change = 0, spread = 0; var sum = new double[3]; var square = new double[3];
            for (int x = 0; x < across; x++)
            {
                int o = (y * across + x) * 4; int hi = Math.Max(px[o], Math.Max(px[o + 1], px[o + 2])), lo = Math.Min(px[o], Math.Min(px[o + 1], px[o + 2])); colour += hi - lo; for (int c = 0; c < 3; c++) { sum[c] += px[o + c]; square[c] += px[o + c] * px[o + c]; }
                if (x > 1) change += Math.Min(60, Math.Abs(px[o] - px[o - 8]) + Math.Abs(px[o + 1] - px[o - 7]) + Math.Abs(px[o + 2] - px[o - 6]));
            }
            for (int c = 0; c < 3; c++) spread += Math.Sqrt(Math.Max(0, square[c] / across - sum[c] * sum[c] / across / across));
            row[y] = spread + change / across * .7 + colour / across * .25 + 1;
        }
        int best = 0; double top = -1;
        for (int y = 0; y <= n; y++) { double off = (double)y / n - .5, v = row.Skip(y).Take(band).Average() * (1 - 1.8 * off * off); if (v > top) { top = v; best = y; } }
        return (double)best / n;
    }
}
