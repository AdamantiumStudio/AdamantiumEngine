// Water on the camera's lens as it comes up out of water, over the frame drawn. First a sheet over all of it, what is
// behind wavering through it, that runs off down the lens - its edge ragged, tongues hanging up from it, dry patches
// opening in it as it thins - and breaks into drops. Each drop bends what is behind it as a lens of water does - turned
// over, drawn in from round it and a little blurred - darker at its rim and lit at its top. Big drops run down the lens
// once the sheet has left them, faster the heavier, in fits and starts, drawn out into tears, leaving a wet trail that
// has gathered the small drops on their way; small drops stay where they are. All of them dry as seconds pass. Laid out
// by the wetting's seed, so each wetting leaves water of its own.

#include "Includes/FullscreenTriangle.fxh"

// Clamped to the edge, so a drop at the edge bends in no light from the opposite one.
SamplerState edgeSampler;
// Every texture of the resource heap - or of the shared texture set - by its slot there.
[[vk::binding(0, 1)]]
Texture2D pictures[];

// The frame as it was before the drops, in pictures.
uint Frame;
// xy: one over the size of the frame, z: its width over its height, w: seconds since the lens was wet.
float4 Lens;
// x: the wetting's seed, y: the seconds the drops take to dry, z: how far a drop bends what is behind it, in its radii.
float4 Drops;

// How many columns of running drops a frame's height holds across, and how many drops each column may have.
static const float RunningColumns = 7.0f;
static const int RunningPerColumn = 2;
// How many cells of small drops a frame's height holds down.
static const float BeadCells = 16.0f;
// The seconds the sheet of water the lens comes up in takes to run off it, and how many tongues it may leave hanging
// across a frame's height.
static const float SheetSeconds = 1.1f;
static const float TongueColumns = 12.0f;
// How many cells of dry patches opening in the sheet as it thins a frame's height holds down.
static const float HoleCells = 9.0f;

// Four numbers from 0 to 1 for a cell of a layer, the same for the same cell and seed.
float4 Hash4(float2 cell, float layer)
{
    float3 p = float3(cell, layer + Drops.x * 17.0f);
    float4 q = frac(float4(p.xyzx) * float4(0.1031f, 0.1030f, 0.0973f, 0.1099f));
    q += dot(q, q.wzxy + 33.33f);
    return frac((q.xxyz + q.yzzw) * q.zywx);
}

struct DROP_HIT
{
    // Where the pixel lies in the drop, -1 to 1 across its radius; zero length where no drop covers it.
    float2 inDrop;
    // How much of the pixel the drop covers, its edge smoothed over a pixel.
    float cover;
    // The drop's radius, in the frame's height.
    float radius;
};

DROP_HIT NoDrop()
{
    DROP_HIT hit;
    hit.inDrop = 0.0f;
    hit.cover = 0.0f;
    hit.radius = 0.0f;
    return hit;
}

// The drop covering p - in the frame's heights, across from its left and down from its top - from a drop at center of
// radius, drawn out by stretch behind it (up the lens) as it runs; kept in hit when it covers more than what is there.
// A pixel is pixel long in p's units.
void TakeDrop(inout DROP_HIT hit, float2 p, float2 center, float radius, float stretch, float pixel)
{
    float2 q = (p - center) / max(radius, 1e-4f);
    // Round in front, where it runs to; drawn out behind into a tail narrowing up to the trail.
    if (q.y < 0.0f)
    {
        q.y /= stretch;
        q.x /= 1.0f - 0.6f * saturate(-q.y) * saturate(stretch - 1.0f);
    }

    float cover = saturate((1.0f - length(q)) * radius / pixel + 0.5f);
    if (cover > hit.cover)
    {
        hit.inDrop = q;
        hit.cover = cover;
        hit.radius = radius;
    }
}

// Where across the lens a running drop's way is at the height y: its column's place, wandering a little.
float WayAt(float y, float across, float4 h)
{
    return across + 0.01f * sin(y * 7.0f + h.y * 40.0f) + 0.0025f * sin(y * 19.0f + h.x * 17.0f);
}

// How far down the lens the sheet's top edge has run at progress, 0 to 1 of its seconds, along the whole width: slow at
// first, then faster.
float SheetRun(float progress)
{
    return -0.12f + 1.3f * pow(saturate(progress), 1.6f);
}

// When the sheet's top edge passed the height y, in seconds since the lens was wet.
float SheetPassed(float y)
{
    return SheetSeconds * pow(saturate((y + 0.12f) / 1.3f), 1.0f / 1.6f);
}

