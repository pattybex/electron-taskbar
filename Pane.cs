using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

// A shader is loaded once and shared, and WPF ties every effect that uses it to it for good, with all its pictures. So each must be let go when it is done.
public abstract class Lens : ShaderEffect { public void Free() { PixelShader = null; } protected void Use(PixelShader s) { if (PixelShader != s) PixelShader = s; } }

// The glass of the bar, drawn by the graphics card (Glass.hlsl).
public class Pane : Lens
{
    static bool broken; static PixelShader code, steel; public static PixelShader Water, Drop, Portal, Genie, Hole, Burn, SteelWater, SteelDrop; public const double Lap = 20 * Math.PI; // steel: the same in liquid metal, which looks as it did once it has flowed this far
    public static bool Works // otherwise the bar draws a plainer glass itself
    {
        get
        {
            if (broken || RenderCapability.Tier >> 16 == 0 || !RenderCapability.IsPixelShaderVersionSupported(3, 0) || Build < 19041) return false; // older ones cannot leave the bar out of the picture of what is behind it
            if (code != null) return true;
            try
            {
                Water = Load("Drop.ps"); Drop = Load("Blob.ps"); Portal = Load("Portal.ps"); Genie = Load("Genie.ps"); Hole = Load("Hole.ps"); Burn = Load("Burn.ps"); steel = Load("GlassMetal.ps"); SteelWater = Load("DropMetal.ps"); SteelDrop = Load("BlobMetal.ps"); code = Load("Glass.ps");
                PixelShader.InvalidPixelShaderEncountered += delegate { broken = true; foreach (var d in Dock.All) d.Paint(); };
            }
            catch (Exception e) { App.Log(e); broken = true; }
            return !broken;
        }
    }
    static readonly int Build = Number(Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuildNumber", "0"));
    static int Number(object o) { int n; return int.TryParse(o as string, out n) ? n : 0; }
    static PixelShader Load(string name)
    {
        var p = new PixelShader { ShaderRenderMode = ShaderRenderMode.HardwareOnly };
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)) p.SetStreamSource(s);
        return p;
    }
    static DependencyProperty Picture(string name, int slot) { return RegisterPixelShaderSamplerProperty(name, typeof(Pane), slot, SamplingMode.Bilinear); }
    static DependencyProperty Number(string name, int slot) { return Number(name, typeof(Pane), slot); }
    public static DependencyProperty Number(string name, Type owner, int slot) { return DependencyProperty.Register(name, typeof(Point4D), owner, new UIPropertyMetadata(new Point4D(), PixelShaderConstantCallback(slot))); }
    public static readonly DependencyProperty Sharp = Picture("Sharp", 1), Soft = Picture("Soft", 2), Wave = Picture("Wave", 3),
        Size = Number("Size", 0), Shape = Number("Shape", 1), Map = Number("Map", 2), Tint = Number("Tint", 3), Look = Number("Look", 4), Neck = Number("Neck", 5), Own = Number("Own", 6);

    public const int Points = 1024; const double Low = 16;
    readonly WriteableBitmap line = new WriteableBitmap(Points, 1, 96, 96, PixelFormats.Bgr32, null); readonly byte[] px = new byte[Points * 4];
    public Pane()
    {
        PixelShader = code; SetValue(Wave, new ImageBrush(line));
        foreach (var p in new[] { Sharp, Soft, Wave, Size, Shape, Map, Tint, Look, Neck, Own }) UpdateShaderValue(p);
    }
    public void Cast(bool metal) { Use(metal ? steel : code); }
    public void Behind(BitmapSource sharp, BitmapSource soft) { SetValue(Sharp, Goo.Ice(new ImageBrush(sharp))); SetValue(Soft, Goo.Ice(new ImageBrush(soft))); }
    public void Outline(Ripple w, double range) // three slightly different roundings: together finer than one byte
    {
        for (int i = 0; i < Points; i++)
        {
            double v = Goo.Clamp((w.Round((double)i / Points) + Low) / range) * 255;
            for (int c = 0; c < 3; c++) px[i * 4 + c] = (byte)Math.Min(255, (int)(v + (c + .5) / 3));
        }
        line.WritePixels(new Int32Rect(0, 0, Points, 1), px, px.Length, 0);
    }
    public static double Range(double room) { return room + Low; }
}

