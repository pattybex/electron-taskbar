// The drop an app's preview lives in: a body, a neck that stands on the bar and loose droplets, melted into one piece of water with the bar's edge.
// Lengths are in WPF units, measured from the rectangle's corner; heights count towards the bar.
sampler2D Under : register(s0); // the rectangle this is drawn on; not used
sampler2D Sharp : register(s1); // what lies behind
sampler2D Soft  : register(s2); // the same, very blurred
sampler2D Near  : register(s3); // what the bar shows, so the two have the same colour
sampler2D Haze  : register(s4); // the same, very blurred
float4 Size  : register(c0);  // the rectangle; pixels per unit; below 0 when the bar is at the top, 2 instead of 1 for a menu, which is all frosted so its words stay readable
float4 Map   : register(c1);  // from the rectangle to the picture behind it: scale, start
float4 Body  : register(c2);  // its middle, half its size
float4 Neck  : register(c3);  // where it leaves the body, where it stands on the bar, how high the bar is there, half its width
float4 Form  : register(c4);  // corner radius, how softly the parts join, how much light passes
float4 Tint  : register(c5);
float4 Hue   : register(c7);  // the app's colour, and how much of it the drop carries
float4 Look  : register(c8);  // 1 for the white style; how stirred up it is, 0 is the calm glass of the bar; how round the body is; how far it leans
float4 Lie   : register(c9);  // how the water of the bar lies around the neck: slope, bend. A swelling that runs along the neck: where, how big
float4 Swing : register(c10); // waves with 2, 3, 4 and 5 crests around the body
float4 Turn  : register(c11); // the same waves, a quarter turn on
float4 X1 : register(c12); float4 Y1 : register(c13); float4 R1 : register(c14); // eight droplets: middle, radius
float4 X2 : register(c15); float4 Y2 : register(c16); float4 R2 : register(c17);
float4 Flow  : register(c19); // metal only: how far that of the bar has flowed, where the bar begins, how much further this has flowed
float4 Home  : register(c20); // from the rectangle to the picture the bar shows: scale, start
float4 Own   : register(c21); // how blurred the bar's middle is; the spot in its picture that gives the body its colour
float4 More  : register(c18); // how far the neck has torn, from its middle to both ends; where the mouse is, how much the water notices it

float2 Times(float2 a, float2 b) { return float2(a.x * b.x - a.y * b.y, a.x * b.y + a.y * b.x); } // adds two angles
float2 Out(float2 q, float soft) { return normalize(max(q, 0) + exp2(min(q, 0) / soft)); } // which way out of a box with round corners is, without a crease inside

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float2 at = uv * Size.xy, p = float2(at.x, Size.w < 0 ? Size.y - at.y : at.y), c = p - Body.xy; c.x -= Look.w * c.y; float2 g = c < 0 ? -1 : 1;
    // Of every part: how far outside it this is (d), and which way out is (n).
    // The body: anything between an ellipse and a panel with round corners, with waves running around it.
    float2 e = c / Body.zw, k = e / Body.zw, q = abs(c) - Body.zw + Form.x; float far = max(length(e), .001), kk = max(length(k), .00001), calm = saturate(far * far * 1.6);
    float2 z1 = e / far, z2 = Times(z1, z1), z3 = Times(z2, z1), z4 = Times(z2, z2), z5 = Times(z4, z1); float4 cs = float4(z2.x, z3.x, z4.x, z5.x), sn = float4(z2.y, z3.y, z4.y, z5.y), many = float4(2, 3, 4, 5);
    float d1 = lerp(length(max(q, 0)) + min(max(q.x, q.y), 0) - Form.x, (far - 1) * far / kk, Look.z) - (dot(Swing, cs) + dot(Turn, sn)) * calm; float2 m1 = (p - More.yz) / float2(74, 52); float close = More.w * exp2(-dot(m1, m1)); d1 -= 5 * close;
    float2 n1 = lerp(Out(q, 5) * g, k / kk, Look.z) - (dot(Turn * many, cs) - dot(Swing * many, sn)) * calm / (far * far) * float2(-k.y * Body.w / Body.z, k.x * Body.z / Body.w);
    // the neck, which ends just inside the body
    float low = Body.y + Body.w, tall = max(4, Neck.z - low), s = saturate((p.y - low) / tall), ease = s * s * (3 - 2 * s), x = clamp(p.x - Neck.y, -34, 34);
    float lean = (Neck.y - Neck.x) * 6 * s * (1 - s) / tall, gulp = (p.y - low - Lie.z * tall) / 9, aside = p.x - lerp(Neck.x, Neck.y, ease), torn = 4 * More.x * (Neck.w + 5), taper = torn * (1 - 2 * s) * (s > 0 && s < 1) / tall, wide = sqrt(aside * aside + 5), half1 = Neck.w + Lie.w * exp2(-gulp * gulp) - torn * s * (1 - s) - max(0, More.x - 1.5) * 12;
    float2 u = float2((wide - .35 - half1) / sqrt(1 + lean * lean + taper * taper), low - 8 - p.y) + 6; float d2 = length(max(u, 0)) + min(max(u.x, u.y), 0) - 6;
    float2 n2 = Out(u, 2) * float2(aside / wide, -1); n2.y += abs(n2.x) * taper - n2.x * lean;
    // the droplets
    float4 x1 = p.x - X1, y1 = p.y - Y1, x2 = p.x - X2, y2 = p.y - Y2, l1 = sqrt(x1 * x1 + y1 * y1 + .01), l2 = sqrt(x2 * x2 + y2 * y2 + .01), b1 = l1 - R1, b2 = l2 - R2, b = min(b1, b2); float loose = min(min(b.x, b.y), min(b.z, b.w)), near = min(d2, loose);
    // the water of the bar around those two; a little further away it sinks below the bar itself
    float rise = Lie.x + 2 * Lie.y * x, steep = sqrt(1 + rise * rise), d3 = (Neck.z + 1.2 + Lie.x * x + Lie.y * x * x - p.y) / steep + max(0, near - 4) * .35; float2 n3 = float2(rise, -1) / steep;

    // all of it melted together
    float m = min(min(d1, near), d3); float3 w = exp2((m - float3(d1, d2, d3)) / Form.y); float4 w1 = exp2((m - b1) / Form.y), w2 = exp2((m - b2) / Form.y); float beads = dot(w1 + w2, 1), sum = w.x + w.y + w.z + beads;
    float d = max(m - Form.y * log2(sum), min(d1, near - 15));
    float2 n = n1 * w.x + n2 * w.y + n3 * w.z + float2(dot(w1 / l1, x1) + dot(w2 / l2, x2), dot(w1 / l1, y1) + dot(w2 / l2, y2)); n /= sum; float firm = max(length(n), .001); d /= clamp(firm, .75, 1.6); n /= max(firm, .5); n.y *= sign(Size.w);

    // glass: the same as the bar's when it is calm, a thick lens of water when it is stirred up
    float stir = Look.y, small = min(Body.z, Body.w), flat = min(17, small * .8), band = (w.x * lerp(flat, min(46, small * .92), stir) + w.y * lerp(flat, half1 + 3, stir) + w.z * flat + dot(w1, R1) + dot(w2, R2)) / sum;
    float into = saturate((Neck.z + 2 - p.y) / 14), depth = max(0, -d), t = saturate(1 - depth / max(band, 2)) * (1 - w.y / sum * (1 - into * into * (3 - 2 * into))), t2 = t * t; // no edge where it goes over into the bar
    float2 from = at * Map.xy + Map.zw, by = (n * (1 - sqrt(1 - t2 * .98)) * lerp(30, band * 1.25, stir) + stir * .14 * float2(c.x, c.y * sign(Size.w)) * (1 - ease)) * Map.xy; float calm2 = 1 - ease, clear = (abs(Size.w) > 1.5 ? 1 : .86) * (1 - .5 * stir), split = .08 + .07 * stir, light = Form.z; float4 tint = Tint; tint.a *= 1 - .45 * stir * calm2;
    // What lies behind only shades the body; its colour is that of the bar. The foot of the neck shows exactly what the bar shows there.
    float2 mid = float2(Body.x, Size.w < 0 ? Size.y - Body.y : Body.y) * Map.xy + Map.zw, wing = Body.zw * .6 * Map.xy, home = at * Home.xy + Home.zw; float shows = .16 + .4 * stir;
    float3 even = tex2D(Haze, Own.yz).rgb - (tex2D(Soft, mid).rgb + tex2D(Soft, mid + wing).rgb + tex2D(Soft, mid - wing).rgb + tex2D(Soft, mid + wing * float2(1, -1)).rgb + tex2D(Soft, mid + wing * float2(-1, 1)).rgb) * .2 * shows;
