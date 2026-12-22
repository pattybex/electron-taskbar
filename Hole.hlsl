// The launch animation "Black hole": it bends the light of the screen around itself, with a glowing disc turning about it, falls in on itself and bursts open onto the new window.
// Lengths are in WPF units, measured from the corner of the screen; the names are those in Portal.hlsl.
sampler2D Under : register(s0); // the rectangle this is drawn on; not used
sampler2D Sharp : register(s1); // the screen as it was
float4 Area  : register(c0); // the rectangle: corner, size
float4 Drop  : register(c1); // its middle, its radius, how far its pull reaches
float4 Form  : register(c2); // how far it winds up what lies around it; how much it is still closed; how bright it is; how much of everything is left
float4 Sway  : register(c3); // how strongly it bends light; how fast it is opening, 0 to 1; how much of the disc there is; how thick the ring is
float4 Phase : register(c4); // four angles that keep turning
float4 Tail  : register(c5); // how the disc is tilted: cosine, sine, how flat it looks; pixels per unit
float4 Hide  : register(c6); // where the new window is: left, top, right, bottom
float4 Hue   : register(c7); // colour of the app
float4 View  : register(c8); // the screen: size

float2 From(float2 v, float by, float far) { float s, c; sincos(by, s, c); return (Drop.xy + float2(v.x * c - v.y * s, v.x * s + v.y * c) * far) / View.xy; }

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float2 p = Area.xy + uv * Area.zw, v = p - Drop.xy; float r = length(v) + .001, d = r - Drop.z, q = r / Drop.z;

    // The screen behind it: light that passes close by comes from further in, and from closer still out of the other side (a ring of it lies in between).
    float near = saturate(1 - max(d, 0) / Drop.w); near *= near * (3 - 2 * near);
    float bend = Sway.x * near / (q * q), by = Form.x * near * near * near;
    float3 col = float3(tex2D(Sharp, From(v, by, 1 - bend * .95)).r, tex2D(Sharp, From(v, by, 1 - bend)).g, tex2D(Sharp, From(v, by, 1 - bend * 1.05)).b);
    col *= 1 - Form.y * .75 * saturate((1.9 - q) / .9);
    float seen = all(p > Hide.xy) && all(p < Hide.zw) ? 1 : saturate(near * 60);
    float4 all1 = lerp(float4(col * seen, seen), float4(0, 0, 0, Form.y), saturate(.5 - d * Tail.w));

    // The disc, seen almost from the side. Its near half passes in front; the light of the far half is bent over the top of the hole and under it.
    float2 w = float2(v.x * Tail.x + v.y * Tail.y, v.y * Tail.x - v.x * Tail.y) / Drop.z, e = float2(w.x, w.y / Tail.z);
    float out1 = length(e), front = w.y > 0 ? 1 : saturate(.5 + d * Tail.w), over = saturate(.62 - .5 * w.y / q);
    float4 on = cos(float4(1, 2, 3, 5) * atan2(e.y, e.x) + float4(7, 11, 17, 29) * out1 - Phase), round = cos(float4(1, 2, 3, 5) * atan2(w.y, w.x) + float4(5, 9, 15, 23) * q - Phase);
    float streak = saturate(.55 + dot(on, float4(.2, .22, .2, .16))), curl = saturate(.6 + dot(round, float4(.2, .2, .16, .12))), side = 1 - .55 * w.x / max(out1, 1); // the side that turns towards us is brighter
    float disc = smoothstep(1.35, 1.75, out1) * (1 - smoothstep(1.9, 3.5, out1)) * front * (.25 + 1.5 * streak * streak) * side;
    float h = (q - 1.27) / .17, halo = exp(-h * h) * over * over * (.5 + curl) * (1 - .3 * w.x / q) * saturate(d);
    float3 hot = lerp(Hue.rgb, float3(1, .97, .92), .3 + .6 * saturate(2.3 - out1)), warm = lerp(Hue.rgb, float3(1, .97, .92), .55);
    float3 light = (disc * hot * 1.1 + halo * warm * 1.25) * Sway.z;

    // The ring of light around the dark: thin while it waits, a wave of light once it opens.
    float away = abs(d); light += exp(-d * d / Sway.w) * (.75 + .25 * float3(1, 1, 1)) + (.55 * exp(-away / 9) + .3 * exp(-away / 30)) * (.25 + .75 * Sway.y) * Hue.rgb;
    light *= Form.z; float full = max(light.r, max(light.g, light.b));
    all1.rgb = saturate(all1.rgb + light * (1 - all1.rgb * .6)); all1.a = max(all1.a, saturate(full)); // where the window shows already, light still lies over it
    return all1 * Form.w;
}
