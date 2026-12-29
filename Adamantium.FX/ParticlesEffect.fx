// Particles simulated on the card. A pool of particles, a list of the free ones and two lists of the living, read and
// written in turn: Reset frees the pool, Begin takes from the free list as many as are asked for, Emit gives them
// their start, Simulate ages and moves the living and frees the dead, Finish counts the living into the draw's
// arguments. Draw puts a quad facing the camera at each living particle.

#include "Includes/TargetModel.fxh"

struct Particle
{
    float4 PositionAge;     // xyz where it is, w its age in seconds
    float4 VelocityLife;    // xyz its velocity, w how long it lives
    float4 SizeTurnSpin;    // x its size's factor, y its turn, z its spin, w its seed (as bits)
};

POINTER_PARAMETER(Particle, Particles);
POINTER_PARAMETER(uint, Free);      // the free particles' indices, Counters[0] of them
POINTER_PARAMETER(uint, Living);    // the living read this step, Counters[LivingCount] of them
POINTER_PARAMETER(uint, Survivors); // the living written this step, Counters[SurvivorCount] of them
POINTER_PARAMETER(uint, Counters);  // [0] free, [1] taken this step, [2] first of them in Free, [3], [4] living, by list
POINTER_PARAMETER(uint, Arguments); // the draw's: vertices, instances, first vertex, first instance

uint Capacity;
uint Asked;                 // how many Begin is asked to take
uint LivingCount;           // which of Counters[3] and [4] counts Living
uint SurvivorCount;         // which counts Survivors
uint Step;                  // the step's number: mixed into the seeds of the particles it emits
uint Seed;

float DeltaTime;
float4x4 Emitter;           // where particles start: the emitter's place, or nothing when they move with it

uint Shape;                 // 0 point, 1 circle, 2 line, 3 rectangle
float3 ShapeSize;
float3 Direction;
float Spread;               // the cone's half angle, in radians
uint Flat;                  // 1: they start and swirl within the XY plane, as a 2D effect wants
float2 Speed;               // least and most
float2 Life;                // least and most
float2 Spin;                // least and most, in radians a second
float SizeSpread;           // how far either way of 1 a particle's own size factor may fall, in [0, 1)
float3 Gravity;
float Drag;
float Turbulence;
float TurbulenceScale;
float Time;

static const float Tau = 6.28318530718f;

uint Hash(uint value)
{
    value ^= value >> 16;
    value *= 0x7feb352du;
    value ^= value >> 15;
    value *= 0x846ca68bu;
    value ^= value >> 16;
    return value;
}

// A number in [0, 1) from a seed, the seed moved on.
float Random(inout uint seed)
{
    seed = Hash(seed);
    return (seed >> 8) * (1.0f / 16777216.0f);
}

float3 StartPlace(inout uint seed)
{
    float a = Random(seed);
    float b = Random(seed);
    if (Shape == 1)
    {
        float angle = a * Tau;
        return float3(cos(angle), sin(angle), 0) * sqrt(b) * ShapeSize.x;
    }

    if (Shape == 2)
    {
        return float3((a - 0.5f) * ShapeSize.x, 0, 0);
    }

    if (Shape == 3)
    {
        return float3((a - 0.5f) * ShapeSize.x, (b - 0.5f) * ShapeSize.y, 0);
    }

    return float3(0, 0, 0);
}

// A direction within Spread of Direction: in a cone, or flat in the XY plane.
float3 StartDirection(inout uint seed)
{
    float3 axis = normalize(Direction);
    if (Flat != 0)
    {
        float2 along = normalize(axis.xy + float2(1e-6f, 0));
        float angle = (Random(seed) * 2 - 1) * Spread;
        float s = sin(angle);
        float c = cos(angle);
        return float3(along.x * c - along.y * s, along.x * s + along.y * c, 0);
    }

    float3 side = abs(axis.z) < 0.99f ? normalize(cross(axis, float3(0, 0, 1))) : float3(1, 0, 0);
    float3 up = cross(side, axis);
    float tilt = Random(seed) * Spread;
    float turn = Random(seed) * Tau;
    return axis * cos(tilt) + (side * cos(turn) + up * sin(turn)) * sin(tilt);
}

