namespace Adamantium.Graphics.Core;

public interface IDepthStencilBuffer : ITexture
{
    /// <summary>The depth alone, as a shader reads it; null for a buffer not made to be read.</summary>
    ITexture DepthTexture { get; }
}