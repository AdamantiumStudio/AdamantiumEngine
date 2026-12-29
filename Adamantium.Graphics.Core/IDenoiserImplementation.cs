using System;

namespace Adamantium.Graphics.Core;

/// <summary>A <see cref="Denoiser"/> on its graphics device.</summary>
public interface IDenoiserImplementation : IDisposable
{
    /// <inheritdoc cref="Denoiser.IsReady"/>
    bool IsReady { get; }

    /// <summary>Clears <paramref name="inputs"/> into <paramref name="output"/>, after what was recorded and before
    /// what is recorded next.</summary>
    void Denoise(in DenoiserInputs inputs, ITexture output);
}
