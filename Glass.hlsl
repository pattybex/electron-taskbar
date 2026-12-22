// The bar as a slab of glass: clear in the middle; where it rounds off it bends and blurs what lies behind, and catches the light.
// Runs on the graphics card for every pixel of the bar. Lengths are in WPF units, measured from the bar's top left corner.
sampler2D Under : register(s0); // the rectangle this is drawn on; not used
sampler2D Sharp : register(s1); // what lies behind
sampler2D Soft  : register(s2); // the same, very blurred
sampler2D Wave  : register(s3); // how far the water pushes the outline out, once around, clockwise from the top left
float4 Size  : register(c0); // the rectangle, the bar
float4 Shape : register(c1); // room around the bar, corner radius, pixels per unit, range of Wave
float4 Map   : register(c2); // from the bar to the picture behind it: scale, start
float4 Tint  : register(c3);
float4 Neck  : register(c5); // where the preview is tied to it: middle, half its width, how firmly; -1 when that is at the lower edge
float4 Own   : register(c6); // how blurred the middle is
float4 Look  : register(c4); // how much light passes, 1 for the white style (metal: how far it has flowed), where the mouse is, how much it shines

float Out(float s, float all) { float3 v = tex2D(Wave, float2(frac(s / all), .5)).rgb; return (v.r + v.g + v.b) / 3 * Shape.w - 16; }

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float2 p = uv * Size.xy - Shape.x, mid = Size.zw / 2, c = p - mid, g = c < 0 ? -1 : 1, n;
    float r = Shape.y, a = Size.z - 2 * r, b = Size.w - 2 * r, k = r * 1.5707963, all = 2 * a + 2 * b + 4 * k, s, d;
    float2 q = abs(c) - mid + r; float len = max(length(q), .001);
    if (q.x > 0 && q.y > 0) // a corner
    {
        float t = g.x * g.y < 0 ? atan2(q.x, q.y) : atan2(q.y, q.x);
        n = q / len * g; d = len - r;
        s = r * t + (g.x > 0 ? g.y > 0 ? a + k + b : a : g.y > 0 ? 2 * a + 2 * k + b : 2 * a + 3 * k + 2 * b);
    }
    else if (q.x > q.y) { n = float2(g.x, 0); d = q.x - r; s = g.x > 0 ? a + k + p.y - r : 2 * a + 3 * k + b + Size.w - r - p.y; }
    else { n = float2(0, g.y); d = q.y - r; s = g.y > 0 ? a + 2 * k + b + Size.z - r - p.x : p.x - r; }

    float push = Out(s, all), slope = (Out(s + 4, all) - Out(s - 4, all)) / 8;
    d = (d - push) / sqrt(1 + slope * slope);
    n = normalize(n - float2(-n.y, n.x) * slope);

    float band = min(17, Size.w * .32), depth = max(0, -d), t = saturate(1 - depth / band), bend;
    float tie = Neck.z * (1 - smoothstep(Neck.y * .7, Neck.y * 1.5, abs(p.x - Neck.x))) * (c.y * Neck.w < 0); // no edge between the two: it is one piece of glass there
    t *= 1 - tie; bend = (1 - sqrt(1 - t * t * .98)) * 30;
    float2 at = p * Map.xy + Map.zw, by = n * bend * Map.xy;
#ifdef METAL
    float near = Look.w * exp(-(p.x - Look.z) * (p.x - Look.z) / 9000); float3 col = Metal(p, n, t, Look.y, .15 + .35 * near, tex2D(Soft, at - by * 3).rgb, 1);
    const float white = 0;
#else
    const float white = Look.y; float near = Look.w * exp(-(p.x - Look.z) * (p.x - Look.z) / 9000);
    float3 sharp = float3(tex2D(Sharp, at - by * .92).r, tex2D(Sharp, at - by).g, tex2D(Sharp, at - by * 1.08).b); // glass splits colours a little
    float3 col = lerp(sharp, tex2D(Soft, at - by).rgb, Own.x + (1 - Own.x) * smoothstep(.02, .6, t)); // a little everywhere, so words on the bar stay readable over a busy page

    float grey = dot(col, float3(.3, .59, .11));
    col = saturate(lerp(grey, col, 1.18));
    col = white > 0 ? 1 - (1 - col) * Look.x : col * Look.x;
#endif
    col = lerp(col, Tint.rgb, Tint.a);

    float facing = abs(dot(n, float2(.447, .894)));
    float lit = facing * facing * facing * (.8 - .2 * n.y), rim = (1 - smoothstep(.2, 1.7, abs(depth - .7))) * (1 - tie);
    col *= 1 - .3 * t * t * (1 - lit) * (1 - white); // the thick edge swallows some light
    col += .055 * saturate(1 - p.y / Size.w) + .02; // the sky in its surface
    col += rim * (.16 + (.5 + .35 * near) * lit) + t * t * t * (.03 + (.13 + .2 * near) * lit);

    float inside = saturate(.5 - d * Shape.z), shade = .3 * exp(-max(0, d) * .3) * (d < 14) * (1 - tie);
    return float4(saturate(col) * inside, inside + (1 - inside) * shade);
}
