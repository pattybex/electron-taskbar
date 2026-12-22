using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

// The sound of a click. Each one is worked out from the way real things ring: what is struck, how hard the thing is that strikes it, and the room around it. No recordings, so the pitch can be anything.
// It goes to Windows in portions of about 5 ms, so you hear it as you press. The speakers are only kept busy for a moment after the last click.
public static class Taps
{
    public static readonly string[] Kinds = { "Thock", "Creamy", "Clicky", "Crisp", "Mouse", "Button", "Switch", "Typewriter", "Soft", "Pop", "Bubble", "Water", "Wood", "Ceramic", "Marble", "Glass", "Chime", "Pluck", "Tick", "Snap", "Swoosh", "Sci-fi", "Zap", "Retro" };
    class Set { public string Key; public float[][] Down, Up; }
    class Voice { public float[] S; public int At; public float Loud; } // S: left and right in turn; At: how far it has been played
    public static volatile bool On, Hush; // Hush: the library plays its own
    static volatile Set now; static volatile bool release; static float loud; static string kind; static double tone; static int rate = 48000; static readonly Random rnd = new Random();
    static readonly List<Voice> asked = new List<Voice>(); static readonly AutoResetEvent go = new AutoResetEvent(false); static Thread player; static readonly object one = new object();

    public static float Gain(double volume) { return (float)Math.Pow(volume / 100, 1.7); } // even steps for the ear
    public static void Wear(Settings s)
    {
        On = s.Sounds && s.SoundVolume > 0; release = s.SoundUp; loud = Gain(s.SoundVolume); kind = s.Sound; tone = s.SoundTone; string key = kind + tone + rate; if (!On || now != null && now.Key == key) return;
        Task.Run(delegate { try { var made = Make(kind, tone, rate, key); if (key == kind + tone + rate) now = made; Wake(); } catch (Exception e) { App.Log(e); } });
    }
    static int before; static float[] Pick(float[][] all) { before = (before + 1 + rnd.Next(all.Length - 1)) % all.Length; return all[before]; } // never the same one twice in a row: that sounds like a machine
    public static void Down() { var n = now; if (On && !Hush && n != null) Ask(Pick(n.Down), loud * (float)(.88 + .12 * rnd.NextDouble())); }
    public static void Up() { var n = now; if (On && !Hush && release && n != null) Ask(Pick(n.Up), loud * (float)(.85 + .15 * rnd.NextDouble())); }
    public static void Try(Settings s) // in the library, also while the sounds are off
    {
        string what = s.Sound; double t = s.SoundTone; float v = Gain(s.SoundVolume); bool both = s.SoundUp;
        Task.Run(async delegate { try { var made = Make(what, t, rate, ""); Ask(made.Down[0], v); if (both) { await Task.Delay(95); Ask(made.Up[0], v); } } catch (Exception e) { App.Log(e); } });
    }
    static void Ask(float[] s, float v)
    {
        lock (one) { if (asked.Count > 8) asked.RemoveAt(0); asked.Add(new Voice { S = s, Loud = v }); }
        Wake();
    }
    static void Wake() { lock (one) if (player == null) { player = new Thread(Run) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "Sounds" }; player.Start(); } go.Set(); }

    // ---------- how they are made ----------
    static Set Make(string kind, double tone, int rate, string key)
    {
        double k = Math.Pow(2, (tone - 50) / 50); // an octave down to an octave up
        Func<int, bool, float[]> one = (i, up) => Room(Render(kind, up, k * (1 + (i - 2.5) * .006), up ? i + 9 : i, rate), rate, i, tuned.Contains(kind) ? .1 : airy.Contains(kind) ? .095 : .065);
        return new Set { Key = key, Down = Enumerable.Range(0, 6).Select(i => one(i, false)).ToArray(), Up = Enumerable.Range(0, 6).Select(i => one(i, true)).ToArray() };
    }
    static readonly string[] tuned = { "Glass", "Chime", "Pluck", "Sci-fi" }, airy = { "Water", "Bubble", "Pop", "Ceramic", "Marble", "Snap", "Swoosh", "Wood", "Zap" }; static readonly double[] scale = { 1, 1.25, 1.5, 1.125, 1.6667, 2 }; // how much of the room is heard; five notes that always go together
    static float[] Room(float[] dry, int rate, int seed, double wet) // many small, dull echoes that die away within a tenth of a second, others for each ear: it happens on your desk and not inside your head
    {
        int far = rate * 9 / 100, n = dry.Length; var o = new float[(n + far) * 2]; var r = new Random(seed + 40); var dull = new float[n]; float x = 0, y = 0, a = (float)(1 - Math.Exp(-2 * Math.PI * 3800 / rate)); for (int i = 0; i < n; i++) { x += (dry[i] - x) * a; y += (x - y) * a; dull[i] = y; o[i * 2] = o[i * 2 + 1] = dry[i] * .92f; }
        for (int side = 0; side < 2; side++) for (int e = 0; e < 130; e++)
        {
            double t = .0016 + .088 * (e + r.NextDouble()) / 130; int at = (int)(t * rate); float v = (float)(wet * Math.Exp(-t / .021) * (r.Next(2) == 0 ? 1 : -1)); if (Math.Abs(v) < .0004) break;
            for (int i = 0, q = at * 2 + side; i < n; i++, q += 2) o[q] += dull[i] * v;
        }
        return o;
    }
    public static float[] Render(string kind, bool up, double k, int seed, int rate)
    {
        var s = new double[(int)(rate * (kind == "Glass" || kind == "Chime" ? .85 : kind == "Pluck" ? .5 : kind == "Water" || kind == "Ceramic" || kind == "Sci-fi" ? .36 : kind == "Marble" ? .28 : .2))]; var r = new Random(seed * 77 + 5);
        double q = 1, brief = up ? .72 : 1; bool sung = tuned.Contains(kind); if (up) { k *= sung ? 1.5 : kind == "Bubble" || kind == "Pop" || kind == "Water" ? 1.3 : 1.15; q = sung ? .42 : kind == "Clicky" || kind == "Crisp" || kind == "Switch" ? .62 : .48; } // letting go is lighter, shorter and higher
        // Something is struck. touch: how long the two are in contact, in thousandths of a second (soft things longer, and what is soft wakes no high tones). Then its tones: pitch, how long it rings in thousandths of a second, loudness.
        Action<double, double, double, double[]> strike = (at, touch, loud, tones) =>
        {
            touch /= 1000; int from = (int)(at / 1000 * rate); for (int j = 0; j < tones.Length; j += 3)
            {
                double f = tones[j] * k * (1 + (r.NextDouble() - .5) * (sung ? .001 : .016)), fade = tones[j + 1] / 1000 * brief / Math.Pow(k, .4), v = tones[j + 2] * loud * (1 + (r.NextDouble() - .5) * .24); if (f > rate * .45) continue;
                double z = 2 * f * touch, soft = Math.Abs(1 - z * z) < .02 ? Math.PI / 4 : Math.Abs(Math.Cos(Math.PI * z / 2) / (1 - z * z)); v *= Math.Max(soft, .5 / (1 + z * z)); if (up && f < 300) v *= .5;
                double w = 2 * Math.PI * f / rate, p = 0, e = v, fall = Math.Exp(-1 / (fade * rate)), g = 1, open = Math.Exp(-1 / (Math.Max(.00005, touch * .4) * rate)); double bend = fade > .04 ? .002 : .035; int end = Math.Min(s.Length, from + (int)(fade * 9 * rate)); // bend: struck hard, short tones begin a little sharp
                for (int i = from; i < end; i++) { s[i] += Math.Sin(p) * e * (1 - g); p += w * (1 + bend * e / v); e *= fall; g *= open; }
            }
        };
        Action<double, double, double, double, double, double, double> breath = (at, f, to, wide, rise, fade, loud) => // noise around a pitch that may move: things that touch, rub or let air go
        {
            double low = 0, band = 0; int from = (int)(at / 1000 * rate); rise /= 1000; fade /= 1000 / brief; for (int i = from; i < s.Length; i++)
            {
                double t = (double)(i - from) / rate, e = Math.Exp(-t / fade) * (1 - Math.Exp(-t / rise)); if (t > rise * 4 && e < .0004) break; double c = 2 * Math.Sin(Math.PI * Math.Min(rate / 6.5, (to + (f - to) * Math.Exp(-t / .03)) * k) / rate);
                for (int twice = 0; twice < 2; twice++) { low += c * .5 * band; band += c * .5 * ((r.NextDouble() * 2 - 1) - low - wide * band); } s[i] += band * wide * loud * e * 1.6;
            }
        };
        Action<double, double, double, double, double, double> bubble = (at, f0, f1, time, fade, loud) => // the tone climbs as the hole in the water closes
        {
            double p = 0; int from = (int)(at / 1000 * rate); time /= 1000; fade /= 1000 / brief; for (int i = from; i < s.Length; i++) { double t = (double)(i - from) / rate, e = Math.Exp(-t / fade); if (e < .0004) break; p += 2 * Math.PI * (f1 + (f0 - f1) * Math.Exp(-t / time)) * k / rate; s[i] += (Math.Sin(p) + .16 * Math.Sin(2 * p + .4) + .05 * Math.Sin(3 * p)) * loud * e * (1 - Math.Exp(-t / .0009)); }
        };
        double note = scale[seed % scale.Length];
        if (kind == "Thock") { strike(0, .34, 1, new[] { 104, 30, .5, 178, 31, 1, 262, 24, .85, 397, 17, .6, 604, 12, .42, 921, 8, .3, 1440, 5, .24, 2310, 3.2, .2, 3650, 2, .14 }); breath(0, 700, 420, 1.1, .2, 6, .5); breath(0, 3600, 3000, .9, .05, 1.3, .16); if (!up) { strike(11.5, .9, .2, new[] { 151, 24, 1, 318, 14, .7, 700, 7, .3 }); breath(12, 900, 600, 1, .4, 5, .1); } }
        else if (kind == "Creamy") { strike(0, .6, 1, new[] { 158, 19, .45, 241, 21, .8, 356, 19, 1, 528, 14, .72, 797, 9.5, .46, 1190, 6.5, .3, 1830, 4, .2 }); breath(0, 1000, 620, .9, .3, 5.5, .34); if (!up) strike(9, 1.2, .2, new[] { 205, 17, 1, 410, 10, .5 }); }
        else if (kind == "Clicky") { strike(0, .05, .8, new[] { 1620, 3.6, .3, 2480, 3.4, .6, 3720, 2.7, .9, 5350, 1.9, .6, 7450, 1.2, .3 }); breath(0, 5200, 5200, .7, .03, .9, .6); if (!up) { strike(6.8, .26, 1, new[] { 152, 20, .5, 232, 20, .8, 405, 14, .75, 735, 9, .55, 1490, 5, .42, 2750, 3, .3 }); breath(6.8, 1900, 1200, .8, .1, 3, .4); strike(9.4, .05, .3, new[] { 2480, 3, .6, 3900, 2.2, .8 }); } }
        else if (kind == "Crisp") { strike(0, .09, 1, new[] { 236, 9, .3, 640, 7, .5, 1210, 5.5, .7, 1960, 4.4, .85, 3150, 3.2, .7, 4820, 2.1, .4, 6900, 1.3, .2 }); breath(0, 3900, 3300, .8, .03, 1.2, .5); strike(1.9, .12, .34, new[] { 980, 6, .6, 2240, 4, .8, 3700, 2.6, .6 }); }
        else if (kind == "Mouse") { strike(0, .24, 1, new[] { 176, 13, .5, 402, 10, .85, 845, 7, .9, 1610, 4.6, .62, 2720, 3, .4, 4300, 1.8, .2 }); breath(0, 2300, 1700, .8, .06, 1.7, .32); strike(2.6, .3, .26, new[] { 520, 8, .9, 1130, 5, .7 }); }
        else if (kind == "Button") { strike(0, .2, 1, new[] { 148, 18, .5, 318, 16, .85, 688, 12, 1, 1130, 8.5, .7, 1980, 5.5, .5, 3300, 3.2, .3 }); breath(0, 1700, 1100, .7, .08, 3.4, .5); if (!up) { strike(4, .4, .055, new[] { 2110, 30, 1, 3480, 22, .7 }); strike(17, .16, .42, new[] { 420, 13, .7, 905, 10, 1, 1630, 6, .7, 2900, 3.5, .5 }); breath(17, 2200, 1700, .7, .05, 2, .22); } }
        else if (kind == "Switch") { strike(0, .1, .55, new[] { 1380, 4, .6, 2600, 3, .8, 4200, 2, .6 }); strike(3.6, .12, 1, new[] { 128, 24, .6, 236, 22, .9, 515, 16, 1, 985, 11, .75, 1860, 7, .6, 3550, 3.6, .4, 5600, 2, .2 }); breath(3.6, 2600, 1500, .6, .04, 3, .62); }
        else if (kind == "Typewriter") { strike(0, .1, .3, new[] { 1900, 4, .7, 3300, 3, .6 }); strike(7, .08, 1, new[] { 186, 22, .75, 415, 15, .5, 1010, 12, .4, 1480, 13, .62, 2620, 10, .52, 3990, 7, .34, 5650, 4, .2 }); breath(7, 2700, 1500, .5, .04, 5.5, .7); if (!up) { strike(33, .12, .2, new[] { 820, 9, .6, 2210, 9, 1, 3500, 6, .5 }); breath(33, 3300, 2600, .6, .1, 3, .12); } }
        else if (kind == "Soft") { strike(0, 1.5, 1, new[] { 218, 22, .5, 436, 21, 1, 655, 13, .34, 1308, 7, .2 }); breath(0, 900, 500, .8, .8, 6, .1); }
        else if (kind == "Pop") { bubble(0, 255, 1180, 7.5, 13, 1); strike(0, .5, .5, new[] { 168, 16, 1, 335, 9, .6 }); breath(0, 1900, 1200, .7, .05, 1.8, .3); breath(4, 700, 500, .7, 1, 9, .06); }
        else if (kind == "Bubble") { bubble(0, 395, 1120, 23, 33, 1); if (!up) { bubble(41, 690, 1750, 14, 17, .2); bubble(66, 940, 2200, 11, 12, .09); } }
        else if (kind == "Water") { strike(0, .2, .22, new[] { 1250, 4, 1, 2300, 3, .7 }); breath(0, 3400, 1800, .6, .1, 5, .16); bubble(3, 640, 1560, 26, 46, 1); if (!up) { bubble(55, 1080, 2250, 16, 27, .32); bubble(93, 1420, 2650, 12, 19, .13); bubble(124, 1800, 3100, 10, 14, .06); } }
        else if (kind == "Wood") { strike(0, .24, 1, new[] { 214, 14, .3, 388, 17, .5, 741, 25, 1, 1392, 13, .6, 2215, 8, .42, 3430, 5, .26, 5150, 3, .12 }); breath(0, 1200, 900, .7, .06, 2.8, .32); }
        else if (kind == "Ceramic") { strike(0, .11, 1, new[] { 402, 12, .3, 836, 26, .4, 1742, 52, 1, 1751, 44, .4, 2630, 36, .5, 3985, 23, .34, 5570, 13, .16 }); breath(0, 2900, 2500, .7, .04, 1.4, .2); }
        else if (kind == "Marble") for (int i = 0; i < (up ? 1 : 4); i++) { double at = new[] { 0, 68, 111, 137 }[i], v = new[] { 1, .27, .11, .05 }[i]; strike(at, .07 + .05 * i, v, new[] { 560, 9, .35, 1135, 11, .45, 2320, 21, 1, 3415, 14, .55, 4790, 9.5, .36, 6400, 6, .16 }); breath(at, 3600, 3000, .7, .03, .9, .22 * v); }
        else if (kind == "Glass") { strike(0, .16, 1, new[] { 659, 60, .16, 1318.5, 190, .8, 1323, 165, .42, 1976, 95, .2, 3062, 90, .5, 3070, 80, .2, 5610, 44, .24, 8400, 18, .08 }); breath(0, 4200, 3600, .8, .04, 1.2, .16); }
        else if (kind == "Chime") { double f = 784 * note; strike(0, .3, 1, new[] { f, 210, 1, f * 1.002, 180, .35, f * 2, 120, .3, f * 2.756, 85, .34, f * 5.404, 32, .16, f / 2, 60, .16 }); breath(0, 2600, 2200, .8, .05, 1.6, .1); }
        else if (kind == "Pluck") { double f = 392 * note; strike(0, .45, 1, new[] { f, 120, 1, f * 2.001, 66, .55, f * 3.004, 40, .36, f * 4.01, 26, .24, f * 5.02, 18, .16, f * 6.3, 9, .16 }); breath(0, 1500, 900, .8, .1, 3, .14); }
        else if (kind == "Tick") { double f = seed % 2 == 0 ? 1 : .82; strike(0, .08, 1, new[] { 410 * f, 9, .3, 1180 * f, 8, .6, 2440 * f, 7.5, 1, 3860 * f, 4.5, .6, 6050 * f, 2.4, .28 }); breath(0, 4400, 3800, .8, .03, .9, .3); if (!up) strike(5.5, .1, .16, new[] { 1650 * f, 6, 1, 3100 * f, 4, .7 }); }
        else if (kind == "Snap") { breath(0, 1500, 1500, .5, .3, 2.2, .3); breath(2.4, 2050, 1700, .32, .05, 7.5, 1.2); strike(2.4, .14, .6, new[] { 235, 10, .4, 1120, 7, .7, 1880, 8, 1, 2900, 5, .6 }); }
        else if (kind == "Swoosh") { breath(0, 420, 2500, .55, 14, 26, 1); breath(6, 900, 4800, .7, 16, 20, .3); strike(0, 1, .12, new[] { 190, 26, 1, 380, 15, .5 }); }
        else if (kind == "Sci-fi") // a tone that shakes another one, and its fifth just after
            for (int j = 0; j < (up ? 1 : 2); j++) { double p = 0, m = 0, f = (j == 0 ? 880 : 1320) * k; int from = j * rate * 26 / 1000; for (int i = from; i < s.Length; i++) { double t = (double)(i - from) / rate, e = Math.Exp(-t / (.034 + .02 * j)) * (1 - Math.Exp(-t / .0009)), b = f * (1 + .32 * Math.Exp(-t / .006)); m += 2 * Math.PI * b * 2.01 / rate; p += 2 * Math.PI * b / rate; s[i] += Math.Sin(p + 1.5 * Math.Exp(-t / .02) * Math.Sin(m)) * e * (j == 0 ? 1 : .62); } }
        else if (kind == "Zap") { double p = 0, x = 0; for (int i = 0; i < s.Length; i++) { double t = (double)i / rate, f = (210 + 2600 * Math.Exp(-t / .013)) * k; p += f / rate; double v = 0; for (int h = 1; h < 14 && f * h < rate * .42; h++) v += Math.Sin(2 * Math.PI * h * p) / h * Math.Exp(-h * .16); x += (v - x) * .5; s[i] = x * Math.Exp(-t / (.034 * brief)) * (1 - Math.Exp(-t / .0004)); } breath(0, 5200, 2600, .6, .1, 9, .16); }
        else // Retro
        {
            double p = 0; for (int i = 0; i < s.Length; i++) { double t = (double)i / rate, f = up ? 1760 : t < .024 ? 880 : 1320, e = Math.Exp(-t / (up ? .012 : .03)) * Math.Min(1, t / .0006); p += f * k / rate; double v = 0; for (int h = 1; h < 12 && f * k * h < rate * .45; h += 2) v += Math.Sin(2 * Math.PI * h * p) / h * Math.Exp(-h * .12); s[i] += v * e; }
        }
        { double low = 0, w = 1 - Math.Exp(-2 * Math.PI * 55 / rate), air = 0, u = 1 - Math.Exp(-2 * Math.PI * 11000 / rate); for (int i = 0; i < s.Length; i++) { low += (s[i] - low) * w; air += (s[i] - low - air) * u; s[i] = air; } } // no rumble, nothing shrill
        // As loud as the others for the ear, which hears deep notes less.
        double hear = 0, sum = 0, most = 0, x1 = 0; double deep = 1 - Math.Exp(-2 * Math.PI * 420 / rate), slow = 1 - Math.Exp(-1 / (.03 * rate));
        foreach (var v in s) { x1 += (v - x1) * deep; double rest = v - .92 * x1; sum += (rest * rest - sum) * slow; hear = Math.Max(hear, sum); most = Math.Max(most, Math.Abs(v)); }
        double gain = Math.Min(.11 / Math.Sqrt(hear), 1.25 / most) * q; int tail = rate / 200; var o = new float[s.Length];
        for (int i = 0; i < s.Length; i++) o[i] = (float)(Math.Tanh(s[i] * gain) * Math.Min(1, (double)(s.Length - i) / tail)); // round tops instead of flat ones, and no edge at the end
        return o;
    }

    // ---------- playing them ----------
    [ComImport, Guid("7ED4EE07-8E67-4CD4-8C1A-2B7A5987AD42"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IClient
    {
        [PreserveSig] int Initialize(int share, uint how, long length, long period, IntPtr format, IntPtr session); [PreserveSig] int GetBufferSize(out int n); int a(); [PreserveSig] int GetCurrentPadding(out int n); int b(); [PreserveSig] int GetMixFormat(out IntPtr f); int c();
        [PreserveSig] int Start(); [PreserveSig] int Stop(); [PreserveSig] int Reset(); [PreserveSig] int SetEventHandle(IntPtr h); [PreserveSig] int GetService(ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object o); int d(); int e(); int f();
        [PreserveSig] int GetSharedModeEnginePeriod(IntPtr f, out int usual, out int step, out int least, out int most); int g(); [PreserveSig] int InitializeSharedAudioStream(uint how, int period, IntPtr format, IntPtr session);
    }
    [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IRender { [PreserveSig] int GetBuffer(int n, out IntPtr p); [PreserveSig] int ReleaseBuffer(int n, int how); }
    [DllImport("avrt", CharSet = CharSet.Unicode)] static extern IntPtr AvSetMmThreadCharacteristics(string task, ref int i);

    static IClient client; static IRender render; static string device; static int channels, ahead, room; static readonly AutoResetEvent more = new AutoResetEvent(false);
    static void Run()
    {
        int task = 0; AvSetMmThreadCharacteristics("Pro Audio", ref task); // the same right of way as other players of sound
        while (true)
        {
            go.WaitOne(); bool any; lock (one) any = asked.Count > 0;
            try { if (!any) Open(); else for (int i = 0; i < 2 && !Play(); i++) Close(); } // once more when the speakers were unplugged or changed
            catch (Exception e) { App.Log(e); Close(); }
            lock (one) if (client == null) asked.Clear(); // no speakers at all
        }
    }
    static void Close() { if (render != null) Marshal.ReleaseComObject(render); if (client != null) Marshal.ReleaseComObject(client); render = null; client = null; }
    static bool Open()
    {
        string id = Audio.Default(); if (client != null && id == device) return true; Close(); device = id; if (id == null) return false;
        var c = Audio.Open("7ED4EE07-8E67-4CD4-8C1A-2B7A5987AD42") as IClient; IntPtr f; if (c == null || c.GetMixFormat(out f) != 0) return false;
        try
        {
            channels = Marshal.ReadInt16(f, 2); int hz = Marshal.ReadInt32(f, 4), usual, step, least, most; if (Marshal.ReadInt16(f, 14) != 32) return false;
            int part = hz / 100; bool ok = false;
            if (c.GetSharedModeEnginePeriod(f, out usual, out step, out least, out most) == 0) { part = usual; int want = Math.Max(least, (hz / 200 + step - 1) / step * step); if (want < usual && c.InitializeSharedAudioStream(0x40000, want, f, IntPtr.Zero) == 0) { part = want; ok = true; } }
            if (!ok) { Marshal.ReleaseComObject(c); c = Audio.Open("7ED4EE07-8E67-4CD4-8C1A-2B7A5987AD42") as IClient; if (c == null || c.Initialize(0, 0x40000, 0, 0, f, IntPtr.Zero) != 0) return false; }
            object o; var g = typeof(IRender).GUID; if (c.SetEventHandle(more.SafeWaitHandle.DangerousGetHandle()) != 0 || c.GetBufferSize(out room) != 0 || c.GetService(ref g, out o) != 0) return false;
            client = c; render = (IRender)o; ahead = Math.Min(room, part * 2);
            if (hz != rate) { rate = hz; string key = kind + tone + rate; if (kind != null) now = Make(kind, tone, rate, key); lock (one) asked.Clear(); } // made for another speed; the next click is right
            return true;
        }
        finally { Marshal.FreeCoTaskMem(f); }
    }
    static bool Play() // false: start over with new speakers
    {
        if (!Open()) return false; var playing = new List<Voice>(); var mix = new float[0]; bool started = false; int quiet = 0; client.Reset();
        while (true)
        {
            lock (one) { playing.AddRange(asked); asked.Clear(); } if (playing.Count > 10) playing.RemoveRange(0, playing.Count - 10);
            int wait; if (client.GetCurrentPadding(out wait) != 0) return Back(playing); int n = ahead - wait;
            if (n > 0)
            {
                if (mix.Length < n * channels) mix = new float[n * channels]; Array.Clear(mix, 0, n * channels);
                foreach (var v in playing)
                    for (int i = 0; i < n && v.At * 2 < v.S.Length; i++, v.At++)
                    {
                        float l = v.S[v.At * 2] * v.Loud, r = v.S[v.At * 2 + 1] * v.Loud; int at = i * channels; if (channels == 1) mix[at] += (l + r) / 2; else { mix[at] += l; mix[at + 1] += r; }
                    }
                playing.RemoveAll(v => v.At * 2 >= v.S.Length); for (int i = 0; i < n * channels; i++) mix[i] = Math.Max(-1, Math.Min(1, mix[i]));
                IntPtr p; if (render.GetBuffer(n, out p) != 0) return Back(playing); Marshal.Copy(mix, 0, p, n * channels); if (render.ReleaseBuffer(n, 0) != 0) return Back(playing);
                quiet = playing.Count > 0 ? 0 : quiet + n;
            }
            if (!started) { started = true; if (client.Start() != 0) return Back(playing); }
            if (quiet > rate * 3) { client.Stop(); return true; } // lets the PC and the speakers sleep again
            if (!more.WaitOne(500)) return Back(playing);
        }
    }
    static bool Back(List<Voice> v) { lock (one) asked.InsertRange(0, v.Where(x => x.At < rate / 50)); return false; }
}
