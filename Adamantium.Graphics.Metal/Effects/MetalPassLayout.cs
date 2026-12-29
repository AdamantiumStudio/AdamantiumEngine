using System;
using System.Collections.Generic;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics.Core;
using Adamantium.Metal;
using Adamantium.Vulkan.Spirv;
using Adamantium.Vulkan.Spirv.Cross;
using Adamantium.Vulkan.Spirv.Reflection;

namespace Adamantium.Graphics.Metal.Effects;

/// <summary>The numbers a pass's resources have on Metal, which counts buffers, textures and samplers apart, in place of
/// the sets and bindings Vulkan finds them by.</summary>
internal sealed class MetalPassLayout
{
    // What SPIRV-Cross calls the buffer a whole descriptor set is read from.
    private const uint WholeSet = ~3u;

    private readonly List<EffectData.PassResource> _resources;
    private readonly SpvcMslResourceBinding2[] _numbers;
    private readonly uint _buffers;
    private readonly uint _textures;
    private readonly uint _samplers;
    private readonly YCbCrConversion[] _conversions;

    /// <summary><paramref name="conversions"/> are those of the pass's textures with samplers, in their order.</summary>
    public MetalPassLayout(EffectData.Pass pass, YCbCrConversion[] conversions)
    {
        _resources = pass.Resources;
        _numbers = new SpvcMslResourceBinding2[_resources.Count];
        _conversions = new YCbCrConversion[_resources.Count];
        var withSamplers = 0;
        for (var i = 0; i < _numbers.Length; i++)
        {
            var resource = _resources[i];
            var count = Math.Max(resource.Count, 1);
            if (resource.Type == EffectParameterType.TextureWithSampler)
            {
                _conversions[i] = conversions[withSamplers++];
            }

            _numbers[i] = new SpvcMslResourceBinding2
            {
                Desc_set = resource.Set, Binding = resource.Binding, Count = count, Msl_buffer = _buffers,
                Msl_texture = _textures, Msl_sampler = _samplers
            };
            _buffers += IsBoundAs(resource, BindingType.Buffer) ? count : 0;
            _textures += IsBoundAs(resource, BindingType.Texture) ? count * CountPlanes(i) : 0;
            _samplers += IsBoundAs(resource, BindingType.Sampler) ? count : 0;
        }
    }

    /// <summary>Whether <paramref name="resource"/> is an array of textures of no length, read from a buffer of their
    /// handles.</summary>
    public static bool IsTextureTable(EffectData.PassResource resource) =>
        resource.Count == 0 && IsImage(resource.Type);

    /// <summary>What the pass asks for that these numbers cannot tell; null when nothing.</summary>
    public string FindUnsupported()
    {
        foreach (var resource in _resources)
        {
            if (resource.Count != 1 && !IsImage(resource.Type))
            {
                return $"{resource.Name} is an array, which only textures are";
            }

            if (IsTextureTable(resource) && _resources.Exists(other => other != resource && other.Set == resource.Set))
            {
                return $"a texture array of no length needs a set of its own; {resource.Name} shares set {resource.Set}";
            }
        }

        return _buffers > MetalArguments.BufferCount || _textures > MetalArguments.TextureCount ||
               _samplers > MetalArguments.SamplerCount
            ? $"it has {_buffers} buffers, {_textures} textures and {_samplers} samplers, and Metal takes " +
              $"{MetalArguments.BufferCount}, {MetalArguments.TextureCount} and {MetalArguments.SamplerCount}"
            : null;
    }

    /// <summary>Has <paramref name="compiler"/> number the resources this way.</summary>
    public void Describe(SpirvCompiler compiler)
    {
        var stage = compiler.GetExecutionModel();
        for (var i = 0; i < _numbers.Length; i++)
        {
            var numbers = _numbers[i];
            if (IsTextureTable(_resources[i]))
            {
                // The table is the set itself, its first texture at the start.
                Add(compiler, new SpvcMslResourceBinding2
                {
                    Stage = stage, Desc_set = numbers.Desc_set, Binding = WholeSet, Count = 1,
                    Msl_buffer = numbers.Msl_buffer
                });
                Add(compiler, new SpvcMslResourceBinding2
                {
                    Stage = stage, Desc_set = numbers.Desc_set, Binding = numbers.Binding, Count = 1
                });
                SpirvResultHelper.CheckResult(compiler.MslSetArgumentBufferDeviceAddressSpace(numbers.Desc_set, true),
                    nameof(compiler.MslSetArgumentBufferDeviceAddressSpace));
                continue;
            }

            Add(compiler, new SpvcMslResourceBinding2
            {
                Stage = stage, Desc_set = numbers.Desc_set, Binding = numbers.Binding, Count = numbers.Count,
                Msl_buffer = numbers.Msl_buffer, Msl_texture = numbers.Msl_texture, Msl_sampler = numbers.Msl_sampler
            });
            SpirvResultHelper.CheckResult(compiler.MslAddDiscreteDescriptorSet(numbers.Desc_set),
                nameof(compiler.MslAddDiscreteDescriptorSet));
            if (_conversions[i] != null)
            {
                MetalYCbCrSampler.Describe(compiler, numbers.Desc_set, numbers.Binding, _conversions[i]);
            }
        }
    }

    /// <summary>Where in the pass's list the resource is that has <paramref name="number"/> among those of its
    /// kind.</summary>
    public int Find(BindingType kind, uint number)
    {
        for (var i = 0; i < _numbers.Length; i++)
        {
            if (IsBoundAs(_resources[i], kind) && kind switch
                {
                    BindingType.Buffer or BindingType.InstanceAccelerationStructure => number == _numbers[i].Msl_buffer,
                    BindingType.Texture => number >= _numbers[i].Msl_texture &&
                                           number < _numbers[i].Msl_texture + CountPlanes(i),
                    _ => number == _numbers[i].Msl_sampler
                })
            {
                return i;
            }
        }

        throw new NotSupportedException($"The shader reads a {kind} of number {number}, which its pass does not declare.");
    }

    /// <summary>Whether the texture of <paramref name="number"/> is the CbCr of the one <see cref="Find"/> gives: its
    /// planes are numbered in a row.</summary>
    public bool IsChroma(int resource, uint number) => number > _numbers[resource].Msl_texture;

    private uint CountPlanes(int resource) => (uint)(_conversions[resource]?.Format.PlaneCount ?? 1);

    private static void Add(SpirvCompiler compiler, SpvcMslResourceBinding2 numbers) =>
        SpirvResultHelper.CheckResult(compiler.MslAddResourceBinding2(numbers), nameof(compiler.MslAddResourceBinding2));

    private static bool IsBoundAs(EffectData.PassResource resource, BindingType kind) => kind switch
    {
        // What rays are traced through is numbered among the buffers.
        BindingType.Buffer or BindingType.InstanceAccelerationStructure => IsTextureTable(resource) ||
            resource.Type is EffectParameterType.UniformBuffer or EffectParameterType.StorageBuffer
                or EffectParameterType.AccelerationStructure,
        BindingType.Texture => !IsTextureTable(resource) &&
                               (IsImage(resource.Type) || resource.Type == EffectParameterType.TextureWithSampler),
        BindingType.Sampler => resource.Type is EffectParameterType.Sampler or EffectParameterType.TextureWithSampler,
        _ => false
    };

    private static bool IsImage(EffectParameterType type) => type is EffectParameterType.SampledImage1D
        or EffectParameterType.SampledImage2D or EffectParameterType.SampledImage3D or EffectParameterType.SampledImageCube;
}