float Noise(float3 at)
{
    float3 cell = floor(at);
    float3 f = at - cell;
    float3 u = f * f * (3.0f - 2.0f * f);
    uint3 c = (uint3)(int3)cell;
    float n000 = Hash(c.x + Hash(c.y + Hash(c.z))) * (1.0f / 4294967296.0f);
    float n100 = Hash(c.x + 1 + Hash(c.y + Hash(c.z))) * (1.0f / 4294967296.0f);
    float n010 = Hash(c.x + Hash(c.y + 1 + Hash(c.z))) * (1.0f / 4294967296.0f);
    float n110 = Hash(c.x + 1 + Hash(c.y + 1 + Hash(c.z))) * (1.0f / 4294967296.0f);
    float n001 = Hash(c.x + Hash(c.y + Hash(c.z + 1))) * (1.0f / 4294967296.0f);
    float n101 = Hash(c.x + 1 + Hash(c.y + Hash(c.z + 1))) * (1.0f / 4294967296.0f);
    float n011 = Hash(c.x + Hash(c.y + 1 + Hash(c.z + 1))) * (1.0f / 4294967296.0f);
    float n111 = Hash(c.x + 1 + Hash(c.y + 1 + Hash(c.z + 1))) * (1.0f / 4294967296.0f);
    float x00 = lerp(n000, n100, u.x);
    float x10 = lerp(n010, n110, u.x);
    float x01 = lerp(n001, n101, u.x);
    float x11 = lerp(n011, n111, u.x);
    return lerp(lerp(x00, x10, u.y), lerp(x01, x11, u.y), u.z);
}

// The curl of three noise fields: a swirl that neither gathers particles nor spreads them.
float3 Curl(float3 at)
{
    const float e = 0.1f;
    float3 dx = float3(e, 0, 0);
    float3 dy = float3(0, e, 0);
    float3 dz = float3(0, 0, e);
    float3 b = float3(31.4f, 15.9f, 26.5f);
    float3 c = float3(-27.1f, 82.8f, -18.2f);
    float dPzdy = Noise(at + c + dy) - Noise(at + c - dy);
    float dPydz = Noise(at + b + dz) - Noise(at + b - dz);
    float dPxdz = Noise(at + dz) - Noise(at - dz);
    float dPzdx = Noise(at + c + dx) - Noise(at + c - dx);
    float dPydx = Noise(at + b + dx) - Noise(at + b - dx);
    float dPxdy = Noise(at + dy) - Noise(at - dy);
    return float3(dPzdy - dPydz, dPxdz - dPzdx, dPydx - dPxdy) / (2.0f * e);
}

[shader("compute")]
[numthreads(64, 1, 1)]
void ResetCS(uint3 tid : SV_DispatchThreadID)
{
    if (tid.x < Capacity)
    {
        Free[tid.x] = tid.x;
    }

    if (tid.x == 0)
    {
        Counters[0] = Capacity;
        Counters[1] = 0;
        Counters[2] = 0;
        Counters[3] = 0;
        Counters[4] = 0;
        Arguments[0] = 6;
        Arguments[1] = 0;
        Arguments[2] = 0;
        Arguments[3] = 0;
    }
}

[shader("compute")]
[numthreads(1, 1, 1)]
void BeginCS(uint3 tid : SV_DispatchThreadID)
{
    uint taken = min(Asked, Counters[0]);
    Counters[0] -= taken;
    Counters[1] = taken;
    Counters[2] = Counters[0];
}

[shader("compute")]
[numthreads(64, 1, 1)]
void EmitCS(uint3 tid : SV_DispatchThreadID)
{
    if (tid.x >= Counters[1])
    {
        return;
    }

    uint index = Free[Counters[2] + tid.x];
    uint seed = Hash(Seed ^ Hash(Step * 4099u + tid.x));
    float3 place = mul(float4(StartPlace(seed), 1), Emitter).xyz;
    float3 direction = normalize(mul(float4(StartDirection(seed), 0), Emitter).xyz);
    float speed = lerp(Speed.x, Speed.y, Random(seed));
    float life = max(lerp(Life.x, Life.y, Random(seed)), 0.001f);
    float turn = Random(seed) * Tau;
    float spin = lerp(Spin.x, Spin.y, Random(seed));
    float sizeFactor = 1 + (Random(seed) * 2 - 1) * SizeSpread;

    Particle particle;
    particle.PositionAge = float4(place, 0);
    particle.VelocityLife = float4(direction * speed, life);
    particle.SizeTurnSpin = float4(sizeFactor, turn, spin, asfloat(seed));
    Particles[index] = particle;

    uint slot;
    ATOMIC_ADD(Counters, LivingCount, 1u, slot);
    Living[slot] = index;
}

