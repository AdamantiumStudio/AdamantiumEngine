using System;

namespace Adamantium.Graphics.Core;

/// <summary>Makes a clean picture of the few rays a frame traces, by what the frames before it showed. One for each
/// view: it keeps that view's history.</summary>
public sealed class Denoiser : GraphicsResource
{
    private Denoiser(IGraphicsDevice device, in DenoiserDescription description, string name) : base(device, name)
    {
        Description = description;
        Implementation = device.CreateDenoiserImplementation(description);
    }

    public DenoiserDescription Description { get; }

    public IDenoiserImplementation Implementation { get; }

    /// <summary>Whether it is made: that takes up to seconds and goes on aside.</summary>
    public bool IsReady => Implementation.IsReady;

    /// <summary>A denoiser for frames of <paramref name="description"/>.</summary>
    /// <exception cref="NotSupportedException">The device has none
    /// (<see cref="GraphicsAdapter.SupportsDenoising"/>).</exception>
    public static Denoiser New(IGraphicsDevice device, in DenoiserDescription description, string name = "") =>
        new(device, description, name);

    /// <summary>Records the clearing of a frame outside any rendering, once <see cref="IsReady"/>.</summary>
    /// <param name="inputs">What the frame's rays left.</param>
    /// <param name="output">Where the clean picture goes: made to be sampled, drawn into and written by shaders.
    /// </param>
    public void Denoise(in DenoiserInputs inputs, ITexture output) => Implementation.Denoise(inputs, output);

    protected override void Dispose(bool disposeManagedResources)
    {
        if (disposeManagedResources)
        {
            Implementation.Dispose();
        }

        base.Dispose(disposeManagedResources);
    }
}
