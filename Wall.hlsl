// The live wallpapers. Every one is a single picture worked out by the graphics card, nothing is loaded or played; each function at the end is one wallpaper.
// p runs from -1 at the bottom to 1 at the top. A: the deep colour, B: the main one, C: the light in it.
cbuffer Numbers : register(b0)
{
    float2 Size, From; float Per, T, Zoom, Soft; float3 A; float Push; float3 B; float Press; float3 C; float Grain;
    float2 Mouse; float Bright, Sun; float Wide, Has, Low, High; float4 Drop[8]; // Per, From: which part is being drawn, and how large. Drop: where, how long ago, how strong
};
Texture2D Photo : register(t0); SamplerState Smooth : register(s0);
#define PI 3.14159265

float4 Vert(uint i : SV_VertexID) : SV_Position { return float4(i == 1 ? 3 : -1, i == 2 ? -3 : 1, 0, 1); }

float2 At(float4 pos) { float2 q = pos.xy * Per + From; return float2(q.x * 2 - Size.x, Size.y - q.y * 2) / Size.y; }
float2x2 Turn(float a) { float s = sin(a), c = cos(a); return float2x2(c, -s, s, c); }
float Hash(float2 p) { float3 q = frac(p.xyx * .1031); q += dot(q, q.yzx + 33.33); return frac((q.x + q.y) * q.z); }
float2 Hash2(float2 p) { float3 q = frac(p.xyx * float3(.1031, .1030, .0973)); q += dot(q, q.yzx + 33.33); return frac((q.xx + q.yz) * q.zy); }
float Noise(float2 p) { float2 i = floor(p), f = p - i; f = f * f * f * (f * (f * 6 - 15) + 10); return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y); }
float Fbm(float2 p, int n) { float v = 0, a = .5; for (int i = 0; i < n; i++) { v += a * Noise(p); p = mul(float2x2(1.6, 1.2, -1.2, 1.6), p) + 7.3; a *= .5; } return v; }
float Min2(float a, float b, float k) { float h = max(k - abs(a - b), 0) / k; return min(a, b) - h * h * k * .25; }
float3 Mix3(float t) { t = saturate(t); return t < .5 ? lerp(A, B, smoothstep(0, 1, t * 2)) : lerp(B, C, smoothstep(0, 1, t * 2 - 1)); }
float Near(float2 p, float wide) { float2 d = p - Mouse; return Push * exp(-dot(d, d) / (wide * wide)); }

// rings on water: where the mouse went and where it was pressed
float2 Rings(float2 p)
{
    float2 sum = 0;
    for (int i = 0; i < 8; i++)
    {
        float4 o = Drop[i]; if (o.w <= 0) continue;
        float2 d = p - o.xy; float r = length(d) + 1e-4, far = r - o.z * .62, wave = exp(-far * far * 90) * o.w * exp(-o.z * 1.7) / (1 + r * 2.5);
        sum += d / r * cos(far * 34) * wave;
    }
    return sum * Push;
}

float3 Stars(float2 p, float many, float size)
{
    float2 i = floor(p), f = p - i, h = Hash2(i + 3.1); float on = step(1 - many, Hash(i + 71.7)), big = pow(Hash(i + 13.7), 6), glow = .55 + .45 * sin(T * (.6 + 2 * h.x) + h.y * 40);
    float d = length(f - .2 - .6 * h); return on * (exp(-d * d * size * size) + big * .35 * exp(-d * size * .5)) * (.35 + .65 * big + .25 * h.x) * glow * lerp(float3(1, .86, .74), float3(.74, .86, 1), h.y);
}

float4 Done(float3 c, float2 p, float4 pos)
{
    c = max(0, c) * Bright; float n = Hash(pos.xy + frac(T) * 61.7) + Hash(pos.xy * 1.31 + frac(T) * 37.1 + 9) - 1; // a hair of noise, so that soft colours have no steps in them
    return float4(saturate(c) + n * (.0042 + Grain * .09 * (.35 + .65 * (1 - saturate(dot(c, .33))))), 1);
}
float3 Film(float3 c) { return c * (2.51 * c + .03) / (c * (2.43 * c + .59) + .14); } // bright light rolls off like on film

// ---------- cloth, metal, glass ----------
float Fold(float2 p, float t)
{
    p = mul(Turn(-.42), p); float w = .55 * sin(p.x * .9 + t * .7 + .8 * sin(p.y * 1.3 - t * .4)); p.y += w;
    p.x += .35 * sin(p.y * 1.7 + t * .5); float a = p.y * 2.3 + .9 * sin(p.x * 1.15 - t * .45) + .35 * sin(p.x * 2.6 + p.y * 1.4 + t * .8);
    return sin(a) * .5 + .22 * sin(a * 2.1 + p.x * 1.9 - t * .6) + .09 * sin(a * 4.3 - p.x * 3.1 + t);
}
float4 Silk(float4 pos : SV_Position) : SV_Target
{
    float2 p = At(pos), q = p / Zoom, d = p - Mouse; q += d * Near(p, .55) * .35 + Rings(p) * .1; float t = T * .32, e = .004;
    float h = Fold(q, t); float2 g = float2(Fold(q + float2(e, 0), t) - h, Fold(q + float2(0, e), t) - h) / e;
    float3 n = normalize(float3(-g * .5, 1)); float lit = saturate(dot(n, normalize(float3(-.45, .65, .62)))), sheen = pow(saturate(dot(n, normalize(float3(-.2, .42, .88)))), 26), back = saturate(dot(n, normalize(float3(.8, -.45, .3))));
    float3 c = lerp(A * .55, B, smoothstep(.1, .95, lit)); c += C * sheen * (.62 + .5 * Low) + C * pow(back, 3) * .16; c *= .74 + .3 * smoothstep(-.8, .7, h);
    return Done(c, p, pos);
}

