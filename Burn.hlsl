// The launch animation "Burn": the screen as it was catches fire like a sheet of paper, and burns away along its own grain until the new window is all there.
// Lengths are in WPF units, measured from the corner of the screen.
sampler2D Under : register(s0); // the rectangle this is drawn on; not used
sampler2D Sharp : register(s1); // the screen as it was
float4 Area  : register(c0); // the rectangle: corner, size
float4 Drop  : register(c1); // the middle of the fire, its radius, how far its heat reaches
float4 Form  : register(c2); // how uneven its edge is; how much it is still closed; how bright it is; how much of everything is left
float4 Phase : register(c4); // where the flicker has got to
float4 Tail  : register(c5); // ., ., ., pixels per unit
float4 Hide  : register(c6); // where the new window is: left, top, right, bottom
float4 Hue   : register(c7); // colour of the app
float4 View  : register(c8); // the screen: size

float Grain(float2 p) // smooth noise, 0 to 1
{
    float2 i = floor(p), f = frac(p); f *= f * (3 - 2 * f);
    float4 h = frac((i.x + 57 * i.y + float4(0, 1, 57, 58)) * .1031); h *= h + 33.33; h = frac(h * (h + h)); h.xy = lerp(h.xz, h.yw, f.x); return lerp(h.x, h.y, f.y);
}

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float2 p = Area.xy + uv * Area.zw, v = p - Drop.xy; float r = length(v);
    float grain = .5 * Grain(p / 83) + .27 * Grain(p / 34) + .15 * Grain(p / 13) + .08 * Grain(p / 5), lick = Grain(p / 11 + Phase.xy), glare = Grain(p / 27 + Phase.zw);
    float d = r - Drop.z + Form.x * (grain - .5) + 7 * (lick - .5) * Form.y, away = abs(d);

    // outside: the air shimmers, and the paper turns brown and black before it catches
    float near = saturate(1 - max(d, 0) / Drop.w), heat = near * near; float3 col = tex2D(Sharp, (p + (float2(lick, glare) - .5) * 9 * heat * heat) / View.xy).rgb;
    float burnt = exp(-max(d, 0) / (5 + .06 * Form.x)); col = lerp(col, dot(col, float3(.3, .5, .2)) * float3(.2, .11, .06), burnt * Form.z) * (1 - .3 * heat * heat * Form.z);
    float seen = all(p > Hide.xy) && all(p < Hide.zw) ? 1 : saturate(near * 40);

    // inside, for as long as it is closed: a coal
    float3 fire = lerp(float3(1, .34, .05), Hue.rgb, .22), deep = float3(.05, .025, .02) + fire * .5 * lick * lick * saturate(r / Drop.z);

    // the edge glows: nearly white where it eats, red where it cools
    float core = exp(-d * d / 5), rim = exp(-away / (d < 0 ? 3.5 : 8)), glow = exp(-away / 34);
    float3 light = (core * float3(1, .84, .5) * (.45 + .9 * lick) + rim * fire * (.35 + 1.1 * glare) + glow * fire * (.12 + .3 * glare)) * Form.z;

    float4 all1 = lerp(float4(col * seen, seen), float4(deep, 1) * Form.y, saturate(.5 - d * Tail.w));
    all1.rgb = saturate(all1.rgb + light * (1 - all1.rgb * .6));
    return all1 * Form.w;
}
