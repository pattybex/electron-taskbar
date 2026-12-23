using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;

// Just enough of Direct3D 11 to draw a wallpaper: one picture made by one small program on the graphics card.
// The numbers are the places of the functions in Microsoft's own interfaces, which never change. One Painter belongs to one thread.
public sealed class Painter : IDisposable
{
    [DllImport("d3d11")] static extern int D3D11CreateDevice(IntPtr adapter, int type, IntPtr module, int flags, int[] levels, int n, int sdk, out IntPtr device, out int level, out IntPtr context);
    [StructLayout(LayoutKind.Sequential)] struct BUFFER { public int size, usage, bind, cpu, misc, stride; }
    [StructLayout(LayoutKind.Sequential)] struct TEXTURE { public int w, h, mips, array, format, count, quality, usage, bind, cpu, misc; }
    [StructLayout(LayoutKind.Sequential)] struct SAMPLER { public int filter, u, v, w; public float bias; public int most, compare; public float r, g, b, a, lo, hi; }
    [StructLayout(LayoutKind.Sequential)] struct DATA { public IntPtr p; public int row, depth; }
    [StructLayout(LayoutKind.Sequential)] struct VIEW { public float x, y, w, h, near, far; }
    [StructLayout(LayoutKind.Sequential)] struct SWAP { public int w, h, format, stereo, count, quality, usage, buffers, scaling, effect, alpha, flags; }

    delegate int Query(IntPtr o, ref Guid id, out IntPtr r); delegate int Make(IntPtr o, IntPtr desc, IntPtr data, out IntPtr r); delegate int Code(IntPtr o, byte[] code, IntPtr n, IntPtr link, out IntPtr r); delegate int MakeState(IntPtr o, IntPtr desc, out IntPtr r);
    delegate void Slots(IntPtr c, int at, int n, IntPtr[] what); delegate void Shade(IntPtr c, IntPtr s, IntPtr a, int n); delegate void Go(IntPtr c, int n, int from); delegate int Map(IntPtr c, IntPtr r, int sub, int how, int flags, out DATA d); delegate void Unmap(IntPtr c, IntPtr r, int sub);
    delegate void One(IntPtr c, IntPtr a); delegate void Topology(IntPtr c, int t); delegate void Targets(IntPtr c, int n, IntPtr[] t, IntPtr depth); delegate void Blend(IntPtr c, IntPtr s, float[] k, uint mask); delegate void Views(IntPtr c, int n, ref VIEW v); delegate void Two(IntPtr c, IntPtr a, IntPtr b);
    delegate void Fill(IntPtr c, IntPtr r, int sub, IntPtr box, byte[] data, int row, int depth); delegate void None(IntPtr c); delegate int Present(IntPtr s, int sync, int flags); delegate int Buffer(IntPtr s, int i, ref Guid id, out IntPtr r); delegate int Parent(IntPtr o, ref Guid id, out IntPtr r); delegate int Adapter(IntPtr o, out IntPtr r);
    delegate int ForWindow(IntPtr f, IntPtr device, IntPtr window, ref SWAP d, IntPtr full, IntPtr output, out IntPtr r); delegate int Number(IntPtr o, int n); delegate IntPtr Handle(IntPtr o);