float Melt(float2 p, float t)
{
    float2 q = p; for (int i = 1; i < 5; i++) { q += float2(sin(q.y * 1.35 * i * .62 + t * .5 + i), cos(q.x * 1.18 * i * .62 - t * .42 + i * 2.1)) * .62 / (i * .72); }
    return sin(q.x * .9 + q.y * .6) * .5 + sin(q.y * 1.25 - q.x * .4) * .5;
}
float4 Mercury(float4 pos : SV_Position) : SV_Target
{
    float2 p = At(pos), q = p * 1.05 / Zoom + Rings(p) * .16; float t = T * .34, e = .006; q -= (p - Mouse) * Near(p, .5) * .3;
    float h = Melt(q, t); float2 g = float2(Melt(q + float2(e, 0), t) - h, Melt(q + float2(0, e), t) - h) / e;
    float3 n = normalize(float3(-g * .8, 1)), r = reflect(float3(0, 0, -1), n); float a = r.y * 1.25 + r.x * .55 + .16 * sin(p.x * 1.3 + t) + h * .22; // what the metal sees: a dark room with long lamps
    float key = smoothstep(.42, .5, a) * smoothstep(1.06, .7, a), thin = smoothstep(-.36, -.31, a) * smoothstep(-.18, -.25, a), low = smoothstep(-.62, -1.25, a), glow = exp(-abs(a - .1) * 3.4);
    float3 c = A * (.5 + .5 * n.z) + B * (glow * .85 + low * .42) + lerp(B, C, .5 + .5 * key) * key * (.72 + .5 * smoothstep(.95, .5, a)) + C * thin * .75; c += C * pow(saturate(dot(n, normalize(float3(-.3, .42, .86)))), 90) * .55; c *= 1 + .35 * Low;
    return Done(c, p, pos);
}

float2 Seat(int i, float t) { return float2(sin(t * (.21 + .037 * i) + i * 2.4) * (1.05 + .12 * i), cos(t * (.26 + .029 * i) + i * 1.7) * .62); }
float Glob(float3 q, float t, float2 m)
{
    float d = 9; for (int i = 0; i < 6; i++) d = Min2(d, length(q - float3(Seat(i, t), .25 * sin(t * .3 + i))) - (.2 + .055 * ((i * 37) % 5)) * Zoom * (1 + .12 * Low), .34);
    if (Push > 0) d = Min2(d, length(q - float3(m, .1)) - .13 * Zoom * Push, .36); return d;
}
float3 Behind(float2 p, float t)
{
    float2 q = p + .22 * float2(sin(p.y * 2.1 + t * .3), cos(p.x * 1.7 - t * .24)); float s = dot(q, float2(.55, .83));
    float3 c = lerp(A * .8, B, smoothstep(-1.1, 1.2, s + .4 * sin(q.x * 1.3 + t * .2))); c = lerp(c, C, .55 * pow(saturate(.5 + .5 * sin(s * 3.1 - t * .16)), 5)); return c;
}
float4 Glass(float4 pos : SV_Position) : SV_Target
{
    float2 p = At(pos), m = Mouse; float t = T * .8; float3 back = Behind(p, T); float k = 1.6, d = 1; bool hit = false; float3 q; float nearest = 9;
    [loop] for (int i = 0; i < 34; i++) { q = float3(p, k); d = Glob(q, t, m); nearest = min(nearest, d); if (d < .004) { hit = true; break; } k -= d * .92; if (k < -1.2) break; }
    float shade = exp(-max(nearest, 0) * 9) * .28; float3 c = back * (1 - shade * !hit);
    if (hit)
    {
        float2 e = float2(.004, 0); float3 n = normalize(float3(Glob(q + e.xyy, t, m) - d, Glob(q + e.yxy, t, m) - d, Glob(q + e.yyx, t, m) - d)); float rim = 1 - saturate(n.z), f = pow(rim, 2.6);
        float2 bend = n.xy * (.16 + .75 * rim * rim); c = float3(Behind(p - bend * .94, T).r, Behind(p - bend, T).g, Behind(p - bend * 1.07, T).b) * 1.06; // colours part a little at the edge
        float3 r = reflect(float3(0, 0, -1), n); float lamp = pow(saturate(dot(r, normalize(float3(-.5, .75, .5)))), 60), window = smoothstep(.35, .75, r.y) * .16;
        c += f * lerp(C, 1, .5) * .55 + lamp * .95 + window + pow(saturate(dot(n, normalize(float3(.5, -.8, .25)))), 5) * C * .34; c = lerp(c, c * (.72 + .4 * n.y), .35);
    }
    return Done(c, p, pos);
}

