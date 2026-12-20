namespace Adamantium.Graphics.Core;

/// <summary>A shader a device made from a <see cref="ShaderDescription"/>; the device that made it destroys it.</summary>
public interface IShader
{
    ShaderStages Stage { get; }
}
