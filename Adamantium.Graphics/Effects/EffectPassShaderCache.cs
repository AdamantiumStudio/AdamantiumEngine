using System;
using System.Collections.Generic;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics.Core;

namespace Adamantium.Graphics.Effects;

/// <summary>
/// The shaders of effect passes on a logical device, one <see cref="EffectPassShaders"/> for a pass's data and the
/// conversions of its textures with samplers: the effects of that data on every render device hold the same, and the last
/// to let go of them retires them.
/// </summary>
internal sealed class EffectPassShaderCache : IEffectPassShaderCache
{
    private readonly object sync = new();
    private readonly Dictionary<EffectData.Pass, List<EffectPassShaders>> made = new(ReferenceEqualityComparer.Instance);
    private readonly VulkanGraphicsDevice device;
    private readonly DescriptorModel model;

    /// <summary>A cache that makes shaders on <paramref name="device"/>, for the descriptor <paramref name="model"/> it
    /// binds them with.</summary>
    internal EffectPassShaderCache(VulkanGraphicsDevice device, DescriptorModel model)
    {
        this.device = device;
        this.model = model;
    }

    /// <inheritdoc />
    public int Count
    {
        get
        {
            lock (sync)
            {
                var count = 0;
                foreach (var variants in made.Values)
                {
                    count += variants.Count;
                }

                return count;
            }
        }
    }

    /// <summary>The shaders of <paramref name="pass"/> of <paramref name="data"/> whose textures with samplers turn Y'CbCr
    /// to RGB by <paramref name="conversions"/> - none, where not given -, made the first time they are asked for - the
    /// cache is not held while they are, so the shaders of other passes are taken and let go of meanwhile; each call is
    /// answered by one <see cref="Release"/>.</summary>
    /// <exception cref="System.NotSupportedException">The pass's resources do not fit the descriptor model or the
    /// device's limits.</exception>
    public EffectPassShaders Acquire(EffectData data, EffectData.Pass pass, string effectName, string techniqueName,
        string passName, YCbCrConversion[] conversions = null)
    {
        conversions ??= new YCbCrConversion[EffectPassShaders.TexturesWithSamplersOf(pass)];
        EffectPassShaders shaders;
        lock (sync)
        {
            if (!made.TryGetValue(pass, out var variants))
            {
                variants = [];
                made.Add(pass, variants);
            }

            shaders = variants.Find(variant => variant.Conversions.AsSpan().SequenceEqual(conversions));
            if (shaders == null)
            {
                shaders = model == DescriptorModel.Sets
                    ? new SetsEffectPassShaders(device, data, pass, effectName, techniqueName, passName, conversions)
                    : new HeapEffectPassShaders(device, data, pass, effectName, techniqueName, passName, conversions);
                variants.Add(shaders);
            }

            shaders.References++;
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

    /// <summary>Lets go of shaders <see cref="Acquire"/> gave; the last release retires them.</summary>
    public void Release(EffectPassShaders shaders)
    {
        lock (sync)
        {
            if (--shaders.References > 0)
            {
                return;
            }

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
            foreach (var variants in made.Values)
            {
                foreach (var shaders in variants)
                {
                    shaders.Dispose();
                }
            }

            made.Clear();
        }
    }
}