float4 Lava(float4 pos : SV_Position) : SV_Target
{
    float2 p = At(pos); float t = T * .5, f = 0; float2 g = 0;
    [loop] for (int i = 0; i < 13; i++)
    {
        float r = (.13 + .19 * Hash(float2(i, 3))) * Zoom * (1 + .25 * Low), sway = Hash(float2(i, 9)) * 6.28; float2 o = i == 12 ? Mouse : float2((Hash(float2(i, 1)) - .5) * 3.5 + .16 * sin(t * .5 + sway), sin(t * (.2 + .22 * Hash(float2(i, 5))) + sway) * 1.12), d = p - o; if (i == 12) r = .17 * Push * Zoom;
        d.x *= 1 + .1 * cos(t + sway); float v = r * r / (dot(d, d) + .002); f += v; g += d * v / (dot(d, d) + .02);
    }
    float edge = smoothstep(.96, 1.05, f), round = 1 / max(f, 1); float3 n = float3(g / (length(g) + .9 * f) * sqrt(round) * 1.25, 0); n.z = sqrt(saturate(1 - dot(n.xy, n.xy))); // as round as a ball would be
    float warm = saturate(.5 - p.y * .42); float3 back = lerp(A * .5, A * 1.3, warm) + B * .34 * smoothstep(0, 1.1, f) * smoothstep(0, 1.1, f), blob = lerp(B, C, saturate(warm * .75 + .5 * (1 - round) - .12)); // hotter at the bottom
    float lit = saturate(dot(n, normalize(float3(-.4, .75, .55)))); blob *= .7 + .42 * lit; blob += pow(saturate(dot(n, normalize(float3(-.3, .55, .8)))), 46) * .34; blob += C * pow(1 - n.z, 3) * .4 * (.4 + warm);
    return Done(lerp(back, blob, edge), p, pos);
}

// ---------- soft and quiet ----------
float4 Mesh(float4 pos : SV_Position) : SV_Target
{
    float2 p = At(pos), q = p / Zoom; float t = T * .22; q += (p - Mouse) * Near(p, .7) * -.35; q += float2(sin(q.y * 1.6 + t * 1.3), cos(q.x * 1.3 - t)) * .3; q += float2(sin(q.y * 2.7 - t * .9), cos(q.x * 2.3 + t * 1.1)) * .12;
    float3 col = 0; float all = 0; float4 k[6] = { float4(A, .8), float4(B, 1.15), float4(C, .95), float4(lerp(B, C, .5), .9), float4(A * 1.25, .75), float4(lerp(A, B, .6), .9) };
    [unroll] for (int i = 0; i < 6; i++) { float2 d = q - float2(sin(t * (.5 + .11 * i) + i * 1.05) * 1.5, cos(t * (.42 + .13 * i) + i * 2.3) * .95); float w = k[i].w / pow(dot(d, d) + .16, 1.7); if (i == 2) w *= 1 + .8 * Low; col += k[i].rgb * k[i].rgb * w; all += w; }
    return Done(sqrt(col / all), p, pos); // mixed as light, so that nothing turns muddy
}

float4 Threads(float4 pos : SV_Position) : SV_Target
{
    float2 p = At(pos), q = p; float t = T * .3; float3 c = lerp(A * .5, A * 1.15, smoothstep(1.2, -1, abs(p.y) + .25 * p.x)); float lift = Near(float2(p.x, Mouse.y), .42), e = 2 / Size.y;
    [loop] for (int i = 0; i < 34; i++)
    {
        float k = i / 33., s = (k - .5); float y = s * .5 * Zoom * (1 + .9 * sin(q.x * .8 + t * .6)) + .3 * sin(q.x * 1.1 + t + k * 1.5) + .16 * sin(q.x * 2.1 - t * 1.4 + k * 2.6) * (1 + 1.6 * Low) + .05 * sin(q.x * 4.6 + t * 2 + k * 5) * (1 + 3 * High);
        y += (Mouse.y - y) * lift * (.55 - .5 * abs(s)); float d = abs(q.y - y), fine = .5 + .5 * sin(k * 9 + q.x * 1.4 - t * 2); float w = e * (1 + .8 * fine);
        c += lerp(B, C, saturate(k * .7 + .3 * fine)) * (smoothstep(w + e, w - e, d) * (.18 + .5 * fine) + .0026 * (.4 + fine) / (d + .012));
    }
    return Done(c, p, pos);
}

float4 Contours(float4 pos : SV_Position) : SV_Target
{
    float2 p = At(pos), q = p * 1.05 / Zoom; float t = T * .05; float h = Noise(q + float2(t, -t * .6)) * .62 + Noise(q * 2.1 + float2(-t * 1.3, t) + 5) * .3 + Noise(q * 4.3 + 11 + t) * .08; h += Near(p, .42) * .22 + dot(Rings(p), float2(.7, .7)) * .06;
    float v = h * 17 + T * .06, w = fwidth(v) + 1e-4, i = floor(v), f = abs(frac(v) - .5), l = smoothstep(w * 1.25, w * .25, .5 - f), bold = fmod(i + (frac(v) > .5), 5) == 0;
    float3 ground = lerp(A * .72, lerp(A, B, .34), smoothstep(.25, .8, h)) * (1 + .05 * fmod(i, 2)); float3 c = ground + lerp(B, C, smoothstep(.35, .75, h)) * l * (bold ? .8 : .3) * (1 + .8 * Low);
    c += C * exp(-(.5 - f) * 9) * .045; return Done(c, p, pos);
}

