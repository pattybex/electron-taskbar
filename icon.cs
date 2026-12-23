using System;
using System.Threading.Tasks;
// The app icon, worked out point by point: an E of liquid glass, its middle a drop that is just leaving.
public static class Ico
{
    struct V { public double X, Y, Z; public V(double x, double y, double z) { X = x; Y = y; Z = z; } public static V operator +(V a, V b) { return new V(a.X + b.X, a.Y + b.Y, a.Z + b.Z); } public static V operator *(V a, double k) { return new V(a.X * k, a.Y * k, a.Z * k); } public double Dot(V b) { return X * b.X + Y * b.Y + Z * b.Z; } public V Unit() { return this * (1 / Math.Sqrt(Dot(this))); } }
    static double Clamp(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
    static double Step(double a, double b, double v) { v = Clamp((v - a) / (b - a)); return v * v * (3 - 2 * v); }
    static V Mix(V a, V b, double k) { return a * (1 - k) + b * k; }
    static V C(int rgb) { Func<int, double> f = c => Math.Pow(c / 255.0, 2.2); return new V(f(rgb >> 16 & 255), f(rgb >> 8 & 255), f(rgb & 255)); }
    static double Join(double a, double b, double k) { double h = Math.Max(k - Math.Abs(a - b), 0) / k; return Math.Min(a, b) - h * h * h * k / 6; }
    static double Line(double x, double y, double ax, double ay, double bx, double by, double r) { double dx = bx - ax, dy = by - ay, t = Clamp(((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy)); dx = x - ax - dx * t; dy = y - ay - dy * t; return Math.Sqrt(dx * dx + dy * dy) - r; }
    static double Shape(double x, double y, double r, bool small)
    {
        const double L = -.32, R = .33, H = .385, Turn = .17; // one line drawn from the top right around to the bottom right, then its middle
        double d; if (x > R) { double b = Math.Abs(y) - H; d = Math.Sqrt((x - R) * (x - R) + b * b) - r; } else { double a = L + Turn - x, b = Math.Abs(y) - (H - Turn), o = Math.Sqrt(Math.Max(a, 0) * Math.Max(a, 0) + Math.Max(b, 0) * Math.Max(b, 0)) + Math.Min(Math.Max(a, b), 0) - Turn; d = Math.Abs(o) - r; }
        if (small) return Join(d, Line(x, y, L, 0, .17, 0, r * .95), .08);
        double arm = Line(x, y, L, 0, .05, 0, r * .36), drop = Math.Sqrt((x - .215) * (x - .215) + y * y) - r * 1.16; return Join(d, Join(arm, drop, .30), .26);
    }
    static V Sky(V n) // what the glass mirrors: a bright window above, blue light around, violet from below
    {
        var c = Mix(C(0x1A2AA8), C(0xCFE2FF), Step(-.7, .8, n.Y)); c = Mix(c, C(0x9B5CFF), .7 * Step(.2, .95, -n.Y) * Step(-.7, .6, n.X)); return c + new V(1, 1, 1) * (1.3 * Step(.50, .66, n.Y) * Step(.0, .3, n.Z)) + C(0x7FE0FF) * (.5 * Step(.75, .98, -n.X));
    }
    static V Ground(double x, double y)
    {
        var c = Mix(C(0x161B33), C(0x05060C), Step(-1, .7, y)); c = c + C(0x2F55FF) * (.50 * Math.Exp(-(x * x + (y - .06) * (y - .06)) * 3.6)); c = c + C(0x8A3DFF) * (.30 * Math.Exp(-((x - .60) * (x - .60) + (y - .66) * (y - .66)) * 3.2)); return c + C(0x2AA8FF) * (.13 * Math.Exp(-((x + .66) * (x + .66) + (y + .62) * (y + .62)) * 3.2));
    }
    // How high the glass stands, worked out once and smoothed so that no fold shows where two parts meet.
    const int M = 700; static double[] Heights(double r, bool small)
    {
        var h = new double[M * M]; Parallel.For(0, M, j => { for (int i = 0; i < M; i++) { double t = Clamp(-Shape(i * 2.0 / (M - 1) - 1, j * 2.0 / (M - 1) - 1, r, small) / r); h[j * M + i] = r * Math.Sqrt(1 - (1 - t) * (1 - t)); } });
        for (int k = 0; k < 6; k++) { int side = k % 2 == 0 ? 1 : M; var o = new double[M * M]; const int w = 5; Parallel.For(0, M, j => { for (int i = w; i < M - w; i++) { int at = side == 1 ? j * M + i : i * M + j; double v = 0; for (int q = -w; q <= w; q++) v += h[at + q * side]; o[at] = v / (2 * w + 1); } }); h = o; } return h;
    }
    static double At(double[] h, double x, double y) { double a = (x + 1) / 2 * (M - 1), b = (y + 1) / 2 * (M - 1); int i = (int)a, j = (int)b; if (i < 0 || j < 0 || i > M - 2 || j > M - 2) return 0; a -= i; b -= j; int p = j * M + i; return (h[p] * (1 - a) + h[p + 1] * a) * (1 - b) + (h[p + M] * (1 - a) + h[p + M + 1] * a) * b; }
    public static byte[] Draw(int n)
    {
        bool small = n <= 32; double r = n <= 20 ? .150 : small ? .142 : .124, edge = small ? .995 : .965, zoom = n <= 20 ? 1.2 : small ? 1.14 : 1.04; int fine = n <= 64 ? 12 : n <= 256 ? 6 : 3; var px = new byte[n * n * 4]; var h = Heights(r, small);
        Parallel.For(0, n, j =>
        {
            for (int i = 0; i < n; i++)
            {
                double red = 0, green = 0, blue = 0, all = 0;
                for (int b = 0; b < fine; b++) for (int a = 0; a < fine; a++)
                {
                    double x = ((i + (a + .5) / fine) / n * 2 - 1), y = ((j + (b + .5) / fine) / n * 2 - 1), q = Math.Pow(Math.Pow(Math.Abs(x / edge), 5) + Math.Pow(Math.Abs(y / edge), 5), .2); if (q > 1) continue;
                    var c = Ground(x, y); double u = x / zoom, v = y / zoom, d = Shape(u, v, r, small); if (!small) c = c + C(0xC4D4FF) * (Step(.981, .987, q) * (.05 + .38 * Step(.35, -1, y + x * .35))); // a fine line of light along the edge
                    c = c * (1 - .6 * Step(.12, -.05, Shape(u, v - .085, r, small))); c = c + C(0x3F66FF) * (.40 * Math.Exp(-Math.Max(0, d) * 13)); // its shadow, and its light on the ground
                    if (d < 0)
                    {
                        const double e = .004; double gx = (At(h, u + e, v) - At(h, u - e, v)) / (2 * e), gy = (At(h, u, v + e) - At(h, u, v - e)) / (2 * e); var m = new V(-gx, gy, .82).Unit(); // y up from here on
                        double shine = Math.Pow(1 - m.Z, 1.6), up = Step(-.85, .75, m.Y); var into = Ground(x - m.X * .4, y + m.Y * .4) * 1.4; // the ground, bent as through a lens
                        var body = Mix(C(0x5B73FF), C(0xFAFCFF), up); body = Mix(body, C(0xA66BFF), .55 * Step(.1, .9, -m.Y) * Step(-.4, .45, u)); var glass = Mix(into, body, .80); var mirror = new V(2 * m.Z * m.X, 2 * m.Z * m.Y, 2 * m.Z * m.Z - 1);
                        glass = Mix(glass, Sky(mirror), Clamp(.10 + .75 * shine)); glass = glass + new V(1, 1, 1) * (1.5 * Math.Pow(Math.Max(0, mirror.Dot(new V(-.40, .72, .56).Unit())), 46)) + C(0xB9C6FF) * (.75 * Math.Pow(Math.Max(0, mirror.Dot(new V(.30, -.84, .45).Unit())), 14)); // the lamp, and the light that comes out again below
                        c = Mix(c, glass, Step(0, -.006, d));
                    }
                    red += c.X; green += c.Y; blue += c.Z; all++;
                }
                if (all == 0) continue; int o = (j * n + i) * 4; Func<double, byte> say = l => { l /= all; l = l * (1 + l * .12) / (1 + l * .16); return (byte)Math.Round(255 * Clamp(Math.Pow(l, 1 / 2.2))); }; px[o] = say(blue); px[o + 1] = say(green); px[o + 2] = say(red); px[o + 3] = (byte)Math.Round(255 * all / (fine * fine));
            }
        }); return px;
    }
}
