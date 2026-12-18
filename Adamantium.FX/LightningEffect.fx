// Lightning: a bolt as segments of its channel, each a ribbon turned to the eye, drawn with a white hot core and a
// colored glow about it. The leader grows down the channel first, dim; then the return stroke lights the whole channel
// at once, flickering as later strokes follow it down the same path, and fades.

struct Segment
{
    float4 From;        // xyz where it starts, w how thick it is in meters
    float4 To;          // xyz where it ends, w how bright it is, a part of the main channel's
    float4 Arrival;     // x and y when the leader reaches its start and its end, a part of the leader's way
};

Segment* Segments;

float4x4 World;             // the bolt's frame as placed in the view's world, where the eye stands at its origin
float4x4 ViewProjection;
float3 Forward;             // the way the eye looks
float3 Color;
float Brightness;
float Leader;               // how far down the channel the leader has grown, a part of its way
float Stroke;               // how bright the return strokes light it now, in [0, 1]
float Glow;                 // how wide the glow about it reaches, a multiple of its thickness

struct BoltPixel
{
    float4 Position : SV_Position;
    float2 Across : TEXCOORD0;  // x across the ribbon in [-1, 1], y how bright the segment is
};

static const float2 Corners[6] = { float2(-1, 0), float2(1, 0), float2(-1, 1), float2(1, 0), float2(1, 1), float2(-1, 1) };

[shader("vertex")]
BoltPixel BoltVS(uint vertexId : SV_VertexID, uint instanceId : SV_InstanceID)
{
    Segment segment = Segments[instanceId];
    float3 from = mul(float4(segment.From.xyz, 1), World).xyz;
    float3 to = mul(float4(segment.To.xyz, 1), World).xyz;
    float2 corner = Corners[vertexId];
    float3 along = to - from;
    float length = max(sqrt(dot(along, along)), 1e-5f);
    float3 way = along / length;
    // Turned to the eye: across both its way and the way the eye looks.
    float3 side = cross(way, Forward);
    side = dot(side, side) > 1e-8f ? normalize(side) : float3(1, 0, 0);
    float half = segment.From.w * Glow;
    // End to end with the next, never over it: overlapping, the light would add up into beads at every joint.
    float3 place = lerp(from, to, corner.y) + side * corner.x * half;

    // Reached by the leader, or not yet: a part of the way into it, lit; past it, nothing.
    float reached = saturate((Leader - segment.Arrival.x) / max(segment.Arrival.y - segment.Arrival.x, 1e-4f));
    float leaderLight = reached > 0 ? 0.25f : 0.0f;
    float light = max(leaderLight * (Stroke > 0 ? 0 : 1), Stroke) * segment.To.w;

    BoltPixel pixel;
    pixel.Position = mul(float4(place, 1), ViewProjection);
    pixel.Across = float2(corner.x, reached >= 1 || Stroke > 0 ? light : light * reached);
    return pixel;
}

[shader("fragment")]
float4 BoltPS(BoltPixel pixel) : SV_TARGET
{
    float across = abs(pixel.Across.x) * Glow;
    // The channel itself, its thickness one; the glow about it falling off far wider.
    float core = exp(-across * across * 2.5f);
    float glow = (1.0f - abs(pixel.Across.x)) * (1.0f - abs(pixel.Across.x)) * 0.3f;
    float3 light = (lerp(Color, float3(1, 1, 1), core) * core + Color * glow) * pixel.Across.y * Brightness;
    return float4(light, saturate((core + glow) * pixel.Across.y));
}

technique Lightning
{
    pass Draw
    {
        VertexShader = BoltVS;
        PixelShader = BoltPS;
    }
}