float4 Dots(float4 pos : SV_Position) : SV_Target
{
    float2 p = At(pos); float cell = .062 * Zoom, t = T; float2 d = p - Mouse; float pull = Near(p, .34); p -= d * pull * .42; float2 r = Rings(p) * .5; float2 g = p / cell, i = floor(g) + .5, f = g - i, w = i * cell;
    float v = sin(w.x * 2.1 + t * .55) + sin(w.y * 2.7 - t * .42 + w.x) + sin(length(w - float2(.6, -.3)) * 3.4 - t * .7); v = v / 6 + .5; v = saturate(v + (r.x + r.y) * 1.4 + pull * .75 + Low * .3 * v);
    float size = lerp(.07, .4, v * v), a = fwidth(g.x) + 1e-4, on = smoothstep(size + a, size - a, length(f)); float3 c = lerp(A * .75, A * 1.2, saturate(.5 + p.y * .35)); float3 ink = lerp(B, C, smoothstep(.45, 1, v));
    return Done(lerp(c, ink, on * (.22 + .78 * v)) + C * pull * .05, p, pos);
}

float4 Ink(float4 pos : SV_Position) : SV_Target
{
    float2 p = At(pos), q = p * 1.15 / Zoom + float2(3, 1); float t = T * .055; q += (p - Mouse) * Near(p, .5) * -.5 + Rings(p) * .22;
    float2 a = float2(Fbm(q + float2(0, t), 4), Fbm(q + float2(5.2, 1.3 - t), 4)), b = float2(Fbm(q + 3.2 * a + float2(1.7 + t * 1.4, 9.2), 4), Fbm(q + 3.2 * a + float2(8.3, 2.8 - t * 1.1), 4)); float f = Fbm(q + 3.1 * b, 5);
    float thick = smoothstep(.34, .8, f + .32 * (length(b) - .7) + .06 * Low), wisp = smoothstep(.45, .95, a.y + .25 * b.x); float3 c = lerp(A, B, thick); c = lerp(c, C, smoothstep(.3, 1, wisp) * (.25 + .75 * thick) * .8); c += (B + .12) * pow(saturate(f * 1.35), 6) * .5;
    return Done(c * (.9 + .16 * f), p, pos);
}

// ---------- the sky ----------
float Curtain(float2 q, float t) // bands that run across the sky and fold
{
    float w = .75 * sin(q.x * .85 + t * .21 + 1.6 * Noise(q * .45 - t * .06)) + .42 * sin(q.x * 1.9 - t * .17) + .5 * Noise(float2(q.x * 2.3 + t * .2, t * .1)); float y = q.y + w, a = abs(y - 2.3) * 2.6, b = abs(y - 4.1) * 1.9;
    return (exp(-a * a * 2.4) + .7 * exp(-b * b * 2.2)) * (.35 + .9 * Noise(float2(q.x * 6.5 + y, y * .6 + t * .5))) * smoothstep(-.35, .45, sin(q.x * .55 - t * .08 + 1.2) + .55);
}
float Ridge(float x, float s) { return Noise(float2(x * 1.4 + s, s)) * .6 + Noise(float2(x * 3.7 + s, s + 3)) * .26 + Noise(float2(x * 9 + s, s + 7)) * .1 + Noise(float2(x * 23, s + 9)) * .035; }
float3 Lights(float2 p)
{
    float3 c = lerp(A * 1.5 + B * .05, A * .32, saturate(p.y * .9 + .25)); float2 s = p * 17; c += Stars(s, .3, 13) * .9 + Stars(s * 2.1 + 40, .3, 9) * .4; float3 ray = normalize(float3(p.x, p.y * .75 + .42, 1.25)); float3 sum = 0; const int n = 16;
    float jump = Hash(p * 731.7);
    [loop] for (int i = 0; i < n; i++) { float h = (i + jump) / n, up = 1 + h * 1.15; float2 q = ray.xz / max(ray.y, .05) * up / Zoom; float d = Curtain(q * .8, T * .5) * exp(-h * 2.6) * smoothstep(0, .06, h); sum += lerp(B, C, smoothstep(.12, .75, h)) * d; }
    sum *= 5.4 / n * smoothstep(-.4, .1, p.y) * (1 + .9 * Low + .8 * Near(p, .7)); return c + sum;
}
float4 Aurora(float4 pos : SV_Position) : SV_Target
{
    float2 p = At(pos); float2 m = Mouse * Push * .02; float water = -.52, y = p.y; bool lake = y < water; float2 q = p; if (lake) { q.y = 2 * water - y; float far = 1 / (water - y + .05); q.x += (Noise(float2(p.x * 9, far * 2.2 + T * .35)) - .5) * .02 * (1 + (water - y) * 5); q.y += (Noise(float2(p.x * 5, far * 5 - T * .5)) - .5) * .07 * (water - y) * 3; q += Rings(p) * .05; }
    float3 c = Lights(q + m); float r1 = water + Ridge(q.x + m.x * 2 + 4, 2) * .34 - .02, r2 = water + Ridge(q.x * 1.3 + m.x * 5 + 1, 11) * .2 - .03, w = 2 / Size.y;
    c = lerp(c, A * .5 + B * .055, smoothstep(w, -w, q.y - r1)); c = lerp(c, A * .2, smoothstep(w, -w, q.y - r2)); if (lake) c = c * float3(.52, .56, .62) + A * .12 + B * .05 * smoothstep(-.12, 0, y - water); c += B * .1 * exp(-abs(y - water) * 26);
    return Done(Film(c * 1.05), p, pos);
}