// How far outside the sheet p is, in the frame's heights - negative under it. Its top edge wavers across, with tongues
// of water hanging up from it, each ending round; as it thins, dry patches open in it and grow until it has broken
// into drops.
float OutsideSheet(float2 p, float age)
{
    float progress = age / SheetSeconds;
    float4 s = Hash4(float2(3.0f, 7.0f), 5.0f);
    float edge = SheetRun(progress) + 0.035f * sin(p.x * 9.0f + s.x * 40.0f) + 0.02f * sin(p.x * 23.0f + s.y * 40.0f)
        + 0.008f * sin(p.x * 51.0f + s.z * 40.0f);
    float outside = edge - p.y;
    float column = floor(p.x * TongueColumns);
    float4 h = Hash4(float2(column, 0.0f), 6.0f);
    if (h.w > 0.4f)
    {
        // Wide where it leaves the sheet, thinning up to a bead at its tip.
        float width = lerp(0.007f, 0.016f, h.y);
        float off = (frac(p.x * TongueColumns) - lerp(0.35f, 0.65f, h.x)) / TongueColumns;
        float reach = lerp(0.04f, 0.2f, h.z) * saturate(progress * 1.6f);
        float along = saturate((edge - p.y) / max(reach, 1e-4f));
        float body = max(abs(off) - width * lerp(1.0f, 0.35f, along), edge - reach - p.y);
        float tip = length(float2(off, p.y - (edge - reach))) - width * 0.7f;
        outside = min(outside, min(body, tip));
    }

    // Dry patches where the sheet is thin, near its edge: none at first, then a few opening, ragged, wider and wider.
    float opening = saturate(progress * 2.0f - 0.7f) * saturate(1.0f + (edge - p.y) / 0.3f);
    if (opening > 0.0f)
    {
        float2 inCells = p * HoleCells;
        for (int index = 0; index < 9; index++)
        {
            float2 cell = floor(inCells) + float2(float(index % 3 - 1), float(index / 3 - 1));
            float4 c = Hash4(cell, 8.0f);
            if (c.w < 0.45f)
            {
                continue;
            }

            float2 d = inCells - cell - c.xy;
            // atan2(0, 0) is undefined.
            float angle = atan2(d.y, d.x == 0.0f && d.y == 0.0f ? 1.0f : d.x);
            float ragged = 1.0f + 0.25f * sin(angle * 3.0f + c.z * 40.0f) + 0.12f * sin(angle * 7.0f + c.w * 40.0f);
            float radius = opening * lerp(0.3f, 0.8f, c.z) * ragged;
            outside = max(outside, (radius - length(d)) / HoleCells);
        }
    }

    return outside;
}

// The running drops over p, and how wet their trails leave it, 0 to 1. Each starts running once the sheet has left it.
DROP_HIT RunningDrop(float2 p, float age, float dryness, out float trail)
{
    DROP_HIT hit = NoDrop();
    trail = 0.0f;
    float width = 1.0f / RunningColumns;
    float column = floor(p.x / width);
    for (int index = 0; index < 3 * RunningPerColumn; index++)
    {
        float c = column + float(index / RunningPerColumn - 1);
        float4 h = Hash4(float2(c, float(index % RunningPerColumn)), 2.0f);
        // Some columns have none, or one.
        if (h.w < 0.5f)
        {
            continue;
        }

        // Heavier drops run faster, and lose less of themselves to their trail as they go.
        float radius = lerp(0.014f, 0.034f, h.z) * (1.0f - 0.4f * dryness);
        float speed = lerp(0.04f, 0.3f, h.z * h.z);
        float start = lerp(-0.05f, 0.75f, h.y);
        float running = age - SheetPassed(start);
        if (running <= 0.0f)
        {
            continue;
        }

        // In fits and starts: held back a moment now and then, never going back up.
        float fits = running + 0.3f * sin(running * 3.0f + h.x * 6.2832f) / 3.0f - 0.3f * sin(h.x * 6.2832f) / 3.0f;
        float y = start + speed * fits + 0.02f * fits * fits;
        float across = (c + lerp(0.2f, 0.8f, h.x)) * width;
        // Drawn out the more the faster it runs this moment, gathering itself up as it is held back.
        float now = (speed + 0.04f * fits) * (1.0f + 0.3f * cos(running * 3.0f + h.x * 6.2832f));
        TakeDrop(hit, p, float2(WayAt(y, across, h), y), radius, 1.5f + now * 9.0f, Lens.y);

        // Its trail, from where it began to just behind it, thinner where it is older.
        if (p.y > start && p.y < y)
        {
            float along = saturate((p.y - start) / max(y - start, 1e-4f));
            float halfWidth = radius * lerp(0.15f, 0.4f, along);
            float off = abs(p.x - WayAt(p.y, across, h));
            trail = max(trail, saturate((halfWidth - off) / Lens.y + 0.5f));
        }
    }

    return hit;
}

