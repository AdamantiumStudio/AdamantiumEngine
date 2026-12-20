namespace Adamantium.Graphics.Core;

/// <summary>What a shader that reads no bound resources is made from; its name names its binary-cache file, and a mesh shader drawn without a task shader says so.</summary>
public sealed class ShaderDescription
{
    public ShaderStages Stage { get; init; }

    public ShaderStages NextStages { get; init; }

    public byte[] Code { get; init; }

    public string EntryPoint { get; init; } = "main";

    public string Name { get; init; }

    public bool WithoutTaskShader { get; init; }
}