float4 Nebula(float4 pos : SV_Position) : SV_Target
{
    float2 p = At(pos), m = Mouse * Push; float t = T * .02; float2 q = mul(Turn(.35), (p + m * .05) / Zoom) * .85 + float2(t, 2); float2 w = float2(Fbm(q * 1.3 + 3, 4), Fbm(q * 1.3 + float2(9, t * 1.6), 4)); float gas = Fbm(q * 1.4 + 2.1 * w + float2(-t * 1.4, 0), 6), dust = Fbm(q * 2.6 + 1.6 * w.yx + 20, 5);
    float lane = smoothstep(1.25, .05, abs(dot(p, normalize(float2(-.38, 1))) + (w.x - .5) * .9)); float d = smoothstep(.34, .86, gas) * lane; float3 c = A * (.3 + .35 * lane); c += lerp(B, C, smoothstep(.35, .7, w.x + .25 * w.y)) * d * 1.2 + lerp(C, 1, .25) * pow(d, 3) * 1.1 * (1 + .6 * Low); c *= lerp(1, .22, smoothstep(.44, .74, dust) * lane * .95); c += lerp(B, C, .3) * pow(saturate(gas * w.y * 2.1), 5) * .5;
    c += Stars((p + m * .02 + t * .2) * 13, .35, 16) * .85 + Stars((p + m * .035 + t * .3) * 27 + 9, .4, 12) * .5 * (.5 + lane) + Stars((p + m * .01 + t * .12) * 52 + 30, .5, 9) * .28 * (.3 + lane);
    float2 big = p + m * .07 - float2(.92, .42); float r = length(big); c += lerp(C, 1, .6) * (exp(-r * 60) * 2 + .0016 / (r * r + .0024) + .004 * exp(-abs(big.y) * 170) / (abs(big.x) + .02) + .004 * exp(-abs(big.x) * 170) / (abs(big.y) + .02)) * (.85 + .15 * sin(T * .9));
    return Done(Film(c * 1.15), p, pos);
}

float3 Disc(float3 q, float r)
{
    float a = atan2(q.z, q.x), spin = a + T * .9 / (r * sqrt(r) * .32 + .2); float band = Fbm(float2(r * 3.1, 0) + float2(cos(spin), sin(spin)) * r * .55, 4), fine = Noise(float2(r * 17, 3)) * .6 + .4; float in0 = smoothstep(2.55, 3.1, r), out0 = smoothstep(9.2, 4.2, r); float heat = pow(saturate(3.4 / r), 1.5);
    float side = 1 + .72 * -q.z / r * 0 + .62 * (q.x / r); return (lerp(B * .9, C, saturate(heat * 1.1 - .12)) * (heat * 1.7 + .12) + .5 * pow(heat, 5)) * in0 * out0 * pow(band * 1.55, 1.7) * (.55 + .7 * fine) * side * side; // the side that comes towards us is brighter
}
float4 Hole(float4 pos : SV_Position) : SV_Target
{
    float2 p = At(pos), m = Mouse * Push; float2 u = mul(Turn(.24), p / Zoom - float2(.12, .02)); float tilt = .17 + m.y * .09, yaw = m.x * .12; float3 eye = float3(0, sin(tilt) * 17, -cos(tilt) * 17), ahead = normalize(-eye), right = float3(1, 0, 0), up = cross(ahead, right);
    float3 v = normalize(ahead * 2.15 + right * (u.x + yaw * 0) + up * u.y), q = eye, sum = 0; float through = 1; bool in0 = false; float3 mom = cross(q, v); float h2 = dot(mom, mom); float closest = 99;
    [loop] for (int i = 0; i < 76; i++)
    {
        float r2 = dot(q, q), r = sqrt(r2); closest = min(closest, r); if (r < 1.02) { in0 = true; break; } if (r > 19 && dot(q, v) > 0) break;
        float step0 = clamp(r * .13, .05, 1.6); float3 to = q + v * step0; v += -1.5 * h2 * q / (r2 * r2 * r) * step0; to = q + v * step0;
        if (q.y * to.y < 0) { float3 at = lerp(q, to, q.y / (q.y - to.y)); float ar = length(at); if (ar > 2.5 && ar < 9.4) { float3 l = Disc(at, ar) * (1 + .8 * Low); sum += l * through; through *= saturate(1 - dot(l, .33) * .75); } }
        q = to;
    }
    if (!in0) { v = normalize(v); float2 s = float2(atan2(v.x, v.z), asin(clamp(v.y, -1, 1))) * 14 + T * .01; float haze = Fbm(s * .16 + 4, 4); sum += through * (Stars(s, .35, 13) * .8 + Stars(s * 2.3 + 17, .4, 9) * .35 + A * (.18 + .55 * haze * haze) + B * .07 * pow(haze, 3)); }
    sum += (B * .5 + C * .5) * .05 * exp(-abs(closest - 1.6) * 3.2); sum += B * .035 * exp(-length(u) * 1.6); return Done(Film(sum * 1.1), p, pos);
}

