using Adamantium.Mathematics;

namespace Adamantium.Engine.WebGpuTests.Scene;

/// <summary>A square the shader reads by its address: its corner and size, and its color.</summary>
public readonly record struct Square(Vector4<float> Place, Vector4<float> Color);