#ifdef METAL
    const float white = 0; float3 col = Metal(at - Flow.yz, n, t, Flow.x + Flow.w * (1 - ease), stir * (1 - ease), lerp(saturate(even + shows * tex2D(Soft, from - by * 2).rgb), tex2D(Haze, home).rgb, ease), 1);
#else
    const float white = Look.x;
    float3 sharp = float3(tex2D(Sharp, from - by * (1 - split)).r, tex2D(Sharp, from - by).g, tex2D(Sharp, from - by * (1 + split)).b);
    float3 col = lerp(sharp, tex2D(Soft, from - by).rgb, clear + (1 - clear) * smoothstep(.02 + .3 * stir, .6 + .35 * stir, t));
    col = lerp(saturate(even + shows * col), lerp(tex2D(Near, home), tex2D(Haze, home), Own.x).rgb, ease); float grey = dot(col, float3(.3, .59, .11));
    col = saturate(lerp(grey, col, 1.18 + .25 * stir * calm2)); col = white > 0 ? 1 - (1 - col) * light : col * light;
#endif
    col = lerp(col, tint.rgb, tint.a);
    col = lerp(col, Hue.rgb, Hue.w * (.26 + .5 * t2));

    // light on it
    float facing = dot(n, float2(.447, .894)), lit = abs(facing) * facing * facing * (.8 - .2 * n.y), rim = 1 - smoothstep(.2, 1.7, abs(depth - .7));
    col *= 1 - .3 * t2 * (1 - lit) * (1 - white); col += .055 * lerp(saturate(.55 - .25 * c.y / Body.w), Size.w > 0, ease) + .02;
    col += rim * (.16 + (.5 + .25 * stir) * lit) + t2 * t * (.03 + .13 * lit);
    float3 film = saturate(abs(frac(facing * .32 + t * .55 + stir * .8 + float3(0, .667, .333)) * 6 - 3) - 1); // a thin skin splits white light into colours, as on a soap bubble
    float glint = saturate(-facing); glint *= glint; glint *= glint; float line1 = (t - .66) * 9, sweep = dot(e, float2(.62, .3)) - 1.5 + 3 * stir;
    col += stir * ((film * .85 + .15) * t2 * t2 * (.16 + .3 * lit) + glint * glint * exp2(-line1 * line1) * .75 + (1 - stir) * .5 * exp2(-sweep * sweep * 14));

    col += close * (.05 + .3 * rim + .1 * t2);
    float inside = saturate(.5 - d * Size.z), off = max(0, d), shade = .32 * exp(-off * off / (55 + 110 * stir));
    return float4(saturate(col) * inside, inside + (1 - inside) * shade);
}