// ---------- places ----------
float4 Hills(float4 pos : SV_Position) : SV_Target
{
    float2 p = At(pos), m = Mouse * Push; float high = Sun; float2 s = float2(.42, high) + m * .01; float d = length(p - s), w = 2 / Size.y; float g = saturate(p.y * .62 + .42); // Sun: how high it stands; the colours follow it
    float3 c = lerp(C, B, smoothstep(0, .62, g)); c = lerp(c, A, smoothstep(.5, 1.05, g)); c = lerp(c, C, .5 * exp(-d * 1.7)); float dark = saturate(1 - dot(C, .5)); c += dark * (Stars(p * 15 + T * .01, .3, 14) + Stars(p * 33 + 9, .3, 9) * .4) * saturate(g * 1.6 - .3);
    float3 disc = lerp(C, 1, .72); c = lerp(c, disc, smoothstep(.105 + w, .105 - w, d)); c += disc * .28 * exp(-max(0, d - .1) * 5.5);
    float cl = Fbm(float2(p.x * .8 + T * .012, p.y * 3.4), 5); c = lerp(c, lerp(C, 1, .4), smoothstep(.5, .85, cl) * .4 * smoothstep(-.3, .3, p.y) * (1 - dark * .6));
    [loop] for (int i = 0; i < 6; i++)
    {
        float k = i / 5., x = p.x + m.x * (.012 + .07 * k * k) + T * .0045 * (k * k + .1), top = .2 - k * .92 + m.y * .03 * k; float h = top + (Ridge(x * (.75 - .2 * k) / Zoom + i * 7.7, i * 5.1) - .5) * lerp(.62, .5, k) * Zoom;
        float3 land = lerp(lerp(C, B, .55), A * .42, pow(k, .72)); float soft = top + (Noise(float2(x * (1.05 - .28 * k) / Zoom + i * 7.7 + i * 5.1, i * 5.1)) * .6 + .2 - .5) * lerp(.62, .5, k) * Zoom, fog = exp(-max(0, soft - p.y) * lerp(3.2, 2.2, k)); float drift = .5 + .5 * Noise(float2(p.x * 1.6 - T * .05 * (k + .3), i * 3 + p.y * 3));
        float3 at = land + (1 - fog) * lerp(C, B, .35) * (.5 - .42 * k) * drift; c = lerp(c, at, smoothstep(w * 1.4, -w * .4, p.y - h));
    }
    return Done(c, p, pos);
}

float2 Swell(float2 q, float t, float far)
{
    float2 g = 0; float a = .5, f = .9; float2 dir = float2(.8, .6);
    [unroll] for (int i = 0; i < 9; i++) { float k = dot(q, dir) * f + t * sqrt(f) * 1.5 + i * 1.9; float s = exp(sin(k) - 1); g += dir * s * cos(k) * a * f / (1 + far * f * f * .004); q += dir * cos(k) * s * a * -.14; f *= 1.55; a *= .56; dir = mul(float2x2(.62, .785, -.785, .62), dir); }
    return g;
}
float4 Ocean(float4 pos : SV_Position) : SV_Target
{
    float2 p = At(pos), m = Mouse * Push; float line0 = .06 + m.y * .012; float2 moon = float2(.0 + m.x * .01, .52); float w = 2 / Size.y; float3 c;
    float y = p.y - line0; float d = length(p - moon); float3 sky = lerp(lerp(B, C, .3) * .8, A * .55, smoothstep(0, .95, abs(y)));
    if (y > 0)
    {
        c = sky + Stars(p * 15, .32, 14) * .8 * smoothstep(.05, .5, y) + Stars(p * 34 + 5, .3, 9) * .3 * smoothstep(.05, .5, y); float face = .86 + .14 * Fbm((p - moon) * 9 + 3, 4); float disc = smoothstep(.135 + w, .135 - w, d); c = lerp(c, lerp(C, 1, .75) * face * 1.05, disc); c += lerp(C, 1, .3) * (.26 * exp(-max(0, d - .13) * 4.5) + .1 * exp(-d * 1.2));
        float cl = Fbm(float2(p.x * .9 + T * .012, p.y * 5), 5); c = lerp(c, lerp(B, C, .5) * .5, smoothstep(.52, .8, cl) * .55 * smoothstep(.75, .1, y));
    }
    else
    {
        float far = .55 / max(-y, .002); float2 q = float2(p.x * far, far) * 1.35 / Zoom; float2 g = Swell(q * 1.5, T * .75, far) * .3 + Rings(p) * 1.1; float3 n = normalize(float3(-g.x, 1, -g.y)), see = normalize(float3(p.x, y * 1.15, 1.3)), r = reflect(see, n); r.y = abs(r.y);
        float f = .03 + .97 * pow(1 - saturate(dot(-see, n)), 5); float2 rp = r.xy / max(r.z, .15) * 1.3; float md = length(rp - float2(moon.x, moon.y - line0)); float3 up = lerp(lerp(B, C, .3) * .8, A * .55, smoothstep(0, .95, rp.y)); c = lerp(A * .22 + B * .05, up, f) ;
        c += lerp(C, 1, .5) * (exp(-md * md * 26) * 1.15 + exp(-md * 4.5) * .22) * (.35 + f) * smoothstep(0, .03, -y + .01); c += lerp(B, C, .4) * .1 * saturate(g.y * 1.6); c = lerp(c, sky, .8 * exp(y * 26));
    }
    return Done(Film(c * 1.18), p, pos);
}

