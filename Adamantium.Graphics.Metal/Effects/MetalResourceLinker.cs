using System;
using System.Collections.Generic;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;

namespace Adamantium.Graphics.Metal.Effects;

/// <summary>What an effect's parameters are bound to on Metal; a sampler state finds its sampler at once.</summary>
internal sealed class MetalResourceLinker(MetalSamplers samplers) : IEffectResourceLinker
{
    private readonly Dictionary<EffectData.Parameter, EffectConstantBuffer> _constants = [];
    private readonly Dictionary<EffectData.Parameter, MetalBoundResource[]> _bound = [];

    public int Count { get; set; }

    public void Initialize()
    {
        _constants.Clear();
        _bound.Clear();
    }

    /// <summary>What an element of <paramref name="parameter"/> is bound to; nothing where none is.</summary>
    public MetalBoundResource GetBound(EffectData.Parameter parameter, uint index = 0) =>
        _bound.TryGetValue(parameter, out var elements) && index < elements.Length ? elements[index] : default;

    public T GetResource<T>(EffectData.Parameter resourceName) where T : class =>
        _constants.TryGetValue(resourceName, out var constants)
            ? constants as T
            : GetBound(resourceName).Resource as T;

    public T[] GetResources<T>(EffectData.Parameter resourceName) where T : class =>
        _bound.TryGetValue(resourceName, out var elements)
            ? Array.ConvertAll(elements, element => element.Resource as T)
            : null;

    public void SetResource<T>(EffectData.ResourceParameter paramDescription, T value) =>
        Bind(paramDescription, value, 0);

    public void SetResource<T>(EffectData.ResourceParameter resourceName, params T[] valueArray) where T : class =>
        SetResource(resourceName, 0, valueArray);

    public void SetResource<T>(EffectData.ResourceParameter parameter, int index, params T[] values) where T : class
    {
        for (var i = 0; i < values.Length; i++)
        {
            Bind(parameter, values[i], index + i);
        }
    }

    public object[] GetBoundValues(EffectData.Parameter resource) => GetResources<object>(resource);

    private void Bind(EffectData.ResourceParameter parameter, object value, int index)
    {
        if (parameter.Type == EffectParameterType.UniformBuffer)
        {
            _constants[parameter] = value as EffectConstantBuffer;
            return;
        }

        if (index >= parameter.Count)
        {
            return;
        }

        if (!_bound.TryGetValue(parameter, out var elements))
        {
            elements = new MetalBoundResource[parameter.Count];
            _bound.Add(parameter, elements);
        }

        elements[index] = ReferenceEquals(value, GraphicsResource.UnboundResource)
            ? new MetalBoundResource(null, default, true)
            : Resolve(parameter, value);
    }

    private MetalBoundResource Resolve(EffectData.ResourceParameter parameter, object value)
    {
        switch (parameter.Type)
        {
            case EffectParameterType.Sampler:
                return value is SamplerState state
                    ? new MetalBoundResource(state, samplers.GetId(state.Description), false)
                    : default;
            case EffectParameterType.SampledImage1D or EffectParameterType.SampledImage2D
                or EffectParameterType.SampledImage3D or EffectParameterType.SampledImageCube
                when value is ITexture { YCbCrConversion: not null } converted:
                throw new NotSupportedException($"'{parameter.Name}' is a {parameter.Type}, and {converted.Name} of " +
                                                $"{converted.SurfaceFormat} is sampled through its conversion; declare " +
                                                "the parameter as a Sampler2D.");
            case EffectParameterType.SampledImage1D or EffectParameterType.SampledImage2D
                or EffectParameterType.SampledImage3D or EffectParameterType.SampledImageCube
                or EffectParameterType.TextureWithSampler:
                return new MetalBoundResource(value as ITexture, default, false);
            case EffectParameterType.StorageBuffer:
                return new MetalBoundResource(value as IBuffer, default, false);
            case EffectParameterType.AccelerationStructure:
                return new MetalBoundResource(value as RayTracingScene, default, false);
            default:
                throw new NotSupportedException($"'{parameter.Name}' is a {parameter.Type}; effects bind uniform " +
                                                "buffers, samplers, sampled images, storage buffers and scenes for " +
                                                "rays.");
        }
    }
}
