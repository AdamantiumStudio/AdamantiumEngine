using System;
using System.Collections.Generic;
using Adamantium.EffectsCompiler;

namespace Adamantium.Graphics.Core;

/// <summary>The shaders of effect passes a device makes, one for a pass's data and the conversions of its textures with samplers; the last to let go of them retires them.</summary>
public sealed class EffectPassShaderCache : IEffectPassShaderCache
{
    private readonly object sync = new();
    private readonly Dictionary<EffectData.Pass, List<IEffectPassShaders>> made = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<IEffectPassShaders, int> references = new(ReferenceEqualityComparer.Instance);
    private readonly IGraphicsDevice device;

    /// <summary>A cache whose shaders <paramref name="device"/> makes.</summary>
    public EffectPassShaderCache(IGraphicsDevice device)
    {
        this.device = device;
    }

    public int Count
    {
        get
        {
            lock (sync)
            {
                return references.Count;
            }
        }
    }

    /// <inheritdoc />
    public IEffectPassShaders Acquire(EffectData data, EffectData.Pass pass, string effectName, string techniqueName,
        string passName, YCbCrConversion[] conversions = null)
    {
        conversions ??= new YCbCrConversion[pass.CountTexturesWithSamplers()];
        IEffectPassShaders shaders;
        lock (sync)
        {
            made.TryGetValue(pass, out var variants);
            shaders = variants?.Find(variant => variant.Conversions.AsSpan().SequenceEqual(conversions));
            if (shaders == null)
            {
                shaders = device.CreateEffectPassShaders(data, pass, effectName, techniqueName, passName, conversions);
                if (variants == null)
                {
                    variants = [];
                    made.Add(pass, variants);
                }

                variants.Add(shaders);
                references.Add(shaders, 0);
            }

            references[shaders]++;
        }

        try
        {
            shaders.Create();
        }
        catch
        {
            Release(shaders);
            throw;
        }

        return shaders;
    }

    /// <inheritdoc />
    public void Release(IEffectPassShaders shaders)
    {
        lock (sync)
        {
            if (--references[shaders] > 0)
            {
                return;
            }

            references.Remove(shaders);
            if (made.TryGetValue(shaders.Pass, out var variants))
            {
                variants.Remove(shaders);
                if (variants.Count == 0)
                {
                    made.Remove(shaders.Pass);
                }
            }
        }

        device.MainDevice.RetireResource(shaders);
    }

    /// <summary>Destroys the shaders no effect let go of.</summary>
    public void Dispose()
    {
        lock (sync)
        {
            foreach (var shaders in references.Keys)
            {
                shaders.Dispose();
            }

            references.Clear();
            made.Clear();
        }
    }
}