[shader("compute")]
[numthreads(64, 1, 1)]
void SimulateCS(uint3 tid : SV_DispatchThreadID)
{
    if (tid.x >= Counters[LivingCount])
    {
        return;
    }

    uint index = Living[tid.x];
    Particle particle = Particles[index];
    float age = particle.PositionAge.w + DeltaTime;
    uint slot;
    if (age >= particle.VelocityLife.w)
    {
        ATOMIC_ADD(Counters, 0, 1u, slot);
        Free[slot] = index;
        return;
    }

    float3 velocity = particle.VelocityLife.xyz;
    velocity += Gravity * DeltaTime;
    if (Turbulence > 0)
    {
        float3 at = particle.PositionAge.xyz * TurbulenceScale + float3(0, 0, Time * 0.5f);
        float3 swirl = Curl(at);
        swirl.z *= Flat != 0 ? 0 : 1;
        velocity += swirl * Turbulence * DeltaTime;
    }

    velocity *= 1.0f / (1.0f + Drag * DeltaTime);
    particle.PositionAge = float4(particle.PositionAge.xyz + velocity * DeltaTime, age);
    particle.VelocityLife.xyz = velocity;
    particle.SizeTurnSpin.y += particle.SizeTurnSpin.z * DeltaTime;
    Particles[index] = particle;

    ATOMIC_ADD(Counters, SurvivorCount, 1u, slot);
    Survivors[slot] = index;
}

[shader("compute")]
[numthreads(1, 1, 1)]
void FinishCS(uint3 tid : SV_DispatchThreadID)
{
    Arguments[1] = Counters[SurvivorCount];
    Counters[LivingCount] = 0;
}

// Drawing: each living particle a quad facing the camera, its color, opacity and size taken along its life.
float4x4 World;             // where the particles are drawn: the emitter's place when they move with it
float4x4 ViewProjection;
float3 CameraRight;
float3 CameraUp;
float3 StartColor;
float3 MiddleColor;
float3 EndColor;
float3 Opacity;             // at the start, the middle and the end
float3 Size;                // in meters, at the start, the middle and the end
float Middle;               // where along the life the middle is, in (0, 1)
float Softness;             // how much of the disc fades out to its rim, in (0, 1]
uint Look;                  // 0 a disc, 1 a flame's tongue, 2 a fluttering scrap of paper, 3 a streak along its way

struct ParticlePixel
{
    float4 Position : SV_Position;
    float2 Corner : TEXCOORD0;
    float2 Along : TEXCOORD1;   // the corner across and along the way it moves on the screen
    float2 SeedAge : TEXCOORD2; // its seed in [0, 1) and its age in seconds
    float4 Color : COLOR0;
};

float AlongLife(float3 keys, float t)
{
    return t < Middle
        ? lerp(keys.x, keys.y, t / Middle)
        : lerp(keys.y, keys.z, (t - Middle) / (1.0f - Middle));
}

float3 ColorAlongLife(float t)
{
    return t < Middle
        ? lerp(StartColor, MiddleColor, t / Middle)
        : lerp(MiddleColor, EndColor, (t - Middle) / (1.0f - Middle));
}

static const float2 Corners[6] = { float2(-1, -1), float2(1, -1), float2(-1, 1), float2(1, -1), float2(1, 1), float2(-1, 1) };

[shader("vertex")]
ParticlePixel DrawVS(uint vertexId : SV_VertexID, uint instanceId : SV_InstanceID)
{
    Particle particle = Particles[Survivors[instanceId]];
    float t = saturate(particle.PositionAge.w / particle.VelocityLife.w);
    float size = particle.SizeTurnSpin.x * AlongLife(Size, t) * 0.5f;
    float2 corner = Corners[vertexId];
    float s = sin(particle.SizeTurnSpin.y);
    float c = cos(particle.SizeTurnSpin.y);
    float2 turned = float2(corner.x * c - corner.y * s, corner.x * s + corner.y * c);
    float3 center = mul(float4(particle.PositionAge.xyz, 1), World).xyz;
    float3 place = center + (CameraRight * turned.x + CameraUp * turned.y) * size;

    ParticlePixel pixel;
    pixel.Position = mul(float4(place, 1), ViewProjection);
    pixel.Corner = corner;
    // The way it moves, as the camera sees it: a flame's tip points there; still, it points up the camera.
    float3 velocity = mul(float4(particle.VelocityLife.xyz, 0), World).xyz;
    float2 onScreen = float2(dot(velocity, CameraRight), dot(velocity, CameraUp));
    float2 way = dot(onScreen, onScreen) > 1e-8f ? normalize(onScreen) : float2(0, 1);
    pixel.Along = float2(turned.x * way.y - turned.y * way.x, dot(turned, way));
    pixel.SeedAge = float2((asuint(particle.SizeTurnSpin.w) >> 8) * (1.0f / 16777216.0f), particle.PositionAge.w);
    pixel.Color = float4(ColorAlongLife(t), AlongLife(Opacity, t));
    return pixel;
}