    static T Fn<T>(IntPtr o, int slot) { return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(o), slot * IntPtr.Size), typeof(T)); }
    static void Ok(int r) { if (r < 0) Marshal.ThrowExceptionForHR(r); }
    public static void Free(ref IntPtr p) { if (p != IntPtr.Zero) Marshal.Release(p); p = IntPtr.Zero; }
    static IntPtr As(IntPtr o, string id) { var g = new Guid(id); IntPtr r; Ok(Marshal.QueryInterface(o, ref g, out r)); return r; }
    static IntPtr Pinned<S>(S s, Func<IntPtr, IntPtr> use) { var h = GCHandle.Alloc(s, GCHandleType.Pinned); try { return use(h.AddrOfPinnedObject()); } finally { h.Free(); } }

    IntPtr dev, ctx, vertex, numbers, sampler, mix; readonly Dictionary<string, IntPtr> scenes = new Dictionary<string, IntPtr>();
    readonly Slots constants, pictures; readonly Shade shade; readonly Go draw; readonly Map map; readonly Unmap unmap; readonly Targets targets; readonly Blend blend; readonly Views views; readonly Two copy; readonly None clear, flush;
    readonly IntPtr[] one = new IntPtr[1];
    public static Func<string, byte[]> Load = delegate(string name) { using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name + ".cso")) { var b = new byte[s.Length]; s.Read(b, 0, b.Length); return b; } };

    public Painter()
    {
        int level; Ok(D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, 0x20, new[] { 0xb000 }, 1, 7, out dev, out level, out ctx));
        try
        {
            var vs = Load("Vert"); Ok(Fn<Code>(dev, 12)(dev, vs, (IntPtr)vs.Length, IntPtr.Zero, out vertex));
            numbers = Pinned(new BUFFER { size = Wall.Numbers * 4, usage = 2, bind = 4, cpu = 0x10000 }, d => { IntPtr r; Ok(Fn<Make>(dev, 3)(dev, d, IntPtr.Zero, out r)); return r; });
            sampler = Pinned(new SAMPLER { filter = 0x15, u = 2, v = 2, w = 2, most = 1, compare = 8, hi = float.MaxValue }, d => { IntPtr r; Ok(Fn<MakeState>(dev, 23)(dev, d, out r)); return r; }); // mirrored past its edges
            var b = new int[2 + 8 * 8]; b[2] = 1; b[3] = 14; b[4] = 15; b[5] = 1; b[6] = 2; b[7] = 1; b[8] = 1; b[9] = 15; mix = Pinned(b, d => { IntPtr r; Ok(Fn<MakeState>(dev, 20)(dev, d, out r)); return r; }); // the new picture over the old one, as strong as we say
            constants = Fn<Slots>(ctx, 16); pictures = Fn<Slots>(ctx, 8); shade = Fn<Shade>(ctx, 9); draw = Fn<Go>(ctx, 13); map = Fn<Map>(ctx, 14); unmap = Fn<Unmap>(ctx, 15); targets = Fn<Targets>(ctx, 33); blend = Fn<Blend>(ctx, 35); views = Fn<Views>(ctx, 44); copy = Fn<Two>(ctx, 47); clear = Fn<None>(ctx, 110); flush = Fn<None>(ctx, 111);
            Ready();
            IntPtr x = As(dev, "54ec77fa-1377-44e6-8c32-88fd5f44c84c"); Fn<Number>(x, 10)(x, -7); Free(ref x); // a wallpaper comes after everything else
        }
        catch { Dispose(); throw; }
    }
    void Ready() { Fn<Topology>(ctx, 24)(ctx, 4); Fn<Shade>(ctx, 11)(ctx, vertex, IntPtr.Zero, 0); one[0] = numbers; constants(ctx, 0, 1, one); one[0] = sampler; Fn<Slots>(ctx, 10)(ctx, 0, 1, one); }
    IntPtr Scene(string name) { IntPtr p; if (scenes.TryGetValue(name, out p)) return p; var c = Load(name); Ok(Fn<Code>(dev, 15)(dev, c, (IntPtr)c.Length, IntPtr.Zero, out p)); return scenes[name] = p; }
    public int Lost { get { return Fn<Number0>(dev, 39)(dev); } } delegate int Number0(IntPtr o); // not 0 once the driver was restarted

    // Something to draw on: a window, or a picture we can read back.
    public sealed class Canvas : IDisposable
    {
        internal IntPtr texture, target, swap, wait; internal IntPtr[] back = new IntPtr[3]; internal int turn; public int W, H; Present present;
        public IntPtr Wait { get { return wait; } } // signalled when Windows is ready for the next frame
        public void Dispose() { Free(ref target); Free(ref texture); for (int i = 0; i < 3; i++) Free(ref back[i]); if (wait != IntPtr.Zero) CloseHandle(wait); wait = IntPtr.Zero; Free(ref swap); }
        public int Show(int sync) { if (present == null) present = Fn<Present>(swap, 8); return present(swap, sync, 0); }
    }
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
    IntPtr Target(IntPtr texture) { IntPtr r; Ok(Fn<Make>(dev, 9)(dev, texture, IntPtr.Zero, out r)); return r; }
    IntPtr Texture(TEXTURE t) { return Pinned(t, d => { IntPtr r; Ok(Fn<Make>(dev, 5)(dev, d, IntPtr.Zero, out r)); return r; }); }
    public Canvas Paper(int w, int h) // a picture; three copies to read, so that nobody waits for the graphics card
    {
        var c = new Canvas { W = w, H = h };
        try
        {
            c.texture = Texture(new TEXTURE { w = w, h = h, mips = 1, array = 1, format = 87, count = 1, bind = 0x20 }); c.target = Target(c.texture);
            for (int i = 0; i < 3; i++) c.back[i] = Texture(new TEXTURE { w = w, h = h, mips = 1, array = 1, format = 87, count = 1, usage = 3, cpu = 0x20000 }); return c;
        }
        catch { c.Dispose(); throw; }
    }
    public Canvas Window(IntPtr hwnd, int w, int h) // Windows stretches it to the size of the window
    {
        var c = new Canvas { W = w, H = h }; IntPtr x = IntPtr.Zero, adapter = IntPtr.Zero, factory = IntPtr.Zero, s2 = IntPtr.Zero;
        try
        {
            x = As(dev, "54ec77fa-1377-44e6-8c32-88fd5f44c84c"); Ok(Fn<Adapter>(x, 7)(x, out adapter)); var id = new Guid("50c83a1c-e072-4c48-87b0-3630fa36a6d0"); Ok(Fn<Parent>(adapter, 6)(adapter, ref id, out factory));
            var d = new SWAP { w = w, h = h, format = 87, count = 1, usage = 0x20, buffers = 2, scaling = 0, effect = 4, alpha = 3, flags = 0x40 }; // thrown away once shown, waitable
            Ok(Fn<ForWindow>(factory, 15)(factory, dev, hwnd, ref d, IntPtr.Zero, IntPtr.Zero, out c.swap));
            s2 = As(c.swap, "a8be2ac4-199f-4946-b331-79599fb98de7"); Fn<Number>(s2, 31)(s2, 1); c.wait = Fn<Handle>(s2, 33)(s2);
            id = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); Ok(Fn<Buffer>(c.swap, 9)(c.swap, 0, ref id, out c.texture)); c.target = Target(c.texture); return c;
        }
        catch { c.Dispose(); throw; }
        finally { Free(ref s2); Free(ref factory); Free(ref adapter); Free(ref x); }
    }
    delegate int Pair(IntPtr o, int a, int b);
    public void Use(Canvas c, int w, int h) { IntPtr s2 = As(c.swap, "a8be2ac4-199f-4946-b331-79599fb98de7"); try { Ok(Fn<Pair>(s2, 29)(s2, w, h)); c.W = w; c.H = h; } finally { Free(ref s2); } } // only this part of it is drawn and stretched over the window
    public IntPtr Picture(byte[] px, int w, int h) // with ever smaller copies, for blurred places
    {
        IntPtr t = Texture(new TEXTURE { w = w, h = h, mips = 0, array = 1, format = 87, count = 1, bind = 0x28, misc = 1 }), r;
        try { Fn<Fill>(ctx, 48)(ctx, t, 0, IntPtr.Zero, px, w * 4, 0); Ok(Fn<Make>(dev, 7)(dev, t, IntPtr.Zero, out r)); Fn<One>(ctx, 54)(ctx, r); return r; } finally { Free(ref t); }
    }

    public void Draw(Canvas to, string scene, float[] values, IntPtr picture, float strength = 1)
    {
        IntPtr ps = Scene(scene); DATA d; Ok(map(ctx, numbers, 0, 4, 0, out d)); Marshal.Copy(values, 0, d.p, Wall.Numbers); unmap(ctx, numbers, 0);
        one[0] = to.target; targets(ctx, 1, one, IntPtr.Zero); var v = new VIEW { w = to.W, h = to.H, far = 1 }; views(ctx, 1, ref v);
        one[0] = picture; pictures(ctx, 0, 1, one); shade(ctx, ps, IntPtr.Zero, 0); blend(ctx, strength < 1 ? mix : IntPtr.Zero, new[] { strength, strength, strength, strength }, 0xFFFFFFFF); draw(ctx, 3, 0);
    }
    // Starts a copy of what was drawn and reads the newest one that is finished. now: wait for this very one.
    public bool Read(Canvas c, byte[] px, bool now)
    {
        copy(ctx, c.back[c.turn], c.texture); int at = now ? c.turn : (c.turn + 1) % 3; c.turn = (c.turn + 1) % 3; DATA d; int r = map(ctx, c.back[at], 0, 1, now ? 0 : 0x100000, out d); if (r != 0) { if (now) Ok(r); flush(ctx); return false; }
        for (int y = 0; y < c.H; y++) Marshal.Copy(d.p + y * d.row, px, y * c.W * 4, c.W * 4); unmap(ctx, c.back[at], 0); if (!now) flush(ctx); return true;
    }
    public void Rest() { if (ctx != IntPtr.Zero) { clear(ctx); flush(ctx); Ready(); } } // lets go of a canvas that is about to be thrown away

    // How many thousandths of a second the graphics card takes for a frame; 1e9 when it changed its speed in between.
    delegate int Data(IntPtr c, IntPtr q, byte[] to, int n, int flags);
    public double Cost(Action frames)
    {
        Func<int, IntPtr> ask = kind => Pinned(new[] { kind, 0 }, d => { IntPtr r; Ok(Fn<MakeState>(dev, 24)(dev, d, out r)); return r; }); IntPtr all = ask(3), a = ask(2), b = ask(2); One begin = Fn<One>(ctx, 27), end = Fn<One>(ctx, 28); var get = Fn<Data>(ctx, 29);
        begin(ctx, all); end(ctx, a); frames(); end(ctx, b); end(ctx, all); byte[] x = new byte[16], p = new byte[8], q = new byte[8]; while (get(ctx, all, x, 16, 0) != 0) System.Threading.Thread.Sleep(1); get(ctx, a, p, 8, 0); get(ctx, b, q, 8, 0);
        foreach (var o in new[] { all, a, b }) Marshal.Release(o); return x[8] != 0 ? 1e9 : (BitConverter.ToInt64(q, 0) - BitConverter.ToInt64(p, 0)) * 1000.0 / BitConverter.ToInt64(x, 0);
    }
    public void Dispose()
    {
        if (ctx != IntPtr.Zero) { Fn<None>(ctx, 110)(ctx); Fn<None>(ctx, 111)(ctx); }
        foreach (var k in scenes.Keys.ToList()) { var p = scenes[k]; Free(ref p); } scenes.Clear(); Free(ref mix); Free(ref sampler); Free(ref numbers); Free(ref vertex); Free(ref ctx); Free(ref dev);
    }
}
