// The launch animation "Portal": a ring of light turns in front of the screen as it was, drags along what lies around it, and opens onto the new window.
// Lengths are in WPF units, measured from the corner of the screen.
sampler2D Under : register(s0); // the rectangle this is drawn on; not used
sampler2D Sharp : register(s1); // the screen as it was
sampler2D Soft  : register(s2); // the same, blurred
float4 Area  : register(c0); // the rectangle: corner, size
float4 Drop  : register(c1); // its middle, its radius, how far its pull reaches
float4 Form  : register(c2); // how far it turns what lies around it; how much it is still closed; how bright it is; how much of everything is left
float4 Sway  : register(c3); // how uneven the ring is; how fast it is opening, 0 to 1
float4 Phase : register(c4); // four angles that keep turning
float4 Tail  : register(c5); // ., ., ., pixels per unit
float4 Hide  : register(c6); // where the new window is: left, top, right, bottom
float4 Hue   : register(c7); // colour of the app
float4 View  : register(c8); // the screen: size

float2 Turned(float2 v, float by, float far) { float s, c; sincos(by, s, c); return (Drop.xy + float2(v.x * c - v.y * s, v.x * s + v.y * c) * far) / View.xy; }

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float2 p = Area.xy + uv * Area.zw, v = p - Drop.xy; float r = length(v) + .001, k = atan2(v.y, v.x);
    float4 waves = cos(float4(3, 5, 8, 13) * k + Phase); float d = r - Drop.z - Sway.x * dot(waves, float4(.4, .3, .2, .1));

    // outside: the screen is wound up around it, and its light is drawn in
    float near = saturate(1 - max(d, 0) / Drop.w), near2 = near * near * near, by = Form.x * near2, far = 1 + .16 * near2 * Form.z; // nothing moves any more where its reach ends, so there is no seam
    float3 col = float3(tex2D(Sharp, Turned(v, by * .88, far)).r, tex2D(Sharp, Turned(v, by, far)).g, tex2D(Sharp, Turned(v, by * 1.12, far)).b) * (1 - .5 * near2 * near2 * Form.z);
    float seen = all(p > Hide.xy) && all(p < Hide.zw) ? 1 : saturate(near * 40);

    // inside, for as long as it is closed: a whirl that runs into the depth
    float in1 = saturate(r / Drop.z), depth = log2(in1 + .04);
    float4 arms = cos(float4(2, 3, 5, 7) * k + float4(5.2, 7.4, 9.1, 12.3) * depth + float4(3, 4, 5, 6) * Phase.w); float arm = saturate(.5 + dot(arms, float4(.3, .24, .18, .12)));
    float3 deep = tex2D(Soft, Turned(v, 2.6 * depth, .8)).rgb * (.25 + .5 * in1) + Hue.rgb * arm * arm * arm * in1 * 1.15; deep *= saturate(in1 * 1.6);

    // the ring itself: white hot in the middle, with knots of light that run around it
    float knot = saturate(.42 + .58 * dot(cos(float4(1, 2, 7, 11) * k - Phase.zwxy * float4(1, 2, 2, 3)), float4(.5, .35, .22, .16))), away = abs(d);
    float core = exp(-d * d / (2.4 + 5 * Sway.y)), glow = .85 * exp(-away / 6) + .32 * exp(-away / 24);
    float3 light = (core * (.55 + .6 * knot) + glow * (.3 + 1.1 * knot * knot) * (.35 * core + Hue.rgb)) * Form.z;

    float4 all1 = lerp(float4(col * seen, seen), float4(deep, 1) * Form.y, saturate(.5 - d * Tail.w));
    all1.rgb = saturate(all1.rgb + light * (1 - all1.rgb * .6));
    return all1 * Form.w;
}
