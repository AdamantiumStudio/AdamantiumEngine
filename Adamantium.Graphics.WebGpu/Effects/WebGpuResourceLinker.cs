using System;
using System.Collections.Generic;
using System.Runtime.Versioning;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;

namespace Adamantium.Graphics.WebGpu.Effects;

/// <summary>What an effect's parameters are bound to on WebGPU; a sampler state finds its sampler at once.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebGpuResourceLinker(WebGpuSamplers samplers) : IEffectResourceLinker
{
    private readonly Dictionary<EffectData.Parameter, EffectConstantBuffer> _constants = [];
    private readonly Dictionary<EffectData.Parameter, WebGpuBoundResource[]> _bound = [];

    public int Count { get; set; }

    public void Initialize()
    {
        _constants.Clear();
        _bound.Clear();
    }

    /// <summary>What the first element of <paramref name="parameter"/> is bound to; nothing where none is.</summary>
    public WebGpuBoundResource FirstOf(EffectData.Parameter parameter) =>
        _bound.TryGetValue(parameter, out var elements) ? elements[0] : default;

    public T GetResource<T>(EffectData.Parameter resourceName) where T : class =>
        _constants.TryGetValue(resourceName, out var constants)
            ? constants as T
            : FirstOf(resourceName).Resource as T;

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
            elements = new WebGpuBoundResource[parameter.Count];
            _bound.Add(parameter, elements);
        }

        elements[index] = ReferenceEquals(value, GraphicsResource.UnboundResource)
            ? new WebGpuBoundResource(null, null, true)
            : Resolve(parameter, value);
    }

    private WebGpuBoundResource Resolve(EffectData.ResourceParameter parameter, object value)
    {
        switch (parameter.Type)
        {
            case EffectParameterType.Sampler:
                return value is SamplerState state
                    ? new WebGpuBoundResource(state, samplers.SamplerOf(state.Description), false)
                    : default;
            case EffectParameterType.SampledImage1D or EffectParameterType.SampledImage2D
                or EffectParameterType.SampledImage3D or EffectParameterType.SampledImageCube
                or EffectParameterType.TextureWithSampler:
                return new WebGpuBoundResource(value as ITexture, null, false);
            case EffectParameterType.StorageBuffer:
                return new WebGpuBoundResource(value as IBuffer, null, false);
            default:
                throw new NotSupportedException($"'{parameter.Name}' is a {parameter.Type}; effects bind uniform " +
                                                "buffers, samplers, sampled images and storage buffers.");
        }
    }
}
