// A mesh's vertices read from memory float by float: no layout rules come between.
#pragma once

// The floats of the engine's MeshVertex, and where in it what is lit by begins.
static const uint VertexFloats = 25;
static const uint NormalPlace = 7;
static const uint TexturePlace = 10;
static const uint TangentPlace = 18;

float2 TwoAt(float* data)
{
    return float2(data[0], data[1]);
}

float3 ThreeAt(float* data)
{
    return float3(data[0], data[1], data[2]);
}

float4 FourAt(float* data)
{
    return float4(data[0], data[1], data[2], data[3]);
}
