// The launch animation: a drop of water in front of the screen as it was, which opens onto the new window.
// Lengths are in WPF units, measured from the corner of the screen.
sampler2D Under : register(s0); // the rectangle this is drawn on; not used
sampler2D Sharp : register(s1); // the screen as it was
sampler2D Soft  : register(s2); // the same, blurred
float4 Area  : register(c0); // the rectangle: corner, size
float4 Drop  : register(c1); // its middle, half its width and height
float4 Form  : register(c2); // 2 is round, more is squarer, below 0 it is a box with corners that round; how much water is in it; how much rim is left; how much of everything is left
float4 Sway  : register(c3); // four waves around it: how high. For a box: where a spark runs along it, how bright
float4 Phase : register(c4); // and where they are
float4 Tail  : register(c5); // which way it is moving, how long its tail is, pixels per unit
float4 Hide  : register(c6); // where the new window is: left, top, right, bottom
float4 Hue   : register(c7); // colour of the app; how much light it gives off
float4 View  : register(c8); // the screen: size; metal only: how far it has flowed

float Far(float2 v) // 0 on the outline
{
    if (Form.x < 0) { float2 b = abs(v) - Drop.zw - Form.x; return length(max(b, 0)) + min(max(b.x, b.y), 0) + Form.x; }
    float2 q = abs(v) / Drop.zw; float m = max(max(q.x, q.y), .0001), k = atan2(v.y, v.x);
    float bend = dot(Sway, cos(float4(2, 3, 4, 2) * k + Phase)) + Tail.z * pow(saturate(-dot(normalize(v), Tail.xy)), 7);
    return m * pow(pow(q.x / m, Form.x) + pow(q.y / m, Form.x), 1 / Form.x) / (1 + bend) - 1;
}

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float2 p = Area.xy + uv * Area.zw, v = p - Drop.xy + .01;
    float f = Far(v); float2 g = float2(Far(v + float2(1, 0)) - f, Far(v + float2(0, 1)) - f);
    float slope = max(length(g), .00001), d = f / slope; float2 n = g / slope;

    float small = min(Drop.z, Drop.w), band = lerp(30, min(small * .85, 54), Form.y), depth = max(0, -d), t = saturate(1 - depth / band);
    float2 by = n * (1 - sqrt(1 - t * t * .98)) * band * 1.35 + v * .16 * Form.y;
    float2 q = v / Drop.zw;
#ifdef METAL
    float3 col = Metal(v * (.35 + .75 * Form.y), n, t, View.z, 1, tex2D(Soft, (p - by * 2) / View.xy).rgb, .72 + .28 * Hue.rgb);
#else
    float3 sharp = float3(tex2D(Sharp, (p - by * .94) / View.xy).r, tex2D(Sharp, (p - by) / View.xy).g, tex2D(Sharp, (p - by * 1.06) / View.xy).b); // water splits colours a little
    float3 col = lerp(sharp, tex2D(Soft, (p - by) / View.xy).rgb, .9 * smoothstep(.3, .95, t));
    col = lerp(col, Hue.rgb, (.14 + .34 * t * t * t) * Form.y);
#endif
    float side = dot(n, float2(-.447, -.894)), lit = pow(saturate(side), 3) + .6 * pow(saturate(-side), 3);
    col *= 1 - .28 * t * t * (1 - lit);
    col += Hue.rgb * .3 * pow(saturate(dot(q, float2(.35, .8))), 2) * (1 - t) * Form.y; // light gathers on the far side
    col += (1 - smoothstep(.3, 2.2, abs(depth - .9))) * (.22 + .75 * lit) + t * t * t * (.04 + .22 * lit);
    float2 s = float2(q.x * .85 + q.y * -.53 + .06, q.x * .53 + q.y * .85 + .66); col += .8 * Form.y * exp(-s.x * s.x * 14 - s.y * s.y * 170); // the window it mirrors
    float glass = max(Form.y, Form.z * smoothstep(0, .75, t)), spark = Sway.y * exp(-(v.y - Sway.x) * (v.y - Sway.x) / 1800);
    if (Form.x < 0) col = lerp(col, .3 * Hue.rgb + .7, Form.y); // a line is made of light

    float shade = .3 * exp(-max(0, d) / 13) * max(Form.y, Form.z) * (1 - Hue.w), off = max(0, d);
    float3 shine = Form.x < 0 ? Hue.rgb * Hue.w * (.5 * exp(-off / 5) + .2 * exp(-off / 24)) * (1 + spark) : 0;
    float4 around = all(p > Hide.xy) && all(p < Hide.zw) ? float4(tex2D(Sharp, p / View.xy).rgb * (1 - shade) + shine, 1) : float4(shine, shade);
    return lerp(around, float4(saturate(col) * glass, glass), saturate(.5 - d * Tail.w)) * Form.w;
}
