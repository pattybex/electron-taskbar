// The preview of an app: a drop of the bar's own glass. Its body and the neck that ties it to the bar flow into each other.
// Runs on the graphics card for every pixel. Lengths are in WPF units; "down" is towards the bar, also when the bar is at the top.
sampler2D Under : register(s0); // the rectangle this is drawn on; not used
sampler2D Sharp : register(s1); // what lies behind
sampler2D Soft  : register(s2); // the same, very blurred
float4 Size : register(c0); // the rectangle; pixels per unit; -1 when the bar is at the top
float4 Map  : register(c1); // from the rectangle to the picture behind it: scale, start
float4 Body : register(c2); // its middle, half its size
float4 Neck : register(c3); // where it leaves the body, where it stands on the bar, how high the bar is there, half its width
float4 Form : register(c4); // corner radius, how softly the parts join, how much light passes: in the body, in the bar
float4 Tint : register(c5); // of the body
float4 Foot : register(c6); // of the bar
float4 Hue  : register(c7); // the app's colour, and how much of it the drop carries
float4 Lie  : register(c9); // how the water of the bar lies around the neck: slope, bend
float4 Look : register(c8); // 1 for the white style; how much it wobbles, and where in the wobble it is

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float2 at = uv * Size.xy, p = float2(at.x, Size.w < 0 ? Size.y - at.y : at.y), c = p - Body.xy, g = c < 0 ? -1 : 1;
    float2 q = abs(c) - Body.zw + Form.x, o = max(q, 0); float len = length(o);
    float d1 = len + min(max(q.x, q.y), 0) - Form.x - Look.y * cos(3 * atan2(c.y / Body.w, c.x / Body.z) + Look.z);
    float2 n1 = q.x > 0 && q.y > 0 ? o / max(len, .001) * g : q.x > q.y ? float2(g.x, 0) : float2(0, g.y);

    float low = Body.y + Body.w, tall = max(4, Neck.z - low), s = saturate((p.y - low) / tall), ease = s * s * (3 - 2 * s);
    float side = p.x - lerp(Neck.x, Neck.y, ease), x = clamp(p.x - Neck.y, -34, 34);
    float2 n2 = float2(side < 0 ? -1 : 1, 0); n2.y = -n2.x * (Neck.y - Neck.x) * 6 * s * (1 - s) / tall;
    float l2 = length(n2), d2 = max((abs(side) - Neck.w) / l2, Body.y - p.y); n2 /= l2;
    float2 n3 = float2(Lie.x + 2 * Lie.y * x, -1); float l3 = length(n3), d3 = (Neck.z + 1.2 + Lie.x * x + Lie.y * x * x - p.y) / l3; n3 /= l3; // the water itself, which the bar draws over this

    float m = min(d1, min(d2, d3)), e1 = exp((m - d1) / Form.y), e2 = exp((m - d2) / Form.y), e3 = exp((m - d3) / Form.y), d = m - Form.y * log(e1 + e2 + e3); // all parts at once, flowing together
    float2 n = normalize(n1 * e1 + n2 * e2 + n3 * e3 + .0001); n.y *= Size.w;
    d = max(d, min(d1, d2 - 15)); // of the water only what lies around the neck

    // the same glass as the bar's (Glass.hlsl), and exactly that where it touches the bar
    float band = min(17, min(Body.z, Body.w) * .8), depth = max(0, -d), t = saturate(1 - depth / band), bend = (1 - sqrt(1 - t * t * .98)) * 30;
    float2 from = at * Map.xy + Map.zw, by = n * bend * Map.xy; float clear = lerp(.86, .5, ease);
    float3 sharp = float3(tex2D(Sharp, from - by * .92).r, tex2D(Sharp, from - by).g, tex2D(Sharp, from - by * 1.08).b);
    float3 col = lerp(sharp, tex2D(Soft, from - by).rgb, clear + (1 - clear) * smoothstep(.02, .6, t));
    float grey = dot(col, float3(.3, .59, .11)), light = lerp(Form.z, Form.w, ease); float4 tint = lerp(Tint, Foot, ease);
    col = saturate(lerp(grey, col, 1.18));
    col = Look.x > 0 ? 1 - (1 - col) * light : col * light;
    col = lerp(col, tint.rgb, tint.a);
    col = lerp(col, Hue.rgb, Hue.w * (.3 + .5 * t * t));

    float facing = abs(dot(n, float2(.447, .894))), lit = facing * facing * facing * (.8 - .2 * n.y), rim = 1 - smoothstep(.2, 1.7, abs(depth - .7));
    col *= 1 - .3 * t * t * (1 - lit) * (1 - Look.x);
    col += .055 * lerp(saturate(.5 - .5 * c.y / Body.w), 1, ease) + .02;
    col += rim * (.16 + .5 * lit) + t * t * t * (.03 + .13 * lit);

    float inside = saturate(.5 - d * Size.z), off = max(0, d), shade = .32 * exp(-off * off / 55);
    return float4(saturate(col) * inside, inside + (1 - inside) * shade);
}
