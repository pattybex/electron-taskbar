// Liquid metal. This goes in front of Glass, Blob and Drop to make their second version: the same shapes, but a mirror of molten metal instead of water.
#define METAL
// The colour at p, where the surface leans towards n as t nears 1, the edge. It mirrors a room with bright windows; slow waves bend that picture, and time moves them.
float3 Metal(float2 p, float2 n, float t, float time, float stir, float3 behind, float3 hue)
{
    float2 q = p / float2(250, 135);
    q += .42 * sin(q.yx * float2(1.7, 2.1) + float2(time, 1.7 - time * .8));
    q += (.16 + .1 * stir) * sin(q.yx * float2(4.3, 3.7) + float2(2 - time * 1.3, time * 1.1));
    float edge = t * t, v = dot(q, float2(.62, .8)) + dot(n, float2(.3, .95)) * edge * (.7 + .3 * stir);
    float3 w = abs(frac(v + float3(-1, 0, 1) * (.008 + .045 * edge + .02 * stir)) * 2 - 1); // the edge splits the light a little
    float3 c = .03 + .3 * smoothstep(.08, .6, w) + .72 * smoothstep(.66, .97, w) - .16 * smoothstep(.5, .64, w) * (1 - smoothstep(.64, .72, w));
    return (c * lerp(.36, 1, saturate(edge * 1.3 + .8 * stir)) + .16 * behind) * hue; // calmer in the middle, where the words are
}