// What the launch animations are drawn with (Drop.hlsl, Portal.hlsl, Genie.hlsl, Hole.hlsl, Burn.hlsl); the names are those in Drop.hlsl.
public class Drip : Lens
{
    static readonly DependencyProperty Sharp = RegisterPixelShaderSamplerProperty("Sharp", typeof(Drip), 1, SamplingMode.Bilinear), Soft = RegisterPixelShaderSamplerProperty("Soft", typeof(Drip), 2, SamplingMode.Bilinear);
    public static readonly DependencyProperty Skin = RegisterPixelShaderSamplerProperty("Skin", typeof(Drip), 3, SamplingMode.Bilinear); // the new window
    public static readonly DependencyProperty Area = Pane.Number("Area", typeof(Drip), 0), Drop = Pane.Number("Drop", typeof(Drip), 1), Form = Pane.Number("Form", typeof(Drip), 2), Sway = Pane.Number("Sway", typeof(Drip), 3), Phase = Pane.Number("Phase", typeof(Drip), 4),
        Tail = Pane.Number("Tail", typeof(Drip), 5), Hide = Pane.Number("Hide", typeof(Drip), 6), Hue = Pane.Number("Hue", typeof(Drip), 7), View = Pane.Number("View", typeof(Drip), 8);
    public Drip(ImageBrush sharp, ImageBrush soft, PixelShader how)
    {
        PixelShader = how; SetValue(Sharp, sharp); SetValue(Soft, soft);
        foreach (var p in new[] { Sharp, Soft, Skin, Area, Drop, Form, Sway, Phase, Tail, Hide, Hue, View }) UpdateShaderValue(p);
    }
    public void Set(DependencyProperty p, double x, double y, double z, double w) { SetValue(p, new Point4D(x, y, z, w)); }
}

// The drop an app's preview lives in (Blob.hlsl).
public class Blob : Lens
{
    static readonly DependencyProperty Sharp = RegisterPixelShaderSamplerProperty("Sharp", typeof(Blob), 1, SamplingMode.Bilinear), Soft = RegisterPixelShaderSamplerProperty("Soft", typeof(Blob), 2, SamplingMode.Bilinear), Near = RegisterPixelShaderSamplerProperty("Near", typeof(Blob), 3, SamplingMode.Bilinear), Haze = RegisterPixelShaderSamplerProperty("Haze", typeof(Blob), 4, SamplingMode.Bilinear);
    public static readonly DependencyProperty Size = Pane.Number("Size", typeof(Blob), 0), Map = Pane.Number("Map", typeof(Blob), 1), Body = Pane.Number("Body", typeof(Blob), 2), Neck = Pane.Number("Neck", typeof(Blob), 3), Form = Pane.Number("Form", typeof(Blob), 4),
        Tint = Pane.Number("Tint", typeof(Blob), 5), Hue = Pane.Number("Hue", typeof(Blob), 7), Look = Pane.Number("Look", typeof(Blob), 8), Lie = Pane.Number("Lie", typeof(Blob), 9), Swing = Pane.Number("Swing", typeof(Blob), 10), Turn = Pane.Number("Turn", typeof(Blob), 11),
        X1 = Pane.Number("X1", typeof(Blob), 12), Y1 = Pane.Number("Y1", typeof(Blob), 13), R1 = Pane.Number("R1", typeof(Blob), 14), X2 = Pane.Number("X2", typeof(Blob), 15), Y2 = Pane.Number("Y2", typeof(Blob), 16), R2 = Pane.Number("R2", typeof(Blob), 17), More = Pane.Number("More", typeof(Blob), 18), Flow = Pane.Number("Flow", typeof(Blob), 19), Home = Pane.Number("Home", typeof(Blob), 20), Own = Pane.Number("Own", typeof(Blob), 21);
    public Blob() { PixelShader = Pane.Drop; foreach (var p in new[] { Sharp, Soft, Near, Haze, Size, Map, Body, Neck, Form, Tint, Hue, Look, Lie, Swing, Turn, X1, Y1, R1, X2, Y2, R2, More, Flow, Home, Own }) UpdateShaderValue(p); }
    public void Cast(bool metal) { Use(metal ? Pane.SteelDrop : Pane.Drop); }
    public void Behind(BitmapSource sharp, BitmapSource soft) { SetValue(Sharp, Goo.Ice(new ImageBrush(sharp))); SetValue(Soft, Goo.Ice(new ImageBrush(soft))); }
    public void Beside(Pane bar) { SetValue(Near, bar.GetValue(Pane.Sharp)); SetValue(Haze, bar.GetValue(Pane.Soft)); } // the bar it belongs to
    public void Set(DependencyProperty p, double x, double y, double z, double w) { SetValue(p, new Point4D(x, y, z, w)); }
    public void Set(DependencyProperty p, Color c) { Set(p, c.R / 255.0, c.G / 255.0, c.B / 255.0, c.A / 255.0); }
}
