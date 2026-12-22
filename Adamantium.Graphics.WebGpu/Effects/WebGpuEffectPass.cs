using System;
using System.Runtime.Versioning;
using Adamantium.Core;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Graphics.Effects;
using Adamantium.WebGpu;
using EffectTechnique = Adamantium.Graphics.Core.EffectsFramework.EffectTechnique;

namespace Adamantium.Graphics.WebGpu.Effects;

/// <summary>A pass on WebGPU: a bind group for each its shaders declare, constants at offsets of their own.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebGpuEffectPass : EffectPassBase<WebGpuEffectPassShaders>
{
    private const ulong ConstantsAlignment = 256;

    private readonly WebGpuGraphicsDevice _device;
    private object[][] _bound = [];
    private ulong[][] _sizes = [];
    private uint[][] _offsets = [];

    public WebGpuEffectPass(WebGpuGraphicsDevice device, Effect effect, EffectTechnique technique, EffectData.Pass pass,
        string name) : base(device, effect, technique, pass, name)
    {
        _device = device;
    }

    protected override void ApplyResources()
    {
        var groups = Shaders.Groups;
        if (_bound.Length != groups.Length)
        {
            MakeRoom(groups);
        }

        _device.BeginPass(Shaders);
        for (var i = 0; i < groups.Length; i++)
        {
            var constants = 0;
            for (var binding = 0; binding < groups[i].Bindings.Length; binding++)
            {
                var declared = groups[i].Bindings[binding];
                var resource = groups[i].Resources[binding];
                if (declared.IsUniform)
                {
                    var (page, offset) = Upload(Resources[resource].ConstantBuffer, out _sizes[i][binding]);
                    _bound[i][binding] = page;
                    _offsets[i][constants++] = (uint)offset;
                }
                else
                {
                    _bound[i][binding] = declared.IsDeviceMemory
                        ? _device.MainDevice.DeviceMemory.Buffer
                        : Find(declared, resource);
                }
            }

            _device.UseGroup(i, groups[i].Take(_bound[i], _sizes[i], _device.MainDevice.Frames), _offsets[i]);
        }
    }

    private void MakeRoom(WebGpuPassGroup[] groups)
    {
        _bound = new object[groups.Length][];
        _sizes = new ulong[groups.Length][];
        _offsets = new uint[groups.Length][];
        for (var i = 0; i < groups.Length; i++)
        {
            _bound[i] = new object[groups[i].Bindings.Length];
            _sizes[i] = new ulong[groups[i].Bindings.Length];
            _offsets[i] = new uint[Array.FindAll(groups[i].Bindings, binding => binding.IsUniform).Length];
        }
    }

    private (GpuBuffer Page, ulong Offset) Upload(EffectConstantBuffer constants, out ulong size)
    {
        var (page, offset) = _device.FramePages.UploadRange(constants, ConstantsAlignment);
        var memory = page.WebGpu;
        size = constants.BackingBuffer.Size;
        return (memory.Handle, memory.Offset + offset);
    }

    private object Find(in WgslBinding declared, int index)
    {
        var parameter = Resources[index].Parameter;
        var linker = (EffectResourceLinker)Effect.ResourceLinker;
        var standIns = _device.MainDevice.StandIns;
        switch (Resources[index].Resource.Type)
        {
            case EffectParameterType.Sampler:
            {
                var sampler = First(linker.GetSamplers(parameter.ParameterDescription));
                if (sampler?.Handle is GpuSampler made) return made;

                ReportUnbound(parameter, sampler);
                return standIns.SamplerOf(declared);
            }
            case EffectParameterType.TextureWithSampler when declared.IsSampler:
                return standIns.SamplerOf(declared);
            case EffectParameterType.StorageBuffer:
            {
                var buffer = First(linker.GetStorageBuffers(parameter.ParameterDescription));
                if (IsLive(buffer?.Resource))
                {
                    throw new NotSupportedException(
                        $"{Effect.Name}.{parameter.Name}: on WebGPU a buffer is read by its address, not bound.");
                }

                ReportUnbound(parameter, buffer);
                return standIns.Buffer;
            }
            default:
            {
                var texture = First(linker.GetSampledImages(parameter.ParameterDescription));
                if (IsLive(texture?.Resource))
                {
                    return texture.Resource.WebGpu.ViewOf(declared.Dimension, declared.SampleType);
                }

                ReportUnbound(parameter, texture);
                return standIns.TextureOf(declared);
            }
        }
    }

    private static ResourceInfo<T> First<T>(ResourceInfo<T>[] bound) where T : class =>
        bound.Length > 0 ? bound[0] : null;

    private static bool IsLive(GraphicsResource resource) =>
        resource is { IsRetired: false } and not DisposableObject { IsDisposed: true };
}