float4 Neon(float4 pos : SV_Position) : SV_Target
{
    float2 p = At(pos), m = Mouse * Push; float line0 = -.14, y = p.y - line0, w = 2 / Size.y; float3 c; float2 s = float2(m.x * .015, .36 + m.y * .01), e = p - s; float d = length(e), R = .47;
    float3 sky = lerp(B * .62, A * .42, smoothstep(0, .72, abs(y))) + C * .22 * exp(-abs(y) * 5);
    if (y > 0)
    {
        c = sky + Stars(p * 16, .32, 14) * smoothstep(.15, .7, y) + Stars(p * 35 + 7, .3, 9) * .35 * smoothstep(.15, .7, y); float v = (e.y / R) * .5 + .5; float cut = frac(v * 9 - T * .09), gap = lerp(.62, .0, saturate(v * 1.65)); float bar = smoothstep(gap - .03, gap + .03, cut) * smoothstep(1.0, .97, cut * (v < .6)); bar = v > .62 ? 1 : bar;
        float on = smoothstep(R + w, R - w, d) * bar; c = lerp(c, lerp(B * 1.1, lerp(B, float3(1, .86, .42), .86), smoothstep(.1, .85, v)), on); c += B * .5 * exp(-max(0, d - R) * 4.2) * (1 + .7 * Low);
        float hill = (Noise(float2(p.x * 2.6 + 3, 1)) * .6 + abs(frac(p.x * 3.1 + Noise(float2(p.x * 2, 4)) * .8) - .5) * .5) * .3 * smoothstep(.3, 1.35, abs(p.x)); c = lerp(c, A * .3, smoothstep(w, -w, y - hill)); c += C * .8 * smoothstep(w * 2.2, 0, abs(y - hill)) * smoothstep(.02, .06, hill);
    }
    else
    {
        float far = .5 / max(-y, .0015); float2 g = float2(p.x * far * 1.05 + m.x * .1, far * 1.1 + T * .55) * 1.5 / Zoom; float2 a = abs(frac(g) - .5), aa = fwidth(g) + 1e-4; float2 l = smoothstep(.5 - .018 - aa * 1.3, .5 - .004, a); float2 halo = exp(-(.5 - a) * 13); float fade = exp(-far * .085);
        c = A * .24 + B * .12 * exp(y * 5) + C * .28 * exp(y * 16); float grid = max(l.x, l.y); c += lerp(B, C, .45) * (grid * 1.25 + (halo.x + halo.y) * .24) * fade * (1 + .9 * Low); float shine = exp(-e.x * e.x * 6) * exp(y * 2.2); c += lerp(B, C, .3) * .34 * shine;
    }
    c += C * .5 * exp(-abs(y) * 60); return Done(1 - exp(-c * (1 + .75 * c)), p, pos);
}