// The small drop over p, of its own cell or a neighbour's reaching over - each its own size, some cells none.
DROP_HIT Bead(float2 p, float dryness)
{
    DROP_HIT hit = NoDrop();
    float2 inCells = p * BeadCells;
    for (int index = 0; index < 9; index++)
    {
        float2 cell = floor(inCells) + float2(float(index % 3 - 1), float(index / 3 - 1));
        float4 h = Hash4(cell, 0.0f);
        if (h.w < 0.55f)
        {
            continue;
        }

        // Mostly small, now and then bigger; anywhere in its cell.
        float radius = lerp(0.06f, 0.42f, h.z * h.z * h.z) * sqrt(saturate(1.0f - dryness));
        float2 center = cell + h.xy;
        TakeDrop(hit, inCells, center, radius, 1.0f, Lens.y * BeadCells);
    }

    hit.radius /= BeadCells;
    return hit;
}

// What is behind the lens at uv, softened over spread of the frame's height.
float3 Behind(float2 uv, float spread)
{
    Texture2D frame = pictures[NonUniformResourceIndex(Frame)];
    float2 x = float2(spread / Lens.z, 0.0f);
    float2 y = float2(0.0f, spread);
    return (frame.Sample(edgeSampler, uv) * 2.0f + frame.Sample(edgeSampler, uv + x) + frame.Sample(edgeSampler, uv - x)
        + frame.Sample(edgeSampler, uv + y) + frame.Sample(edgeSampler, uv - y)).rgb / 6.0f;
}

[shader("fragment")]
float4 Drops_PS(FULLSCREEN_PIXEL input) : SV_TARGET
{
    float age = Lens.w;
    float dryness = saturate(age / Drops.y);
    if (dryness >= 1.0f)
    {
        discard;
    }

    float2 uv = input.position.xy * Lens.xy;
    float2 p = float2(uv.x * Lens.z, uv.y);
    float fade = 1.0f - dryness * dryness;
    float above = age < SheetSeconds ? OutsideSheet(p, age) : 1.0f;
    if (above < Lens.y)
    {
        // Under the sheet: what is behind it wavering as the water runs down over it, a little blurred and darker,
        // the sheet's edge a darker rim lit along its top.
        float sheet = saturate(0.5f - above / Lens.y);
        float4 s = Hash4(float2(5.0f, 1.0f), 7.0f);
        float2 flow = float2(0.004f * sin(p.x * 31.0f + p.y * 7.0f - age * 9.0f + s.x * 40.0f),
            0.007f * sin(p.y * 19.0f - age * 14.0f + p.x * 5.0f + s.y * 40.0f)
            + 0.003f * sin(p.y * 47.0f - age * 23.0f + p.x * 13.0f + s.z * 40.0f));
        float edge = saturate(1.0f + above / 0.012f);
        float3 color = Behind(uv + float2(flow.x / Lens.z, flow.y - 0.004f * edge), 0.003f) * lerp(0.88f, 0.55f,
            edge * edge);
        color += pow(saturate(1.0f - abs(above + 0.004f) / 0.003f), 2.0f) * 0.35f;
        float alpha = sheet * fade;
        return float4(color * alpha, alpha);
    }

    float trail;
    DROP_HIT hit = RunningDrop(p, age, dryness, trail);
    // The running drops gathered the small ones on their way.
    if (trail < 0.5f && hit.cover < 1.0f)
    {
        DROP_HIT bead = Bead(p, dryness);
        if (bead.cover > hit.cover)
        {
            hit = bead;
        }
    }

    if (hit.cover <= 0.0f)
    {
        // A trail: a film of water, a little darker and bending a little.
        if (trail <= 0.0f)
        {
            discard;
        }

        float alpha = trail * 0.35f * fade;
        float3 film = Behind(uv + float2(0.0f, 0.002f), 0.001f) * 0.85f;
        return float4(film * alpha, alpha);
    }

    // A lens of water: what is behind it drawn in from round it and turned over, more towards its rim.
    float2 n = clamp(hit.inDrop, -1.0f, 1.0f);
    float rim = saturate(dot(n, n));
    float2 bent = -n * hit.radius * Drops.z * (0.6f + rim);
    float3 color = Behind(uv + float2(bent.x / Lens.z, bent.y), hit.radius * 0.12f);
    // Darker at the rim, where light leaves it at a slant; a glint at its top, towards the light above.
    color *= lerp(1.05f, 0.45f, rim * rim);
    float glint = pow(saturate(1.0f - length(n - float2(-0.3f, -0.45f)) * 2.6f), 2.0f);
    color += glint * 0.8f;
    float alpha = hit.cover * fade;
    return float4(color * alpha, alpha);
}

technique LensDrops
{
    pass Drops
    {
        VertexShader = Fullscreen_VS;
        PixelShader = Drops_PS;
    }
}
