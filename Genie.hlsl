// The launch animation "Genie": the new window is poured out of the app's icon.
// Lengths are in WPF units, measured from the corner of the screen. Heights are counted towards the bar, so a bar at the top is the same picture upside down.
sampler2D Under : register(s0); // the rectangle this is drawn on; not used
sampler2D Sharp : register(s1); // the screen as it was
sampler2D Soft  : register(s2); // the same, blurred
sampler2D Skin  : register(s3); // the new window
float4 Area  : register(c0); // the rectangle: corner, size
float4 Drop  : register(c1); // where the window will be: left, top, right, bottom
float4 Form  : register(c2); // how much its sides still run into the icon; how far its top is down from its place; how much of the glass is left, for a window without a picture; how much of everything is left
float4 Sway  : register(c3); // the icon: x, height of its mouth, half its width; 1 for a bar at the bottom, -1 at the top
float4 Phase : register(c4); // a wave down its sides: height, phase; how round its front is; how lively it is
float4 Tail  : register(c5); // ., 1 when there is a picture of the window, ., pixels per unit
float4 Hide  : register(c6); // what has to be hidden of the new window: left, top, right, bottom
float4 Hue   : register(c7); // colour of the app
float4 View  : register(c8); // the screen: size

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float2 p = Area.xy + uv * Area.zw; float y = Sway.w < 0 ? View.y - p.y : p.y;
    float drop = max(1, Sway.y - Drop.y), s = saturate((y - Drop.y) / drop), ease = s * s * (3 - 2 * s) * Form.x, steep = 6 * s * (1 - s) * Form.x / drop;
    float wave = Phase.x * sin(y * .021 + Phase.y) * 4 * s * (1 - s);
    float left = lerp(Drop.x, Sway.x - Sway.z, ease) + wave, right = lerp(Drop.z, Sway.x + Sway.z, ease) + wave, wide = max(1, right - left), u = (p.x - left) / wide, off = 2 * u - 1;
    float tall = Drop.w - Drop.y, top = Drop.y + Form.y + Phase.z * off * off, v = (y - top) / tall;
    float slope = lerp(Sway.x - Sway.z - Drop.x, Sway.x + Sway.z - Drop.z, saturate(u)) * steep; // how far its sides lean over here
    float side = min(p.x - left, right - p.x) / sqrt(1 + slope * slope), edge = min(side, min(y - top, min(top + tall - y, Sway.y - y)));

    // the window itself, with the light and the thickness of something liquid for as long as it moves
    float live = Phase.w, t = saturate(1 - side / 26), t2 = t * t, bend = (1 - sqrt(1 - t2 * .96)) * 20 * live; float2 at = float2(u + (off > 0 ? -bend : bend) / wide, v); if (Sway.w < 0) at.y = 1 - at.y;
    float2 here = p / View.xy; float3 soft = tex2D(Soft, here).rgb;
    float3 col = lerp(lerp(soft, Hue.rgb, .22), tex2D(Skin, at).rgb, Tail.y);
    float lean = clamp(slope * .5, -1, 1), narrow = 1 - wide / max(1, Drop.z - Drop.x);
    col *= 1 - live * (.34 * narrow + .2 * t2); col = lerp(col, Hue.rgb, live * .3 * s * s * narrow);
    float shine = saturate(.5 + .5 * sin(off * 3.1 + lean * 2.2)); col += live * (.10 * shine * shine * shine + (1 - smoothstep(.3, 2, abs(side - 1))) * (.28 + .4 * saturate(-lean * sign(off))) + t2 * t * .10);
    col += live * Hue.rgb * .8 * exp(-max(0, Sway.y - y) / 26); // the mouth it comes out of glows
    float glass = max(Tail.y, Form.z);

    float out1 = max(0, -edge), shade = .3 * exp(-out1 / 14) * saturate(live * 2);
    float4 around = all(p > Hide.xy) && all(p < Hide.zw) ? float4(tex2D(Sharp, here).rgb * (1 - shade), 1) : float4(0, 0, 0, shade);
    return lerp(around, float4(saturate(col) * glass, glass), saturate(.5 + edge * Tail.w)) * Form.w;
}