// Smooth noise along one axis, in [-1, 1].
float Wobble(float x)
{
    float cell = floor(x);
    float part = x - cell;
    float from = Hash(asuint(cell) * 747796405u) * (2.0f / 4294967296.0f) - 1.0f;
    float to = Hash(asuint(cell + 1.0f) * 747796405u) * (2.0f / 4294967296.0f) - 1.0f;
    return lerp(from, to, part * part * (3.0f - 2.0f * part));
}

// A flame's tongue: round at its base, narrowing to a tip the way it moves, its sides licked by noise as it lives.
float FlameCoverage(float2 along, float2 seedAge)
{
    float height = saturate(along.y * 0.5f + 0.5f);
    float flicker = seedAge.x * 97.0f - seedAge.y * 6.0f;
    float across = along.x + (Wobble(height * 3.0f + flicker) * 0.35f + Wobble(height * 7.0f + flicker * 1.7f) * 0.15f) * height;
    float width = 0.75f * sqrt(1.0f - height) * (0.6f + 0.4f * smoothstep(0.0f, 0.35f, height));
    float side = abs(across) / max(width, 1e-3f);
    float edge = 1.0f - smoothstep(1.0f - Softness, 1.0f, side);
    float base = smoothstep(0.0f, 0.2f, height);
    return edge * base * (1.0f - height * 0.35f);
}

// A scrap of paper tumbling as it falls: its width shrinks and grows as it turns over, darker on its far side.
float PaperCoverage(float2 corner, float2 seedAge, inout float shade)
{
    float turnOver = cos(seedAge.x * Tau + seedAge.y * (4.0f + seedAge.x * 6.0f));
    shade = 0.55f + 0.45f * abs(turnOver);
    float2 half = float2(max(abs(turnOver), 0.08f), 0.55f);
    float2 inside = abs(corner) / half;
    float rim = max(inside.x, inside.y);
    return 1.0f - smoothstep(1.0f - Softness, 1.0f, rim);
}

// A streak drawn out along its way, as a hot spark or a drop is to the eye: thin across, brightest at its head.
float StreakCoverage(float2 along)
{
    float across = 1.0f - smoothstep(0.12f * (1.0f - Softness * 0.5f), 0.12f, abs(along.x));
    float head = saturate(along.y * 0.5f + 0.5f);
    return across * head * head * (1.0f - smoothstep(0.92f, 1.0f, head));
}

[shader("fragment")]
float4 DrawPS(ParticlePixel pixel) : SV_TARGET
{
    float shade = 1.0f;
    float coverage;
    if (Look == 1)
    {
        coverage = FlameCoverage(pixel.Along, pixel.SeedAge);
    }
    else if (Look == 2)
    {
        coverage = PaperCoverage(pixel.Corner, pixel.SeedAge, shade);
    }
    else if (Look == 3)
    {
        coverage = StreakCoverage(pixel.Along);
    }
    else
    {
        coverage = 1.0f - smoothstep(1.0f - Softness, 1.0f, length(pixel.Corner));
    }
    float alpha = pixel.Color.a * coverage;
    // Premultiplied: added or laid over by the blend the system draws with.
    return float4(pixel.Color.rgb * shade * alpha, alpha);
}

technique Particles
{
    pass Reset
    {
        ComputeShader = ResetCS;
    }

    pass Begin
    {
        ComputeShader = BeginCS;
    }

    pass Emit
    {
        ComputeShader = EmitCS;
    }

    pass Simulate
    {
        ComputeShader = SimulateCS;
    }

    pass Finish
    {
        ComputeShader = FinishCS;
    }

    pass Draw
    {
        VertexShader = DrawVS;
        PixelShader = DrawPS;
    }
}