// Drops on a window: how the glass bends the light there, and how clear it is. Some hang on, some run down and leave a trail.
float3 Run(float2 p, float t, float2 cell)
{
    float col = floor(p.x / cell.x); p.y += Hash(float2(col, 1.7)) * 9 + t * .035; float2 i = float2(col, floor(p.y / cell.y)), f = p / cell - i - .5; float3 h = float3(Hash2(i + 5.3), Hash(i + 23.1)); if (h.z < .38) return 0;
    float k = frac(t * (.05 + .07 * h.z) + h.y), slip = k + .035 * sin(k * 25) + .02 * sin(k * 57), y = lerp(.44, -.44, saturate(slip)); float R = (.02 + .026 * h.x) * smoothstep(0, .08, k) * smoothstep(1, .95, k) + 1e-4;
    float mid = (h.x - .5) * .5, way = mid + .1 * sin(f.y * 7 + h.y * 30) * sin(f.y * 17 + h.x * 9), here = mid + .1 * sin(y * 7 + h.y * 30) * sin(y * 17 + h.x * 9); float2 d = (f - float2(here, y)) * cell; d.y *= d.y > 0 ? .7 : 1.05; float l = length(d) / R;
    float3 o = float3(d / R, 1) * smoothstep(1, .86, l); float up = (f.y - y) * cell.y; float2 b = float2((f.x - way) * cell.x, (frac(f.y * cell.y / .034) - .5) * .034); float keep = smoothstep(.55, .02, up) * step(0, up) * smoothstep(1, .95, k), r = R * (.2 + .3 * Hash(float2(floor(f.y * cell.y / .034), col))) * keep + 1e-4;
    float bl = length(b) / r; float3 small = float3(b / r, 1) * smoothstep(1, .7, bl) * step(R, up); o = o.z > small.z ? o : small; o.z = max(o.z, .75 * smoothstep(R * .95, R * .5, abs((f.x - way) * cell.x)) * keep); return o;
}
float3 Hang(float2 p, float t, float cell) { float2 i = floor(p / cell), f = p / cell - i - .5; float3 h = float3(Hash2(i + 1.7), Hash(i + 9.4)); float life = frac(t * .025 + h.z * 7), R = (.09 + .26 * h.x * h.x) * smoothstep(0, .1, life) * smoothstep(1, .8, life) * step(.55, h.z) + 1e-4; float2 d = (f - (h.xy - .5) * .45) / R; d.x += .25 * sin(d.y * 2 + h.y * 9); return float3(d, 1) * smoothstep(1, .8, length(d)); }
float3 Blurred(float2 uv, float level) // nine looks at a smaller copy of the photo, so that its dots do not show
{
    float w, h, n; Photo.GetDimensions(0, w, h, n); float2 d = .8 * exp2(level) / float2(w, h) * saturate(level); float3 c = 0;
    [unroll] for (int j = -1; j <= 1; j++) [unroll] for (int i = -1; i <= 1; i++) c += Photo.SampleLevel(Smooth, uv + d * float2(i, j), level).rgb * (2 - abs(i)) * (2 - abs(j));
    return c / 16;
}
float2 Cover(float2 p) { float k = Size.x / Size.y; return p * float2(.5, -.5) * (k > Wide ? float2(1 / k, Wide / k) : float2(1 / Wide, 1)); } // fills the screen without stretching
float3 Town(float2 p, float blur)
{
    if (Has > 0) return Blurred(Cover(p) * .96 + .5, blur * 6);
    float3 c = lerp(A * 2.1, A * .55, saturate(p.y * .5 + .5)) + B * .3 * exp(-abs(p.y + .4) * 2.2);
    [unroll] for (int k = 0; k < 3; k++)
    {
        float2 g = p * (1.7 + k * 1.1) + float2(k * 3.3 + T * .01 * (k + 1), k * 1.7), i = floor(g), f = g - i;
        [unroll] for (int a = 0; a < 4; a++)
        {
            float2 o = i + float2(a & 1, a >> 1) - (f < .5), h = Hash2(o + k * 19), d = g - o - .2 - .6 * h; float R = .17 + .2 * h.x, e = lerp(.05, .16, blur), l = length(d), on = step(.36, h.y) * smoothstep(1, -.7, p.y + .3 * h.x);
            c += lerp(lerp(B, C, frac(h.x * 7.3)), frac(h.y * 13.7) > .7 ? A * 2 + .25 : B, .25) * smoothstep(R, R - e, l) * (.6 + .4 * smoothstep(R * .3, R, l)) * on * (1.05 - .2 * k) * (.82 + .18 * sin(T * (.4 + h.y) + h.x * 30));
        }
    }
    return c;
}
float4 Rain(float4 pos : SV_Position) : SV_Target
{
    float2 p = At(pos), q = p / Zoom; float t = T * .9; float3 a = Run(q, t, float2(.17, .74)), b = Run(q * 1.5 + 3.7, t * 1.2, float2(.15, .66)), h = Hang(q, t, .12), h2 = Hang(q + 7, t * .8, .06); float wipe = smoothstep(.05, .8, Near(p, .3));
    float3 o = a.z > b.z ? a : b; if (o.z < .8 && h.z > .2) o = h; if (o.z < .2) o = h2; float drop = smoothstep(.8, 1, o.z), clear = saturate(max(max(a.z, b.z), wipe)); float2 n = o.xy * drop;
    float3 fog = Town(p + Rings(p) * .12, lerp(.85, .12, clear)); fog = lerp(fog * .86 + lerp(A, C, .3) * .12, fog, clear);
    float3 seen = Town(p * .9 - n * .5, .1) * 1.25; float r = dot(n, n); seen *= 1 - .75 * pow(saturate(r), 2) * saturate(.6 + n.y * .8); seen += lerp(C, 1, .6) * (.5 * smoothstep(.35, .12, length(n - float2(-.32, .42))) + .28 * saturate(-n.y) * r); // upside down, as in a real drop; dark above, light below, one glint
    return Done(lerp(fog, seen, drop), p, pos);
}

float4 Picture(float4 pos : SV_Position) : SV_Target // the user's own photo as if under clear water
{
    float2 p = At(pos), m = Mouse * Push; float t = T * .4; float2 q = p; q += float2(sin(p.y * 3.1 + t * 1.3) + sin(p.y * 5.3 - t + p.x * 2), cos(p.x * 2.7 - t * 1.1) + cos(p.x * 4.9 + t * .9 + p.y * 2)) * .0055 * Zoom; float2 r = Rings(p); q += r * .055; q -= m * .02;
    if (Has <= 0) { float3 e = lerp(A, B, saturate(q.y * .5 + .5)) + C * .3 * exp(-dot(q - .4, q - .4) * 2); return Done(e + saturate(r.x + r.y) * .3, p, pos); }
    float2 uv = Cover(q) * .94 / (1 + .03 * sin(T * .06)); float3 c = Blurred(uv + .5, Soft * 6 + saturate(length(r) * 1.5)); c += saturate(dot(r, float2(-.5, .8))) * .55; return Done(c * (1 + .12 * Low), p, pos);
}
